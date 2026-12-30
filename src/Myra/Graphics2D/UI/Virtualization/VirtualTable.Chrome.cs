#nullable enable

using System;
using FontStashSharp.RichText;
using Microsoft.Xna.Framework;
using Myra.Events;
using Myra.Graphics2D.UI.Styles;

namespace Myra.Graphics2D.UI.Virtualization
{
	// Header row and context menu. The header lives outside the clipping viewport, so a row hanging past
	// the top edge cannot be clicked through it.
	partial class VirtualTable<T>
	{
		/// <summary>Sort state of an unsorted column, which no <see cref="MarkerKey"/> can collide with.</summary>
		private const int UnsortedMarkerKey = 0;

		/// <summary>An offer nothing can fill, for asking a widget what it actually wants.</summary>
		private static readonly Point UnboundedMeasure = new Point(int.MaxValue / 2, int.MaxValue / 2);


		#region Private members

		private readonly VirtualTableHeaderHost _headerHost = new VirtualTableHeaderHost();
		private VirtualTableRow? _headerRow;
		private Label?[] _headerCaptions = Array.Empty<Label?>();

		/// <summary>The header's select-all box, at a selection column's slot and null everywhere else.</summary>
		private TableCheckBox<T>?[] _headerChecks = Array.Empty<TableCheckBox<T>?>();
		private Widget?[] _headerMarkers = Array.Empty<Widget?>();
		private int[] _headerMarkerKeys = Array.Empty<int>();
		private HorizontalStackPanel?[] _headerGroups = Array.Empty<HorizontalStackPanel?>();

		/// <summary>
		/// Cells from <see cref="HeaderCellFactory"/> that left the table's caption out, which are the
		/// ones that have to be measured whole and that the header stops writing into. Null at every
		/// other slot.
		/// </summary>
		private Widget?[] _selfSizedHeaderCells = Array.Empty<Widget?>();

		/// <summary>
		/// What sits inside each header cell's padding: the header's own stack, or a cell from
		/// <see cref="HeaderCellFactory"/>.
		/// </summary>
		private Widget?[] _headerContents = Array.Empty<Widget?>();

		private Func<TableHeaderContext<T>, Widget>? _headerCellFactory;
		private TriStateCheckBoxStyle? _selectionCheckStyle;
		private int _selectionColumnWidth = SelectionColumn<T>.DefaultWidth;
		private Func<SortSpec<T>, int, Widget>? _sortMarkerFactory;

		/// <summary>Cached <see cref="MarkerReserve"/>; negative when it has to be measured again.</summary>
		private int _markerReserve = -1;
		private int _headerHeight;
		private bool _showHeader = true;

		#endregion

		#region Public accessors

		/// <summary>Tooltip on the select-all box when the count is known. Takes the count.</summary>
		public string SelectionCountFormat { get; set; } = "{0} selected";

		/// <summary>Tooltip on the select-all box when the count cannot be known.</summary>
		public string SelectionUnknownCountText { get; set; } = "Selection size unknown";

		/// <summary>Whether the header row is shown.</summary>
		public bool ShowHeader
		{
			get => _showHeader;

			set
			{
				if (value == _showHeader)
				{
					return;
				}

				_showHeader = value;
				InvalidateMeasure();
			}
		}

		/// <summary>
		/// Whether clicking a header cell cycles that column's sort: ascending, descending, then off.
		/// Columns that cannot be ordered never respond.
		/// </summary>
		public bool SortOnHeaderClick { get; set; } = true;

