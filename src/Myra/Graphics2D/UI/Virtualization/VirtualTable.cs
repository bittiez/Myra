#nullable enable

using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using Microsoft.Xna.Framework;
using Myra.Graphics2D.UI.Styles;

namespace Myra.Graphics2D.UI.Virtualization
{
	/// <summary>Whole-table condition, which decides whether rows are shown at all.</summary>
	/// <summary>
	/// Table whose widget count is bounded by viewport pixels rather than by row count: a four-hundred
	/// thousand row table holds about twenty row widgets.
	/// <para>
	/// Rows come from an <see cref="ITableSource{T}"/>, which owns all fetching policy; the table only
	/// states what it wants on screen. Data residency and widget residency are independent, so a row can
	/// be on screen before its data has arrived and is drawn as a placeholder until then.
	/// </para>
	/// <para>
	/// Rows must be homogeneous. Recycling rebinds one pooled row from index to index and assumes the
	/// cell widget types never change, so a per-row template would bind a text cell into an image column.
	/// </para>
	/// </summary>
	/// <typeparam name="T">Row type.</typeparam>
	public partial class VirtualTable<T> : Widget
	{
		/// <summary>Rows the sampler measures when a sizing mode does not say how many.</summary>
		private const int DefaultSampleRows = 32;

		#region Public events

		/// <summary>Raised after a drain changed what the table holds.</summary>
		public event EventHandler? RowsLoaded;

		/// <summary>Raised when the sort order changes.</summary>
		public event EventHandler? SortChanged;

		/// <summary>Raised when the filter changes.</summary>
		public event EventHandler? FilterChanged;

		/// <summary>Raised when the scroll offset changes.</summary>
		public event EventHandler? ScrollPositionChanged;

		/// <summary>
		/// Raised for every failed fetch, visible or not. Only a failure overlapping the visible window
		/// also sets <see cref="LastError"/> and blanks the table.
		/// </summary>
		public event EventHandler<TableErrorEventArgs>? FetchFailed;

		#endregion

		#region Private members

		private readonly RowVirtualizer _virtualizer = new RowVirtualizer();
		private readonly ScrollBars _scrollBars = new ScrollBars();
		private readonly List<VirtualTableRow> _pool = new List<VirtualTableRow>();
		private readonly VirtualTableViewport _viewport = new VirtualTableViewport();

		private ITableSource<T>? _source;
		private FilterClause<T>? _filter;
		private RowSizing _rowSizing = RowSizing.Auto();

		private ColumnSizing[] _sizings = Array.Empty<ColumnSizing>();
		private int[] _autoWidths = Array.Empty<int>();
		private int[] _columnWidths = Array.Empty<int>();
		private VirtualTableRow? _sampleRow;
		private int _totalColumnWidth;

		private Widget? _stateOverlay;
		private TableState _overlayState = TableState.Rows;

		private IBrush? _alternateRowBackground;
		private IBrush? _selectionBackground;
		private IBrush? _selectionHoverBackground;
		private Rectangle _viewportBounds;
		private int _defaultRowHeight = 20;

		private int _rowCount;
		private int _bindableMax;
		private int _scrollOffset;
		private int _lastWindowOffset;
		private int _lastWindowLimit;

		private bool _sourceHooked;
		private bool _cellsDirty = true;
		private bool _sampleDirty = true;
		private volatile bool _pagesPending;

		#endregion

		#region Public accessors

		/// <summary>
		/// Where rows come from. Assigning bumps <see cref="QueryVersion"/> and returns to the top.
		/// </summary>
		public ITableSource<T>? Source
		{
			get => _source;

			set
			{
				if (ReferenceEquals(_source, value))
				{
					return;
				}

				UnhookSource();
				_source?.CancelAll();

				_source = value;

				if (Desktop != null)
				{
					HookSource();
				}

				BumpQueryVersion();
			}
		}

		/// <summary>
		/// Columns, in display order. Adding, removing or reordering rebuilds every pooled row's cells and
		/// re-samples; none of that happens on the scroll path.
		/// </summary>
		public ObservableCollection<TableColumn<T>> Columns { get; } = new ObservableCollection<TableColumn<T>>();

