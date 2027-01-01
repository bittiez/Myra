#nullable enable

using System.ComponentModel;

#if MONOGAME || FNA
using Microsoft.Xna.Framework;
#elif STRIDE
using Stride.Core.Mathematics;
#else
using Color = FontStashSharp.FSColor;
#endif

namespace Myra.Graphics2D.UI.Styles
{
	/// <summary>
	/// Stylesheet style for <see cref="Chip"/>: the pill itself, the caption inside it, and the button
	/// that takes it off.
	/// </summary>
	public class ChipStyle : WidgetStyle
	{
		/// <summary>Gets or sets the style of the chip's caption, or null to leave it as built.</summary>
		public LabelStyle? LabelStyle { get; set; }

		/// <summary>Gets or sets the style of the close button, or null to leave it as built.</summary>
		public ButtonStyle? CloseButtonStyle { get; set; }

		/// <summary>Gets or sets the colour of the close cross.</summary>
		[Category("Appearance")]
		public Color CloseColor { get; set; } = Color.White;

		/// <summary>Initializes a new instance of the <see cref="ChipStyle"/> class.</summary>
		public ChipStyle()
		{
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="ChipStyle"/> class by copying properties from
		/// another style.
		/// </summary>
		/// <param name="style">The source chip style to copy from.</param>
		public ChipStyle(ChipStyle style) : base(style)
		{
			CloseColor = style.CloseColor;
			LabelStyle = style.LabelStyle == null ? null : new LabelStyle(style.LabelStyle);
			CloseButtonStyle = style.CloseButtonStyle == null ? null : new ButtonStyle(style.CloseButtonStyle);
		}

		/// <summary>Creates a deep copy of this chip style.</summary>
		/// <returns>A new ChipStyle instance with the same properties.</returns>
		public override WidgetStyle Clone() => new ChipStyle(this);
	}
}
