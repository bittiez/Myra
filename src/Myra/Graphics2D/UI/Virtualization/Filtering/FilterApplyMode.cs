#nullable enable

namespace Myra.Graphics2D.UI.Virtualization
{
	/// <summary>When a change to a table's filter reaches its source.</summary>
	public enum FilterApplyMode
	{
		/// <summary>As it is made. What a table does unless told otherwise.</summary>
		Live,

		/// <summary>
		/// Only when <see cref="VirtualTable{T}.CommitFilter"/> is called, for a source where every
		/// keystroke is expensive.
		/// </summary>
		OnCommit
	}
}