		/// <summary>
		/// Rows to keep, or null for all of them. Assigning bumps <see cref="QueryVersion"/>.
		/// </summary>
		public FilterClause<T>? Filter
		{
			get => _filter;

			set
			{
				if (ReferenceEquals(_filter, value))
				{
					return;
				}

				_filter = value;
				BumpQueryVersion();
				FilterChanged?.Invoke(this, EventArgs.Empty);
			}
		}

		/// <summary>
		/// Sort terms in priority order. An observable collection so that in-place mutation is visible -
		/// with a plain list, <c>Sort.Add(...)</c> would change nothing until the property was reassigned.
		/// </summary>
		public ObservableCollection<SortSpec<T>> Sort { get; } = new ObservableCollection<SortSpec<T>>();

		/// <summary>
		/// Query generation. A monotonic counter, not a timestamp: it is stamped onto every outgoing query
		/// and pages carrying a superseded value are dropped at drain.
		/// </summary>
		public long QueryVersion { get; private set; }

		/// <summary>
		/// How row height is decided. Assigning replaces the extent map, since a uniform height and a
		/// per-row height need different storage.
		/// </summary>
		/// <exception cref="ArgumentNullException">The value is null.</exception>
		public RowSizing RowSizing
		{
			get => _rowSizing;

			set
			{
				_rowSizing = value ?? throw new ArgumentNullException(nameof(value));
				RebuildExtentMap();
				_sampleDirty = true;
				InvalidateMeasure();
			}
		}

		/// <summary>
		/// Height of one row, required by <see cref="RowSizingType.PerItem"/> and ignored otherwise.
		/// </summary>
		public Func<T, int>? RowHeightProvider { get; set; }

		/// <summary>Whether the view may sit between rows or only on a row boundary.</summary>
		public ScrollUnit ScrollUnit { get; set; } = ScrollUnit.Pixel;

		/// <summary>Extra rows bound either side of the visible range, so fast scrolling shows no gaps.</summary>
		public int Overscan { get; set; } = 2;

		/// <summary>Pixels from the top of the extent to the top of the viewport.</summary>
		public int ScrollOffset => _scrollOffset;

		/// <summary>Wheel step. Read by the table's own wheel handling, not by the scrollbars.</summary>
		public int ScrollMultiplier { get; set; } = 10;

		/// <summary>Shown in place of the rows when there are none and none are coming.</summary>
		public Func<Widget>? EmptyTemplate { get; set; }

		/// <summary>Shown in place of the rows while the first page is still in flight.</summary>
		public Func<Widget>? LoadingTemplate { get; set; }

		/// <summary>Shown in place of the rows when a visible fetch failed.</summary>
		public Func<Widget>? ErrorTemplate { get; set; }

		/// <summary>
		/// Why the visible rows could not be fetched, or null. A prefetch or overscan failure raises
		/// <see cref="FetchFailed"/> without setting this - a block the user cannot see must not blank an
		/// otherwise healthy table. Cleared by <see cref="Refresh"/> and by any query change.
		/// </summary>
		public Exception? LastError { get; private set; }

		#endregion

		#region Ctor

		/// <summary>Creates a table.</summary>
		/// <param name="stylesheet">Stylesheet to take the style from.</param>
		/// <param name="styleName">Name of the style to apply.</param>
		public VirtualTable(Stylesheet stylesheet, string styleName = Stylesheet.DefaultStyleName)
		{
			HorizontalAlignment = HorizontalAlignment.Stretch;
			VerticalAlignment = VerticalAlignment.Stretch;

			Children.Add(_viewport);

			Columns.CollectionChanged += OnColumnsChanged;
			Sort.CollectionChanged += OnSortCollectionChanged;

			SetStyle(stylesheet, styleName);
			RebuildExtentMap();
		}

		/// <summary>Creates a table styled from the current stylesheet.</summary>
		/// <param name="styleName">Name of the style to apply.</param>
		public VirtualTable(string styleName = Stylesheet.DefaultStyleName) : this(Stylesheet.Current, styleName)
		{
		}

		#endregion

		#region Public methods

