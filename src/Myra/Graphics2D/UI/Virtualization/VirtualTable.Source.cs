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

			// Every recorded index refers to the old ordering, so the rule cannot survive a reorder.
			ResetSelection();

			InvalidateMeasure();
		}

		private void OnSortCollectionChanged(object? sender, NotifyCollectionChangedEventArgs args)
		{
			BumpQueryVersion();
			SortChanged?.Invoke(this, EventArgs.Empty);
		}

		private void OnColumnsChanged(object? sender, NotifyCollectionChangedEventArgs args)
		{
			_cellsDirty = true;
			_sampleDirty = true;
			InvalidateMeasure();
		}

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

		private bool OverlapsVisibleWindow(int start) =>
			_lastWindowLimit > 0 && start >= _lastWindowOffset && start < _lastWindowOffset + _lastWindowLimit;

		#endregion
	}
}
