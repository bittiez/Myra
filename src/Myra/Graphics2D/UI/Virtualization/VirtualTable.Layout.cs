#nullable enable

using System;
using Microsoft.Xna.Framework;

namespace Myra.Graphics2D.UI.Virtualization
{
	// Chrome layout, the extent update, scroll clamping and the whole-table state overlay.
	partial class VirtualTable<T>
	{
		#region Geometry

		/// <summary>
		/// Border every row reserves, drawing it or not.
		/// </summary>
		/// <remarks>
		/// The cursor outline takes the place of a plain border rather than adding to it: a row wears one
		/// or the other, and the space has to be the same either way or the cursor would reflow the table
		/// as it moves.
		/// </remarks>
		private Thickness RowBorderThickness =>
			(RowStyle.FocusOutline ?? RowStyle.Border)?.Thickness ?? default(Thickness);

		/// <summary>
		/// Space a row keeps to itself, outside its cells: its margin and the border it reserves.
		/// </summary>
		/// <remarks>
		/// The columns have the rest. Both this and <see cref="ColumnOrigin"/> have to come from the same
		/// number as the rows themselves use, or the cells land somewhere the table does not expect them.
		/// </remarks>
		private Thickness RowReservation
		{
			get
			{
				var border = RowBorderThickness;
				var margin = RowStyle.Margin;

				return new Thickness(
					border.Left + margin.Left,
					border.Top + margin.Top,
					border.Right + margin.Right,
					border.Bottom + margin.Bottom);
			}
		}

		/// <summary>Where the first column starts, before scrolling.</summary>
		private int ColumnOrigin => RowReservation.Left;

		/// <summary>
		/// The column x-axis, for locating a column or resolving a position to one.
		/// </summary>
		/// <remarks>
		/// A view over the width array rather than a copy, so taking one costs nothing - but it captures
		/// the scroll offset and the origin, so take one where it is used rather than keeping it.
		/// </remarks>
		private ColumnAxis Axis =>
			new ColumnAxis(_columnWidths, EffectiveColumnCount, ColumnOrigin, _horizontalOffset);

		#endregion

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

			// No gutter for a bar that will not be drawn: something shown in place of the rows suppresses
			// both bars, and a gutter reserved for one of them would leave a strip of nothing beside a
			// header that does not know to stop short of it.
			var showingRows = CurrentState() == TableState.Rows;

			var verticalGutter = showingRows && extent > bounds.Height ? _scrollBars.VerticalWidth : 0;
			var viewportWidth = Math.Max(0, bounds.Width - verticalGutter);

			// What a row leaves them, not what the table has: a row lays its cells out inside its own
			// border and margin, so columns measured against the full width would not fit in the row that
			// has to hold them.
			var columnWidth = Math.Max(0, viewportWidth - RowReservation.Width);

			_columnWidthsChanged = ResolveColumnWidths(columnWidth);

			// Before the header is placed, not after: the header is arranged at this offset, so clamping
			// it later left the header a pass behind the rows - they stopped at the last column while it
			// carried on sliding.
			ClampHorizontalScroll(columnWidth);

			var headerHeight = LayoutHeader(bounds, viewportWidth, columnWidth);

			var horizontalGutter =
				showingRows && _totalColumnWidth > columnWidth ? _scrollBars.HorizontalHeight : 0;
			var viewportHeight = Math.Max(0, bounds.Height - horizontalGutter - headerHeight);

			return new Rectangle(bounds.X, bounds.Y + headerHeight, viewportWidth, viewportHeight);
		}

		/// <summary>Resolves the column widths and reports whether any moved.</summary>
		/// <param name="viewportWidth">Width the columns share.</param>
		/// <returns>True when at least one width differs from the last pass.</returns>
		/// <remarks>
		/// Rows slice the shared width array during their own arrange, and <see cref="Widget.Arrange"/>
		/// early-outs when a widget's rectangle has not moved. A column changing width while the row it
		/// sits in keeps the same bounds would therefore never re-slice - which is exactly what a resize
		/// does. Callers use this to force those rows to arrange anyway.
		/// </remarks>
		private bool ResolveColumnWidths(int viewportWidth)
		{
			var resized = _previousColumnWidths.Length != _columnWidths.Length;
			if (resized)
			{
				_previousColumnWidths = new int[_columnWidths.Length];
			}

			_totalColumnWidth = ColumnWidths.Resolve(_sizings, _autoWidths, viewportWidth, _columnWidths, _columnBounds);

			for (var i = 0; i < _columnWidths.Length; i++)
			{
				if (_columnWidths[i] == _previousColumnWidths[i])
				{
					continue;
				}

				_previousColumnWidths[i] = _columnWidths[i];
				resized = true;
			}

			return resized;
		}

