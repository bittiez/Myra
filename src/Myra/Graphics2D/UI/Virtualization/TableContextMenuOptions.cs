#nullable enable

using System;
using Microsoft.Xna.Framework;

namespace Myra.Graphics2D.UI.Virtualization
{
	/// <summary>
	/// The menu a right-click opens, and what the click does to the selection first.
	/// </summary>
	/// <typeparam name="T">Row type.</typeparam>
	public sealed class TableContextMenuOptions<T>
	{
		/// <summary>Builds the menu. Null shows none, which is the default.</summary>
		public Func<TableContextMenuContext<T>, Widget>? Factory { get; set; }

		/// <summary>
		/// Shifts the menu from where the click landed, so the first item need not sit under the pointer.
		/// </summary>
		/// <remarks>
		/// Applied before the desktop clamps the menu inside the screen, so one opened near an edge still
		/// stays on it.
		/// </remarks>
		public Point Offset { get; set; }

		/// <summary>What a right-click does to an existing selection before the menu opens.</summary>
		public ContextMenuSelectionMode SelectionMode { get; set; } = ContextMenuSelectionMode.UseSelection;
	}
}
