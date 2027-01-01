#nullable enable

using System;
using System.ComponentModel;
using Myra.Graphics2D.UI.Styles;
using Myra.Utility;

#if MONOGAME || FNA
using Microsoft.Xna.Framework;
#elif STRIDE
using Stride.Core.Mathematics;
#else
using System.Drawing;
using Color = FontStashSharp.FSColor;
#endif

namespace Myra.Graphics2D.UI
{
	/// <summary>
	/// A cross, drawn as two strokes through the corners of a square.
	/// <para>
	/// Drawn rather than typed, because a glyph only shows in fonts that carry it - most text faces have no
	/// cross - and rather than taken from art, because no skin is obliged to ship any. Swap it for an
	/// <see cref="Image"/> wherever a skin does.
	/// </para>
	/// </summary>
	public class ChipCross : Widget
	{
		private const int DefaultSize = 7;
		private const int DefaultThickness = 1;

		private int _size = DefaultSize;

		/// <summary>Gets or sets the side of the square the strokes span, in pixels.</summary>
		[Category("Appearance")]
		[DefaultValue(DefaultSize)]
		public int Size
		{
			get => _size;

			set
			{
				if (value == _size)
				{
					return;
				}

				_size = value;
				InvalidateMeasure();
			}
		}

		/// <summary>Gets or sets the stroke thickness, in pixels. Default is 1.</summary>
		[Category("Appearance")]
		[DefaultValue(DefaultThickness)]
		public int Thickness { get; set; } = DefaultThickness;

		/// <summary>
		/// Gets or sets the stroke colour. Its own property because no button style carries a foreground -
		/// <see cref="WidgetStyle"/> holds brushes only, and text colour lives on <see cref="Label"/>.
		/// </summary>
		[Category("Appearance")]
		public Color Color { get; set; } = Color.White;

		/// <inheritdoc />
		public override void InternalRender(RenderContext context)
		{
			var bounds = ActualBounds;

			if (bounds.Width <= 0 || bounds.Height <= 0)
			{
				return;
			}

			var side = Math.Min(_size, Math.Min(bounds.Width, bounds.Height));

			if (side <= 0)
			{
				return;
			}

			// Centred in whatever the layout gave us, so alignment does not have to be exact.
			var left = bounds.X + (bounds.Width - side) / 2;
			var top = bounds.Y + (bounds.Height - side) / 2;
			var white = Stylesheet.Current.WhiteRegion;
			var color = Color * context.Opacity;
			var thickness = Math.Max(1, Thickness);
			var reach = Math.Max(1, side - thickness);

			for (var step = 0; step < side; step++)
			{
				var offset = step * reach / Math.Max(1, side - 1);

				white.Draw(context, new Rectangle(left + offset, top + offset, thickness, thickness), color);
				white.Draw(context, new Rectangle(left + reach - offset, top + offset, thickness, thickness), color);
			}
		}

		/// <inheritdoc />
		protected override Point InternalMeasure(Point availableSize) => new Point(_size, _size);
	}
}
