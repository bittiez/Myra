#nullable enable

using System;
using Microsoft.Xna.Framework;
using Myra.Graphics2D.UI.Styles;

namespace Myra.Graphics2D.UI.Virtualization
{
	// Column arrays, the sizing sampler, the row pool and the bind loop.
	partial class VirtualTable<T>
	{
		#region Columns and sizing

		/// <summary>Resizes the per-column arrays and rebuilds cells after a column collection change.</summary>
		private void EnsureColumnArrays()
		{
			if (!_cellsDirty && _sizings.Length == EffectiveColumnCount)
			{
				RefreshSizings();

				return;
			}

			_sizings = new ColumnSizing[EffectiveColumnCount];
			_columnBounds = new ColumnBounds[EffectiveColumnCount];
			_autoWidths = new int[EffectiveColumnCount];
			_columnWidths = new int[EffectiveColumnCount];

			// The auto widths were just thrown away, so they have to be measured again. Set here rather
			// than left to whoever dirtied the cells: a caller that forgets collapses every auto column to
			// the minimum width, with nothing to say why.
			_sampleDirty = true;

			RefreshSizings();
			RebuildCells();
			RebuildHeader();

			_cellsDirty = false;
		}

		private void RefreshSizings()
		{
			for (var i = 0; i < EffectiveColumnCount; i++)
			{
				_sizings[i] = EffectiveColumn(i).Sizing;

				// A column with no minimum of its own still gets the table's, so no mode can resolve a
				// column down to something there is no way to grab again.
				_columnBounds[i] = new ColumnBounds(EffectiveColumn(i).MinWidth ?? MinColumnWidth, EffectiveColumn(i).MaxWidth);
			}
		}

		private void RebuildCells()
		{
			for (var i = 0; i < _pool.Count; i++)
			{
				_pool[i].BuildCells(CreateCells());
				_pool[i].AttachColumnWidths(_columnWidths);
			}

			_sampleRow = null;
		}

		private Widget[] CreateCells()
		{
			var cells = new Widget[EffectiveColumnCount];
			for (var i = 0; i < cells.Length; i++)
			{
				var column = EffectiveColumn(i);

				cells[i] = column.CreateCell();

				// Only a Label can be styled from here. A column building anything else owns its own
				// look, and has TextStyle in hand to honour if it wants to.
				if (cells[i] is Label label && (column.TextStyle ?? ColumnStyle.TextStyle) is { } text)
				{
					ApplyCellText(label, text);
				}

				// After the style, never before: WidgetStyle carries a Padding of its own, so applying a
				// label style would otherwise overwrite the column's.
				cells[i].Padding = ColumnStyle.Padding;
				cells[i].HorizontalAlignment = ResolveAlignment(column);
				cells[i].VerticalAlignment = ResolveVerticalAlignment(column);
			}

			return cells;
		}

		/// <summary>
		/// Applies a text style to a cell, keeping the font it already had if the style names none.
		/// </summary>
		/// <param name="label">The cell.</param>
		/// <param name="style">Style to apply.</param>
		/// <remarks>
		/// A style is a legitimate way to say "this column is red" without saying anything about the font,
		/// and a cell with no font faults during arrange.
		/// </remarks>
		private static void ApplyCellText(Label label, LabelStyle style)
		{
			var font = label.Font;

			label.ApplyLabelStyle(style);
			label.Font ??= font;
		}

		/// <summary>
		/// Where a column's cells sit across their width: the column, then the table, then the column's
		/// own default.
		/// </summary>
		/// <param name="column">Column to resolve for.</param>
		/// <returns>The alignment.</returns>
		internal HorizontalAlignment ResolveAlignment(TableColumn<T> column) =>
			column.HorizontalAlignment ?? ColumnStyle.HorizontalAlignment ?? column.DefaultHorizontalAlignment;

