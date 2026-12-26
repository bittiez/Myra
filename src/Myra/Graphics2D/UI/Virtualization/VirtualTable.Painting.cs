#nullable enable

using System;
using Microsoft.Xna.Framework;

namespace Myra.Graphics2D.UI.Virtualization
{
	// The style objects, and the lines the table paints over its own content.
	partial class VirtualTable<T>
	{
		#region Public accessors

		/// <summary>How every row is painted.</summary>
		public TableRowStyle RowStyle { get; } = new TableRowStyle();

		/// <summary>How every column's data cells are painted.</summary>
		public TableColumnStyle ColumnStyle { get; } = new TableColumnStyle();

		/// <summary>How the header row is painted.</summary>
		public TableHeaderStyle HeaderStyle { get; } = new TableHeaderStyle();

		#endregion

		#region Private methods

		/// <summary>
		/// Repaints the rows and re-measures them: a row's border and margin count towards its height, and
		/// towards the width the table asks a content-sized host for.
		/// </summary>
		private void OnRowStyleChanged()
		{
			_sampleDirty = true;
			InvalidateMeasure();
			InvalidateArrange();
		}

		/// <summary>
		/// Rebuilds the cells, which is where column padding and text style reach them.
		/// </summary>
		/// <remarks>
		/// Arrange as well as measure: padding that leaves the table's own size unchanged would otherwise
		/// never be arranged, since <see cref="Widget.Arrange"/> early-outs on an unmoved rectangle.
		/// </remarks>
		private void OnCellStyleChanged()
		{
			_cellsDirty = true;
			_sampleDirty = true;
			InvalidateMeasure();
			InvalidateArrange();
		}

		/// <summary>Rebuilds the header, and re-measures the sort marker against its new font.</summary>
		private void OnHeaderStyleChanged()
		{
			_cellsDirty = true;
			_headerHeight = 0;
			_markerReserve = -1;
			InvalidateMeasure();
			InvalidateArrange();
		}

		/// <summary>
		/// Draws the column backgrounds and the dividers, after the content and before the reorder
		/// feedback.
		/// </summary>
		/// <param name="context">Render context.</param>
		private void RenderGridLines(RenderContext context)
		{
			var bounds = ActualBounds;
			var tint = Color.White * context.Opacity;

			RenderColumnBackground(context, bounds, tint);
			RenderColumnLines(context, bounds, tint);
			RenderRowSeparators(context, bounds, tint);

			// No separate check that the header is shown: LayoutHeader zeroes the height when it is not.
			if (HeaderStyle.Separator is { } separator && _headerHeight > 0)
			{
				var width = Math.Max(1, separator.Thickness);

				separator.Brush?.Draw(
					context,
					new Rectangle(bounds.X, bounds.Y + _headerHeight - width, _viewportBounds.Width, width),
					tint);
			}
		}

		/// <summary>
		/// Fills the strip every column occupies, behind the rows that cross it.
		/// </summary>
		/// <remarks>
		/// Drawn after the rows, so it tints rather than replaces them - a row's own background is
		/// opaque, and a column colour painted under it would never be seen.
		/// </remarks>
		private void RenderColumnBackground(RenderContext context, Rectangle bounds, Color tint)
		{
			if (ColumnStyle.Background is not { } brush)
			{
				return;
			}

			var axis = Axis;

			for (var i = 0; i < axis.Count; i++)
			{
				var x = bounds.X + axis.LeftOf(i);
				var width = axis.WidthOf(i);

				var clippedLeft = Math.Max(x, bounds.X);
				var clippedRight = Math.Min(x + width, bounds.X + _viewportBounds.Width);

				if (clippedRight <= clippedLeft)
				{
					continue;
				}

				brush.Draw(
					context,
					new Rectangle(clippedLeft, bounds.Y + _headerHeight, clippedRight - clippedLeft,
						bounds.Height - _headerHeight),
					tint);
			}
		}

		/// <summary>
		/// Draws a vertical divider at every column boundary but the table's own trailing edge, taking
		/// the header and the rows separately.
		/// </summary>
		private void RenderColumnLines(RenderContext context, Rectangle bounds, Color tint)
		{
			var body = ColumnStyle.Separator;
			var header = HeaderStyle.ColumnSeparator;

			if (body == null && header == null)
			{
				return;
			}

			var axis = Axis;

			// From the first inner boundary: a divider on the table's own leading or trailing edge is a
			// border, not a column divider.
			for (var i = 1; i < axis.Count; i++)
			{
				var x = bounds.X + axis.LeftOf(i);
				if (x < bounds.X || x >= bounds.X + _viewportBounds.Width)
				{
					continue;
				}

				if (header is { } headerLine && _headerHeight > 0)
				{
					DrawVertical(context, headerLine, x, bounds.Y, _headerHeight, tint);
				}

				if (body is { } bodyLine)
				{
					DrawVertical(context, bodyLine, x, bounds.Y + _headerHeight, bounds.Height - _headerHeight, tint);
				}
			}
		}

		/// <summary>Draws one vertical divider, centred on a boundary.</summary>
		private static void DrawVertical(RenderContext context, LineStyle line, int x, int top, int height, Color tint)
		{
			if (height <= 0)
			{
				return;
			}

			var width = Math.Max(1, line.Thickness);

			line.Brush?.Draw(context, new Rectangle(x - width / 2, top, width, height), tint);
		}

		/// <summary>
		/// Draws a horizontal divider under each row on screen.
		/// </summary>
		/// <remarks>
		/// Taken from the pool's arranged rows rather than from the extent map, so a partial row at either
		/// edge is bounded by the same geometry it was drawn with. Dividers outside the viewport are
		/// dropped rather than clipped - the header sits above it and the scrollbars below.
		/// </remarks>
		private void RenderRowSeparators(RenderContext context, Rectangle bounds, Color tint)
		{
			if (RowStyle.Separator is not { } line)
			{
				return;
			}

			var width = Math.Max(1, line.Thickness);
			var top = _viewportBounds.Y - bounds.Y;
			var limit = top + _viewportBounds.Height;

			for (var slot = 0; slot < _pool.Count; slot++)
			{
				var row = _pool[slot];
				if (!row.Visible || row.RowIndex < 0)
				{
					continue;
				}

				// A pool row's bounds are relative to the viewport it lives in, not to the table, so the
				// viewport's own offset has to be added before comparing against it.
				var y = top + row.ContainerBounds.Y + row.ContainerBounds.Height - width;
				if (y < top || y + width > limit)
				{
					continue;
				}

				line.Brush?.Draw(
					context,
					new Rectangle(bounds.X, bounds.Y + y, _viewportBounds.Width, width),
					tint);
			}
		}

		#endregion
	}
}
