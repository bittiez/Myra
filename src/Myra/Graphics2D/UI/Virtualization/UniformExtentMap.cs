#nullable enable

using System;

namespace Myra.Graphics2D.UI.Virtualization
{
	/// <summary>
	/// Extent map for rows of one shared height. O(1) in both directions and stores nothing per row, so
	/// it is the only viable map for very large row counts.
	/// </summary>
	public sealed class UniformExtentMap : IRowExtentMap
	{
		private int _rowHeight;
		private int _count;

		/// <summary>
		/// Height shared by every row. Re-sampling assigns this; <see cref="Extent"/> follows.
		/// </summary>
		/// <exception cref="ArgumentOutOfRangeException">The value is not positive.</exception>
		public int RowHeight
		{
			get => _rowHeight;

			set
			{
				if (value <= 0)
				{
					throw new ArgumentOutOfRangeException(nameof(value), value, "Row height must be positive.");
				}

				_rowHeight = value;
			}
		}

		/// <inheritdoc />
		public int Count => _count;

		/// <inheritdoc />
		public int Extent => _count * _rowHeight;

		/// <inheritdoc />
		public int MinRowHeight => _rowHeight;

		/// <summary>Creates a map over rows of the given height.</summary>
		/// <param name="rowHeight">Shared row height in pixels.</param>
		/// <exception cref="ArgumentOutOfRangeException">The height is not positive.</exception>
		public UniformExtentMap(int rowHeight)
		{
			RowHeight = rowHeight;
		}

		/// <inheritdoc />
		public int OffsetOf(int index)
		{
			if (index < 0 || index > _count)
			{
				throw new ArgumentOutOfRangeException(nameof(index), index, "Index is outside the mapped rows.");
			}

			return index * _rowHeight;
		}

		/// <inheritdoc />
		public int IndexAt(int offset)
		{
			if (_count == 0 || offset <= 0)
			{
				return 0;
			}

			var index = offset / _rowHeight;

			return index >= _count ? _count - 1 : index;
		}

		/// <inheritdoc />
		public void SetRowCount(int rowCount)
		{
			_count = rowCount < 0 ? 0 : rowCount;
		}
	}
}
