#nullable enable

namespace Myra.Graphics2D.UI.Virtualization
{
	/// <summary>
	/// Clipping host for the header row, so it cannot spill into the scrollbar gutter when the columns
	/// are scrolled sideways.
	/// <para>
	/// A distinct type from the row viewport purely so the two are telling apart in a widget tree - they
	/// want identical behaviour, but one holds the pool and the other the header.
	/// </para>
	/// </summary>
	internal sealed class VirtualTableHeaderHost : VirtualTableViewport
	{
	}
}
