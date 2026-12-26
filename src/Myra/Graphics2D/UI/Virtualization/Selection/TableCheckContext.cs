#nullable enable

namespace Myra.Graphics2D.UI.Virtualization
{
	/// <summary>Which of the table's two check boxes is being built or refreshed.</summary>
	public enum TableCheckKind
	{
		/// <summary>A row's own mark.</summary>
		Row,

		/// <summary>The header's select-all, which is the only one that can read as partly selected.</summary>
		SelectAll
	}

	/// <summary>
	/// What a selection box is being asked to show.
	/// </summary>
	/// <param name="Kind">Which box this is.</param>
	/// <param name="State">How much of its scope is selected.</param>
	/// <param name="RowIndex">Row it belongs to, or -1 for the select-all.</param>
	/// <param name="Item">The row itself, for a box that decorates from its contents.</param>
	/// <param name="HasItem">
	/// Whether <paramref name="Item"/> holds a row. False for a placeholder - a box is bound before the
	/// page carrying its row arrives - and for the select-all, which belongs to no row at all. The two
	/// are told apart by <paramref name="Kind"/>.
	/// </param>
	/// <typeparam name="T">Row type.</typeparam>
	public readonly record struct TableCheckContext<T>(
		TableCheckKind Kind,
		TableSelectionState State,
		int RowIndex,
		T? Item,
		bool HasItem
	);
}
