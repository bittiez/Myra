#nullable enable

using System;
using Microsoft.Xna.Framework;
using System.Collections.Specialized;

namespace Myra.Graphics2D.UI.Virtualization
{
	// Query construction, version discipline and the mailbox drain.
	partial class VirtualTable<T>
	{
		#region Query

		private TableQuery<T> BuildQuery()
		{
			var limit = _lastWindowLimit > 0
				? _lastWindowLimit
				: _virtualizer.RequiredPoolSize(ActualBounds.Height, Overscan);

			return new TableQuery<T>(_lastWindowOffset, limit, _filter, Sort, QueryVersion);
		}

		private void BumpQueryVersion()
		{
			QueryVersion++;
			LastError = null;
			_scrollOffset = 0;
			_virtualizer.ScrollOffset = 0;
			_lastWindowOffset = 0;
			_lastWindowLimit = 0;
			_sampleDirty = true;

			// No anchoring until this version's own rows have landed: the row that was on top belongs to
			// the old ordering, and re-pinning it is what sent a descending sort straight to the bottom.
			// Held against the version rather than as a one-shot, so an unrelated drain cannot clear it.
			_suppressAnchorForVersion = QueryVersion;

			// Every recorded index refers to the old ordering, so neither the selection rule nor the
			// keyboard cursor can survive a reorder.
			ResetSelection();
			ResetCursor();

			InvalidateMeasure();
		}

		private void OnSortCollectionChanged(object? sender, NotifyCollectionChangedEventArgs args)
		{
			BumpQueryVersion();
			SortChanged?.Invoke(this, EventArgs.Empty);
		}

		private void OnColumnsChanged(object? sender, NotifyCollectionChangedEventArgs args) => OnColumnSetChanged();

		/// <summary>
		/// Re-derives everything keyed to the column set. Raised by the observable collection and by
		/// <see cref="ShowSelectionColumn"/>, which changes the laid-out set without touching it.
		/// </summary>
		private void OnColumnSetChanged()
		{
			ResubscribeColumns();

			_cellsDirty = true;
			_sampleDirty = true;
			InvalidateMeasure();
		}

		/// <summary>
		/// Re-hooks every column's change notification. Columns outlive the table that shows them, so a
		/// missed unhook would keep a removed table reachable through one.
		/// </summary>
		private void ResubscribeColumns()
		{
			for (var i = 0; i < _subscribedColumns.Count; i++)
			{
				_subscribedColumns[i].Changed -= OnColumnChanged;
				_subscribedColumns[i].AppearanceChanged -= OnCellStyleChanged;
			}

			_subscribedColumns.Clear();

			for (var i = 0; i < EffectiveColumnCount; i++)
			{
				var column = EffectiveColumn(i);

				column.Changed += OnColumnChanged;
				column.AppearanceChanged += OnCellStyleChanged;
				_subscribedColumns.Add(column);
			}
		}

		private void OnColumnChanged() => InvalidateArrange();

		#endregion
		#region Mailbox

		private void HookSource()
		{
			if (_sourceHooked || _source == null)
			{
				return;
			}

			_source.RowsAvailable += OnRowsAvailable;
			_sourceHooked = true;

			// Anything that completed while detached is still in the mailbox but raised its signal to
			// nobody, so assume a drain is due rather than waiting for the next page.
			_pagesPending = true;
		}

		private void UnhookSource()
		{
			if (!_sourceHooked || _source == null)
			{
				return;
			}

			_source.RowsAvailable -= OnRowsAvailable;
			_sourceHooked = false;
		}

		/// <summary>
		/// Signals a pending drain and nothing else. Runs on whichever thread the source completed on, so
		/// it must not touch widget state.
		/// </summary>
		private void OnRowsAvailable(object? sender, EventArgs args) => _pagesPending = true;

