#nullable enable

namespace Myra.Graphics2D.UI.Virtualization
{
	/// <summary>
	/// A divider between two things: what to paint it with, and how many pixels wide.
	/// </summary>
	/// <param name="Brush">Paint for the line.</param>
	/// <param name="Thickness">Width in pixels; values below one are drawn as one.</param>
	/// <remarks>
	/// No sides, because a divider has one direction. Use <see cref="BorderStyle"/> for an outline
	/// around something.
	/// </remarks>
	public readonly record struct LineStyle(IBrush Brush, int Thickness = 1);

	/// <summary>
	/// An outline around something, with a thickness per side.
	/// </summary>
	/// <param name="Brush">Paint for the outline.</param>
	/// <param name="Thickness">Width per side; a side of zero is not drawn.</param>
	public readonly record struct BorderStyle(IBrush Brush, Thickness Thickness);
}
