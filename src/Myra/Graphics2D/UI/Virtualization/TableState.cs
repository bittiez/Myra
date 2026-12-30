#nullable enable

namespace Myra.Graphics2D.UI.Virtualization
{
	/// <summary>
	/// Which of a table's contents is on screen. Independent of busy: a fetch can be in flight while the
	/// state is <see cref="Rows"/>, with <c>BusyContent</c> drawn over them.
	/// </summary>
	public enum TableState
	{
		/// <summary>Rows are being shown.</summary>
		Rows,

		/// <summary>No rows yet and a query is still in progress.</summary>
		Loading,

		/// <summary>No rows, and none are coming.</summary>
		Empty,

		/// <summary>A fetch for a visible row failed.</summary>
		Error
	}
}