		/// <summary>Where a column's cells sit down their height, resolved the same way.</summary>
		/// <param name="column">Column to resolve for.</param>
		/// <returns>The alignment.</returns>
		private VerticalAlignment ResolveVerticalAlignment(TableColumn<T> column) =>
			column.VerticalAlignment ?? ColumnStyle.VerticalAlignment ?? column.DefaultVerticalAlignment;

		private void RebuildExtentMap()
		{
			// The per-item floor comes from the sizing, never from the style's seed height: the map raises
			// any height below its minimum, so a seed of 20 would silently turn every 10px row into 20.
			_virtualizer.ExtentMap = _rowSizing.Type switch
			{
				RowSizingType.PerItem => new PrefixSumExtentMap(HeightOfRow, Math.Max(1, _rowSizing.Value)),
				// A floor of one pixel, since what bounds the pool here is the shortest row measured rather
				// than anything declared up front.
				RowSizingType.Measured => new MeasuredExtentMap(UniformHeight(), 1),
				_ => new UniformExtentMap(UniformHeight())
			};
		}

		/// <summary>
		/// The one height every row gets, or - under <see cref="RowSizingType.Measured"/> - the height an
		/// unmeasured row is credited with until it has been laid out.
		/// </summary>
		/// <returns>The height in pixels.</returns>
		private int UniformHeight() =>
			_rowSizing.Value > 0 && _rowSizing.Type != RowSizingType.Auto
				? _rowSizing.Value
				: Math.Max(1, RowStyle.DefaultHeight);

		/// <summary>
		/// Height of one row under <see cref="RowSizingType.PerItem"/>.
		/// </summary>
		/// <param name="index">Row index.</param>
		/// <returns>The height.</returns>
		/// <exception cref="InvalidOperationException">No provider is set, or the row is not resident -
		/// a height cannot be derived from an item the source has not supplied.</exception>
		private int HeightOfRow(int index)
		{
			var provider = RowHeightProvider;
			if (provider == null)
			{
				throw new InvalidOperationException(
					"RowSizing.PerItem requires RowHeightProvider to be set.");
			}

			if (_source == null || !_source.TryGetRow(index, out var item))
			{
				throw new InvalidOperationException(
					$"RowSizing.PerItem cannot size row {index}, which is not resident. " +
					"Per-item heights need every row loaded; use a uniform height with an on-demand source.");
			}

			return provider(item);
		}

		/// <summary>
		/// Measures a page of real rows to settle the automatic row height and column widths, once, and
		/// freezes the result. Re-runs on a style, column or query change - never on page arrival, which
		/// would make a streaming table's columns jitter on every append.
		/// </summary>
		private void SampleIfNeeded()
		{
			if (!_sampleDirty)
			{
				return;
			}

			_sampleDirty = false;

			// The triggers for a re-sample are the triggers for forgetting learned heights: a new style,
			// scale, column set, source or query all make a measured height wrong rather than merely old.
			// A query among them, so the rows themselves may be a different set.
			(_virtualizer.ExtentMap as MeasuredExtentMap)?.ClearMeasurements(MeasurementReset.DifferentRows);

			var sampleHeight = _rowSizing.Type == RowSizingType.Auto;
			var sampleWidths = NeedsAutoWidths();

			if (!sampleHeight && !sampleWidths)
			{
				return;
			}

			var source = _source;
			if (source == null || EffectiveColumnCount == 0)
			{
				return;
			}

			var samples = Math.Min(SampleCount(), source.LoadedCount);
			if (samples <= 0)
			{
				_sampleDirty = true;

				return;
			}

			var row = EnsureSampleRow();

			// The sample stands in for a real row, so it has to carry what a real row carries: a height
			// measured without the border would leave every row short of it.
			ApplyRowReservation(row);

			var rowHeight = 0;
			Array.Clear(_autoWidths, 0, _autoWidths.Length);

			for (var index = 0; index < samples; index++)
			{
				if (!source.TryGetRow(index, out var item))
				{
					continue;
				}

				for (var column = 0; column < EffectiveColumnCount; column++)
				{
					EffectiveColumn(column).Bind(row.GetCell(column), item);
				}

				var size = row.Measure(new Point(int.MaxValue / 2, int.MaxValue / 2));
				if (size.Y > rowHeight)
				{
					rowHeight = size.Y;
				}

				var cellSizes = row.LastCellSizes;
				for (var column = 0; column < cellSizes.Count && column < _autoWidths.Length; column++)
				{
					if (cellSizes[column].X > _autoWidths[column])
					{
						_autoWidths[column] = cellSizes[column].X;
					}
				}
			}

			if (sampleWidths)
			{
				// A column sized to its content has to fit the header too, or an auto column ellipsizes
				// its own caption - which is the one thing an auto column is for.
				for (var column = 0; column < _autoWidths.Length; column++)
				{
					if (_sizings[column].Type != ColumnSizingType.Auto)
					{
						continue;
					}

					var header = HeaderNaturalWidth(column);
					if (header > _autoWidths[column])
					{
						_autoWidths[column] = header;
					}
				}
			}

			if (sampleHeight && rowHeight > 0 && _virtualizer.ExtentMap is UniformExtentMap uniform)
			{
				uniform.RowHeight = rowHeight;
			}
		}

