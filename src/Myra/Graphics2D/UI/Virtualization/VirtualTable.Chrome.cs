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
		private const int MarkerSpacingPx = 3;

		#region Private members

		private readonly VirtualTableHeaderHost _headerHost = new VirtualTableHeaderHost();
		private VirtualTableRow? _headerRow;
		private Label[] _headerCaptions = Array.Empty<Label>();
		private Label[] _headerMarkers = Array.Empty<Label>();
		private HorizontalStackPanel[] _headerGroups = Array.Empty<HorizontalStackPanel>();
		private LabelStyle? _headerStyle;
		private int _headerHeight;
		private bool _showHeader = true;

		#endregion

		#region Public accessors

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
		/// Marker shown beside the header of the column sorted low to high.
		/// </summary>
		/// <remarks>
		/// An arrow rather than a triangle. Myra's default font has no glyph for the small triangles
		/// U+25B4/U+25BE - they measure as five pixels wide and draw nothing - and the display-sized
		/// U+25B2/U+25BC pair is twice the ink of a capital letter. Verified by rendering each candidate
		/// and counting pixels, since a measured width is no evidence that a glyph exists.
		/// </remarks>
		public string AscendingMarker { get; set; } = "\u2191";

		/// <summary>Marker shown beside the header of the column sorted high to low.</summary>
		public string DescendingMarker { get; set; } = "\u2193";

		/// <summary>Brush behind the header row, or null to leave it unpainted.</summary>
		public IBrush? HeaderBackground
		{
			get => _headerHost.Background;
			set => _headerHost.Background = value;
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

			_headerCaptions = new Label[Columns.Count];
			_headerMarkers = new Label[Columns.Count];
			_headerGroups = new HorizontalStackPanel[Columns.Count];

			var cells = new Widget[Columns.Count];
			for (var i = 0; i < cells.Length; i++)
			{
				cells[i] = CreateHeaderCell(i);
			}

			_headerRow.BuildCells(cells);
			_headerRow.AttachColumnWidths(_columnWidths);
			RefreshHeaderText();
		}

		/// <summary>
		/// Rewrites the header captions, appending a marker to whichever column is sorted. Cheap enough to
		/// run per layout pass: the text only changes when the sort does, and an unchanged
		/// <c>Label.Text</c> assignment does nothing.
		/// </summary>
		private void RefreshHeaderText()
		{
			if (_headerCaptions.Length != Columns.Count)
			{
				return;
			}

			var unbounded = new Point(int.MaxValue / 2, int.MaxValue / 2);

			for (var i = 0; i < Columns.Count; i++)
			{
				var marker = SortMarkerFor(Columns[i]);

				_headerCaptions[i].Text = Columns[i].Header;
				_headerMarkers[i].Text = marker;
				_headerGroups[i].HorizontalAlignment = Columns[i].HeaderAlignment;

				// The caption is capped at what the marker leaves, so it ellipsizes rather than pushing
				// the marker out of the column. Capping rather than padding keeps the two adjacent.
				var reserved = marker.Length == 0 ? 0 : _headerMarkers[i].Measure(unbounded).X;
				var available = (i < _columnWidths.Length ? _columnWidths[i] : 0) - reserved;

				_headerCaptions[i].MaxWidth = available > 0 ? available : 1;
			}
		}

		private string SortMarkerFor(TableColumn<T> column)
		{
			for (var i = 0; i < Sort.Count; i++)
			{
				if (ReferenceEquals(Sort[i].Column, column))
				{
					return Sort[i].Descending ? DescendingMarker : AscendingMarker;
				}
			}

			return string.Empty;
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
			var caption = new Label
			{
				Text = Columns[index].Header,
				Wrap = false,
				AutoEllipsisMethod = AutoEllipsisMethod.Character,
				VerticalAlignment = VerticalAlignment.Center
			};

			var marker = new Label
			{
				Wrap = false,
				Margin = new Thickness(MarkerSpacingPx, 0, 0, 0),
				VerticalAlignment = VerticalAlignment.Center
			};

			if (_headerStyle != null)
			{
				caption.ApplyLabelStyle(_headerStyle);
				marker.ApplyLabelStyle(_headerStyle);
			}

			var group = new HorizontalStackPanel
			{
				HorizontalAlignment = Columns[index].HeaderAlignment,
				VerticalAlignment = VerticalAlignment.Center
			};

			group.Widgets.Add(caption);
			group.Widgets.Add(marker);

			_headerCaptions[index] = caption;
			_headerMarkers[index] = marker;
			_headerGroups[index] = group;

			var cell = new Panel { ClipToBounds = true };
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
			_headerHost.Visible = _showHeader && Columns.Count > 0;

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

			if (_headerHeight <= 0)
			{
				_headerHeight = Math.Max(1, _headerRow.Measure(new Point(viewportWidth, int.MaxValue / 2)).Y);
			}

			_headerHost.Arrange(new Rectangle(bounds.X, bounds.Y, viewportWidth, _headerHeight));

			// Follows the rows sideways, and is clipped by its host so it cannot spill into the gutter.
			_headerRow.Arrange(new Rectangle(-_horizontalOffset, 0,
				Math.Max(_totalColumnWidth, viewportWidth), _headerHeight));

			return _headerHeight;
		}

		/// <summary>Cycles the sort on the column under a header click.</summary>
		/// <param name="localPoint">Touch position in the table's coordinates.</param>
		/// <returns>True when the header consumed the touch.</returns>
		private bool HandleHeaderTouch(Point localPoint)
		{
			if (!_headerHost.Visible || !SortOnHeaderClick || localPoint.Y >= _headerHeight)
			{
				return false;
			}

			var column = ColumnAt(localPoint.X);
			if (column == null || column.CreateComparer(false) == null)
			{
				// Nothing to order by, so the click is still the header's but changes nothing.
				return true;
			}

			CycleSort(column);

			return true;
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
			for (var i = 0; i < Columns.Count && i < _columnWidths.Length; i++)
			{
				left += _columnWidths[i];
				if (offset < left)
				{
					return Columns[i];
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
