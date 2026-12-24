#nullable enable

using System;
using Microsoft.Xna.Framework;

namespace Myra.Graphics2D.UI.Virtualization
{
	// Column reorder by dragging a header cell. Shares the table's single Desktop.TouchMoved/TouchUp pair
	// with the scrollbar and resize drags rather than subscribing a third one.
	partial class VirtualTable<T>
	{
		#region Private members

		/// <summary>Effective index of the column under the press, or null when nothing is armed.</summary>
		private int? _reorderColumn;

		/// <summary>Where the press landed, in desktop coordinates, for measuring the threshold.</summary>
		private int _reorderStartX;

		/// <summary>Insertion boundary the drop would use, in effective slots. -1 while nothing is armed.</summary>
		private int _reorderTarget = -1;

		/// <summary>True once the press has travelled far enough to be a drag rather than a click.</summary>
		private bool _reorderActive;

		/// <summary>When the press landed, for the hold that takes hold of the column.</summary>
		private DateTime? _reorderPressedAt;

		#endregion

		#region Public accessors

		/// <summary>Whether a header cell can be dragged to move its column.</summary>
		/// <remarks>
		/// The selection column never moves: it is not in <see cref="Columns"/>, so there is no element to
		/// reorder and nowhere for it to go.
		/// </remarks>
		public bool ReorderableColumns { get; set; } = true;

		/// <summary>
		/// How far a press must travel before it becomes a drag rather than a click. Below it the press
		/// still sorts on release, so an unsteady hand does not move a column by accident.
		/// </summary>
		public int ReorderThresholdPx { get; set; } = 5;

		/// <summary>
		/// Whether a press has hold of a column: travelled far enough, or held long enough. True for the
		/// whole of the gesture that will not sort.
		/// </summary>
		public bool IsReorderingColumn => IsArmedColumnGrabbed();

		/// <summary>Brush for the line marking where a dragged column would land, or null to draw none.</summary>
		public IBrush? DropIndicatorBrush { get; set; }

		/// <summary>Width of that line, in pixels.</summary>
		public int DropIndicatorWidthPx { get; set; } = 2;

		/// <summary>
		/// Brush laid over the column a drag has hold of, or null to draw none. Translucent is the point -
		/// it sits on top of the column's own cells.
		/// </summary>
		public IBrush? DraggedColumnBrush { get; set; }

		/// <summary>
		/// How long a press must be held before it takes hold of the column under it.
		/// </summary>
		/// <remarks>
		/// Short enough to feel immediate, long enough that an ordinary click does not trip it - a
		/// deliberate click runs 80-150ms. One threshold serves both the mark and the gesture, so that
		/// "marked" and "will not sort" are the same condition; splitting them is what made a held press
		/// claim to have grabbed a column it was still going to sort.
		/// </remarks>
		public TimeSpan ReorderGrabDelay { get; set; } = TimeSpan.FromMilliseconds(150);

		#endregion

		#region Private methods

		/// <summary>
		/// Arms a potential drag on a header press.
		/// </summary>
		/// <param name="localPoint">Touch position in the table's coordinates.</param>
		/// <param name="globalPoint">Touch position in desktop coordinates, which the drag measures against.</param>
		/// <remarks>
		/// Arming is not consuming. Whether the press was a click or a drag is only knowable on release,
		/// so the header's sort runs from <see cref="EndColumnReorder"/> rather than from the press.
		/// </remarks>
		private void ArmColumnReorder(Point localPoint, Point globalPoint)
		{
			_reorderColumn = null;
			_reorderTarget = -1;
			_reorderActive = false;
			_reorderPressedAt = null;

			if (!_headerHost.Visible || localPoint.Y >= _headerHeight)
			{
				return;
			}

			var column = EffectiveColumnIndexAt(localPoint.X);
			if (column < 0)
			{
				return;
			}

			// Recorded whether or not the column can move: the release reads this to know which header it
			// was on, and a header that cannot be dragged can still be sorted.
			_reorderColumn = column;
			_reorderStartX = globalPoint.X;
			_reorderPressedAt = DateTime.UtcNow;
		}

		/// <summary>Whether the armed column is one a drag may actually pick up.</summary>
		private bool CanDragArmedColumn =>
			ReorderableColumns && _reorderColumn != null && _reorderColumn.Value >= FirstMovableColumn;

		/// <summary>Follows an armed press, promoting it to a drag once it has travelled far enough.</summary>
		private void UpdateColumnReorder()
		{
			if (!CanDragArmedColumn || Desktop?.TouchPosition == null)
			{
				return;
			}

			var position = Desktop.TouchPosition.Value;

			if (!_reorderActive && Math.Abs(position.X - _reorderStartX) < ReorderThresholdPx)
			{
				return;
			}

			_reorderActive = true;
			_reorderTarget = DropSlotAt(ToLocal(position).X);
		}

		/// <summary>
		/// Ends a press on the header: moves the column when it was dragged, sorts when it was a click.
		/// </summary>
		private void EndColumnReorder()
		{
			var column = _reorderColumn;
			var target = _reorderTarget;

			// Read before the state it depends on is cleared.
			var grabbed = IsArmedColumnGrabbed();

			_reorderColumn = null;
			_reorderTarget = -1;
			_reorderActive = false;
			_reorderPressedAt = null;

			if (column == null)
			{
				return;
			}

			if (!grabbed)
			{
				SortByHeaderColumn(column.Value);

				return;
			}

			// A grab aimed nowhere leaves the target at -1, which MoveColumn refuses: a press that took hold
			// of a column and let it go again is neither a move nor a click.
			MoveColumn(column.Value, target);
		}