		/// <summary>Pulls the sideways offset back to what the columns actually allow.</summary>
		/// <param name="columnWidth">Width the columns are laid out in.</param>
		private void ClampHorizontalScroll(int columnWidth)
		{
			var maximum = _totalColumnWidth - columnWidth;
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

			// Re-evaluated every pass, not only when the offset moves: engagement also has to react to
			// StickEdges being assigned, and to the extent changing underneath a stationary view.
			UpdateSticking();

			if (clamped == _scrollOffset)
			{
				_virtualizer.ScrollOffset = clamped;

				return;
			}

			_scrollOffset = clamped;
			_virtualizer.ScrollOffset = clamped;
			ScrollPositionChanged?.Invoke(this, EventArgs.Empty);
		}

		/// <summary>
		/// Places the bars. The vertical one spans the rows only, not the header above them - a track
		/// taller than the viewport it scrolls maps the thumb to the wrong place and makes a drag that
		/// strays over the header snap back.
		/// </summary>
		/// <param name="bounds">The table's content rectangle.</param>
		/// <param name="viewportBounds">The rows' rectangle, already below the header.</param>
		private void UpdateScrollBars(Rectangle bounds, Rectangle viewportBounds, bool showingRows)
		{
			// Nothing to scroll while something is drawn in place of the rows: a live bar over a hidden
			// viewport moves an offset the user cannot see the effect of.
			if (!showingRows)
			{
				_scrollBars.Vertical.Extent = 0;
				_scrollBars.Vertical.Viewport = viewportBounds.Height;
				_scrollBars.Horizontal.Extent = 0;
				_scrollBars.Horizontal.Viewport = viewportBounds.Width;

				_scrollBars.Layout(new Rectangle(
					bounds.X,
					viewportBounds.Y,
					bounds.Width,
					bounds.Bottom - viewportBounds.Y));

				return;
			}

			_scrollBars.Vertical.Extent = _virtualizer.ExtentMap!.Extent;
			_scrollBars.Vertical.Viewport = viewportBounds.Height;
			_scrollBars.Vertical.Position = _scrollOffset;

			_scrollBars.Horizontal.Extent = _totalColumnWidth;
			_scrollBars.Horizontal.Viewport = viewportBounds.Width;
			_scrollBars.Horizontal.Position = _horizontalOffset;

			_scrollBars.Layout(new Rectangle(
				bounds.X,
				viewportBounds.Y,
				bounds.Width,
				bounds.Bottom - viewportBounds.Y));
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
				var previous = _overlayState;

				ReplaceOverlay(state);
				_overlayState = state;
				RaiseStateChanged(previous, state);
			}

			_viewport.Visible = state == TableState.Rows;

			if (_stateOverlay == null)
			{
				return;
			}

			_stateOverlay.Visible = state != TableState.Rows;
			_stateOverlay.Background = OverlayBackground;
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

			var content = state switch
			{
				TableState.Error => ErrorContent,
				TableState.Loading => LoadingContent,
				TableState.Empty => EmptyContent,
				_ => default
			};

			if (content.IsEmpty)
			{
				return;
			}

			var widget = content.Build();
			if (widget == null)
			{
				return;
			}

			// Hosted in a panel of its own rather than added directly: the host fills the table so a
			// background can cover it, while the content stays centred inside. A template wanting
			// something other than centred wraps itself and sets its own alignment.
			widget.HorizontalAlignment = HorizontalAlignment.Center;
			widget.VerticalAlignment = VerticalAlignment.Center;

			_stateOverlay = new Panel();
			_stateOverlay.Widgets.Add(widget);

			Children.Add(_stateOverlay);
		}

		/// <summary>
		/// Shows or hides the busy overlay, which sits over the rows rather than replacing them. Built on
		/// first use and then only toggled, so a busy spell costs no <c>Children</c> mutation.
		/// </summary>
		/// <param name="bounds">The table's content rectangle.</param>
		private void UpdateBusyOverlay(Rectangle bounds)
		{
			if (!IsBusy)
			{
				_busySince = null;

				if (_busyOverlay != null)
				{
					_busyOverlay.Visible = false;
				}

				return;
			}

			_busySince ??= DateTime.UtcNow;

			if (DateTime.UtcNow - _busySince.Value < BusyDelay)
			{
				// Still inside the grace period, so keep arranging until it elapses - a rebuild that
				// settles first shows nothing at all.
				InvalidateArrange();

				return;
			}

			if (_busyOverlay == null)
			{
				var widget = BusyContent.Build();
				if (widget == null)
				{
					return;
				}

				widget.HorizontalAlignment = HorizontalAlignment.Center;
				widget.VerticalAlignment = VerticalAlignment.Center;

				_busyOverlay = new Panel();
				_busyOverlay.Widgets.Add(widget);

				Children.Add(_busyOverlay);
			}

			_busyOverlay.Visible = true;
			_busyOverlay.Background = BusyBackground;
			_busyOverlay.Arrange(bounds);
		}

		#endregion
	}
}