		private bool NeedsAutoWidths()
		{
			for (var i = 0; i < _sizings.Length; i++)
			{
				if (_sizings[i].Type == ColumnSizingType.Auto)
				{
					return true;
				}
			}

			return false;
		}

		private int SampleCount()
		{
			var requested = _rowSizing.Type == RowSizingType.Auto ? _rowSizing.Value : 0;

			for (var i = 0; i < _sizings.Length; i++)
			{
				if (_sizings[i].Type == ColumnSizingType.Auto && _sizings[i].Value > requested)
				{
					requested = (int)_sizings[i].Value;
				}
			}

			return requested > 0 ? requested : DefaultSampleRows;
		}

		/// <summary>
		/// One scratch row, measured unconstrained so cells report their natural width. Kept out of the
		/// pool so sampling never changes how many slots exist.
		/// </summary>
		private VirtualTableRow EnsureSampleRow()
		{
			if (_sampleRow != null)
			{
				return _sampleRow;
			}

			_sampleRow = new VirtualTableRow();
			_sampleRow.BuildCells(CreateCells());
			_sampleRow.AttachColumnWidths(null);

			return _sampleRow;
		}

		#endregion
		#region Pool and binding

		private void BindVisibleRows(Rectangle viewportBounds)
		{
			var source = _source;
			if (source == null)
			{
				return;
			}

			EnsurePoolSize(_virtualizer.RequiredPoolSize(viewportBounds.Height, Overscan));
			if (_pool.Count == 0)
			{
				return;
			}

			_virtualizer.ComputeWindow(viewportBounds.Height, Overscan, _bindableMax, out var first, out var last);

			var map = _virtualizer.ExtentMap!;
			// The columns plus what the row keeps for itself: the cells tile the row's inside, which is
			// narrower than its rectangle by exactly that much.
			var rowWidth = Math.Max(_totalColumnWidth + RowReservation.Width, viewportBounds.Width);

			// Rows whose height is learned rather than declared are measured as they are bound, which
			// moves everything below them - so binding and placing are two passes with the view pinned
			// back in between. Every other sizing mode knows its heights already and the pinning is a
			// no-op, so the passes are shared rather than branched.
			var learned = map as MeasuredExtentMap;
			var anchorIndex = learned == null ? -1 : map.IndexAt(_scrollOffset);
			var anchorFraction = anchorIndex < 0 ? 0 : _scrollOffset - map.OffsetOf(anchorIndex);

			// Read before the measuring, since measuring is what moves the end away from the view.
			var followingEnd = learned != null && IsSticking && IsAtFollowedEdge(out var toEnd) && toEnd;

			// A column that changed width changed what the text wraps into, so every height learned at the
			// old width is wrong. Read the anchor first, above, and the reader keeps their row through it.
			if (_columnWidthsChanged)
			{
				learned?.ClearMeasurements(MeasurementReset.SameRows);
			}

			// Mandatory, not an optimisation: Label.Text invalidates measure, which would otherwise walk
			// to the root and dirty the whole layout once per cell per scroll tick.
			SuppressInvalidateMeasure = true;
			try
			{
				for (var slot = 0; slot < _pool.Count; slot++)
				{
					var row = _pool[slot];
					var index = first + slot;

					if (index > last || index >= _bindableMax)
					{
						row.Visible = false;
						row.RowIndex = -1;

						continue;
					}

					row.Visible = true;
					ReleaseFocusOnRecycle(row, index);

					if (_columnWidthsChanged)
					{
						row.InvalidateArrange();
					}

					if (index < _boundRowCount && source.TryGetRow(index, out var item))
					{
						BindRow(row, index, item);

						// Only a row showing its own data: an empty placeholder measures to nothing in
						// particular, and recording that would shrink the extent until the data lands.
						learned?.SetMeasuredHeight(index, row.Measure(new Point(rowWidth, int.MaxValue)).Y);
					}
					else
					{
						BindPlaceholderRow(row, index);
					}
				}

				// The rows above the viewport may have grown or shrunk under the measurements just taken.
				// Putting the anchor row back where it was is what keeps the text the reader is looking at
				// from sliding as heights are learned.
				//
				// The scrollbar was placed earlier in this pass and so trails the correction by one: the
				// extent cannot be known before the rows that make it up have been measured, and measuring
				// them is what this pass is for.
				if (anchorIndex >= 0 && anchorIndex <= map.Count)
				{
					// Sticking wins over the anchor, as it does when a page lands: a view parked at the
					// end follows it, and measurement growing the extent moves the end as surely as
					// arriving rows do.
					_scrollOffset = followingEnd
						? Math.Max(0, map.Extent - viewportBounds.Height)
						: Math.Max(0, map.OffsetOf(anchorIndex) + anchorFraction);
				}

				for (var slot = 0; slot < _pool.Count; slot++)
				{
					var row = _pool[slot];

					if (!row.Visible)
					{
						continue;
					}

					var index = first + slot;
					var top = map.OffsetOf(index) - _scrollOffset;
					var height = map.OffsetOf(index + 1) - map.OffsetOf(index);

					row.Arrange(new Rectangle(-_horizontalOffset, top, rowWidth, height));
				}
			}
			finally
			{
				SuppressInvalidateMeasure = false;
			}

			_lastWindowOffset = first;
			_lastWindowLimit = last >= first ? last - first + 1 : 0;
		}