		/// <summary>
		/// Builds a header cell from the widgets the table would have used, or replaces it outright. Null
		/// uses the built-in cell.
		/// </summary>
		/// <remarks>
		/// Called once per column when the column set changes, not per sort or per pass. A cell keeping
		/// <see cref="TableHeaderContext{T}.Caption"/> goes on being written to by the header - its text,
		/// its ellipsis cap, and its marker swapped as the sort moves; one that leaves it out is measured
		/// whole instead and is left to size its own contents. Either way the table keeps the cell's
		/// padding, its clipping, and the click that sorts the column.
		/// <para>
		/// A <see cref="SelectionColumn{T}"/>'s header is not built here - its select-all box comes from
		/// <see cref="TableRowSelection{T}.CheckFactory"/>, and two seams onto one widget is worse than
		/// the gap.
		/// </para>
		/// </remarks>
		public Func<TableHeaderContext<T>, Widget>? HeaderCellFactory
		{
			get => _headerCellFactory;

			set
			{
				if (value == _headerCellFactory)
				{
					return;
				}

				_headerCellFactory = value;

				// Every cell came from the old factory, so none of them can be kept. Rebuilt on the next
				// pass rather than here, since the header is laid out against column widths that a table
				// which has not had one yet does not have.
				_cellsDirty = true;

				// Auto columns were sized against the old cells, and a new one answers for its own width.
				_sampleDirty = true;

				InvalidateMeasure();
			}
		}

		/// <summary>
		/// Builds the sort indicator for a sorted column, given its <see cref="SortSpec{T}"/> and its
		/// position in <see cref="Sort"/> - zero for the primary key - so a multi-column sort can show
		/// which key ranks where. Null uses the built-in glyph.
		/// </summary>
		/// <remarks>
		/// Called when a column's sort state changes, not per pass, and the result is kept until it
		/// changes again. The table owns the gap to the caption and overwrites the returned widget's left
		/// margin.
		/// </remarks>
		public Func<SortSpec<T>, int, Widget>? SortMarkerFactory
		{
			get => _sortMarkerFactory;

			set
			{
				if (value == _sortMarkerFactory)
				{
					return;
				}

				_sortMarkerFactory = value;

				// Every marker was built by the old factory, so none of them can be reused.
				for (var i = 0; i < _headerMarkerKeys.Length; i++)
				{
					_headerMarkerKeys[i] = UnsortedMarkerKey;
					ReplaceMarker(i, CreateDefaultMarker());
				}

				InvalidateMeasure();
			}
		}

		#endregion

		#region Private methods

		/// <summary>Rebuilds the header's cells to match the column collection.</summary>
		private void RebuildHeader()
		{
			if (_headerRow == null)
			{
				_headerRow = new VirtualTableHeaderRow
				{
					HorizontalAlignment = HorizontalAlignment.Stretch,
					VerticalAlignment = VerticalAlignment.Stretch
				};

				_headerHost.Children.Add(_headerRow);
			}

			_headerHost.Background = HeaderStyle.Background;
			_headerCaptions = new Label?[EffectiveColumnCount];
			_headerMarkers = new Widget?[EffectiveColumnCount];
			_headerMarkerKeys = new int[EffectiveColumnCount];
			_headerGroups = new HorizontalStackPanel?[EffectiveColumnCount];
			_headerChecks = new TableCheckBox<T>?[EffectiveColumnCount];
			_selfSizedHeaderCells = new Widget?[EffectiveColumnCount];
			_headerContents = new Widget?[EffectiveColumnCount];

			var cells = new Widget[EffectiveColumnCount];
			for (var i = 0; i < cells.Length; i++)
			{
				cells[i] = CreateHeaderCell(i);
			}

			_headerRow.BuildCells(cells);
			_headerRow.AttachColumnWidths(_columnWidths);
			RefreshHeaderText();
		}