		/// <summary>
		/// Bumps the query version, clears the error, flushes the source and returns to the top.
		/// </summary>
		public void Refresh()
		{
			_source?.Refresh();
			BumpQueryVersion();
		}

		/// <summary>Moves the view, clamped to the extent on the next layout pass.</summary>
		/// <param name="offset">Pixels from the top of the extent.</param>
		public void SetScrollOffset(int offset)
		{
			if (offset < 0)
			{
				offset = 0;
			}

			if (offset == _scrollOffset)
			{
				return;
			}

			_scrollOffset = offset;
			_virtualizer.ScrollOffset = offset;
			InvalidateArrange();
			ScrollPositionChanged?.Invoke(this, EventArgs.Empty);
		}

		#endregion

		#region Myra overrides

		/// <summary>
		/// Reports the content's size, capped at what the parent offers - a virtualized table must never
		/// ask for its whole extent, or a parent that honours the request would arrange every row.
		/// </summary>
		/// <param name="availableSize">Space the parent offers.</param>
		/// <returns>The desired size.</returns>
		protected override Point InternalMeasure(Point availableSize)
		{
			var extent = _virtualizer.ExtentMap?.Extent ?? 0;

			return new Point(
				Cap(_totalColumnWidth, availableSize.X),
				Cap(extent, availableSize.Y));
		}

		/// <inheritdoc />
		protected override void InternalArrange()
		{
			var bounds = ActualBounds;

			EnsureColumnArrays();

			// Before the bind loop, not after: a query version change has to reach the source while this
			// pass can still read the result, or the pass renders the superseded view.
			_source?.EnsureRows(BuildQuery());

			SampleIfNeeded();
			UpdateRowCounts(bounds.Height);

			var viewportBounds = LayoutChrome(bounds);
			_viewportBounds = viewportBounds;

			ClampScroll(viewportBounds.Height);
			UpdateScrollBars(bounds, viewportBounds);
			UpdateStateOverlay(bounds);

			_viewport.Arrange(viewportBounds);

			if (_viewport.Visible)
			{
				BindVisibleRows(viewportBounds);
			}
		}

		/// <inheritdoc />
		public override void InternalRender(RenderContext context)
		{
			if (_pagesPending)
			{
				_pagesPending = false;
				DrainMailbox();
			}

			base.InternalRender(context);

			_scrollBars.Render(context);
		}

		/// <inheritdoc />
		public override Desktop Desktop
		{
			get => base.Desktop;

			internal set
			{
				if (value == null)
				{
					// A source outlives the table that showed it, so its event would keep a removed table
					// reachable. Cancelling also stops completions landing in a mailbox nobody drains.
					UnhookSource();
					_source?.CancelAll();
				}

				base.Desktop = value;

				if (value != null)
				{
					HookSource();
				}
			}
		}

		/// <inheritdoc />
		protected override void ApplyStyle(WidgetStyle style)
		{
			base.ApplyStyle(style);

			var tableStyle = (VirtualTableStyle)style;

			if (tableStyle.ScrollStyle != null)
			{
				_scrollBars.ApplyStyle(tableStyle.ScrollStyle);
			}

			_alternateRowBackground = tableStyle.AlternateRowBackground;
			_selectionBackground = tableStyle.SelectionBackground;
			_selectionHoverBackground = tableStyle.SelectionHoverBackground;
			_defaultRowHeight = tableStyle.DefaultRowHeight > 0 ? tableStyle.DefaultRowHeight : 1;

			RebuildExtentMap();
			_sampleDirty = true;
		}

		internal override IDictionary GetStylesDictionary(Stylesheet stylesheet) => stylesheet.VirtualTableStyles;

		#endregion

		/// <summary>
		/// Natural size capped at what is on offer: a virtualized widget must never ask for its whole
		/// extent, since a parent that honoured the request would arrange every row.
		/// </summary>
		/// <param name="desired">Size the content wants, or 0 when it is not known yet.</param>
		/// <param name="available">Size the parent offers.</param>
		/// <returns>The smaller of the two, never negative.</returns>
		private static int Cap(int desired, int available)
		{
			if (available < 0)
			{
				available = 0;
			}

			return desired > 0 && desired < available ? desired : available;
		}
	}
}
