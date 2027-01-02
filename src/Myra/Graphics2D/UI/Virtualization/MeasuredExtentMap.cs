#nullable enable

using System;

namespace Myra.Graphics2D.UI.Virtualization
{
	/// <summary>Why a <see cref="MeasuredExtentMap"/> is being asked to forget what it measured.</summary>
	public enum MeasurementReset
	{
		/// <summary>
		/// The same rows, drawn differently - a column resized, the font or scale changed. What was
		/// learned is still the best guess for what these rows cost, so the estimate is re-seeded from it.
		/// </summary>
		SameRows,

		/// <summary>
		/// A different set of rows - a filter, a sort, a new source. What was learned describes rows that
		/// may not be here any more, so the estimate goes back to the one the map was created with.
		/// </summary>
		DifferentRows
	}

	/// <summary>
	/// Extent map for rows whose heights are only learned as they are laid out: a row that has been
	/// measured contributes its real height, and one that has not contributes
	/// <see cref="EstimatedRowHeight"/>.
	/// <para>
	/// This is the only map that works for wrapping cells over an on-demand source. A height that depends
	/// on the text cannot be known before the row is fetched, and fetching every row to total them up is
	/// what virtualization exists to avoid - so the total is an estimate that sharpens as the reader
	/// scrolls. Offsets within the measured region are exact; the scrollbar is not.
	/// </para>
	/// </summary>
	/// <remarks>
	/// Two <see cref="int"/> of storage per row - the height and a Fenwick node - against one for
	/// <see cref="PrefixSumExtentMap"/>, which buys O(log n) updates as heights arrive one at a time.
	/// <para>
	/// A measurement belongs to a row index, not to a row. Anything that reorders or re-filters the rows
	/// invalidates every measurement, and the owner is expected to call <see cref="ClearMeasurements"/>;
	/// so does a change to the width the rows wrap into.
	/// </para>
	/// </remarks>
	public sealed class MeasuredExtentMap : IRowExtentMap
	{
		private readonly int _minRowHeight;

		/// <summary>The estimate the map was created with, which a change of rows falls back to.</summary>
		private readonly int _declaredEstimate;

		/// <summary>Height of each row, or 0 where it has not been measured.</summary>
		private int[] _heights = new int[0];

		/// <summary>
		/// Fenwick tree over each row's difference from the estimate, one-based. Lets
		/// <see cref="OffsetOf"/> total the differences below a row without walking them.
		/// </summary>
		private int[] _tree = new int[1];

		private int _count;
		private int _estimate;
		private int _measuredCount;
		private long _measuredTotal;
		private int _smallestMeasured;

		/// <inheritdoc />
		public int Count => _count;

		/// <inheritdoc />
		public int Extent => OffsetOf(_count);

		/// <inheritdoc />
		/// <remarks>
		/// The shortest row seen so far, which is what bounds the pool: measuring a shorter row than any
		/// before it means more rows fit the viewport than the pool was built for, and the table resizes
		/// the pool from this.
		/// </remarks>
		public int MinRowHeight => _smallestMeasured > 0 ? Math.Min(_smallestMeasured, _estimate) : _estimate;

		/// <summary>
		/// Height credited to a row that has not been measured. Seeded by the caller and re-seeded from
		/// what was learned whenever <see cref="ClearMeasurements"/> runs.
		/// </summary>
		public int EstimatedRowHeight => _estimate;

		/// <summary>Rows measured so far.</summary>
		public int MeasuredCount => _measuredCount;

		/// <summary>Creates a map over rows of unknown height.</summary>
		/// <param name="estimatedRowHeight">Height to credit an unmeasured row with.</param>
		/// <param name="minRowHeight">Smallest height any row may have, at least 1. Measurements below it
		/// are raised to it, so the bound stays honest for pool sizing.</param>
		/// <exception cref="ArgumentOutOfRangeException">Either height is not positive.</exception>
		public MeasuredExtentMap(int estimatedRowHeight, int minRowHeight)
		{
			if (estimatedRowHeight <= 0)
			{
				throw new ArgumentOutOfRangeException(nameof(estimatedRowHeight), estimatedRowHeight,
					"Estimated row height must be positive.");
			}

			if (minRowHeight <= 0)
			{
				throw new ArgumentOutOfRangeException(nameof(minRowHeight), minRowHeight,
					"Minimum row height must be positive.");
			}

			_minRowHeight = minRowHeight;
			_declaredEstimate = Math.Max(estimatedRowHeight, minRowHeight);
			_estimate = _declaredEstimate;
		}

		/// <inheritdoc />
		public int OffsetOf(int index)
		{
			if (index < 0 || index > _count)
			{
				throw new ArgumentOutOfRangeException(nameof(index), index, "Index is outside the mapped rows.");
			}

			return index * _estimate + Prefix(index);
		}

		/// <inheritdoc />
		public int IndexAt(int offset)
		{
			if (_count == 0 || offset <= 0)
			{
				return 0;
			}

			// Binary search rather than a descent of the tree: offsets are monotonic in the index, and
			// this keeps the tree a plain prefix sum with nothing layout-aware in it.
			var low = 0;
			var high = _count - 1;

			while (low < high)
			{
				var middle = low + (high - low + 1) / 2;

				if (OffsetOf(middle) <= offset)
				{
					low = middle;
				}
				else
				{
					high = middle - 1;
				}
			}

			return low;
		}

