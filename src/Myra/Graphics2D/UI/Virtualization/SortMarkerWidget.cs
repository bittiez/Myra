#nullable enable

using System;
using Microsoft.Xna.Framework;
using Myra.Graphics2D.UI.Styles;

namespace Myra.Graphics2D.UI.Virtualization
{
	/// <summary>
	/// The sort direction indicator: a filled triangle drawn as a stack of one-pixel rows.
	/// <para>
	/// Drawn rather than typed, because a glyph only shows in fonts that carry it. The arrows and
	/// triangles are absent from most text faces - Roboto has neither U+2191/U+2193 nor U+25B2/U+25BC,
	/// and even Noto Sans Symbols 2 carries only the triangles - so a text marker silently disappeared
	/// for whichever font the host happened to be using.
	/// </para>
	/// </summary>
	public sealed class SortMarkerWidget : Widget
	{
		#region Private members

		/// <summary>Stands in until <see cref="SetMarkerSize"/> scales the triangle to the header font.</summary>
		private const int FallbackWidthPx = 7;
		private const int FallbackHeightPx = 4;

		private int _markerWidth = FallbackWidthPx;
		private int _markerHeight = FallbackHeightPx;

		#endregion

		#region Public accessors

		/// <summary>
		/// Which way the triangle points: down for descending, up for ascending. Costs no layout - both
		/// directions are the same size.
		/// </summary>
		public bool Descending { get; set; }

		/// <summary>Colour of the triangle.</summary>
		public Color MarkerColor { get; set; } = Color.White;

		/// <summary>
		/// Sizes the triangle. Taken from the header font rather than fixed, so the marker keeps its
		/// proportion to the caption beside it at any font size.
		/// </summary>
		/// <param name="width">Base width, in pixels.</param>
		/// <param name="height">Height, in pixels.</param>
		public void SetMarkerSize(int width, int height)
		{
			if (width == _markerWidth && height == _markerHeight)
			{
				return;
			}

			_markerWidth = width;
			_markerHeight = height;
			InvalidateMeasure();
		}

		#endregion

		#region Public methods

		/// <inheritdoc />
		public override void InternalRender(RenderContext context)
		{
			var bounds = ActualBounds;
			if (bounds.Width <= 0 || bounds.Height <= 0)
			{
				return;
			}

			// Centred in whatever the layout gave us, so vertical alignment does not have to be exact.
			var width = Math.Min(_markerWidth, bounds.Width);
			var height = Math.Min(_markerHeight, bounds.Height);
			var left = bounds.X + (bounds.Width - width) / 2;
			var top = bounds.Y + (bounds.Height - height) / 2;
			var white = Stylesheet.Current.WhiteRegion;
			var color = MarkerColor * context.Opacity;

			for (var row = 0; row < height; row++)
			{
				// Rows narrow towards the point: full width at the base, never below one pixel.
				var fromBase = Descending ? row : height - 1 - row;
				var rowWidth = Math.Max(1, width - fromBase * width / height);
				var inset = (width - rowWidth) / 2;

				white.Draw(context, new Rectangle(left + inset, top + row, rowWidth, 1), color);
			}
		}

		#endregion

		#region Protected methods

		/// <inheritdoc />
		protected override Point InternalMeasure(Point availableSize) =>
			new Point(_markerWidth, _markerHeight);

		#endregion
	}
}
