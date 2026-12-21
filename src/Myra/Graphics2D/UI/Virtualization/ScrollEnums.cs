#nullable enable

namespace Myra.Graphics2D.UI.Virtualization
{
	/// <summary>
	/// Granularity of a scroll position: free pixels, or snapped to row boundaries.
	/// </summary>
	public enum ScrollUnit
	{
		/// <summary>Any pixel offset. First and last rows may render partially clipped.</summary>
		Pixel,

		/// <summary>Offsets snap down to the top of a row, so rows are never partially clipped.</summary>
		Row
	}

	/// <summary>
	/// Which extent edges the view follows when rows arrive while it is parked there.
	/// </summary>
	public enum StickEdges
	{
		/// <summary>Never follow. Arriving rows do not move the view.</summary>
		None,

		/// <summary>Follow the top, for a feed whose newest rows sort first.</summary>
		Start,

		/// <summary>Follow the bottom, for a feed that appends.</summary>
		End,

		/// <summary>Follow whichever edge the view is currently parked at.</summary>
		Both
	}
}
