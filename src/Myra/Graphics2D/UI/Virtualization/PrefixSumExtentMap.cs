#nullable enable

using System;

namespace Myra.Graphics2D.UI.Virtualization
{
	/// <summary>
	/// Extent map for rows of individual heights, backed by prefix sums: O(1) append, O(log n) lookup by
	/// offset, and one <see cref="int"/> of storage per row (~1.6 MB per 400k rows) - which is why
	/// <see cref="UniformExtentMap"/> exists alongside it rather than being a special case of it.
	/// </summary>
	/// <remarks>
	/// A row's height is read once, when the row enters the map, and is never re-read. To pick up changed
	/// heights for rows already mapped, <see cref="SetRowCount"/> down past them and back up.
	/// </remarks>
	public sealed class PrefixSumExtentMap : IRowExtentMap
	{
		private readonly Func<int, int> _heightOfRow;
		private readonly int _minRowHeight;

		// _offsets[i] is the top of row i, for i in [0, _count]. Length is capacity, not _count + 1.
		private int[] _offsets = new int[1];
		private int _count;

		/// <inheritdoc />
		public int Count => _count;

		/// <inheritdoc />
		public int Extent => _offsets[_count];

		/// <inheritdoc />
		public int MinRowHeight => _minRowHeight;

		/// <summary>Creates a map that pulls each row's height on demand.</summary>
		/// <param name="heightOfRow">Returns a row's height in pixels, given its index. Results below
		/// <paramref name="minRowHeight"/> are raised to it, so that bound stays honest for pool sizing.</param>
		/// <param name="minRowHeight">Smallest height any row may have, at least 1.</param>
		/// <exception cref="ArgumentNullException"><paramref name="heightOfRow"/> is null.</exception>
		/// <exception cref="ArgumentOutOfRangeException"><paramref name="minRowHeight"/> is not positive.</exception>
		public PrefixSumExtentMap(Func<int, int> heightOfRow, int minRowHeight)
		{
			if (heightOfRow == null)
			{
				throw new ArgumentNullException(nameof(heightOfRow));
			}

			if (minRowHeight <= 0)
			{
				throw new ArgumentOutOfRangeException(nameof(minRowHeight), minRowHeight,
					"Minimum row height must be positive.");
			}

			_heightOfRow = heightOfRow;
			_minRowHeight = minRowHeight;
		}

		/// <inheritdoc />
		public int OffsetOf(int index)
		{
			if (index < 0 || index > _count)
			{
				throw new ArgumentOutOfRangeException(nameof(index), index, "Index is outside the mapped rows.");
			}

			return _offsets[index];
		}

		/// <inheritdoc />
		public int IndexAt(int offset)
		{
			if (_count == 0 || offset <= 0)
			{
				return 0;
			}

			var found = Array.BinarySearch(_offsets, 0, _count, offset);
			if (found >= 0)
			{
				return found;
			}

			// ~found is the first row starting past the offset, so the containing row is the one before it.
			var index = ~found - 1;

			return index < 0 ? 0 : index;
		}

		/// <inheritdoc />
		public void SetRowCount(int rowCount)
		{
			if (rowCount < 0)
			{
				rowCount = 0;
			}

			if (rowCount <= _count)
			{
				_count = rowCount;
				return;
			}

			EnsureCapacity(rowCount + 1);

			for (var index = _count; index < rowCount; index++)
			{
				var height = _heightOfRow(index);
				if (height < _minRowHeight)
				{
					height = _minRowHeight;
				}

				_offsets[index + 1] = _offsets[index] + height;
			}

			_count = rowCount;
		}

		private void EnsureCapacity(int required)
		{
			if (_offsets.Length >= required)
			{
				return;
			}

			var capacity = _offsets.Length * 2;
			if (capacity < required)
			{
				capacity = required;
			}

			Array.Resize(ref _offsets, capacity);
		}
	}
}