		/// <inheritdoc />
		public void SetRowCount(int rowCount)
		{
			if (rowCount < 0)
			{
				rowCount = 0;
			}

			if (rowCount == _count)
			{
				return;
			}

			// Shrinking drops the measurements past the new end, which is a rebuild rather than a series
			// of removals: the rows that remain keep theirs, and the tree is rebuilt around them.
			if (rowCount < _count)
			{
				for (var index = rowCount; index < _count; index++)
				{
					Forget(index);
				}

				_count = rowCount;
				RescanSmallest();
				Rebuild();

				return;
			}

			EnsureCapacity(rowCount);

			// Growing appends unmeasured rows, which differ from the estimate by nothing. A new node
			// still has to total the range it covers, all of which is already known.
			for (var index = _count; index < rowCount; index++)
			{
				var node = index + 1;
				var rangeStart = node - (node & -node);

				_heights[index] = 0;
				_count = index + 1;
				_tree[node] = 0;
				_tree[node] = Prefix(index) - Prefix(rangeStart);
			}

			_count = rowCount;
		}

		/// <summary>Whether a row's height has been measured.</summary>
		/// <param name="index">Row index.</param>
		/// <returns>True when it has.</returns>
		public bool IsMeasured(int index) => index >= 0 && index < _count && _heights[index] > 0;

		/// <summary>
		/// Records a row's real height, replacing the estimate or an earlier measurement.
		/// </summary>
		/// <param name="index">Row index.</param>
		/// <param name="height">Measured height in pixels, raised to the map's minimum.</param>
		/// <returns>
		/// How much the extent above the rows below this one moved, which is what a caller holding a
		/// scroll offset has to add to it to keep the view still. Zero when nothing changed.
		/// </returns>
		/// <exception cref="ArgumentOutOfRangeException">The index is outside the mapped rows.</exception>
		public int SetMeasuredHeight(int index, int height)
		{
			if (index < 0 || index >= _count)
			{
				throw new ArgumentOutOfRangeException(nameof(index), index, "Index is outside the mapped rows.");
			}

			if (height < _minRowHeight)
			{
				height = _minRowHeight;
			}

			var previous = _heights[index];

			if (previous == height)
			{
				return 0;
			}

			Forget(index);

			_heights[index] = height;
			_measuredCount++;
			_measuredTotal += height;

			if (_smallestMeasured == 0 || height < _smallestMeasured)
			{
				_smallestMeasured = height;
			}

			var delta = height - (previous > 0 ? previous : _estimate);

			Add(index, delta);

			return delta;
		}

		/// <summary>
		/// Forgets every measurement, for a change that makes the heights wrong rather than merely old.
		/// The row count is left alone.
		/// </summary>
		/// <param name="reset">What changed, which is what decides the estimate the map falls back on.</param>
		/// <remarks>
		/// The estimate matters because it is what every unmeasured row is credited with, and so what the
		/// scrollbar is drawn from. Re-seeding it from an average of rows that have just been filtered
		/// away would describe a set that is no longer there.
		/// </remarks>
		public void ClearMeasurements(MeasurementReset reset)
		{
			if (reset == MeasurementReset.DifferentRows)
			{
				_estimate = _declaredEstimate;
			}
			else if (_measuredCount > 0)
			{
				_estimate = Math.Max(_minRowHeight, (int)(_measuredTotal / _measuredCount));
			}

			Array.Clear(_heights, 0, _count);
			_measuredCount = 0;
			_measuredTotal = 0;
			_smallestMeasured = 0;

			Rebuild();
		}

		/// <summary>
		/// Drops one row's measurement from the running totals, leaving the tree to the caller - every
		/// caller either rebuilds it or writes the replacement height straight after.
		/// </summary>
		/// <param name="index">Row index.</param>
		private void Forget(int index)
		{
			if (_heights[index] <= 0)
			{
				return;
			}

			_measuredCount--;
			_measuredTotal -= _heights[index];
			_heights[index] = 0;
		}

		/// <summary>
		/// Re-reads the shortest measured row. Needed after dropping measurements, which may have taken
		/// the shortest with them.
		/// </summary>
		private void RescanSmallest()
		{
			_smallestMeasured = 0;

			for (var index = 0; index < _count; index++)
			{
				var height = _heights[index];

				if (height > 0 && (_smallestMeasured == 0 || height < _smallestMeasured))
				{
					_smallestMeasured = height;
				}
			}
		}

		/// <summary>Totals the differences from the estimate for the first <paramref name="rows"/> rows.</summary>
		/// <param name="rows">How many rows from the top.</param>
		/// <returns>The total.</returns>
		private int Prefix(int rows)
		{
			var sum = 0;

			for (var node = rows; node > 0; node -= node & -node)
			{
				sum += _tree[node];
			}

			return sum;
		}

		/// <summary>Adds to one row's difference from the estimate.</summary>
		/// <param name="index">Row index.</param>
		/// <param name="delta">Amount to add.</param>
		private void Add(int index, int delta)
		{
			for (var node = index + 1; node <= _count; node += node & -node)
			{
				_tree[node] += delta;
			}
		}

		/// <summary>Rebuilds the tree from <see cref="_heights"/>, in O(n).</summary>
		private void Rebuild()
		{
			Array.Clear(_tree, 0, Math.Min(_tree.Length, _count + 1));

			for (var index = 0; index < _count; index++)
			{
				var node = index + 1;
				var height = _heights[index];

				if (height > 0)
				{
					_tree[node] += height - _estimate;
				}

				// Every node carries its total upward, measured or not: an unmeasured row's node may
				// still hold the measured rows beneath it in the tree.
				var parent = node + (node & -node);

				if (parent <= _count)
				{
					_tree[parent] += _tree[node];
				}
			}
		}

		private void EnsureCapacity(int rowCount)
		{
			if (_heights.Length >= rowCount)
			{
				return;
			}

			var capacity = _heights.Length == 0 ? 4 : _heights.Length * 2;

			if (capacity < rowCount)
			{
				capacity = rowCount;
			}

			Array.Resize(ref _heights, capacity);
			Array.Resize(ref _tree, capacity + 1);
		}
	}
}
