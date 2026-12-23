#nullable enable

using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Myra.Utility;

namespace Myra.Graphics2D.UI.Virtualization
{
	/// <summary>
	/// One pooled row. Non-generic on purpose: it owns cell widgets and column widths, never data, so a
	/// single slot can be rebound to any row index without knowing the row type.
	/// <para>
	/// Rows are constructed once per pool slot and reused for the lifetime of the table. The owning table
	/// is responsible for the cell array, the width array and every rebind.
	/// </para>
	/// </summary>
	public class VirtualTableRow : Widget
	{
		private Widget[] _cells = Array.Empty<Widget>();
		private Point[] _cellSizes = Array.Empty<Point>();
		private int[]? _widths;

		/// <summary>Row this slot currently shows, or -1 while parked.</summary>
		public int RowIndex { get; internal set; } = -1;

		/// <summary>Cells in column order.</summary>
		internal int CellCount => _cells.Length;

		/// <summary>
		/// Each cell's measured size from the last measure pass, for the sizing sampler. Only meaningful
		/// while no width array is attached, since an attached width constrains the measure.
		/// </summary>
		internal IReadOnlyList<Point> LastCellSizes => _cellSizes;

		/// <summary>
		/// Replaces the cell array. Mutates <c>Children</c>, so this runs at pool construction and when the
		/// column collection changes shape - never on the scroll path.
		/// </summary>
		/// <param name="cells">New cells, one per column, in column order.</param>
		/// <exception cref="ArgumentNullException"><paramref name="cells"/> or any element is null.</exception>
		internal void BuildCells(Widget[] cells)
		{
			if (cells == null)
			{
				throw new ArgumentNullException(nameof(cells));
			}

			for (var i = 0; i < cells.Length; i++)
			{
				if (cells[i] == null)
				{
					throw new ArgumentNullException(nameof(cells), "A cell is null.");
				}
			}

			Children.Clear();

			_cells = cells;
			_cellSizes = new Point[cells.Length];

			for (var i = 0; i < cells.Length; i++)
			{
				Children.Add(cells[i]);
			}
		}

		/// <summary>
		/// Points the row at the table's width array. Held by reference, not copied: the table rewrites it
		/// in place each layout pass and every row reads whatever is current.
		/// </summary>
		/// <param name="sharedWidths">The table's width array, or null to measure cells unconstrained.</param>
		internal void AttachColumnWidths(int[]? sharedWidths)
		{
			_widths = sharedWidths;
		}

		/// <summary>Reads one cell.</summary>
		/// <param name="columnIndex">Column position.</param>
		/// <returns>The cell.</returns>
		/// <exception cref="ArgumentOutOfRangeException">There is no cell at that position.</exception>
		/// <summary>Reads one cell. Visible to the test assembly, which has no other way in.</summary>
		/// <param name="columnIndex">Column position.</param>
		/// <returns>The cell.</returns>
		internal Widget GetCellForTest(int columnIndex) => GetCell(columnIndex);

		internal Widget GetCell(int columnIndex)
		{
			if (columnIndex < 0 || columnIndex >= _cells.Length)
			{
				throw new ArgumentOutOfRangeException(nameof(columnIndex), columnIndex, "No cell at that column.");
			}

			return _cells[columnIndex];
		}

		/// <summary>
		/// Measures as the tallest cell by the sum of the column widths. With no width array attached each
		/// cell is measured unconstrained, which is what the sampler reads out of
		/// <see cref="LastCellSizes"/>.
		/// </summary>
		/// <param name="availableSize">Space the parent offers.</param>
		/// <returns>The row's content size.</returns>
		protected override Point InternalMeasure(Point availableSize)
		{
			var widths = _widths;
			var result = Mathematics.PointZero;

			for (var i = 0; i < _cells.Length; i++)
			{
				var constraint = widths != null && i < widths.Length ? widths[i] : availableSize.X;
				var size = _cells[i].Measure(new Point(constraint, availableSize.Y));

				_cellSizes[i] = size;

				result.X += widths != null && i < widths.Length ? widths[i] : size.X;

				if (size.Y > result.Y)
				{
					result.Y = size.Y;
				}
			}

			return result;
		}

		/// <summary>Lays the cells out side by side, slicing the attached width array.</summary>
		protected override void InternalArrange()
		{
			var widths = _widths;
			if (widths == null)
			{
				return;
			}

			var bounds = ActualBounds;
			var left = bounds.X;

			for (var i = 0; i < _cells.Length && i < widths.Length; i++)
			{
				var width = widths[i];
				_cells[i].Arrange(new Rectangle(left, bounds.Y, width, bounds.Height));
				left += width;
			}
		}
	}
}