		/// <summary>
		/// Rewrites the header captions and points each column's sort marker at its current state. Cheap
		/// enough to run per layout pass: nothing is rebuilt unless a column's sort state has moved, and an
		/// unchanged <c>Label.Text</c> assignment does nothing.
		/// </summary>
		private void RefreshHeaderText()
		{
			if (_headerCaptions.Length != EffectiveColumnCount)
			{
				return;
			}

			for (var i = 0; i < EffectiveColumnCount; i++)
			{
				if (_headerChecks[i] != null)
				{
					// A select-all box, not a caption: nothing to write and nothing to reserve beside it.
					RefreshHeaderCheck(_headerChecks[i]!);

					continue;
				}

				var rank = SortRankOf(EffectiveColumn(i));

				ApplyMarker(i, rank);

				if (_selfSizedHeaderCells[i] != null)
				{
					// The caption is not in this cell, so writing to it would move nothing on screen.
					continue;
				}

				var caption = _headerCaptions[i]!;

				caption.Text = EffectiveColumn(i).Header;
				// Null follows the cells, so a right-aligned number column does not sit under a left-aligned
				// caption.
				_headerGroups[i]!.HorizontalAlignment =
					EffectiveColumn(i).HeaderAlignment ?? ResolveAlignment(EffectiveColumn(i));

				// The caption is capped at what the marker leaves, so it ellipsizes rather than pushing
				// the marker out of the column. Capping rather than padding keeps the two adjacent.
				//
				var available = Axis.WidthOf(i) - HeaderChrome(i, rank);

				caption.MaxWidth = available > 0 ? available : 1;
			}
		}

		/// <summary>
		/// Width column <paramref name="index"/> needs to show its header whole: the caption, the room its
		/// sort marker is owed, and the cell's own padding.
		/// </summary>
		/// <param name="index">Column position.</param>
		/// <returns>The width, or 0 before the header exists.</returns>
		/// <remarks>
		/// Three ways to answer, by what the cell is:
		/// <list type="bullet">
		/// <item>A cell holding no caption is measured whole, there being nothing else to ask.</item>
		/// <item>The header's own cell is arithmetic - a free label plus the marker's reserved room -
		/// because its caption is already capped to the column's width, so asking it would answer with the
		/// number this is meant to replace.</item>
		/// <item>A cell that kept the caption and added beside it is measured whole with the cap lifted,
		/// which is the only way to count what it added.</item>
		/// </list>
		/// </remarks>
		internal int HeaderNaturalWidth(int index)
		{
			if (index >= _headerCaptions.Length)
			{
				return 0;
			}

			if (_selfSizedHeaderCells[index] is { } selfSized)
			{
				return selfSized.Measure(UnboundedMeasure).X + HeaderStyle.Padding.Width;
			}

			if (_headerCaptions[index] is not { } caption)
			{
				return 0;
			}

			var rank = SortRankOf(EffectiveColumn(index));

			if (_headerCellFactory == null || _headerContents[index] is not { } content)
			{
				var gauge = new Label { Wrap = false, Text = caption.Text, Font = caption.Font };

				return gauge.Measure(UnboundedMeasure).X + HeaderChrome(index, rank);
			}

			// Two things are taken out of the way first, and both have to be:
			//
			//   the cap, because it is the width the column already allows, so measuring under it reports
			//   the width the cell has rather than the width it wants;
			//
			//   the marker, because its width moves with the sort - a visible ascending glyph, a wider
			//   descending one, nothing at all when unsorted - and a column whose width followed that
			//   would resize under every header click. Its reserved room is added back instead, the same
			//   room the header's own cell reserves whether or not it is sorted.
			//
			// Reached while sampling auto widths, not per pass.
			var capped = caption.MaxWidth;
			var markerWidget = _headerMarkers[index];
			var markerShown = markerWidget?.Visible ?? false;

			caption.MaxWidth = null;
			if (markerWidget != null)
			{
				markerWidget.Visible = false;
			}

			var natural = content.Measure(UnboundedMeasure).X;

			caption.MaxWidth = capped;
			if (markerWidget != null)
			{
				markerWidget.Visible = markerShown;
			}

			return natural + MarkerReserve(index, rank) + HeaderStyle.Padding.Width;
		}

		/// <summary>
		/// Width a header cell spends on everything but its caption: the room its sort marker is owed, and
		/// the cell's own padding.
		/// </summary>
		/// <param name="index">Column position.</param>
		/// <param name="rank">Position in <see cref="Sort"/>, or -1 when the column is not sorted.</param>
		/// <returns>The width.</returns>
		private int HeaderChrome(int index, int rank) => MarkerReserve(index, rank) + HeaderStyle.Padding.Width;