		/// <summary>
		/// Hides every pooled row, for a table that has stopped showing rows at all.
		/// </summary>
		/// <remarks>
		/// The bind loop runs only while the viewport is visible, so without this a table that went empty
		/// would keep the pool exactly as the last pass left it - holding the shape of the very rows the
		/// filter removed.
		/// </remarks>
		private void ParkRows()
		{
			// Not guarded on the last window: a query change zeroes that before the pass that hides the
			// viewport, so it reads as "nothing laid out" while the pool is still holding the old rows.
			// Each row is checked instead, which also makes the usual case - already parked - free.
			SuppressInvalidateMeasure = true;

			try
			{
				for (var slot = 0; slot < _pool.Count; slot++)
				{
					VirtualTableRow row = _pool[slot];

					if (!row.Visible && row.RowIndex < 0)
					{
						continue;
					}

					row.Visible = false;
					row.RowIndex = -1;
				}
			}
			finally
			{
				SuppressInvalidateMeasure = false;
			}

			_lastWindowOffset = 0;
			_lastWindowLimit = 0;
		}

		private void BindRow(VirtualTableRow row, int index, T item)
		{
			for (var column = 0; column < EffectiveColumnCount; column++)
			{
				EffectiveColumn(column).Bind(row.GetCell(column), item);
			}

			row.RowIndex = index;
			ApplyRowVisualState(row, index, item, hasItem: true);
		}

