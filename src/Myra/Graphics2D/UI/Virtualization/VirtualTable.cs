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

		/// <summary>
		/// Raised when a drain added rows past the end of what the table held. Carries where they start
		/// and how many - the hook a consumer wanting a forced stick handles.
		/// </summary>
		public event EventHandler<RowsChangedEventArgs>? RowsAppended;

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
		private ColumnBounds[] _columnBounds = Array.Empty<ColumnBounds>();
		private readonly List<TableColumn<T>> _subscribedColumns = new List<TableColumn<T>>();

		/// <summary>The leading selection column, or null when <see cref="ShowSelectionColumn"/> is off.</summary>
		private SelectionColumn<T>? _selectionColumn;
		private int[] _autoWidths = Array.Empty<int>();
		private int[] _columnWidths = Array.Empty<int>();
		private int[] _previousColumnWidths = Array.Empty<int>();
		private bool _columnWidthsChanged;
		private long? _suppressAnchorForVersion;
		private VirtualTableRow? _sampleRow;
		private int _totalColumnWidth;

		private Panel? _stateOverlay;
		private TableState _overlayState = TableState.Rows;
		private Panel? _busyOverlay;
		private DateTime? _busySince;

		private Rectangle _viewportBounds;
		private IBrush? _alternateRowBackground;
		private IBrush? _rowHoverBackground;
		private IBrush? _selectionBackground;
		private IBrush? _selectionHoverBackground;
		private int _defaultRowHeight = 20;

		/// <summary>
		/// Row count the last layout pass bound against. Distinct from <see cref="RowCount"/>, which is
		/// live: the bind loop must not see the count change underneath it mid-pass.
		/// </summary>
		private int _boundRowCount;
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
		/// Whether the leading selection column is shown: a check box per row, and a tri-state select-all
		/// in its header.
		/// </summary>
		/// <remarks>
		/// The column is the table's, not the collection's - <see cref="Columns"/> stays exactly what the
		/// consumer put in it, so turning this on shifts no index the consumer holds. The cost is that it
		/// is pinned leftmost and cannot be reordered.
		/// </remarks>
		public bool ShowSelectionColumn
		{
			get => _selectionColumn != null;

			set
			{
				if (value == (_selectionColumn != null))
				{
					return;
				}

				_selectionColumn = value ? new SelectionColumn<T>() : null;
				OnColumnSetChanged();
			}
		}

		/// <summary>
		/// Columns the table actually lays out: the selection column, when shown, then
		/// <see cref="Columns"/>. Every internal index is an index into this, never into
		/// <see cref="Columns"/>.
		/// </summary>
		private int EffectiveColumnCount => Columns.Count + (_selectionColumn != null ? 1 : 0);

		/// <summary>
		/// Column at an effective index.
		/// </summary>
		/// <param name="index">Position in the laid-out order.</param>
		/// <returns>The column.</returns>
		private TableColumn<T> EffectiveColumn(int index) =>
			_selectionColumn == null
				? Columns[index]
				: index == 0
					? _selectionColumn
					: Columns[index - 1];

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

		/// <summary>
		/// Pixels from the top of the extent to the top of the viewport.
		/// </summary>
		/// <remarks>
		/// Reads back whatever was last requested until layout clamps it, since the clamp needs a viewport
		/// height that only a layout pass knows. Setting 1,000,000 on a short table reads as 1,000,000
		/// until the next pass settles it.
		/// </remarks>
		public int ScrollOffset => _scrollOffset;

		/// <summary>
		/// Rows that exist: the source's total when it knows one, its loaded count otherwise. Excludes the
		/// unknown-count pad.
		/// </summary>
		/// <remarks>
		/// Live rather than whatever the last layout pass bound against, so it is correct the moment
		/// <see cref="Filter"/> or <see cref="Sort"/> changes. Getting there means handing the source the
		/// current query first, since it learns of a filter change no other way - version-gated, so
		/// repeated reads cost nothing, but the first read after a change does the work the next layout
		/// pass would otherwise have done.
		/// </remarks>
		public int RowCount
		{
			get
			{
				var source = _source;
				if (source == null)
				{
					return 0;
				}

				source.EnsureRows(BuildQuery());

				return source.TotalCount ?? source.LoadedCount;
			}
		}

		/// <summary>
		/// Row widgets allocated as of the last layout pass. Diagnostic: this is the number that must stay
		/// bounded by the viewport rather than tracking <see cref="RowCount"/>. The pool is only ever
		/// resized during layout, so there is no live value to report.
		/// </summary>
		public int PoolSize => _pool.Count;

		/// <summary>Brush behind every other row, or null for no banding.</summary>
		public IBrush? AlternateRowBackground
		{
			get => _alternateRowBackground;
			set => SetRowBrush(ref _alternateRowBackground, value);
		}

		/// <summary>Brush behind an unselected row under the mouse, or null for no hover highlight.</summary>
		public IBrush? RowHoverBackground
		{
			get => _rowHoverBackground;
			set => SetRowBrush(ref _rowHoverBackground, value);
		}

		/// <summary>Brush behind a selected row.</summary>
		public IBrush? SelectionBackground
		{
			get => _selectionBackground;
			set => SetRowBrush(ref _selectionBackground, value);
		}

		/// <summary>
		/// Brush behind a selected row under the mouse. Null falls back to
		/// <see cref="SelectionBackground"/>, so hovering a selected row never makes it look unselected.
		/// </summary>
		public IBrush? SelectionHoverBackground
		{
			get => _selectionHoverBackground;
			set => SetRowBrush(ref _selectionHoverBackground, value);
		}

		/// <summary>
		/// True while the source has a query-level operation in flight. Forwarded so a consumer never has
		/// to reach through to the source for UI-facing state.
		/// </summary>
		public bool IsBusy => _source?.IsBusy ?? false;

		/// <summary>
		/// Brush filling the table behind an empty, loading or error message. Null leaves it unpainted,
		/// which is fine when the rows are hidden anyway - the message then sits on whatever the table's
		/// own background is.
		/// </summary>
		public IBrush? OverlayBackground { get; set; }

		/// <summary>
		/// Brush filling the table behind the busy message. This one is a scrim: the stale rows stay
		/// visible underneath, so a translucent brush is what marks them as not current.
		/// </summary>
		public IBrush? BusyBackground { get; set; }

		/// <summary>Shown in place of the rows when there are none and none are coming.</summary>
		public TableContent EmptyContent { get; set; }

		/// <summary>Shown in place of the rows while the first page is still in flight.</summary>
		public TableContent LoadingContent { get; set; }

		/// <summary>Shown in place of the rows when a visible fetch failed.</summary>
		public TableContent ErrorContent { get; set; }

		/// <summary>
		/// Shown <b>over</b> the rows, not instead of them, while <see cref="IsBusy"/> persists past
		/// <see cref="BusyDelay"/>. Keeping the stale rows visible is what makes a re-sort read as a
		/// re-sort rather than as the table emptying itself.
		/// </summary>
		public TableContent BusyContent { get; set; } = "Loading...";

		/// <summary>
		/// How long the source must stay busy before <see cref="BusyContent"/> appears. A rebuild that
		/// settles inside this shows nothing at all, which is the point - an overlay that flashes for two
		/// frames is worse than no overlay.
		/// </summary>
		public TimeSpan BusyDelay { get; set; } = TimeSpan.FromMilliseconds(150);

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

			// Matches KeyboardNavigation's default; the property keeps the two in step after that.
			AcceptsKeyboardFocus = true;

			Children.Add(_headerHost);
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
			UpdateSticking();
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
				Cap(NaturalWidth(), availableSize.X),
				Cap(extent, availableSize.Y));
		}

		/// <summary>
		/// Width the columns want, independent of any previous layout pass.
		/// </summary>
		/// <returns>The sum of what every column needs, plus the vertical gutter.</returns>
		/// <remarks>
		/// Must be finite and must not be derived from the width just offered. Reporting the last pass's
		/// resolved total makes a parent that sizes to content ratchet down by the gutter each measure;
		/// reporting "everything offered" because a column fills makes it swell to whatever the measure
		/// pass happened to pass in, which for an unconstrained parent is the screen. A share contributes
		/// only its floor here - expanding is what arrange is for.
		/// </remarks>
		private int NaturalWidth()
		{
			var total = 0;

			for (var i = 0; i < _sizings.Length; i++)
			{
				total += _sizings[i].Type switch
				{
					ColumnSizingType.Pixels => (int)_sizings[i].Value,
					ColumnSizingType.Auto => i < _autoWidths.Length ? _autoWidths[i] : 0,
					_ => ColumnFloor(i)
				};
			}

			return total == 0 ? 0 : total + _scrollBars.VerticalWidth;
		}

		/// <summary>Smallest width a share-sized column will ever resolve to.</summary>
		private int ColumnFloor(int index) =>
			index < EffectiveColumnCount ? EffectiveColumn(index).MinWidth ?? MinColumnWidth : MinColumnWidth;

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

			ClampHorizontalScroll(viewportBounds.Width);
			ClampScroll(viewportBounds.Height);
			UpdateScrollBars(bounds, viewportBounds);
			UpdateStateOverlay(bounds);
			UpdateBusyOverlay(bounds);

			_viewport.Arrange(viewportBounds);

			if (_viewport.Visible)
			{
				BindVisibleRows(viewportBounds);
			}
		}

		/// <inheritdoc />
		public override void InternalRender(RenderContext context)
		{
			UpdatePaging();

			if (_pagesPending)
			{
				_pagesPending = false;
				DrainMailbox();
			}

			base.InternalRender(context);

			_scrollBars.Render(context);
			RenderGridLines(context);
			RenderReorderFeedback(context);
		}

		/// <inheritdoc />
		public override Desktop Desktop
		{
			get => base.Desktop;

			internal set
			{
				if (base.Desktop != null)
				{
					base.Desktop.TouchMoved -= DesktopTouchMoved;
					base.Desktop.TouchUp -= DesktopTouchUp;
				}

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
					// A missed unsubscribe here leaks the whole table through Desktop's event.
					value.TouchMoved += DesktopTouchMoved;
					value.TouchUp += DesktopTouchUp;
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

			_headerStyle = tableStyle.HeaderStyle;
			_selectionCheckStyle = tableStyle.SelectionCheckStyle;
			DropIndicatorBrush = tableStyle.DropIndicatorBrush;
			DraggedColumnBrush = tableStyle.DraggedColumnBrush;
			FocusedRowBorder = tableStyle.FocusedRowBorder;
			GridLines.CopyFrom(tableStyle.GridLines);

			// The style carries the header font, and the reserve is a glyph width in that font.
			_markerReserve = -1;
			HeaderBackground = tableStyle.HeaderBackground;
			OverlayBackground = tableStyle.OverlayBackground;
			BusyBackground = tableStyle.BusyBackground;
			_headerHeight = 0;
			AlternateRowBackground = tableStyle.AlternateRowBackground;
			RowHoverBackground = tableStyle.RowHoverBackground;
			SelectionBackground = tableStyle.SelectionBackground;
			SelectionHoverBackground = tableStyle.SelectionHoverBackground;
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
		/// <summary>
		/// Assigns a row brush and schedules a rebind, since the brushes are applied per row during
		/// binding rather than read back on each paint.
		/// </summary>
		private void SetRowBrush(ref IBrush? field, IBrush? value)
		{
			if (ReferenceEquals(field, value))
			{
				return;
			}

			field = value;
			InvalidateArrange();
		}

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
