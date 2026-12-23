#nullable enable

using System;
using Microsoft.Xna.Framework;

namespace Myra.Graphics2D.UI.Virtualization
{
	// Rules between cells, drawn over the table's own content.
	partial class VirtualTable<T>
	{
		#region Public accessors

		/// <summary>
		/// Lines drawn between rows, between columns and under the header. Empty by default.
		/// </summary>
		public TableGridLines GridLines { get; } = new TableGridLines();

		#endregion

		#region Private methods

		/// <summary>
		/// Draws the grid lines, after the content and before the reorder feedback.
		/// </summary>
		/// <param name="context">Render context.</param>
		private void RenderGridLines(RenderContext context)
		{
			if (GridLines.IsEmpty)
			{
				return;
			}

			var bounds = ActualBounds;
			var tint = Color.White * context.Opacity;

			RenderColumnLines(context, bounds, tint);
			RenderRowLines(context, bounds, tint);

			// No separate check that the header is shown: LayoutHeader zeroes the height when it is not.
			if (GridLines.HeaderBrush != null && _headerHeight > 0)
			{
				var width = Math.Max(1, GridLines.HeaderWidthPx);

				GridLines.HeaderBrush.Draw(
					context,
					new Rectangle(bounds.X, bounds.Y + _headerHeight - width, _viewportBounds.Width, width),
					tint);
			}
		}

		/// <summary>Draws a vertical line at every column boundary but the table's own edge.</summary>
		private void RenderColumnLines(RenderContext context, Rectangle bounds, Color tint)
		{
			if (GridLines.ColumnBrush == null)
			{
				return;
			}

			var width = Math.Max(1, GridLines.ColumnWidthPx);
			var left = 0;

			for (var i = 0; i < EffectiveColumnCount - 1 && i < _columnWidths.Length; i++)
			{
				left += _columnWidths[i];

				var x = bounds.X + left - _horizontalOffset;
				if (x < bounds.X || x >= bounds.X + _viewportBounds.Width)
				{
					continue;
				}

				GridLines.ColumnBrush.Draw(context, new Rectangle(x - width / 2, bounds.Y, width, bounds.Height), tint);
			}
		}

		/// <summary>
		/// Draws a horizontal line under each row on screen.
		/// </summary>
		/// <remarks>
		/// Taken from the pool's arranged rows rather than from the extent map, so a partial row at either
		/// edge is bounded by the same geometry it was drawn with. Lines outside the viewport are dropped
		/// rather than clipped - the header sits above it and the scrollbars below.
		/// </remarks>
		private void RenderRowLines(RenderContext context, Rectangle bounds, Color tint)
		{
			if (GridLines.RowBrush == null)
			{
				return;
			}

			var width = Math.Max(1, GridLines.RowWidthPx);
			var top = _viewportBounds.Y - bounds.Y;
			var limit = top + _viewportBounds.Height;

			for (var slot = 0; slot < _pool.Count; slot++)
			{
				var row = _pool[slot];
				if (!row.Visible || row.RowIndex < 0)
				{
					continue;
				}

				var y = row.ContainerBounds.Y - bounds.Y + row.ContainerBounds.Height - width;
				if (y < top || y + width > limit)
				{
					continue;
				}

				GridLines.RowBrush.Draw(
					context,
					new Rectangle(bounds.X, bounds.Y + y, _viewportBounds.Width, width),
					tint);
			}
		}

		#endregion
	}
}