		/// <summary>
		/// Width column <paramref name="index"/>'s caption gives up to the sort marker.
		/// </summary>
		/// <param name="index">Column position.</param>
		/// <param name="rank">Position in <see cref="Sort"/>, or -1 when the column is not sorted.</param>
		/// <returns>The reserved width, in pixels.</returns>
		/// <remarks>
		/// Together with <see cref="TableHeaderStyle.Padding"/> this is what a caption pays before a
		/// character is drawn - roughly 28px at the default font and skin - so a fixed-width column has to
		/// be sized for its title plus that, not for its title alone.
		/// <para>
		/// Held back whether or not the column is sorted, so sorting one never re-ellipsizes its caption:
		/// a header that fits does so in both states, and one that does not shows it immediately rather
		/// than on first click. The default glyph's width is known from the two markers; a widget from
		/// <see cref="SortMarkerFactory"/> is not, since the table cannot build one for a column that has
		/// no sort to describe - there, an unsorted column reserves nothing.
		/// </para>
		/// </remarks>
		private int MarkerReserve(int index, int rank)
		{
			if (_sortMarkerFactory != null)
			{
				return rank < 0 ? 0 : _headerMarkers[index]!.Measure(UnboundedMeasure).X;
			}

			if (_markerReserve < 0)
			{
				// A free label, not the header's own: measuring that one would mean rewriting its text
				// twice per pass, and Label dirties its measure cache on every text change.
				var gauge = CreateDefaultMarker();
				gauge.Visible = true;
				gauge.Text = HeaderStyle.SortMarkerAscending;
				var ascending = gauge.Measure(UnboundedMeasure).X;
				gauge.Text = HeaderStyle.SortMarkerDescending;

				_markerReserve = Math.Max(ascending, gauge.Measure(UnboundedMeasure).X) + HeaderStyle.SortMarkerSpacing;
			}

			return _markerReserve;
		}

		/// <summary>
		/// Brings column <paramref name="index"/>'s marker in line with its sort state.
		/// </summary>
		/// <param name="index">Column position.</param>
		/// <param name="rank">Position in <see cref="Sort"/>, or -1 when the column is not sorted.</param>
		private void ApplyMarker(int index, int rank)
		{
			var marker = _headerMarkers[index]!;

			if (_sortMarkerFactory == null)
			{
				// The built-in glyph is one label for the column's lifetime; only its text changes.
				((Label)marker).Text = rank < 0
					? string.Empty
					: Sort[rank].Descending ? HeaderStyle.SortMarkerDescending : HeaderStyle.SortMarkerAscending;

				marker.Visible = rank >= 0;

				return;
			}

			var key = MarkerKey(rank, rank < 0 ? false : Sort[rank].Descending);

			if (key != _headerMarkerKeys[index])
			{
				_headerMarkerKeys[index] = key;
				marker = rank < 0 ? CreateDefaultMarker() : _sortMarkerFactory(Sort[rank], rank);
				ReplaceMarker(index, marker);
			}

			marker.Visible = rank >= 0;
		}

		/// <summary>
		/// Swaps in a column's marker widget, taking over its left margin - the gap to the caption belongs
		/// to the header, not to whoever built the marker.
		/// </summary>
		/// <param name="index">Column position.</param>
		/// <param name="marker">The widget to install.</param>
		private void ReplaceMarker(int index, Widget marker)
		{
			marker.Margin = new Thickness(HeaderStyle.SortMarkerSpacing, 0, 0, 0);
			marker.VerticalAlignment = VerticalAlignment.Center;

			// Swapped where the old marker actually sits rather than in the header's own stack, so a
			// cell from HeaderCellFactory that took the marker elsewhere still follows the sort.
			var previous = _headerMarkers[index];
			if (previous?.Parent is Container host)
			{
				// Not every container keeps its children in the list it shows here, and one that does
				// not leaves the new marker unplaced rather than throwing on a position of -1.
				var at = host.Widgets.IndexOf(previous);
				if (at >= 0)
				{
					host.Widgets.RemoveAt(at);
					host.Widgets.Insert(at, marker);
				}
			}

			_headerMarkers[index] = marker;
		}

