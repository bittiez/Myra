#nullable enable

namespace Myra.Graphics2D.UI.Virtualization
{
	internal enum TableState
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
