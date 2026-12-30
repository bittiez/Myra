#nullable enable

namespace Myra.Graphics2D.UI.Virtualization
{
	/// <summary>
	/// A header cell the table has built but not yet placed, handed to
	/// <see cref="VirtualTable{T}.HeaderCellFactory"/>.
	/// <para>
	/// The widgets are the table's own: return <paramref name="Caption"/> as it stands, put it inside
	/// something, or ignore both and return a widget of your own. A cell that keeps them stays driven by
	/// the table - the caption's text and ellipsis cap, and the marker swapped as the sort moves. One
	/// that drops them gets neither.
	/// </para>
	/// </summary>
	/// <param name="Column">Column this cell heads.</param>
	/// <param name="Index">Its position, counting the selection column.</param>
	/// <param name="Sort">
	/// How the column is sorted as the cell is built, null when it is not. A snapshot: the factory runs
	/// when the column set changes, not per click, so a cell reading this itself sees only the state it
	/// was born with. <see cref="VirtualTable{T}.Sort"/> is the live answer.
	/// </param>
	/// <param name="Caption">The header label.</param>
	/// <param name="SortMarker">The sort glyph, hidden while the column is unsorted.</param>
	/// <typeparam name="T">Row type.</typeparam>
	public readonly record struct TableHeaderContext<T>(
		TableColumn<T> Column,
		int Index,
		SortSpec<T>? Sort,
		Widget Caption,
		Widget? SortMarker
	);
}
