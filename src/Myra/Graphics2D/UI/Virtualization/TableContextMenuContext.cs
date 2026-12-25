#nullable enable

using System.Collections.Generic;
using Microsoft.Xna.Framework;

namespace Myra.Graphics2D.UI.Virtualization
{
	/// <summary>
	/// What a right-click landed on, handed to <see cref="VirtualTable{T}.ContextMenuFactory"/>.
	/// </summary>
	/// <param name="Rows">
	/// Rows the menu acts on. Under <see cref="ContextMenuSelectionMode.UseSelection"/> a right-click
	/// inside a selection keeps the whole of it, so this can be wider than <paramref name="Target"/>.
	/// </param>
	/// <param name="Target">The row actually clicked.</param>
	/// <param name="Column">Column under the pointer, or null past the last one.</param>
	/// <param name="ClickPositionGlobal">Where the click landed, in desktop coordinates.</param>
	/// <param name="ClickPositionLocal">
	/// Where it landed relative to the table's content origin - so it includes the header's height, and
	/// does not move with the horizontal scroll.
	/// </param>
	/// <typeparam name="T">Row type.</typeparam>
	/// <remarks>
	/// Everything here is a snapshot. A pool row rebinds under an open menu, so a menu holding a row
	/// widget rather than its contents would act on whatever that slot shows later.
	/// </remarks>
	public readonly record struct TableContextMenuContext<T>(
		IReadOnlyList<SelectedRow<T>> Rows,
		SelectedRow<T> Target,
		TableColumn<T>? Column,
		Point ClickPositionGlobal,
		Point ClickPositionLocal);
}
