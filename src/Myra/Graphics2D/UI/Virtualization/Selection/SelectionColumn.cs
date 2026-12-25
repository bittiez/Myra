#nullable enable

using System.Collections.Generic;

namespace Myra.Graphics2D.UI.Virtualization
{
	/// <summary>
	/// The leading column of selection check boxes, with a tri-state select-all in its header.
	/// <para>
	/// Built and owned by the table when <see cref="VirtualTable{T}.ShowSelectionColumn"/> is set; it is
	/// deliberately absent from <see cref="VirtualTable{T}.Columns"/>, so showing it shifts no index a
	/// consumer holds. Nothing here reads or writes the selection - a cell is bound from a row's
	/// <i>item</i> and membership is a question about its <i>index</i>, so the table pushes the state.
	/// </para>
	/// </summary>
	/// <typeparam name="T">Row type.</typeparam>
	internal sealed class SelectionColumn<T> : TableColumn<T>
	{
		/// <summary>Width that fits the default skin's check art with room to click either side.</summary>
		public const int DefaultWidth = 33;

		/// <summary>Creates the column at a given width.</summary>
		/// <param name="width">Column width in pixels, wide enough for the skin's check art.</param>
		public SelectionColumn(int width)
			: base(string.Empty, ColumnSizing.Pixels(width), null)
		{
			// The header here is a check box rather than a caption, so it belongs over the ones beneath it.
			HeaderAlignment = null;
		}

		/// <inheritdoc />
		public override Widget CreateCell() => new SelectionCheckBox();

		/// <inheritdoc />
		protected internal override HorizontalAlignment DefaultHorizontalAlignment =>
			Myra.Graphics2D.UI.HorizontalAlignment.Center;

		/// <inheritdoc />
		/// <remarks>Deliberately empty; the table pushes the state, which only it knows.</remarks>
		public override void Bind(Widget cell, T item)
		{
		}

		/// <inheritdoc />
		public override void BindPlaceholder(Widget cell) =>
			((SelectionCheckBox)cell).State = TableSelectionState.None;

		/// <inheritdoc />
		/// <remarks>Null: a selection is not an order, so clicking this header never sorts.</remarks>
		public override IComparer<T>? CreateComparer(bool descending) => null;
	}
}