		/// <summary>
		/// Builds the header cell of a <see cref="SelectionColumn{T}"/>: the tri-state select-all box.
		/// </summary>
		/// <param name="index">Column position.</param>
		/// <returns>The cell.</returns>
		private Widget CreateHeaderCheckCell(int index)
		{
			var check = CreateCheck(TableCheckKind.SelectAll);
			check.HorizontalAlignment = HorizontalAlignment.Center;
			check.VerticalAlignment = VerticalAlignment.Center;

			_headerChecks[index] = check;

			var cell = new Panel { ClipToBounds = true, Padding = HeaderStyle.Padding };
			cell.Widgets.Add(check);

			return cell;
		}

		/// <summary>
		/// Brings the select-all box in line with the selection, and says in words what the box cannot.
		/// </summary>
		/// <param name="check">The header's box.</param>
		/// <remarks>
		/// The count is <b>unknown</b> whenever the selection is inverted over a source that cannot say how
		/// many rows match - "everything except these three" out of an unknown total. Reporting that as a
		/// number would mean guessing, so the tooltip says so instead.
		/// </remarks>
		private void RefreshHeaderCheck(TableCheckBox<T> check)
		{
			check.Bind(new TableCheckContext<T>(
				TableCheckKind.SelectAll,
				CheckStateOf(SelectionState),
				-1, default,
				false
			));
			check.Visible = RowSelection.Mode == TableSelectionMode.Multi;

			var count = SelectedCount();
			check.Tooltip = count == null
				? SelectionUnknownCountText
				: string.Format(SelectionCountFormat, count.Value);
		}

		/// <summary>The built-in glyph marker, which also stands in for an unsorted column.</summary>
		/// <returns>The label.</returns>
		private Label CreateDefaultMarker()
		{
			var marker = new Label { Wrap = false, Visible = false };

			if (HeaderStyle.TextStyle is { } headerText)
			{
				marker.ApplyLabelStyle(headerText);
			}

			return marker;
		}

		/// <summary>
		/// Encodes a column's sort state, so a factory-built marker is only rebuilt when it actually moves.
		/// </summary>
		/// <param name="rank">Position in <see cref="Sort"/>, or -1 when unsorted.</param>
		/// <param name="descending">Which way that key orders.</param>
		/// <returns>The key, <see cref="UnsortedMarkerKey"/> for an unsorted column.</returns>
		private static int MarkerKey(int rank, bool descending) =>
			rank < 0 ? UnsortedMarkerKey : (rank + 1) * 2 + (descending ? 1 : 0);

		/// <summary>
		/// Where <paramref name="column"/> sits in the sort order.
		/// </summary>
		/// <param name="column">The column to look up.</param>
		/// <returns>Its index in <see cref="Sort"/>, or -1 when it is not sorted.</returns>
		private int SortRankOf(TableColumn<T> column)
		{
			for (var i = 0; i < Sort.Count; i++)
			{
				if (ReferenceEquals(Sort[i].Column, column))
				{
					return i;
				}
			}

			return -1;
		}