		/// <summary>
		/// Applies everything the source has queued. Lives in render because that is the only per-frame
		/// hook with no dirty check - an arrange-only drain would never run against an idle viewport.
		/// </summary>
		private void DrainMailbox()
		{
			var source = _source;
			if (source == null)
			{
				return;
			}

			var anchoring = _suppressAnchorForVersion != QueryVersion;

			var rowCountBefore = CurrentRowCount();

			// Captured even when anchoring is suppressed: it is also how an insertion above the viewport
			// is told from an append, which a count alone cannot distinguish.
			var anchorIndex = TopVisibleIndex();
			var anchorKey = anchorIndex < 0 ? null : source.GetKey(anchorIndex);
			var anchorFraction = anchorIndex < 0 ? 0 : _scrollOffset - _virtualizer.ExtentMap!.OffsetOf(anchorIndex);

			if (!anchoring)
			{
				anchorIndex = -1;
				anchorKey = null;
			}
			var atFollowedEdge = IsAtFollowedEdge(out var stickToEnd);
			var sticking = anchoring && IsSticking && atFollowedEdge;

			var applied = false;

			while (source.TryDequeuePage(out var page))
			{
				if (page.Version != QueryVersion)
				{
					continue;
				}

				if (page.Error != null)
				{
					ApplyFailure(page);
					continue;
				}

				applied = true;
				ResolvePendingSelections(page.Start, page.Rows.Length);
			}

			if (!applied)
			{
				return;
			}

			// This version's rows are in, so anchoring is meaningful again from here on.
			_suppressAnchorForVersion = null;

			var rowCountAfter = CurrentRowCount();
			if (rowCountAfter > rowCountBefore && !InsertedAbove(source, anchorKey, anchorIndex))
			{
				RowsAppended?.Invoke(this, new RowsChangedEventArgs(rowCountBefore, rowCountAfter - rowCountBefore));
			}

			// Sticking wins: a view parked at an edge follows it, whatever moved above.
			if (sticking)
			{
				SetScrollOffset(stickToEnd ? int.MaxValue : 0);
			}
			else
			{
				RestoreAnchor(anchorIndex, anchorKey, anchorFraction);
			}

			// Never InvalidateMeasure here: that walks to the root every time a page lands, which is
			// exactly the cascade the bind loop suppresses.
			InvalidateArrange();
			RowsLoaded?.Invoke(this, EventArgs.Empty);
		}

		private void ApplyFailure(RowPage<T> page)
		{
			FetchFailed?.Invoke(this, new TableErrorEventArgs(page.Error!));

			if (OverlapsVisibleWindow(page.Start))
			{
				LastError = page.Error;
				InvalidateArrange();
			}
		}

		/// <summary>
		/// Whether the rows that arrived went in above the viewport rather than onto the end. The row
		/// count grows either way, so the only tell is the top row having moved down.
		/// </summary>
		/// <param name="source">Source to resolve the anchor against.</param>
		/// <param name="anchorKey">The top row's identity before the drain, or null.</param>
		/// <param name="anchorIndex">Where it sat before the drain.</param>
		/// <returns>True when the top row moved down.</returns>
		private static bool InsertedAbove(ITableSource<T> source, object? anchorKey, int anchorIndex) =>
			anchorKey != null
			&& anchorIndex >= 0
			&& source.TryGetIndexOf(anchorKey, out var currentIndex)
			&& currentIndex > anchorIndex;

		/// <summary>Row at the top of the viewport, or -1 when there is nothing to anchor to.</summary>
		private int TopVisibleIndex()
		{
			var map = _virtualizer.ExtentMap;

			return map == null || map.Count == 0 ? -1 : map.IndexAt(_scrollOffset);
		}

		/// <summary>
		/// Keeps the row that was at the top of the viewport there, when rows arriving pushed it down.
		/// An append past the end moves nothing, so the pixel offset is simply left alone.
		/// </summary>
		/// <param name="previousIndex">Where the anchor row sat before the drain.</param>
		/// <param name="key">The anchor row's identity, or null when it had none.</param>
		/// <param name="fraction">How far into the anchor row the viewport started, so a partially
		/// scrolled row is put back exactly rather than snapped to its top edge.</param>
		private void RestoreAnchor(int previousIndex, object? key, int fraction)
		{
			if (key == null || previousIndex < 0 || _source == null)
			{
				return;
			}

			if (!_source.TryGetIndexOf(key, out var currentIndex) || currentIndex == previousIndex)
			{
				return;
			}

			var map = _virtualizer.ExtentMap;
			if (map == null || currentIndex > map.Count)
			{
				// Falls back to holding the pixel offset: the row moved somewhere the extent cannot
				// address yet, so there is nothing better to aim at.
				return;
			}

			SetScrollOffset(map.OffsetOf(currentIndex) + fraction);
		}

		private bool OverlapsVisibleWindow(int start) =>
			_lastWindowLimit > 0 && start >= _lastWindowOffset && start < _lastWindowOffset + _lastWindowLimit;

		#endregion
	}
}
