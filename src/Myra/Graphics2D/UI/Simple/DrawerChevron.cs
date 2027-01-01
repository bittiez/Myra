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
	/// <summary>Which way a <see cref="DrawerChevron"/> points.</summary>
	public enum ChevronDirection
	{
		/// <summary>Points left.</summary>
		Left,

		/// <summary>Points right.</summary>
		Right,

		/// <summary>Points up.</summary>
		Up,

		/// <summary>Points down.</summary>
		Down
	}

	/// <summary>
	/// A chevron, drawn as two strokes meeting at a point.
	/// <para>
	/// Drawn rather than typed, because a glyph only shows in fonts that carry it - most text faces have no
	/// arrow or chevron - and rather than taken from art, because no skin is obliged to ship any. Swap it for
	/// an <see cref="Image"/> wherever a skin does.
	/// </para>
	/// </summary>
	public class DrawerChevron : Widget
	{
		private const int DefaultLength = 5;
		private const int DefaultSpread = 9;
		private const int DefaultThickness = 2;

		private ChevronDirection _direction = ChevronDirection.Left;
		private int _length = DefaultLength;
		private int _spread = DefaultSpread;

		/// <summary>
		/// Gets or sets which way the chevron points. Costs no layout along the axis it points on - only a
		/// change of axis resizes it.
		/// </summary>
		[Category("Appearance")]
		[DefaultValue(ChevronDirection.Left)]
		public ChevronDirection Direction
		{
			get => _direction;

			set
			{
				if (value == _direction)
				{
					return;
				}

				var wasHorizontal = IsHorizontal;
				_direction = value;

				if (wasHorizontal != IsHorizontal)
				{
					InvalidateMeasure();
				}
			}
		}

		/// <summary>Gets or sets how far the chevron reaches towards its point, in pixels.</summary>
		[Category("Appearance")]
		[DefaultValue(DefaultLength)]
		public int Length
		{
			get => _length;

			set
			{
				if (value == _length)
				{
					return;
				}

				_length = value;
				InvalidateMeasure();
			}
		}

		/// <summary>Gets or sets how wide the chevron's arms open, across the way it points, in pixels.</summary>
		[Category("Appearance")]
		[DefaultValue(DefaultSpread)]
		public int Spread
		{
			get => _spread;

			set
			{
				if (value == _spread)
				{
					return;
				}

				_spread = value;
				InvalidateMeasure();
			}
		}

		/// <summary>Gets or sets the stroke thickness, in pixels. Default is 2.</summary>
		[Category("Appearance")]
		[DefaultValue(DefaultThickness)]
		public int Thickness { get; set; } = DefaultThickness;

		/// <summary>
		/// Gets or sets the stroke colour. Its own property because no button style carries a foreground -
		/// <see cref="WidgetStyle"/> holds brushes only, and text colour lives on <see cref="Label"/>.
		/// </summary>
		[Category("Appearance")]
		public Color Color { get; set; } = Color.White;

		/// <summary>Whether the chevron points along the horizontal axis.</summary>
		private bool IsHorizontal =>
			_direction == ChevronDirection.Left || _direction == ChevronDirection.Right;

		/// <inheritdoc />
		public override void InternalRender(RenderContext context)
		{
			var bounds = ActualBounds;

			if (bounds.Width <= 0 || bounds.Height <= 0)
			{
				return;
			}

			var size = InternalMeasure(Mathematics.PointZero);
			var width = Math.Min(size.X, bounds.Width);
			var height = Math.Min(size.Y, bounds.Height);

			// Centred in whatever the layout gave us, so alignment does not have to be exact.
			var left = bounds.X + (bounds.Width - width) / 2;
			var top = bounds.Y + (bounds.Height - height) / 2;
			var white = Stylesheet.Current.WhiteRegion;
			var color = Color * context.Opacity;
			var thickness = Math.Max(1, Thickness);

			if (IsHorizontal)
			{
				var reach = Math.Max(0, width - thickness);

				for (var row = 0; row < height; row++)
				{
					var offset = StrokeOffset(row, height, reach);
					var x = _direction == ChevronDirection.Left ? offset : reach - offset;

					white.Draw(context, new Rectangle(left + x, top + row, thickness, 1), color);
				}

				return;
			}

			var drop = Math.Max(0, height - thickness);

			for (var column = 0; column < width; column++)
			{
				var offset = StrokeOffset(column, width, drop);
				var y = _direction == ChevronDirection.Up ? offset : drop - offset;

				white.Draw(context, new Rectangle(left + column, top + y, 1, thickness), color);
			}
		}

		/// <summary>
		/// How far along the pointing axis the stroke sits for one step across the spread: nothing at the
		/// tip, the full reach at either arm's end.
		/// </summary>
		/// <param name="step">Position across the spread.</param>
		/// <param name="steps">Size of the spread.</param>
		/// <param name="reach">Distance between the tip and the arms' ends.</param>
		/// <returns>The offset in pixels.</returns>
		private static int StrokeOffset(int step, int steps, int reach)
		{
			var middle = (steps - 1) / 2;

			if (middle <= 0)
			{
				return 0;
			}

			return Math.Abs(step - middle) * reach / middle;
		}

		/// <inheritdoc />
		protected override Point InternalMeasure(Point availableSize) =>
			IsHorizontal ? new Point(_length, _spread) : new Point(_spread, _length);
	}
}
