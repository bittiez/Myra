#nullable enable

namespace Myra.Graphics2D.UI.Virtualization
{
	/// <summary>
	/// Maps row indices to pixel offsets and back over a contiguous run of rows.
	/// <para>
	/// A map owns no data and no source reference - only the heights. Implementations differ in storage
	/// and lookup cost, not in semantics, so a table may swap one for the other when its row-sizing mode
	/// changes. Not thread-safe: the owning table mutates it from the layout pass.
	/// </para>
	/// </summary>
	public interface IRowExtentMap
	{
		/// <summary>Number of rows currently mapped.</summary>
		int Count { get; }

		/// <summary>Total height of all mapped rows, in pixels.</summary>
		int Extent { get; }

		/// <summary>
		/// Smallest row height this map can produce, always at least 1. Over-provisions a row pool so a
		/// scroll from tall rows into short ones never needs more slots than exist.
		/// </summary>
		int MinRowHeight { get; }

		/// <summary>Pixel offset of a row's top edge.</summary>
		/// <param name="index">Row index, from 0 to <see cref="Count"/> inclusive.</param>
		/// <returns>The offset. <c>OffsetOf(Count)</c> is <see cref="Extent"/>.</returns>
		/// <exception cref="System.ArgumentOutOfRangeException">The index is outside that range.</exception>
		int OffsetOf(int index);

		/// <summary>Row containing a pixel offset.</summary>
		/// <param name="offset">Offset in pixels; values outside the extent clamp to the end rows.</param>
		/// <returns>The row index, or 0 when the map is empty.</returns>
		int IndexAt(int offset);

		/// <summary>
		/// Grows or shrinks the mapped run. The only mutator - <see cref="Extent"/> follows from it.
		/// </summary>
		/// <param name="rowCount">New row count. Negative is treated as zero.</param>
		void SetRowCount(int rowCount);
	}
}