		/// <summary>
		/// Empties a row whose data has not arrived, or which sits in the unknown-count pad. The two are
		/// behaviourally the same - past what is loaded, fetch pending - so they share this path.
		/// </summary>
		private void BindPlaceholderRow(VirtualTableRow row, int index)
		{
			for (var column = 0; column < EffectiveColumnCount; column++)
			{
				EffectiveColumn(column).BindPlaceholder(row.GetCell(column));
			}

			row.RowIndex = index;
			ApplyRowVisualState(row, index, default, hasItem: false);
		}

		/// <summary>Gives a row the space it keeps outside its cells.</summary>
		/// <param name="row">Row to lay out.</param>
		/// <remarks>
		/// The same on every row, cursor or not - see <see cref="RowBorderThickness"/> - and the same
		/// numbers <see cref="RowReservation"/> takes out of the column widths.
		/// </remarks>
		private void ApplyRowReservation(VirtualTableRow row)
		{
			row.BorderThickness = RowBorderThickness;
			row.Margin = RowStyle.Margin;
		}

		/// <summary>
		/// Paints a row for its index and selection state. The hover brush goes on
		/// <c>OverBackground</c> rather than being applied here, because Myra already swaps to it while
		/// the mouse is inside - deciding hover during arrange would always be a frame stale.
		/// </summary>
		private void ApplyRowVisualState(VirtualTableRow row, int index, T? item, bool hasItem)
		{
			ApplyRowReservation(row);
			RefreshRowCheck(row, index, item, hasItem);
			RefreshRowCursor(row, index);

			if (IsSelected(index))
			{
				row.Background = RowStyle.SelectedBackground;
				row.OverBackground = RowStyle.SelectedHoverBackground ?? RowStyle.SelectedBackground;

				return;
			}

			row.Background = (index & 1) == 1 ? RowStyle.AlternateBackground ?? RowStyle.Background : RowStyle.Background;
			row.OverBackground = RowStyle.HoverBackground;
		}

		/// <summary>
		/// Drops keyboard focus held inside a slot about to show a different row. Pinning the focused row
		/// out of the pool was the alternative, and it makes the pool size variable - so an in-cell editor
		/// loses focus when it scrolls out of view.
		/// </summary>
		private void ReleaseFocusOnRecycle(VirtualTableRow row, int index)
		{
			if (row.RowIndex == index || Desktop == null)
			{
				return;
			}

			for (var focused = Desktop.FocusedKeyboardWidget; focused != null; focused = focused.Parent)
			{
				if (ReferenceEquals(focused, row))
				{
					Desktop.FocusedKeyboardWidget = null;

					return;
				}
			}
		}

		/// <summary>
		/// Grows or shrinks the pool. Mutates <c>Children</c>, so it must only ever run when the viewport
		/// resizes - a mutation per scroll tick would invalidate every ancestor's measure cache.
		/// </summary>
		/// <param name="required">Slots the viewport needs.</param>
		private void EnsurePoolSize(int required)
		{
			if (required < 0)
			{
				required = 0;
			}

			while (_pool.Count > required)
			{
				var last = _pool.Count - 1;
				_viewport.Children.Remove(_pool[last]);
				_pool.RemoveAt(last);
			}

			while (_pool.Count < required)
			{
				var row = new VirtualTableRow
				{
					HorizontalAlignment = HorizontalAlignment.Stretch,
					VerticalAlignment = VerticalAlignment.Stretch
				};

				row.BuildCells(CreateCells());
				row.AttachColumnWidths(_columnWidths);

				_pool.Add(row);
				_viewport.Children.Add(row);
			}
		}

		#endregion
	}
}
