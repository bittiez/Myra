#nullable enable

using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Xna.Framework;
using Myra.Events;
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

		/// <summary>Raised when <see cref="Filter"/> changes.</summary>
		public event EventHandler? FilterChanged;

		/// <summary>Raised when <see cref="BaseFilter"/> changes.</summary>
		public event EventHandler? BaseFilterChanged;

		/// <summary>
		/// Raised when <see cref="EffectiveFilter"/> changes, which either of the other two does. The one
		/// to handle for "the rows are about to change"; <see cref="FilterChanged"/> is the one to handle
		/// when routing a filter pane, which has no business hearing about <see cref="BaseFilter"/>.
		/// </summary>
		public event EventHandler? EffectiveFilterChanged;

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
		private FilterClause<T>? _baseFilter;

		/// <summary>Cached <see cref="EffectiveFilter"/>; <c>_effectiveValid</c> says whether it stands.</summary>
		private FilterClause<T>? _effectiveFilter;
		private bool _effectiveValid = true;

		/// <summary>
		/// The filter the source has been given, which is <see cref="EffectiveFilter"/> as of the last
		/// time one was applied. The two differ only while a change waits for
		/// <see cref="CommitFilter"/>.
		/// </summary>
		private FilterClause<T>? _appliedFilter;

		private FilterApplyMode _filterApply = FilterApplyMode.Live;
		private RowSizing _rowSizing = RowSizing.Auto();

		private ColumnSizing[] _sizings = Array.Empty<ColumnSizing>();
		private ColumnBounds[] _columnBounds = Array.Empty<ColumnBounds>();
		private readonly List<TableColumn<T>> _subscribedColumns = new List<TableColumn<T>>();

		/// <summary>The leading selection column, or null when the selection column is off.</summary>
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

		/// <summary>What the last layout pass laid out, for a drain to measure the next change against.</summary>
		private ViewBaseline _baseline = ViewBaseline.Empty;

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

		/// <summary>How the table lets a user select rows.</summary>
		public TableRowSelection<T> RowSelection { get; } = new TableRowSelection<T>();

		/// <summary>The menu a right-click opens, and what the click does to the selection first.</summary>
		public TableContextMenuOptions<T> ContextMenu { get; } = new TableContextMenuOptions<T>();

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
		/// <para>
		/// The filter a pane produces, routed in by the consumer. ANDed with <see cref="BaseFilter"/>
		/// before the source sees anything.
		/// </para>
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
				FilterChanged?.Invoke(this, EventArgs.Empty);
				InvalidateFilter();
			}
		}

		/// <summary>
		/// A first-pass filter of the consumer's own, ANDed ahead of <see cref="Filter"/>. Assigning bumps
		/// <see cref="QueryVersion"/>.
		/// </summary>
		/// <remarks>
		/// Nothing to do with a filter pane: it applies whenever it is set, with a pane, without one, and
		/// with no user filter at all - a searchable view over a predefined subset is the case it exists
		/// for. A pane is never shown this and cannot clear it.
		/// </remarks>
		public FilterClause<T>? BaseFilter
		{
			get => _baseFilter;

			set
			{
				if (ReferenceEquals(_baseFilter, value))
				{
					return;
				}

				_baseFilter = value;
				BaseFilterChanged?.Invoke(this, EventArgs.Empty);
				InvalidateFilter();
			}
		}

		/// <summary>
		/// When a change to any of the filters reaches the source. <see cref="FilterApplyMode.Live"/>
		/// unless set.
		/// </summary>
		/// <remarks>
		/// Switching back to <see cref="FilterApplyMode.Live"/> applies whatever was waiting, so a table
		/// cannot be left holding a filter nothing will ever commit.
		/// </remarks>
		public FilterApplyMode FilterApply
		{
			get => _filterApply;

			set
			{
				if (value == _filterApply)
				{
					return;
				}

				_filterApply = value;

				if (value == FilterApplyMode.Live)
				{
					CommitFilter();
				}
			}
		}

		/// <summary>
		/// Whether a filter change is waiting for <see cref="CommitFilter"/>. Always false under
		/// <see cref="FilterApplyMode.Live"/>.
		/// </summary>
		public bool HasPendingFilter { get; private set; }

		/// <summary>
		/// A search box over several columns at once, ANDed in with the other two. Never null - an empty
		/// <see cref="FreeTextFilter{T}.Value"/> searches nothing.
		/// </summary>
		/// <remarks>
		/// Separate from <see cref="Filter"/> because it is a different kind of input: one text box over
		/// many columns, rather than a test on one. Both grids this follows keep it separate too.
		/// </remarks>
		public FreeTextFilter<T> FreeText { get; }

		/// <summary>
		/// <see cref="BaseFilter"/>, <see cref="Filter"/> and <see cref="FreeText"/> together, which is the
		/// only filter a source is ever given. Null when none of them is set.
		/// </summary>
		public FilterClause<T>? EffectiveFilter
		{
			get
			{
				if (_effectiveValid)
				{
					return _effectiveFilter;
				}

				// Composed once and kept: a query is built per layout pass, and a fresh AndClause per pass
				// would defeat the source's own "same filter as last time" check.
				_effectiveFilter = Combine(_baseFilter, _filter, FreeText.Build(SearchableColumns()));
				_effectiveValid = true;

				return _effectiveFilter;
			}
		}

		/// <summary>Restarts the query for a change to what the search box holds.</summary>
		private void OnFreeTextChanged() => InvalidateFilter();

		/// <summary>ANDs whichever of the filters are set.</summary>
		/// <param name="parts">Filters to combine, any of them null.</param>
		/// <returns>The composition, or null when none of them is set.</returns>
		private static FilterClause<T>? Combine(params FilterClause<T>?[] parts)
		{
			FilterClause<T>? composed = null;

			for (var i = 0; i < parts.Length; i++)
			{
				if (parts[i] is { } part)
				{
					composed = composed == null ? part : composed & part;
				}
			}

			return composed;
		}

		/// <summary>
		/// Text columns a search covers when <see cref="FreeTextFilter{T}.Columns"/> names none: every one
		/// that can be filtered at all.
		/// </summary>
		/// <returns>The columns.</returns>
		private TextColumn<T>[] SearchableColumns()
		{
			var found = new List<TextColumn<T>>();

			for (var i = 0; i < Columns.Count; i++)
			{
				if (Columns[i] is TextColumn<T> text && text.IsFilterable)
				{
					found.Add(text);
				}
			}

			return found.ToArray();
		}

		/// <summary>
		/// Hands the source whatever the filters now say, for a table on
		/// <see cref="FilterApplyMode.OnCommit"/>. Does nothing when nothing is waiting.
		/// </summary>
		/// <remarks>
		/// Raises <see cref="EffectiveFilterChanged"/>, which is the event that means "applied" - the
		/// per-property events mean "edited", and under this mode the two stop coinciding.
		/// </remarks>
		public void CommitFilter()
		{
			if (!HasPendingFilter)
			{
				return;
			}

			HasPendingFilter = false;
			Apply();
		}

		/// <summary>
		/// Hands the composed filter to the source and says so. The one place
		/// <see cref="EffectiveFilterChanged"/> is raised from, which is what makes it mean "applied"
		/// rather than "edited".
		/// </summary>
		private void Apply()
		{
			_appliedFilter = EffectiveFilter;

			BumpQueryVersion();
			OnFilterApplied();
			EffectiveFilterChanged?.Invoke(this, EventArgs.Empty);
		}

		/// <summary>
		/// Puts the table into <see cref="TableState.Error"/> and shows its error content, for a failure
		/// the table could not have seen - a filter the consumer judged invalid before it ever reached a
		/// source, say.
		/// </summary>
		/// <param name="error">Why, for whatever the error content shows.</param>
		/// <exception cref="ArgumentNullException"><paramref name="error"/> is null.</exception>
		/// <remarks>
		/// A method rather than a settable <see cref="State"/>: a state the consumer could assign freely
		/// would let them claim <see cref="TableState.Loading"/> over a table full of rows, which the next
		/// pass would contradict. Cleared by <see cref="ClearError"/>, by <see cref="Refresh"/>, and by any
		/// query change.
		/// <para>
		/// Raises no <see cref="FetchFailed"/>: nothing fetched, and the caller is holding the exception
		/// already.
		/// </para>
		/// </remarks>
		public void ShowError(Exception error)
		{
			if (error == null)
			{
				throw new ArgumentNullException(nameof(error));
			}

			LastError = error;
			InvalidateArrange();
		}

		/// <summary>Drops an error, letting the table show whatever its rows say it should.</summary>
		public void ClearError()
		{
			if (LastError == null)
			{
				return;
			}

			LastError = null;
			InvalidateArrange();
		}

		/// <summary>Announces a state change.</summary>
		/// <param name="previous">State left.</param>
		/// <param name="current">State taken.</param>
		private void RaiseStateChanged(TableState previous, TableState current) =>
			StateChanged?.Invoke(this, new ValueChangedEventArgs<TableState>(previous, current));

		/// <summary>
		/// The values <paramref name="column"/> can be filtered by, for a UI offering a list to pick from.
		/// </summary>
		/// <param name="column">Column to ask about.</param>
		/// <param name="token">Cancels the walk.</param>
		/// <returns>The values, empty when nothing can say what they are.</returns>
		/// <exception cref="ArgumentNullException"><paramref name="column"/> is null.</exception>
		/// <remarks>
		/// Asked of the column first, then of the source: a fixed vocabulary - an enum, a list fed in ahead
		/// of any data - is the common case and needs nothing loaded to answer. A source that cannot
		/// enumerate its population does not implement <see cref="ITableTermsSource{T}"/> and the answer is
		/// empty, which a UI shows as a box to type in rather than a list to pick from.
		/// <para>
		/// Nothing is cached here. The source decides what it caches, and a vocabulary that can change is
		/// re-asked when it is next shown.
		/// </para>
		/// </remarks>
		public ValueTask<IReadOnlyList<object?>> GetTermsAsync(
			TableColumn<T> column,
			CancellationToken token = default)
		{
			if (column == null)
			{
				throw new ArgumentNullException(nameof(column));
			}

			if (column.FilterSupport?.Terms is { } fixedTerms)
			{
				return fixedTerms(token);
			}

			return _source is ITableTermsSource<T> source
				? source.GetTermsAsync(column, token)
				: new ValueTask<IReadOnlyList<object?>>(Array.Empty<object?>());
		}

		/// <summary>
		/// Every leaf of <see cref="EffectiveFilter"/> that tests <paramref name="column"/>.
		/// </summary>
		/// <param name="column">Column to look for.</param>
		/// <returns>The clauses, in tree order; empty when the column is not filtered.</returns>
		/// <exception cref="ArgumentNullException"><paramref name="column"/> is null.</exception>
		/// <remarks>
		/// Enough for a header glyph, a tooltip, or rebuilding the filter without this column's leaves.
		/// Exact while the tree is an AND of per-column groups, which is the only shape a pane produces; a
		/// leaf nested under a cross-column OR has no independent answer, since removing it changes what
		/// the other column's filter means.
		/// </remarks>
		public IReadOnlyList<FilterClause<T>> ClausesFor(TableColumn<T> column)
		{
			if (column == null)
			{
				throw new ArgumentNullException(nameof(column));
			}

			if (EffectiveFilter == null)
			{
				return Array.Empty<FilterClause<T>>();
			}

			var found = new List<FilterClause<T>>();
			Collect(EffectiveFilter, column, found);

			return found;
		}

		/// <summary>Walks a clause tree, gathering the leaves that test one column.</summary>
		/// <param name="clause">Clause to walk.</param>
		/// <param name="column">Column to look for.</param>
		/// <param name="found">Collected leaves.</param>
		/// <remarks>
		/// Reads <see cref="FilterClause{T}.TargetColumn"/> and <see cref="FilterClause{T}.Parts"/> rather
		/// than testing for each kind of clause, so a clause type added later is walked without this
		/// having to hear about it.
		/// </remarks>
		private static void Collect(
			FilterClause<T> clause,
			TableColumn<T> column,
			List<FilterClause<T>> found)
		{
			if (ReferenceEquals(clause.TargetColumn, column))
			{
				found.Add(clause);
			}

			var parts = clause.Parts;
			for (var i = 0; i < parts.Count; i++)
			{
				Collect(parts[i], column, found);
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
		/// The row heights this table is laying out against. Visible to the test assembly, which has no
		/// other way to read what a measuring pass learned.
		/// </summary>
		internal IRowExtentMap? ExtentMapForTest => _virtualizer.ExtentMap;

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
		/// <remarks>
		/// Not public: the exception reaches a consumer through <see cref="FetchFailed"/>, and
		/// <see cref="State"/> says what came of it. A second public way to ask invites the two to
		/// disagree.
		/// </remarks>
		internal Exception? LastError { get; private set; }

		/// <summary>Which of the table's contents is on screen.</summary>
		/// <remarks>
		/// Settled during layout, so it trails a change by one pass. Read it from
		/// <see cref="StateChanged"/> rather than after assigning something.
		/// </remarks>
		public TableState State => _overlayState;

		/// <summary>Raised when <see cref="State"/> changes, carrying the state it left and the one it took.</summary>
		public event EventHandler<ValueChangedEventArgs<TableState>>? StateChanged;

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

			FreeText = new FreeTextFilter<T>();
			FreeText.Changed += OnFreeTextChanged;

			Children.Add(_headerHost);
			Children.Add(_viewport);

			Columns.CollectionChanged += OnColumnsChanged;
			Sort.CollectionChanged += OnSortCollectionChanged;

			// Brushes are pushed onto the rows at bind time, so a style changed later needs a pass to
			// reach them. Padding and text reach the cells only when those are built.
			RowStyle.Changed += OnRowStyleChanged;
			RowSelection.Changed += OnRowSelectionChanged;
			ColumnStyle.Changed += OnCellStyleChanged;
			HeaderStyle.Changed += OnHeaderStyleChanged;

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

			// The rows' own reservation counts too: a host that sizes to this hands the table a width the
			// columns then have to share with a border, and they would come up short by it.
			return total == 0 ? 0 : total + RowReservation.Width + _scrollBars.VerticalWidth;
		}

		/// <summary>Smallest width a share-sized column will ever resolve to.</summary>
		private int ColumnFloor(int index) =>
			index < EffectiveColumnCount ? EffectiveColumn(index).MinWidth ?? MinColumnWidth : MinColumnWidth;

		/// <inheritdoc />
		protected override void InternalArrange()
		{
			var bounds = ActualBounds;

			EnsureColumnArrays();

			// Ahead of UpdateRowCounts, which is what replaces the count and extent the drain measures a
			// change against. The scroll offset it may set is clamped later in this pass, against the new
			// extent, so a stick takes hold without waiting for another.
			DrainPendingPages(insideArrange: true);

			// Before the bind loop, not after: a query version change has to reach the source while this
			// pass can still read the result, or the pass renders the superseded view.
			_source?.EnsureRows(BuildQuery());

			SampleIfNeeded();
			UpdateRowCounts(bounds.Height);

			var viewportBounds = LayoutChrome(bounds);
			_viewportBounds = viewportBounds;

			ApplyPendingScrollIntoView();

			ClampScroll(viewportBounds.Height);

			// Settled before the bars, which have nothing to scroll unless the rows are what is on screen.
			UpdateStateOverlay(bounds);
			UpdateScrollBars(bounds, viewportBounds, State == TableState.Rows);
			UpdateBusyOverlay(bounds);

			_viewport.Arrange(viewportBounds);

			if (_viewport.Visible)
			{
				BindVisibleRows(viewportBounds);
			}
			else
			{
				ParkRows();
			}

			CaptureBaseline();
		}

		/// <inheritdoc />
		public override void InternalRender(RenderContext context)
		{
			UpdatePaging();
			DrainPendingPages(insideArrange: false);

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

			RowStyle.CopyFrom(tableStyle.RowStyle);
			ColumnStyle.CopyFrom(tableStyle.ColumnStyle);
			HeaderStyle.CopyFrom(tableStyle.HeaderStyle);

			_selectionCheckStyle = tableStyle.SelectionCheckStyle;
			DropIndicator = tableStyle.DropIndicator;
			DraggedColumn = tableStyle.DraggedColumn;
			OverlayBackground = tableStyle.OverlayBackground;
			BusyBackground = tableStyle.BusyBackground;

			// Left as they are when the skin is silent: a style that carries no value for these must not
			// flatten a column to nothing or take the grab zone away.
			if (tableStyle.ResizeHandleWidth is { } resizeHandle)
			{
				ResizeHandleWidth = resizeHandle;
			}

			if (tableStyle.MinColumnWidth is { } minimumColumn)
			{
				MinColumnWidth = minimumColumn;
			}

			if (tableStyle.SelectionColumnWidth is { } selectionWidth)
			{
				_selectionColumnWidth = selectionWidth;

				if (_selectionColumn != null)
				{
					_selectionColumn.Sizing = ColumnSizing.Pixels(selectionWidth);
				}
			}

			// The style carries the header font, and the marker reserve is a glyph width in that font.
			_markerReserve = -1;
			_headerHeight = 0;
			_cellsDirty = true;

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
