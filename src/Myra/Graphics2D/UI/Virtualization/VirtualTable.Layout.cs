#nullable enable

using System;
using Microsoft.Xna.Framework;

namespace Myra.Graphics2D.UI.Virtualization
{
	// Chrome layout, the extent update, scroll clamping and the whole-table state overlay.
	partial class VirtualTable<T>
	{
		#region Layout

		/// <summary>Recomputes how many indices exist and resizes the extent map to match.</summary>
		/// <param name="availableHeight">Height the table has, used to size the unknown-count pad.</param>
		private void UpdateRowCounts(int availableHeight)
		{
			var map = _virtualizer.ExtentMap!;
			var source = _source;

			if (source == null)
			{
				_boundRowCount = 0;
				_bindableMax = 0;
				map.SetRowCount(0);

				return;
			}

			_boundRowCount = source.TotalCount ?? source.LoadedCount;

			// Headroom past the loaded edge, so scrolling into it is what triggers the next fetch. Without
			// it the scrollbar bottoms out at the last loaded row and nothing ever asks for more.
			var padRows = source.TotalCount == null && !source.IsExhausted
				? (availableHeight + map.MinRowHeight - 1) / map.MinRowHeight
				: 0;

			_bindableMax = _boundRowCount + padRows;
			map.SetRowCount(_bindableMax);
		}

		/// <summary>
		/// Reserves the scrollbar gutters and resolves the column widths against what is left.
		/// </summary>
		/// <param name="bounds">The table's content rectangle.</param>
		/// <returns>The rectangle the rows live in.</returns>
		private Rectangle LayoutChrome(Rectangle bounds)
		{
			var extent = _virtualizer.ExtentMap!.Extent;

			var verticalGutter = extent > bounds.Height ? _scrollBars.VerticalWidth : 0;
			var viewportWidth = Math.Max(0, bounds.Width - verticalGutter);

			_totalColumnWidth = ColumnWidths.Resolve(_sizings, _autoWidths, viewportWidth, _columnWidths);

			var horizontalGutter = _totalColumnWidth > viewportWidth ? _scrollBars.HorizontalHeight : 0;
			var viewportHeight = Math.Max(0, bounds.Height - horizontalGutter);

			return new Rectangle(bounds.X, bounds.Y, viewportWidth, viewportHeight);
		}

		private void ClampHorizontalScroll(int viewportWidth)
		{
			var maximum = _totalColumnWidth - viewportWidth;
			if (maximum < 0)
			{
				maximum = 0;
			}

			if (_horizontalOffset > maximum)
			{
				_horizontalOffset = maximum;
			}
		}

		private void ClampScroll(int viewportHeight)
		{
			var quantized = _virtualizer.QuantizeOffset(_scrollOffset, ScrollUnit);
			var clamped = _virtualizer.ClampOffset(quantized, viewportHeight);

			if (clamped == _scrollOffset)
			{
				_virtualizer.ScrollOffset = clamped;

				return;
			}

			_scrollOffset = clamped;
			_virtualizer.ScrollOffset = clamped;
			ScrollPositionChanged?.Invoke(this, EventArgs.Empty);
		}

		private void UpdateScrollBars(Rectangle bounds, Rectangle viewportBounds)
		{
			_scrollBars.Vertical.Extent = _virtualizer.ExtentMap!.Extent;
			_scrollBars.Vertical.Viewport = viewportBounds.Height;
			_scrollBars.Vertical.Position = _scrollOffset;

			_scrollBars.Horizontal.Extent = _totalColumnWidth;
			_scrollBars.Horizontal.Viewport = viewportBounds.Width;
			_scrollBars.Horizontal.Position = _horizontalOffset;

			_scrollBars.Layout(bounds);
		}

		#endregion
		#region State overlay

		private TableState CurrentState()
		{
			if (LastError != null)
			{
				return TableState.Error;
			}

			if (_source == null)
			{
				return TableState.Empty;
			}

			// Gated on the loaded row count, never on the bindable maximum: the unknown-count pad inflates
			// that above zero exactly when the table is empty and fetching, which would hide Loading.
			if (_boundRowCount > 0)
			{
				return TableState.Rows;
			}

			return _source.IsExhausted ? TableState.Empty : TableState.Loading;
		}

		private void UpdateStateOverlay(Rectangle bounds)
		{
			var state = CurrentState();

			if (state != _overlayState)
			{
				ReplaceOverlay(state);
				_overlayState = state;
			}

			_viewport.Visible = state == TableState.Rows;

			if (_stateOverlay == null)
			{
				return;
			}

			_stateOverlay.Visible = state != TableState.Rows;
			_stateOverlay.Arrange(bounds);
		}

		/// <summary>
		/// Swaps the overlay widget. Mutates <c>Children</c>, which is why it runs on state entry only and
		/// never per frame.
		/// </summary>
		private void ReplaceOverlay(TableState state)
		{
			if (_stateOverlay != null)
			{
				Children.Remove(_stateOverlay);
				_stateOverlay = null;
			}

			var template = state switch
			{
				TableState.Error => ErrorTemplate,
				TableState.Loading => LoadingTemplate,
				TableState.Empty => EmptyTemplate,
				_ => null
			};

			if (template == null)
			{
				return;
			}

			_stateOverlay = template();
			if (_stateOverlay == null)
			{
				return;
			}

			// Centred by default, since the overlay is arranged into the whole table. A template wanting
			// something else wraps itself in a panel and sets the alignment there.
			_stateOverlay.HorizontalAlignment = HorizontalAlignment.Center;
			_stateOverlay.VerticalAlignment = VerticalAlignment.Center;

			Children.Add(_stateOverlay);
		}

		#endregion
	}
}
