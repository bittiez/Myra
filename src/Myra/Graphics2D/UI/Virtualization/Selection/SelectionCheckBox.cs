#nullable enable

namespace Myra.Graphics2D.UI.Virtualization
{
	/// <summary>
	/// The table's selection box: a <see cref="TriStateCheckBox"/> told what to show through the row it
	/// marks.
	/// <para>
	/// Derive and override <see cref="Apply"/> to decorate a box from its row, and
	/// <see cref="Widget.InternalRender"/> to draw something else entirely - a subclass drawing its own
	/// art should say how big it is as well. Hand the table the subclass through
	/// <see cref="TableRowSelection{T}.CheckFactory"/>.
	/// </para>
	/// </summary>
	/// <typeparam name="T">Row type, for the context <see cref="Apply"/> is given.</typeparam>
	public class SelectionCheckBox<T> : TriStateCheckBox
	{
		/// <summary>
		/// Takes what the table is asking the box to show. Override to decorate a box from its row.
		/// </summary>
		/// <param name="context">What to show, and the row it belongs to where there is one.</param>
		/// <remarks>
		/// The table's to call, on every bind - which for a row means every time it is recycled into
		/// view. Public only because an override has to be reachable from another assembly.
		/// </remarks>
		public virtual void Apply(in TableCheckContext<T> context) => State = ToCheckState(context.State);

		/// <summary>Says a table's selection state in the box's own terms.</summary>
		/// <param name="state">How much of the box's scope is selected.</param>
		/// <returns>The state to draw.</returns>
		private static CheckState ToCheckState(TableSelectionState state) =>
			state switch
			{
				TableSelectionState.All => CheckState.Checked,
				TableSelectionState.Some => CheckState.Indeterminate,
				_ => CheckState.Unchecked
			};
	}
}