		/// <summary>
		/// Builds one header cell: a caption that ellipsizes and a sort marker that does not.
		/// </summary>
		/// <param name="index">Column position.</param>
		/// <returns>The cell.</returns>
		/// <remarks>
		/// Two widgets rather than one string, because a marker appended to the caption is the first
		/// thing an ellipsis eats - so a column narrow enough to truncate its own title silently lost the
		/// only indication of which way it was sorted. They sit in a stack so the marker travels with the
		/// caption instead of pinning to the column's edge, and the stack as a whole takes the column's
		/// <see cref="TableColumn{T}.HeaderAlignment"/>.
		/// </remarks>
		private Widget CreateHeaderCell(int index)
		{
			if (EffectiveColumn(index) is SelectionColumn<T>)
			{
				return CreateHeaderCheckCell(index);
			}

			var caption = new Label
			{
				Text = EffectiveColumn(index).Header,
				Wrap = false,
				AutoEllipsisMethod = AutoEllipsisMethod.Character,
				VerticalAlignment = VerticalAlignment.Center
			};

			var marker = CreateDefaultMarker();
			marker.Margin = new Thickness(HeaderStyle.SortMarkerSpacing, 0, 0, 0);
			marker.VerticalAlignment = VerticalAlignment.Center;

			if (HeaderStyle.TextStyle is { } headerText)
			{
				caption.ApplyLabelStyle(headerText);
			}

			var group = new HorizontalStackPanel
			{
				HorizontalAlignment =
					EffectiveColumn(index).HeaderAlignment ?? ResolveAlignment(EffectiveColumn(index)),
				VerticalAlignment = VerticalAlignment.Center
			};

			group.Widgets.Add(caption);
			group.Widgets.Add(marker);

			_headerCaptions[index] = caption;
			_headerMarkers[index] = marker;
			_headerMarkerKeys[index] = UnsortedMarkerKey;
			_headerGroups[index] = group;

			Widget content = group;
			if (_headerCellFactory != null)
			{
				var rank = SortRankOf(EffectiveColumn(index));

				content = _headerCellFactory(new TableHeaderContext<T>(
					EffectiveColumn(index),
					index,
					rank < 0 ? null : Sort[rank],
					caption,
					marker
				)) ?? throw new InvalidOperationException("HeaderCellFactory returned null.");

				// A cell that kept the caption is still the header's to drive; one that did not has to
				// answer for its own width, since the caption it would have been measured by is no
				// longer anywhere in it.
				_selfSizedHeaderCells[index] = Holds(content, caption) ? null : content;
			}

			_headerContents[index] = content;

			var cell = new Panel { ClipToBounds = true, Padding = HeaderStyle.Padding };
			cell.Widgets.Add(content);

			return cell;
		}

		/// <summary>
		/// Whether <paramref name="candidate"/> sits somewhere inside <paramref name="root"/>.
		/// </summary>
		/// <param name="root">Widget to search.</param>
		/// <param name="candidate">Widget to look for.</param>
		/// <returns>True when it is inside, or is <paramref name="root"/> itself.</returns>
		private static bool Holds(Widget root, Widget candidate)
		{
			for (var widget = candidate; widget != null; widget = widget.Parent)
			{
				if (ReferenceEquals(widget, root))
				{
					return true;
				}
			}

			return false;
		}

		/// <summary>
		/// Measures and places the header, and reports how much height it took from the rows.
		/// </summary>
		/// <param name="bounds">The table's content rectangle.</param>
		/// <param name="viewportWidth">Width available to the columns.</param>
		/// <returns>Height the header occupies, 0 when hidden.</returns>
		private int LayoutHeader(Rectangle bounds, int viewportWidth, int columnWidth)
		{
			_headerHost.Visible = _showHeader && EffectiveColumnCount > 0;

			if (!_headerHost.Visible || _headerRow == null)
			{
				_headerHeight = 0;

				return 0;
			}

			RefreshHeaderText();

			if (_columnWidthsChanged)
			{
				_headerRow.InvalidateArrange();
			}

			_headerHost.Margin = HeaderStyle.Margin;

			if (_headerHeight <= 0)
			{
				// The margin counts towards the band the header occupies, so the rows start below the gap
				// rather than under it, and every hit test that compares against _headerHeight agrees.
				_headerHeight = Math.Max(1, _headerRow.Measure(new Point(columnWidth, int.MaxValue / 2)).Y)
					+ HeaderStyle.Margin.Height;
			}

			var inner = Math.Max(1, _headerHeight - HeaderStyle.Margin.Height);

			_headerHost.Arrange(new Rectangle(bounds.X, bounds.Y, viewportWidth, _headerHeight));

			// Follows the rows sideways, and is clipped by its host so it cannot spill into the gutter.
			// Starts where a row's cells start rather than at the host's edge: a row holds its cells
			// inside its own border, and a caption has to sit over the values beneath it.
			_headerRow.Arrange(new Rectangle(ColumnOrigin - _horizontalOffset, 0,
				Math.Max(_totalColumnWidth, columnWidth), inner));

			return _headerHeight;
		}

