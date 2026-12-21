#nullable enable

namespace Myra.Graphics2D.UI.Virtualization
{
	/// <summary>
	/// One axis of a scrollable area, in pixels. Carries no geometry and no clamping of its own - the
	/// owner writes <see cref="Position"/> already clamped.
	/// </summary>
	public sealed class ScrollAxis
	{
		/// <summary>Total scrollable length of the content.</summary>
		public int Extent { get; set; }

		/// <summary>Length of the content actually on screen, gutters already subtracted.</summary>
		public int Viewport { get; set; }

		/// <summary>Distance from the start of the extent to the start of the viewport.</summary>
		public int Position { get; set; }

		/// <summary>Largest meaningful <see cref="Position"/>, 0 when the content fits.</summary>
		public int Maximum
		{
			get
			{
				var maximum = Extent - Viewport;

				return maximum < 0 ? 0 : maximum;
			}
		}

		/// <summary>Whether a scrollbar is warranted at all.</summary>
		public bool IsScrollable => Extent > Viewport;
	}
}
