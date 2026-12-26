#nullable enable

using System;

namespace Myra.Graphics2D.UI.Virtualization
{
	/// <summary>
	/// Where the columns sit across a table, and which one a position falls in.
	/// <para>
	/// Every position here is in the table's own coordinates with the horizontal scroll already applied -
	/// the space a touch arrives in and the space the table paints in, offset by the table's own bounds.
	/// The widths are held by reference, so an axis taken before a resize still answers from the current
	/// ones.
	/// </para>
	/// </summary>
	internal readonly struct ColumnAxis
	{
		private readonly int[] _widths;
		private readonly int _origin;
		private readonly int _scrollOffset;

		/// <summary>Columns on the axis.</summary>
		public int Count { get; }

		/// <summary>Creates an axis over a set of resolved widths.</summary>
		/// <param name="widths">Resolved column widths, held by reference.</param>
		/// <param name="count">Columns to read from them, clamped to how many there are.</param>
		/// <param name="origin">Where the first column starts before scrolling - a row's left inset.</param>
		/// <param name="scrollOffset">Pixels the view is scrolled to the right.</param>
		/// <exception cref="ArgumentNullException"><paramref name="widths"/> is null.</exception>
		public ColumnAxis(int[] widths, int count, int origin, int scrollOffset)
		{
			_widths = widths ?? throw new ArgumentNullException(nameof(widths));
			_origin = origin;
			_scrollOffset = scrollOffset;

			Count = Math.Clamp(count, 0, widths.Length);
		}

		/// <summary>Width of a column.</summary>
		/// <param name="index">Column to measure.</param>
		/// <returns>Its width, or zero for an index off the axis.</returns>
		public int WidthOf(int index) => index >= 0 && index < Count ? _widths[index] : 0;

		/// <summary>
		/// Left edge of a column.
		/// </summary>
		/// <param name="index">Column to locate. <see cref="Count"/> gives the trailing edge.</param>
		/// <returns>The position.</returns>
		/// <remarks>
		/// Taking the count as the trailing edge is what makes a boundary and a column start the same
		/// question: boundary <c>n</c> is the left edge of column <c>n</c>.
		/// </remarks>
		public int LeftOf(int index) => _origin - _scrollOffset + PrefixTo(index);

		/// <summary>Column a position falls in.</summary>
		/// <param name="x">Position to resolve.</param>
		/// <returns>The column, or -1 when the position is off either end.</returns>
		public int IndexAt(int x)
		{
			var offset = OffsetOf(x);
			if (offset < 0)
			{
				return -1;
			}

			var left = 0;
			for (var i = 0; i < Count; i++)
			{
				left += _widths[i];

				if (offset < left)
				{
					return i;
				}
			}

			return -1;
		}

		/// <summary>Whether a position falls inside one particular column.</summary>
		/// <param name="x">Position to test.</param>
		/// <param name="index">Column to test it against.</param>
		/// <returns>True when the position is inside that column.</returns>
		public bool Contains(int x, int index)
		{
			if (index < 0 || index >= Count)
			{
				return false;
			}

			var offset = OffsetOf(x);
			var left = PrefixTo(index);

			return offset >= left && offset < left + _widths[index];
		}

		/// <summary>
		/// Column whose right edge a position is close to, for grabbing it.
		/// </summary>
		/// <param name="x">Position to resolve.</param>
		/// <param name="tolerance">How far from the edge still counts as being on it.</param>
		/// <returns>The column before the edge, or -1 when no edge is that close.</returns>
		public int EdgeNear(int x, int tolerance)
		{
			var offset = OffsetOf(x);
			var edge = 0;

			for (var i = 0; i < Count; i++)
			{
				edge += _widths[i];

				if (Math.Abs(offset - edge) <= tolerance)
				{
					return i;
				}
			}

			return -1;
		}

		/// <summary>
		/// Boundary a position belongs to, for dropping a column there. Each column's midpoint decides
		/// which of its two edges is nearer.
		/// </summary>
		/// <param name="x">Position to resolve.</param>
		/// <returns>A boundary from 0 to <see cref="Count"/>.</returns>
		public int NearestBoundary(int x)
		{
			var offset = OffsetOf(x);
			var left = 0;

			for (var i = 0; i < Count; i++)
			{
				var width = _widths[i];

				if (offset < left + width / 2)
				{
					return i;
				}

				left += width;
			}

			return Count;
		}

		/// <summary>Distance from the first column's left edge to a position.</summary>
		/// <param name="x">Position in the table's coordinates.</param>
		/// <returns>The distance, negative when the position is left of the first column.</returns>
		private int OffsetOf(int x) => x + _scrollOffset - _origin;

		/// <summary>Width of every column before one.</summary>
		/// <param name="index">Column to stop at, clamped to the axis.</param>
		/// <returns>Their total width.</returns>
		private int PrefixTo(int index)
		{
			var left = 0;
			for (var i = 0; i < index && i < Count; i++)
			{
				left += _widths[i];
			}

			return left;
		}
	}
}
