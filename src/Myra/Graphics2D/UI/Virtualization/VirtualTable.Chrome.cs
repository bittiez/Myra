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
		/// <summary>Gap between a header caption and its sort marker.</summary>
		private const int MarkerSpacingPx = 5;

		/// <summary>Sort state of an unsorted column, which no <see cref="MarkerKey"/> can collide with.</summary>
		private const int UnsortedMarkerKey = 0;

		/// <summary>An offer nothing can fill, for asking a widget what it actually wants.</summary>
		private static readonly Point UnboundedMeasure = new Point(int.MaxValue / 2, int.MaxValue / 2);


		#region Private members

		private readonly VirtualTableHeaderHost _headerHost = new VirtualTableHeaderHost();
		private VirtualTableRow? _headerRow;
		private Label?[] _headerCaptions = Array.Empty<Label?>();

		/// <summary>The header's select-all box, at a selection column's slot and null everywhere else.</summary>
		private SelectionCheckBox?[] _headerChecks = Array.Empty<SelectionCheckBox?>();
		private Widget?[] _headerMarkers = Array.Empty<Widget?>();
		private int[] _headerMarkerKeys = Array.Empty<int>();
		private HorizontalStackPanel?[] _headerGroups = Array.Empty<HorizontalStackPanel?>();
		private CheckButtonStyle? _selectionCheckStyle;
		private Func<SortSpec<T>, int, Widget>? _sortMarkerFactory;

		/// <summary>Cached <see cref="MarkerReserve"/>; negative when it has to be measured again.</summary>
		private int _markerReserve = -1;
		private string _ascendingMarker = "\u2191";
		private string _descendingMarker = "\u2193";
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
		/// Marker shown beside the header of the column sorted low to high. Ignored when
		/// <see cref="SortMarkerFactory"/> is set.
		/// </summary>
		/// <remarks>
		/// An arrow rather than a triangle. Myra's default font has no glyph for the small triangles
		/// U+25B4/U+25BE - they measure as five pixels wide and draw nothing - and the display-sized
		/// U+25B2/U+25BC pair is twice the ink of a capital letter. Verified by rendering each candidate
		/// and counting pixels, since a measured width is no evidence that a glyph exists.
		/// <para>
		/// Only glyphs Myra's own font carries are safe here. A host whose font lacks them wants
		/// <see cref="SortMarkerFactory"/> with a <see cref="SortMarkerWidget"/>, which draws rather than
		/// types.
		/// </para>
		/// </remarks>
		public string AscendingMarker
		{
			get => _ascendingMarker;

			set
			{
				if (value == _ascendingMarker)
				{
					return;
				}

				_ascendingMarker = value;
				_markerReserve = -1;
				InvalidateMeasure();
			}
		}

		/// <summary>
		/// Marker shown beside the header of the column sorted high to low. Ignored when
		/// <see cref="SortMarkerFactory"/> is set.
		/// </summary>
		public string DescendingMarker
		{
			get => _descendingMarker;

			set
			{
				if (value == _descendingMarker)
				{
					return;
				}

				_descendingMarker = value;
				_markerReserve = -1;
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

		/// <summary>
		/// Builds the context menu for a right-click, given the rows it applies to. Null shows no menu.
		/// </summary>
		/// <remarks>
		/// The rows are captured by value at open time. A pooled row rebinds under an open menu, so a menu
		/// holding a row widget rather than its contents would act on whatever that slot shows later.
		/// </remarks>
		public Func<System.Collections.Generic.IReadOnlyList<SelectedRow<T>>, Widget>? ContextMenuFactory { get; set; }

		/// <summary>What a right-click does to the selection before the menu opens.</summary>
		public ContextMenuSelectionMode ContextMenuSelection { get; set; } = ContextMenuSelectionMode.UseSelection;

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
			_headerChecks = new SelectionCheckBox?[EffectiveColumnCount];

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

				var caption = _headerCaptions[i]!;
				var rank = SortRankOf(EffectiveColumn(i));

				caption.Text = EffectiveColumn(i).Header;
				// Null follows the cells, so a right-aligned number column does not sit under a left-aligned
				// caption.
				_headerGroups[i]!.HorizontalAlignment =
					EffectiveColumn(i).HeaderAlignment ?? ResolveAlignment(EffectiveColumn(i));
				ApplyMarker(i, rank);

				// The caption is capped at what the marker leaves, so it ellipsizes rather than pushing
				// the marker out of the column. Capping rather than padding keeps the two adjacent.
				//
				// Net of the cell's own padding: the caption sits inside it, so the column's full width is
				// not what it has to spend.
				var reserved = MarkerReserve(i, rank) + HeaderStyle.Padding.Width;
				var available = (i < _columnWidths.Length ? _columnWidths[i] : 0) - reserved;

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
		/// Measured on a free label rather than the header's own, whose width is already capped to what
		/// the column allows - asking it would answer with the number this is meant to replace.
		/// </remarks>
		internal int HeaderNaturalWidth(int index)
		{
			if (index >= _headerCaptions.Length || _headerCaptions[index] is not { } caption)
			{
				return 0;
			}

			var gauge = new Label { Wrap = false, Text = caption.Text, Font = caption.Font };

			return gauge.Measure(UnboundedMeasure).X
				+ MarkerReserve(index, SortRankOf(EffectiveColumn(index)))
				+ HeaderStyle.Padding.Width;
		}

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
				gauge.Text = AscendingMarker;
				var ascending = gauge.Measure(UnboundedMeasure).X;
				gauge.Text = DescendingMarker;

				_markerReserve = Math.Max(ascending, gauge.Measure(UnboundedMeasure).X) + MarkerSpacingPx;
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
					: Sort[rank].Descending ? DescendingMarker : AscendingMarker;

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
			marker.Margin = new Thickness(MarkerSpacingPx, 0, 0, 0);
			marker.VerticalAlignment = VerticalAlignment.Center;

			var group = _headerGroups[index]!;
			if (group.Widgets.Count > 1)
			{
				group.Widgets.RemoveAt(1);
			}

			group.Widgets.Insert(1, marker);
			_headerMarkers[index] = marker;
		}

		/// <summary>
		/// Builds the header cell of a <see cref="SelectionColumn{T}"/>: the tri-state select-all box.
		/// </summary>
		/// <param name="index">Column position.</param>
		/// <returns>The cell.</returns>
		private Widget CreateHeaderCheckCell(int index)
		{
			var check = new SelectionCheckBox
			{
				HorizontalAlignment = HorizontalAlignment.Center,
				VerticalAlignment = VerticalAlignment.Center
			};

			check.ApplyCheckStyle(_selectionCheckStyle);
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
		private void RefreshHeaderCheck(SelectionCheckBox check)
		{
			check.State = State;
			check.Visible = TableSelectionMode == TableSelectionMode.Multi;

			var count = SelectedCount();
			check.Tooltip = count == null
				? SelectionUnknownCountText
				: string.Format(SelectionCountFormat, count.Value);
		}

		/// <summary>The built-in glyph marker, which also stands in for an unsorted column.</summary>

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
			marker.Margin = new Thickness(MarkerSpacingPx, 0, 0, 0);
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

			var cell = new Panel { ClipToBounds = true, Padding = HeaderStyle.Padding };
			cell.Widgets.Add(group);

			return cell;
		}

		/// <summary>
		/// Measures and places the header, and reports how much height it took from the rows.
		/// </summary>
		/// <param name="bounds">The table's content rectangle.</param>
		/// <param name="viewportWidth">Width available to the columns.</param>
		/// <returns>Height the header occupies, 0 when hidden.</returns>
		private int LayoutHeader(Rectangle bounds, int viewportWidth)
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
				_headerHeight = Math.Max(1, _headerRow.Measure(new Point(viewportWidth, int.MaxValue / 2)).Y)
					+ HeaderStyle.Margin.Height;
			}

			var inner = Math.Max(1, _headerHeight - HeaderStyle.Margin.Height);

			_headerHost.Arrange(new Rectangle(bounds.X, bounds.Y, viewportWidth, _headerHeight));

			// Follows the rows sideways, and is clipped by its host so it cannot spill into the gutter.
			_headerRow.Arrange(new Rectangle(-_horizontalOffset, 0,
				Math.Max(_totalColumnWidth, viewportWidth), inner));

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
			var offset = x + _horizontalOffset;
			if (offset < 0)
			{
				return null;
			}

			var left = 0;
			for (var i = 0; i < EffectiveColumnCount && i < _columnWidths.Length; i++)
			{
				left += _columnWidths[i];
				if (offset < left)
				{
					return EffectiveColumn(i);
				}
			}

			return null;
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
			if (ContextMenuFactory == null || Desktop == null || !TryRowAt(localPoint, out var index))
			{
				return;
			}

			// A placeholder or pad row names nothing, so there is nothing for a menu to act on.
			if (_source?.GetKey(index) == null)
			{
				return;
			}

			if (ContextMenuSelection == ContextMenuSelectionMode.CollapseToRow || !IsSelected(index))
			{
				SelectOnly(index);
				_rangeAnchor = index;
				CaptureRangeBase();
			}

			// By value: the pool rebinds under an open menu, so the rows it acts on must be a snapshot.
			var menu = ContextMenuFactory(SelectedRows);
			if (menu != null)
			{
				Desktop.ShowContextMenu(menu, globalPoint);
			}
		}

		#endregion
	}
}