		/// <summary>
		/// Whether a press landed on the header, which owns it whether or not anything comes of it.
		/// </summary>
		/// <param name="localPoint">Touch position in the table's coordinates.</param>
		/// <returns>True when the header consumed the touch.</returns>
		/// <remarks>
		/// The sort itself runs on release, from <see cref="EndColumnReorder"/>: a press on a header is
		/// only a click once it is known not to have been the start of a drag.
		/// </remarks>
		private bool HandleHeaderTouch(Point localPoint) =>
			_headerHost.Visible && localPoint.Y < _headerHeight;

		/// <summary>
		/// Cycles the sort on a header column, if it can be ordered at all.
		/// </summary>
		/// <param name="index">Effective column index.</param>
		private void SortByHeaderColumn(int index)
		{
			if (!SortOnHeaderClick || index < 0 || index >= EffectiveColumnCount)
			{
				return;
			}

			var column = EffectiveColumn(index);
			if (column.CreateComparer(false) == null)
			{
				return;
			}

			CycleSort(column);
		}

		/// <summary>Column under an x position, accounting for the horizontal scroll.</summary>
		/// <param name="x">Position in the table's coordinates.</param>
		/// <returns>The column, or null past the last one.</returns>
		private TableColumn<T>? ColumnAt(int x)
		{
			var index = Axis.IndexAt(x);

			return index < 0 ? null : EffectiveColumn(index);
		}

		/// <summary>
		/// Ascending, then descending, then off. Replaces the whole sort rather than appending, since a
		/// header click is a single-column gesture.
		/// </summary>
		private void CycleSort(TableColumn<T> column)
		{
			var descending = false;
			var found = false;

			for (var i = 0; i < Sort.Count; i++)
			{
				if (ReferenceEquals(Sort[i].Column, column))
				{
					descending = Sort[i].Descending;
					found = true;

					break;
				}
			}

			Sort.Clear();

			if (!found)
			{
				Sort.Add(new SortSpec<T>(column, false));

				return;
			}

			if (!descending)
			{
				Sort.Add(new SortSpec<T>(column, true));
			}
		}

		/// <summary>
		/// Settles the selection and opens the menu for a right-click.
		/// </summary>
		/// <param name="localPoint">Touch position in the table's coordinates.</param>
		/// <param name="globalPoint">Touch position in desktop coordinates, where the menu opens.</param>
		private void HandleContextMenu(Point localPoint, Point globalPoint)
		{
			if (ContextMenu.Factory == null || Desktop == null || !TryRowAt(localPoint, out var index))
			{
				return;
			}

			// A placeholder or pad row names nothing, so there is nothing for a menu to act on.
			if (_source?.GetKey(index) == null)
			{
				return;
			}

			// The cursor follows a right-click as it follows a left one, or the outline is left behind on
			// whatever was clicked before while the highlight moves.
			_focusedRow = index;

			if (ContextMenu.SelectionMode == ContextMenuSelectionMode.CollapseToRow || !IsSelected(index))
			{
				SelectOnly(index);
				_rangeAnchor = index;
				CaptureRangeBase();
			}

			var context = new TableContextMenuContext<T>(
				SelectedRows,
				MaterializeRow(index),
				ColumnAt(localPoint.X),
				globalPoint,
				localPoint);

			var menu = ContextMenu.Factory(context);
			if (menu != null)
			{
				Desktop.ShowContextMenu(menu, globalPoint + ContextMenu.Offset);
			}
		}

		#endregion
	}
}
