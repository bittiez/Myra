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

			return new TableQuery<T>(_lastWindowOffset, limit, _appliedFilter, Sort, QueryVersion);
		}

		/// <summary>
		/// Drops the composed filter and restarts the query, for a change to either half of it.
		/// </summary>
		private void InvalidateFilter()
		{
			_effectiveValid = false;

			if (FilterApply == FilterApplyMode.OnCommit)
			{
				// Held back rather than handed over: the source goes on answering the filter it was last
				// given until something commits this one.
				HasPendingFilter = true;

				return;
			}

			Apply();
		}

		/// <summary>
		/// Runs when the source has been given a different filter, as opposed to one merely being edited.
		/// </summary>
		private void OnFilterApplied()
		{
			// An inverted selection is "everything except these", and what "everything" means has just
			// changed under it - so it would silently come to stand for a different set of rows. Cleared
			// whatever the setting says, there being no honest alternative until an inverted selection
			// carries the filter it was made under.
			if (RowSelection.ClearOnFilter || IsSelectionInverted)
			{
				ClearSelection();
			}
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

			// Every recorded index refers to the old ordering, so the range anchor and the keyboard cursor
			// cannot survive a reorder. The selection itself is keyed, and a key means the same row
			// whatever order the rows arrive in, so it is left alone - see OnFilterApplied for the one
			// case that is not true of.
			ResetSelectionAnchors();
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
		/// <see cref="TableRowSelection{T}.ShowColumn"/>, which changes the laid-out set without touching it.
		/// </summary>
		private void OnColumnSetChanged()
		{
			ResubscribeColumns();

			// A search that names no columns covers whichever ones are there, so the clause it composed
			// has just gone stale.
			if (FreeText.Value.Length > 0 && FreeText.Columns == null)
			{
				InvalidateFilter();
			}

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
		/// Takes delivery of a pending view, if one is waiting.
		/// </summary>
		/// <remarks>
		/// Called from both ends of the frame. Render is the only per-frame hook with no dirty check, so an
		/// arrange-only drain would never run against an idle viewport; but a source that rebuilds inline
		/// serves its new view to whoever reads next, and an arrange running before the next render would
		/// then lay the new rows out before anything had measured the change. Hence also at the top of
		/// arrange, ahead of everything that pass replaces.
		/// </remarks>
		/// <param name="insideArrange">
		/// True when called from the layout pass itself, which then applies whatever the drain changes -
		/// so the drain must not also schedule a pass, leaving the table flagged for a bind it has had.
		/// </param>
		private void DrainPendingPages(bool insideArrange)
		{
			if (!_pagesPending)
			{
				return;
			}

			_pagesPending = false;
			DrainMailbox(insideArrange);
		}

		/// <summary>
		/// Records what this pass laid out, for the next drain to measure a change against.
		/// </summary>
		/// <remarks>
		/// Taken at the end of a pass because that is when the view, the extent map and the rows on screen
		/// are known to agree - which they no longer do once a source has rebuilt itself inline.
		/// </remarks>
		private void CaptureBaseline()
		{
			var source = _source;
			var map = _virtualizer.ExtentMap;
			var index = TopVisibleIndex();

			_baseline = new ViewBaseline(
				_boundRowCount,
				new RowAnchor(
					index,
					index < 0 || source == null ? null : source.GetKey(index),
					index < 0 || map == null ? 0 : _scrollOffset - map.OffsetOf(index)));
		}

		/// <summary>Applies everything the source has queued.</summary>
		private void DrainMailbox(bool insideArrange)
		{
			var source = _source;
			if (source == null)
			{
				return;
			}

			var anchoring = _suppressAnchorForVersion != QueryVersion;

			// Both from the last bind rather than read here, and for the same reason: a source that
			// rebuilds inline can have swapped its view in already, in which case its count is the one
			// after the change and the key at the anchor index belongs to whichever row took that place.
			var rowCountBefore = _baseline.RowCount;
			var anchor = _baseline.Anchor;

			// Kept even when anchoring is suppressed: the anchor is also how an insertion above the
			// viewport is told from an append, which a count alone cannot distinguish.
			if (!anchoring)
			{
				anchor = RowAnchor.None;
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
			if (rowCountAfter > rowCountBefore && !InsertedAbove(source, anchor.Key, anchor.Index))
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
				RestoreAnchor(anchor.Index, anchor.Key, anchor.Fraction);
			}

			// Never InvalidateMeasure here: that walks to the root every time a page lands, which is
			// exactly the cascade the bind loop suppresses.
			if (!insideArrange)
			{
				InvalidateArrange();
			}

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

		/// <summary>The row the view is pinned to while rows move around it.</summary>
		/// <param name="Index">Where the row sat in the view, or -1 for no anchor.</param>
		/// <param name="Key">Identity of the row, so it can be found again after a reorder.</param>
		/// <param name="Fraction">Pixels the view was scrolled past the top of that row.</param>
		private readonly record struct RowAnchor(int Index, object? Key, int Fraction)
		{
			/// <summary>No row to hold on to.</summary>
			public static readonly RowAnchor None = new RowAnchor(-1, null, 0);
		}

		/// <summary>What one layout pass laid out, as the next drain's before-picture.</summary>
		/// <param name="RowCount">Rows the pass bound against.</param>
		/// <param name="Anchor">The row at the top of the viewport.</param>
		private readonly record struct ViewBaseline(int RowCount, RowAnchor Anchor)
		{
			/// <summary>Before any pass has laid anything out.</summary>
			public static readonly ViewBaseline Empty = new ViewBaseline(0, RowAnchor.None);
		}
	}
}
