#nullable enable

using System;
using Microsoft.Xna.Framework;

namespace Myra.Graphics2D.UI.Virtualization
{
	// Column resize by dragging a header boundary. Shares the table's single Desktop.TouchMoved/TouchUp
	// pair with the scrollbar drag rather than subscribing a second one - see 05-deviations.md.
	partial class VirtualTable<T>
	{
		#region Private members

		private int? _resizingColumn;
		private int _resizeStartX;
		private int _resizeStartWidth;

		#endregion

		#region Public accessors

		/// <summary>Whether a header boundary can be dragged to resize the column before it.</summary>
		public bool ResizableColumns { get; set; } = true;

		/// <summary>How close to a boundary counts as grabbing it.</summary>
		public int ResizeHandleWidth { get; set; } = 4;

		/// <summary>
		/// Smallest width a drag may leave a column. Narrower than this and a column becomes impossible to
		/// grab again.
		/// </summary>
		public int MinColumnWidth { get; set; } = 16;

		/// <summary>Whether a column resize is in progress.</summary>
		public bool IsResizingColumn => _resizingColumn != null;

		#endregion

		#region Myra overrides

		/// <inheritdoc />
		public override void OnMouseMoved()
		{
			base.OnMouseMoved();

			MyraEnvironment.MouseCursorType = CurrentCursor();
		}

		/// <summary>
		/// The cursor for whatever the pointer is over or doing.
		/// </summary>
		/// <returns>The cursor type.</returns>
		/// <remarks>
		/// Ordered by what the next press or release will actually do, most committed first. A resize
		/// handle beats a reorder grab because the handle is the narrow strip inside the header cell a
		/// drag would otherwise start from, so the cursor has to name whichever of the two a press there
		/// would begin.
		/// </remarks>
		private MouseCursorType CurrentCursor()
		{
			if (ResizableColumns && (_resizingColumn != null || IsOverResizeHandle()))
			{
				return MouseCursorType.SizeWE;
			}

			if (_reorderActive)
			{
				// A drop that would leave the order unchanged is worth saying so before the release, since
				// nothing else about the drag distinguishes it.
				return IsDropRejected ? MouseCursorType.No : MouseCursorType.SizeAll;
			}

			if (IsBusy)
			{
				return MouseCursorType.Wait;
			}

			return IsOverSortableHeader() ? MouseCursorType.Hand : MouseCursor ?? MyraEnvironment.DefaultMouseCursorType;
		}

		/// <summary>Whether the pointer is over a header cell a click would reorder the rows by.</summary>
		/// <returns>True when clicking there would sort.</returns>
		private bool IsOverSortableHeader()
		{
			var localPosition = LocalMousePosition;

			if (!SortOnHeaderClick || !_headerHost.Visible || localPosition == null
				|| localPosition.Value.Y >= _headerHeight)
			{
				return false;
			}

			var column = ColumnAt(localPosition.Value.X);

			return column != null && column.CreateComparer(false) != null;
		}

		/// <inheritdoc />
		public override void OnMouseLeft()
		{
			base.OnMouseLeft();

			if (_resizingColumn == null && !_reorderActive)
			{
				MyraEnvironment.MouseCursorType = MouseCursor ?? MyraEnvironment.DefaultMouseCursorType;
			}
		}

		#endregion

		#region Private methods

		private bool IsOverResizeHandle()
		{
			var localPosition = LocalMousePosition;

			return localPosition != null && TryResizeHandleAt(localPosition.Value, out _);
		}

		/// <summary>
		/// Finds the column whose trailing boundary a point is grabbing.
		/// </summary>
		/// <param name="localPoint">Point in the table's coordinates.</param>
		/// <param name="column">Column the boundary belongs to.</param>
		/// <returns>False when the point is not in the header, or not near a boundary.</returns>
		private bool TryResizeHandleAt(Point localPoint, out int column)
		{
			column = -1;

			if (!ResizableColumns || !_headerHost.Visible || localPoint.Y >= _headerHeight)
			{
				return false;
			}

			var offset = localPoint.X + _horizontalOffset;
			var boundary = 0;

			for (var i = 0; i < EffectiveColumnCount && i < _columnWidths.Length; i++)
			{
				boundary += _columnWidths[i];

				if (Math.Abs(offset - boundary) <= ResizeHandleWidth)
				{
					column = i;

					return true;
				}
			}

			return false;
		}

		/// <summary>Begins a resize if the touch grabbed a boundary.</summary>
		/// <param name="localPoint">Touch position in the table's coordinates.</param>
		/// <param name="globalPoint">Touch position in desktop coordinates, which the drag measures against.</param>
		/// <returns>True when the resize consumed the touch.</returns>
		private bool HandleResizeTouch(Point localPoint, Point globalPoint)
		{
			if (!TryResizeHandleAt(localPoint, out var column))
			{
				return false;
			}

			_resizingColumn = column;
			_resizeStartX = globalPoint.X;
			_resizeStartWidth = _columnWidths[column];

			return true;
		}

		/// <summary>
		/// Follows a boundary drag. Measured from where the drag began, so rounding cannot accumulate.
		/// </summary>
		private void UpdateColumnResize()
		{
			if (_resizingColumn == null || Desktop?.TouchPosition == null)
			{
				return;
			}

			var width = _resizeStartWidth + (Desktop.TouchPosition.Value.X - _resizeStartX);
			if (width < MinColumnWidth)
			{
				width = MinColumnWidth;
			}

			// Dragging settles a column: a Fill or Part share cannot survive being given an exact width,
			// so the mode converts to Pixels and stays there.
			EffectiveColumn(_resizingColumn.Value).Sizing = ColumnSizing.Pixels(width);

			_headerHeight = 0;
			InvalidateMeasure();
		}

		private void EndColumnResize() => _resizingColumn = null;

		#endregion
	}
}
