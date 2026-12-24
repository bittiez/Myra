namespace Myra.Graphics2D.UI.Styles
{
	/// <summary>
	/// Style class that defines the visual appearance of virtualized table widgets.
	/// </summary>
	public class VirtualTableStyle : WidgetStyle
	{
		/// <summary>
		/// Gets or sets the style supplying the table's scrollbar images.
		/// </summary>
		public ScrollViewerStyle ScrollStyle { get; set; }

		/// <summary>
		/// Gets or sets the style applied to header cells.
		/// </summary>
		public LabelStyle HeaderStyle { get; set; }

		/// <summary>
		/// Check art for <see cref="Virtualization.SelectionColumn{T}"/>, in the header and in rows. Null
		/// falls back to the stylesheet's check box, so a skin needs no entry of its own.
		/// </summary>
		public CheckButtonStyle SelectionCheckStyle { get; set; }

		/// <summary>Brush for the line marking where a dragged column would land.</summary>
		public IBrush DropIndicatorBrush { get; set; }

		/// <summary>Brush laid over the column a drag has hold of.</summary>
		public IBrush DraggedColumnBrush { get; set; }

		/// <summary>Outline drawn around the keyboard cursor's row.</summary>
		public IBrush FocusedRowBorder { get; set; }

		/// <summary>Lines drawn between rows, between columns and under the header.</summary>
		public Virtualization.TableGridLines GridLines { get; set; }

		/// <summary>
		/// Gets or sets the brush painted behind the header row.
		/// </summary>
		public IBrush HeaderBackground { get; set; }

		/// <summary>
		/// Gets or sets the style applied to text cells.
		/// </summary>
		public LabelStyle TextCellStyle { get; set; }

		/// <summary>
		/// Gets or sets the brush painted behind a selected row.
		/// </summary>
		public IBrush SelectionBackground { get; set; }

		/// <summary>
		/// Gets or sets the brush painted behind a selected row under the mouse.
		/// </summary>
		public IBrush SelectionHoverBackground { get; set; }

		/// <summary>
		/// Gets or sets the brush painted behind every other row.
		/// </summary>
		public IBrush AlternateRowBackground { get; set; }

		/// <summary>
		/// Gets or sets the brush painted behind an unselected row under the mouse.
		/// </summary>
		public IBrush RowHoverBackground { get; set; }

		/// <summary>
		/// Gets or sets the brush filling the table behind an empty, loading or error message.
		/// </summary>
		public IBrush OverlayBackground { get; set; }

		/// <summary>
		/// Gets or sets the brush filling the table behind the busy message. A scrim: the stale rows stay
		/// visible underneath it.
		/// </summary>
		public IBrush BusyBackground { get; set; }

		/// <summary>
		/// Gets or sets the row height the table starts from, before it has measured anything.
		/// Must be positive: it seeds the extent map, whose minimum row height divides the pool size.
		/// </summary>
		public int DefaultRowHeight { get; set; }

		/// <summary>
		/// Initializes a new instance of the <see cref="VirtualTableStyle"/> class.
		/// </summary>
		public VirtualTableStyle()
		{
			DefaultRowHeight = 20;
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="VirtualTableStyle"/> class by copying properties from another style.
		/// </summary>
		/// <param name="style">The source virtual table style to copy from.</param>
		public VirtualTableStyle(VirtualTableStyle style) : base(style)
		{
			ScrollStyle = style.ScrollStyle == null ? null : new ScrollViewerStyle(style.ScrollStyle);
			HeaderStyle = style.HeaderStyle == null ? null : new LabelStyle(style.HeaderStyle);
			HeaderBackground = style.HeaderBackground;
			TextCellStyle = style.TextCellStyle == null ? null : new LabelStyle(style.TextCellStyle);
			SelectionBackground = style.SelectionBackground;
			SelectionHoverBackground = style.SelectionHoverBackground;
			AlternateRowBackground = style.AlternateRowBackground;
			RowHoverBackground = style.RowHoverBackground;
			OverlayBackground = style.OverlayBackground;
			BusyBackground = style.BusyBackground;
			DefaultRowHeight = style.DefaultRowHeight;
			SelectionCheckStyle =
				style.SelectionCheckStyle == null ? null : new CheckButtonStyle(style.SelectionCheckStyle);
			DropIndicatorBrush = style.DropIndicatorBrush;
			DraggedColumnBrush = style.DraggedColumnBrush;
			FocusedRowBorder = style.FocusedRowBorder;

			if (style.GridLines != null)
			{
				GridLines = new Virtualization.TableGridLines();
				GridLines.CopyFrom(style.GridLines);
			}
		}

		/// <summary>
		/// Creates a deep copy of this virtual table style.
		/// </summary>
		/// <returns>A new VirtualTableStyle instance with the same properties.</returns>
		public override WidgetStyle Clone()
		{
			return new VirtualTableStyle(this);
		}
	}
}
