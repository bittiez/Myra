#nullable enable

namespace Myra.Graphics2D.UI.Virtualization
{
	/// <summary>How many rows a table lets the user select.</summary>
	public enum TableSelectionMode
	{
		/// <summary>None. Clicks neither select nor move the range anchor.</summary>
		None,

		/// <summary>One row at a time.</summary>
		Single,

		/// <summary>Any number, with ctrl-click toggling and shift-click extending.</summary>
		Multi
	}

	/// <summary>
	/// How much of the table is selected, for a tri-state header check box. Answerable in O(1) even over
	/// rows that were never loaded.
	/// </summary>
	public enum TableSelectionState
	{
		/// <summary>Nothing is selected.</summary>
		None,

		/// <summary>Some rows are selected, which includes an inverted selection with exclusions.</summary>
		Some,

		/// <summary>Every row is selected.</summary>
		All
	}

	/// <summary>What a right-click does to an existing selection before the menu opens.</summary>
	public enum ContextMenuSelectionMode
	{
		/// <summary>
		/// Keep the selection when the clicked row is part of it, replace it otherwise. Explorer and
		/// Finder both behave this way.
		/// </summary>
		UseSelection,

		/// <summary>Always reduce the selection to the clicked row.</summary>
		CollapseToRow
	}
}
