#nullable enable

using Microsoft.Xna.Framework;

namespace Myra.Graphics2D.UI.Virtualization
{
	/// <summary>
	/// Clipping host for a table's pooled rows.
	/// <para>
	/// Rows parent here rather than to the table because hit-testing uses widget bounds, not the scissor
	/// rect: a row hanging past the top or bottom edge would otherwise stay clickable under the header.
	/// An ancestor that clips is what clears the mouse for everything inside it.
	/// </para>
	/// <para>
	/// Arranges nothing. The table positions each row itself, from the extent map and the scroll offset,
	/// so a child layout here would only fight it.
	/// </para>
	/// </summary>
	internal class VirtualTableViewport : Widget
	{
		public VirtualTableViewport()
		{
			ClipToBounds = true;
		}

		protected override Point InternalMeasure(Point availableSize) => availableSize;

		protected override void InternalArrange()
		{
		}
	}
}