		/// <summary>
		/// Moves a column to an insertion boundary.
		/// </summary>
		/// <param name="from">Effective index of the column being moved.</param>
		/// <param name="target">Insertion boundary in effective slots, 0 through the column count.</param>
		private void MoveColumn(int from, int target)
		{
			var to = ResolveDropIndex(from, target);

			if (to < 0)
			{
				return;
			}

			Columns.Move(from - FirstMovableColumn, to - FirstMovableColumn);
		}

		/// <summary>
		/// Where a drop would land a column, or -1 when releasing there would change nothing.
		/// </summary>
		/// <param name="from">Effective index of the column being moved.</param>
		/// <param name="target">Insertion boundary in effective slots.</param>
		/// <returns>The destination index, or -1 for a drop that is no move.</returns>
		/// <remarks>
		/// Shared with the cursor, so what the pointer promises and what the release does cannot drift
		/// apart. The boundary is measured with the column still in place, so a drop to its right names a
		/// slot one past where it lands.
		/// </remarks>
		private int ResolveDropIndex(int from, int target)
		{
			if (target < 0)
			{
				return -1;
			}

			var to = target > from ? target - 1 : target;

			return to == from || to < FirstMovableColumn || to >= EffectiveColumnCount ? -1 : to;
		}

		/// <summary>Whether releasing the drag right now would leave the order exactly as it is.</summary>
		private bool IsDropRejected =>
			_reorderActive && _reorderColumn != null && ResolveDropIndex(_reorderColumn.Value, _reorderTarget) < 0;

		/// <summary>First effective slot a column may be dragged from or dropped on.</summary>
		private int FirstMovableColumn => _selectionColumn != null ? 1 : 0;

		/// <summary>
		/// Effective index of the column a position falls in.
		/// </summary>
		/// <param name="x">Position in the table's coordinates.</param>
		/// <returns>The index, or -1 past the last column.</returns>
		private int EffectiveColumnIndexAt(int x)
		{
			var offset = x + _horizontalOffset;
			if (offset < 0)
			{
				return -1;
			}

			var left = 0;
			for (var i = 0; i < EffectiveColumnCount && i < _columnWidths.Length; i++)
			{
				left += _columnWidths[i];

				if (offset < left)
				{
					return i;
				}
			}

			return -1;
		}

		/// <summary>
		/// Insertion boundary nearest a position - the midpoint of each column decides which side of it a
		/// drop lands on.
		/// </summary>
		/// <param name="x">Position in the table's coordinates.</param>
		/// <returns>The boundary, in effective slots.</returns>
		private int DropSlotAt(int x)
		{
			var offset = x + _horizontalOffset;
			var left = 0;

			for (var i = 0; i < EffectiveColumnCount && i < _columnWidths.Length; i++)
			{
				var width = _columnWidths[i];

				if (offset < left + width / 2)
				{
					return Math.Max(i, FirstMovableColumn);
				}

				left += width;
			}

			return EffectiveColumnCount;
		}

		/// <summary>Left edge of an insertion boundary, in the table's coordinates.</summary>
		/// <param name="slot">Boundary in effective slots.</param>
		/// <returns>The position.</returns>
		private int BoundaryPosition(int slot)
		{
			var left = 0;
			for (var i = 0; i < slot && i < _columnWidths.Length; i++)
			{
				left += _columnWidths[i];
			}

			return left - _horizontalOffset;
		}

		/// <summary>
		/// Marks the column a drag has hold of, and where releasing would put it.
		/// </summary>
		/// <param name="context">Render context.</param>
		/// <remarks>
		/// The grabbed column is marked as soon as the press takes hold of it, before any travel: the mark
		/// and the suppressed sort are the same condition, so a marked column is one a release will not
		/// sort. The drop line only appears once there is a target to name.
		/// </remarks>
		private void RenderReorderFeedback(RenderContext context)
		{
			var bounds = ActualBounds;

			if (DraggedColumnBrush != null && IsArmedColumnGrabbed())
			{
				var slice = ColumnSlice(_reorderColumn!.Value);

				DraggedColumnBrush.Draw(
					context,
					new Rectangle(bounds.X + slice.X, bounds.Y, slice.Y, bounds.Height),
					Color.White * context.Opacity);
			}

			if (!_reorderActive || _reorderTarget < 0 || DropIndicatorBrush == null)
			{
				return;
			}

			var width = Math.Max(1, DropIndicatorWidthPx);
			var x = bounds.X + BoundaryPosition(_reorderTarget) - width / 2;

			DropIndicatorBrush.Draw(
				context,
				new Rectangle(x, bounds.Y, width, bounds.Height),
				Color.White * context.Opacity);
		}

		/// <summary>Whether the armed column has been held long enough to be shown as grabbed.</summary>
		/// <returns>True when it should be marked.</returns>
		private bool IsArmedColumnGrabbed() => CanDragArmedColumn && (_reorderActive || HasHeldLongEnough());

		/// <summary>Whether the press has been held past <see cref="ReorderGrabDelay"/>.</summary>
		/// <returns>True once the hold has elapsed.</returns>
		private bool HasHeldLongEnough() =>
			_reorderPressedAt != null && DateTime.UtcNow - _reorderPressedAt.Value >= ReorderGrabDelay;

		/// <summary>
		/// Where a column sits across the table, accounting for the horizontal scroll.
		/// </summary>
		/// <param name="index">Effective column index.</param>
		/// <returns>Left edge in X, width in Y.</returns>
		private Point ColumnSlice(int index)
		{
			var left = 0;
			for (var i = 0; i < index && i < _columnWidths.Length; i++)
			{
				left += _columnWidths[i];
			}

			return new Point(left - _horizontalOffset, index < _columnWidths.Length ? _columnWidths[index] : 0);
		}

		#endregion
	}
}
