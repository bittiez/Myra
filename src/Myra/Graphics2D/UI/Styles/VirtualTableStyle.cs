using Myra.Graphics2D.UI.Virtualization;

namespace Myra.Graphics2D.UI.Styles
{
	/// <summary>
	/// Stylesheet style for <see cref="VirtualTable{T}"/>.
	/// </summary>
	public class VirtualTableStyle : WidgetStyle
	{
		/// <summary>How every row is painted.</summary>
		public TableRowStyle RowStyle { get; set; }

		/// <summary>How every column's data cells are painted.</summary>
		public TableColumnStyle ColumnStyle { get; set; }

		/// <summary>How the header row is painted.</summary>
		public TableHeaderStyle HeaderStyle { get; set; }

		/// <summary>Style for the table's own scrollbars.</summary>
		public ScrollViewerStyle ScrollStyle { get; set; }

		/// <summary>Check art for the selection column, in the header and in rows.</summary>
		public CheckButtonStyle SelectionCheckStyle { get; set; }

		/// <summary>Line marking where a dragged column would land.</summary>
		public LineStyle? DropIndicator { get; set; }

		/// <summary>Laid over the column a drag has hold of.</summary>
		public IBrush DraggedColumn { get; set; }

		/// <summary>Behind the empty, error and loading messages.</summary>
		public IBrush OverlayBackground { get; set; }

		/// <summary>Behind the busy message, over the stale rows it covers.</summary>
		public IBrush BusyBackground { get; set; }

		/// <summary>Width of the selection column, wide enough for the check art to be clicked either side of.</summary>
		public int? SelectionColumnWidth { get; set; }

		/// <summary>How strongly a partly selected scope's check mark is drawn.</summary>
		public float? CheckIndeterminateOpacity { get; set; }

		/// <summary>Check art for a partly selected scope, for a skin that carries a third image.</summary>
		public IImage CheckIndeterminateImage { get; set; }

		/// <summary>Grab zone either side of a column edge, for resizing it.</summary>
		public int? ResizeHandleWidth { get; set; }

		/// <summary>Narrowest a column is allowed to become, absent one of its own.</summary>
		public int? MinColumnWidth { get; set; }

		/// <summary>
		/// Initializes a new instance of the <see cref="VirtualTableStyle"/> class.
		/// </summary>
		public VirtualTableStyle()
		{
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="VirtualTableStyle"/> class as a deep copy.
		/// </summary>
		/// <param name="style">The source style to copy from.</param>
		public VirtualTableStyle(VirtualTableStyle style) : base(style)
		{
			ScrollStyle = style.ScrollStyle == null ? null : new ScrollViewerStyle(style.ScrollStyle);
			SelectionCheckStyle =
				style.SelectionCheckStyle == null ? null : new CheckButtonStyle(style.SelectionCheckStyle);
			DropIndicator = style.DropIndicator;
			DraggedColumn = style.DraggedColumn;
			OverlayBackground = style.OverlayBackground;
			BusyBackground = style.BusyBackground;
			SelectionColumnWidth = style.SelectionColumnWidth;
			CheckIndeterminateOpacity = style.CheckIndeterminateOpacity;
			CheckIndeterminateImage = style.CheckIndeterminateImage;
			ResizeHandleWidth = style.ResizeHandleWidth;
			MinColumnWidth = style.MinColumnWidth;

			RowStyle = Copy(style.RowStyle);
			ColumnStyle = Copy(style.ColumnStyle);
			HeaderStyle = Copy(style.HeaderStyle);
		}

		private static TableRowStyle Copy(TableRowStyle source)
		{
			if (source == null)
			{
				return null;
			}

			var result = new TableRowStyle();
			result.CopyFrom(source);

			return result;
		}

		private static TableColumnStyle Copy(TableColumnStyle source)
		{
			if (source == null)
			{
				return null;
			}

			var result = new TableColumnStyle();
			result.CopyFrom(source);

			return result;
		}

		private static TableHeaderStyle Copy(TableHeaderStyle source)
		{
			if (source == null)
			{
				return null;
			}

			var result = new TableHeaderStyle();
			result.CopyFrom(source);

			return result;
		}

		/// <summary>
		/// Creates a deep copy of this style.
		/// </summary>
		/// <returns>A new instance with the same values.</returns>
		public override WidgetStyle Clone()
		{
			return new VirtualTableStyle(this);
		}
	}
}
