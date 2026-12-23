#nullable enable

namespace Myra.Graphics2D.UI.Virtualization
{
	/// <summary>
	/// The header's cells, laid out against the same column widths as a data row.
	/// <para>
	/// A distinct type rather than a plain <see cref="VirtualTableRow"/> so that anything walking the
	/// widget tree can tell the header from a row. It is not pooled, never recycled, and has no row index
	/// - which a parked pool row also reports as -1, making that no discriminator at all.
	/// </para>
	/// </summary>
	internal sealed class VirtualTableHeaderRow : VirtualTableRow
	{
	}
}
