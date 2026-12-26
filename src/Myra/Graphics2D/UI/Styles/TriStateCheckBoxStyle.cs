namespace Myra.Graphics2D.UI.Styles
{
	/// <summary>
	/// Stylesheet style for <see cref="TriStateCheckBox"/>.
	/// </summary>
	public class TriStateCheckBoxStyle : WidgetStyle
	{
		/// <summary>The frame, drawn under every state.</summary>
		public IImage UncheckedImage { get; set; }

		/// <summary>The frame while the pointer is inside.</summary>
		public IImage OverImage { get; set; }

		/// <summary>The mark, for <see cref="CheckState.Checked"/>.</summary>
		public IImage CheckedImage { get; set; }

		/// <summary>The mark for <see cref="CheckState.Indeterminate"/>.</summary>
		public IImage IndeterminateImage { get; set; }

		/// <summary>How strongly the <see cref="CheckState.Indeterminate"/> mark is drawn.</summary>
		public float? IndeterminateOpacity { get; set; }

		/// <summary>
		/// Initializes a new instance of the <see cref="TriStateCheckBoxStyle"/> class.
		/// </summary>
		public TriStateCheckBoxStyle()
		{
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="TriStateCheckBoxStyle"/> class as a copy.
		/// </summary>
		/// <param name="style">The source style to copy from.</param>
		public TriStateCheckBoxStyle(TriStateCheckBoxStyle style) : base(style)
		{
			UncheckedImage = style.UncheckedImage;
			OverImage = style.OverImage;
			CheckedImage = style.CheckedImage;
			IndeterminateImage = style.IndeterminateImage;
			IndeterminateOpacity = style.IndeterminateOpacity;
		}

		/// <summary>
		/// Creates a deep copy of this style.
		/// </summary>
		/// <returns>A new instance with the same values.</returns>
		public override WidgetStyle Clone() => new TriStateCheckBoxStyle(this);
	}
}
