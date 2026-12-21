#nullable enable

using System;

namespace Myra.Graphics2D.UI.Virtualization
{
	/// <summary>
	/// Index-and-pixel arithmetic for a virtualized row list: which rows a viewport covers, how many row
	/// widgets that needs, and where a scroll offset may legally sit.
	/// <para>
	/// Holds no data, no source reference and no request state - deliberately, so there is never a second
	/// answer to "is this fetch pending". It owns the one <see cref="IRowExtentMap"/> instance the table
	/// uses; the table reads it back through <see cref="ExtentMap"/> rather than keeping its own handle.
	/// </para>
	/// </summary>
	public sealed class RowVirtualizer
	{
		/// <summary>
		/// Heights of the rows being virtualized. Null until the owning table picks a sizing mode; every
		/// method degrades to an empty or unscrollable answer while it is.
		/// </summary>
		public IRowExtentMap? ExtentMap { get; set; }

		/// <summary>
		/// Pixels from the top of the extent to the top of the viewport. Assigned by the table, which is
		/// responsible for passing the value through <see cref="QuantizeOffset"/> and
		/// <see cref="ClampOffset"/> first.
		/// </summary>
		public int ScrollOffset { get; set; }

		/// <summary>
		/// Rows intersecting the viewport, widened by overscan on both sides.
		/// </summary>
		/// <param name="viewportHeight">Visible height in pixels.</param>
		/// <param name="overscan">Extra rows to include either side. Negative is treated as zero.</param>
		/// <param name="bindableMax">Exclusive upper bound on bindable indices, including any unknown-count
		/// pad. Indices past the extent map are not bindable whatever this says, since they have no offset.</param>
		/// <param name="firstIndex">First row in the window.</param>
		/// <param name="lastIndex">Last row in the window, inclusive. Less than
		/// <paramref name="firstIndex"/> when there is nothing to bind.</param>
		/// <remarks>The result already includes overscan - a caller that adds it again doubles the
		/// window's reach and the fetches that follow from it.</remarks>
		public void ComputeWindow(int viewportHeight, int overscan, int bindableMax,
			out int firstIndex, out int lastIndex)
		{
			firstIndex = 0;
			lastIndex = -1;

			var map = ExtentMap;
			if (map == null || viewportHeight <= 0 || bindableMax <= 0 || map.Count <= 0)
			{
				return;
			}

			if (overscan < 0)
			{
				overscan = 0;
			}

			var maxIndex = Math.Min(bindableMax, map.Count) - 1;
			var top = map.IndexAt(ScrollOffset);
			var bottom = map.IndexAt(ScrollOffset + viewportHeight - 1);

			firstIndex = Clamp(top - overscan, 0, maxIndex);
			lastIndex = Clamp(bottom + overscan, 0, maxIndex);
		}

		/// <summary>
		/// Row widgets a viewport needs, derived from <see cref="IRowExtentMap.MinRowHeight"/> so that
		/// scrolling from tall rows into short ones cannot need more slots than exist.
		/// </summary>
		/// <param name="viewportHeight">Visible height in pixels.</param>
		/// <param name="overscan">Extra rows bound either side. Negative is treated as zero.</param>
		/// <returns>The slot count, or 0 when there is nothing to show.</returns>
		public int RequiredPoolSize(int viewportHeight, int overscan)
		{
			var map = ExtentMap;
			if (map == null || viewportHeight <= 0)
			{
				return 0;
			}

			if (overscan < 0)
			{
				overscan = 0;
			}

			var minRowHeight = map.MinRowHeight < 1 ? 1 : map.MinRowHeight;

			// The extra row covers misalignment: a viewport spanning n row-heights touches n + 1 rows
			// whenever its top edge falls inside a row rather than on its boundary.
			var spanned = (viewportHeight + minRowHeight - 1) / minRowHeight + 1;

			return spanned + overscan * 2;
		}

		/// <summary>
		/// Snaps an offset to the granularity of a scroll unit.
		/// </summary>
		/// <param name="rawOffset">Offset in pixels. Negative is treated as zero.</param>
		/// <param name="unit">Granularity to snap to.</param>
		/// <returns>The snapped offset, which for <see cref="ScrollUnit.Row"/> is never above
		/// <paramref name="rawOffset"/>.</returns>
		public int QuantizeOffset(int rawOffset, ScrollUnit unit)
		{
			if (rawOffset < 0)
			{
				rawOffset = 0;
			}

			var map = ExtentMap;
			if (unit == ScrollUnit.Pixel || map == null || map.Count <= 0)
			{
				return rawOffset;
			}

			return map.OffsetOf(map.IndexAt(rawOffset));
		}

		/// <summary>
		/// Confines an offset to the range that keeps content against the bottom of the viewport.
		/// </summary>
		/// <param name="rawOffset">Offset in pixels.</param>
		/// <param name="viewportHeight">Visible height in pixels.</param>
		/// <returns>The confined offset, 0 whenever the whole extent fits in the viewport.</returns>
		public int ClampOffset(int rawOffset, int viewportHeight)
		{
			var map = ExtentMap;
			if (map == null)
			{
				return 0;
			}

			if (viewportHeight < 0)
			{
				viewportHeight = 0;
			}

			var maxOffset = map.Extent - viewportHeight;

			return maxOffset <= 0 ? 0 : Clamp(rawOffset, 0, maxOffset);
		}

		private static int Clamp(int value, int min, int max)
		{
			if (value < min)
			{
				return min;
			}

			return value > max ? max : value;
		}
	}
}
