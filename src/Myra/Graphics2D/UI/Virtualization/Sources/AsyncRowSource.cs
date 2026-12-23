#nullable enable

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Myra.Graphics2D.UI.Virtualization
{
	/// <summary>
	/// Source that fetches rows a block at a time, for data too large or too remote to hold in memory.
	/// Implementations supply <see cref="FetchAsync"/> and <see cref="GetKeyForItem"/>; block alignment,
	/// request dedup, prefetch, cancellation, caching and eviction are handled here.
	/// <para>
	/// <b>Threading.</b> A fetch continuation enqueues its page and does nothing else. Every cache write
	/// happens on the UI thread inside <see cref="TryDequeuePage"/>, so the members the bind loop calls
	/// each frame have no concurrent writer and take no lock. The mailbox is the only shared state.
	/// Writing a cache from a continuation instead would make this a materially different class.
	/// </para>
	/// </summary>
	/// <typeparam name="T">Row type.</typeparam>
	public abstract class AsyncRowSource<T> : ITableSource<T>
	{
		private readonly ConcurrentQueue<PendingPage> _mailbox = new ConcurrentQueue<PendingPage>();
		private readonly Dictionary<int, Block> _blocks = new Dictionary<int, Block>();
		private readonly Dictionary<int, CancellationTokenSource> _inFlight =
			new Dictionary<int, CancellationTokenSource>();

		// Independent of the payload cache on purpose: evicting a key would silently drop a member of a
		// selection made thousands of rows ago. Keys are small, payloads are not.
		private readonly Dictionary<int, object> _keysByIndex = new Dictionary<int, object>();
		private readonly Dictionary<object, int> _indexByKey = new Dictionary<object, int>();

		private FilterClause<T>? _filter;
		private SortSpec<T>[] _sorts = Array.Empty<SortSpec<T>>();
		private long _version;
		private bool _hasVersion;

		private int _knownRowCount;
		private int? _totalCount;
		private bool _isExhausted;
		private bool _queryBusy;
		private long _tick;
		private int _pageSize = 50;

		private Timer? _debounceTimer;
		private volatile bool _debouncedDispatchDue;
		private int _debouncedOffset;
		private int _debouncedLimit;

		#region Public accessors

		/// <summary>Rows per fetch, and the unit of caching, dedup and eviction.</summary>
		/// <remarks>
		/// Never auto-adjusted to the requested range. Clamping it up to the viewport would make the
		/// effective page size vary with window height and shift the block grid out from under the cache.
		/// A page smaller than a viewport costs extra round trips per screen; that is a misconfiguration,
		/// not something to silently correct.
		/// </remarks>
		public int PageSize
		{
			get => _pageSize;

			set
			{
				if (value == _pageSize)
				{
					return;
				}

				_pageSize = value;

				// Block keys are derived from this, so every cached block is mis-keyed the moment it
				// changes. They would only ever miss from here on; dropping them says so.
				Flush();
			}
		}

		/// <summary>Blocks fetched either side of the requested range.</summary>
		public int PrefetchBlocks { get; set; } = 1;

		/// <summary>
		/// Blocks of row payloads kept. Never bounds the key cache.
		/// </summary>
		/// <remarks>
		/// Must exceed the blocks a viewport spans, plus prefetch, or the window evicts its own rows and
		/// the table thrashes: fetch, evict, refetch.
		/// </remarks>
		public int MaxCachedPages { get; set; } = 8;

		/// <summary>
		/// How deep the undrained mailbox may get before new fetches stop being issued. A table in a
		/// collapsed panel never drains, and without this a background prefetch against one grows without
		/// bound.
		/// </summary>
		public int MaxPendingPages { get; set; } = 32;

		/// <summary>
		/// How long a requested range must stay still before it is fetched. Zero dispatches immediately.
		/// Placeholders render throughout either way, since binding never waits on fetching.
		/// </summary>
		public TimeSpan FetchDebounce { get; set; } = TimeSpan.Zero;

		/// <summary>Rows known to exist, which is the highest index any page has reached.</summary>
		/// <remarks>
		/// Deliberately not "rows currently cached": the table derives its extent from this, and payload
		/// eviction shrinking it would make the scrollbar jump mid-scroll. Only a query change resets it.
		/// </remarks>
		public int LoadedCount => _knownRowCount;

		/// <inheritdoc />
		public int? TotalCount => _totalCount;

		/// <inheritdoc />
		public bool IsExhausted => _isExhausted;

		/// <inheritdoc />
		public bool IsBusy => _queryBusy;

		/// <inheritdoc />
		public event EventHandler? RowsAvailable;

		#endregion

		#region Public methods

		/// <inheritdoc />
		public bool TryGetRow(int index, out T item)
		{
			if (index >= 0 && PageSize > 0 && _blocks.TryGetValue(index / PageSize, out var block))
			{
				var slot = index - block.FirstIndex;
				if (slot >= 0 && slot < block.Present.Length && block.Present[slot])
				{
					block.Tick = ++_tick;
					item = block.Rows[slot];

					return true;
				}
			}

			item = default!;

			return false;
		}

		/// <inheritdoc />
		public object? GetKey(int index) => _keysByIndex.TryGetValue(index, out var key) ? key : null;

		/// <inheritdoc />
		public bool TryGetIndexOf(object key, out int index)
		{
			if (key == null)
			{
				index = 0;

				return false;
			}

			return _indexByKey.TryGetValue(key, out index);
		}

		/// <inheritdoc />
		public void EnsureRows(TableQuery<T> query)
		{
			if (!_hasVersion || query.Version != _version)
			{
				StartNewQuery(query);
			}

			if (FetchDebounce > TimeSpan.Zero)
			{
				ScheduleDispatch(query.Offset, query.Limit);

				return;
			}

			Dispatch(query.Offset, query.Limit);
		}

		/// <summary>
		/// Takes one page off the mailbox, filing it into the caches first. Pages answering a superseded
		/// query are consumed and skipped rather than handed on.
		/// </summary>
		/// <param name="page">The page, or default when nothing usable remains.</param>
		/// <returns>False when nothing usable remains.</returns>
		public bool TryDequeuePage(out RowPage<T> page)
		{
			if (_debouncedDispatchDue)
			{
				_debouncedDispatchDue = false;
				Dispatch(_debouncedOffset, _debouncedLimit);
			}

			while (_mailbox.TryDequeue(out var pending))
			{
				RetireInFlight(pending.RequestedBlock);

				if (pending.Page.Version != _version)
				{
					continue;
				}

				_queryBusy = false;

				if (pending.Page.Error == null)
				{
					Apply(pending.Page);
				}

				page = pending.Page;

				return true;
			}

			page = default;

			return false;
		}

		/// <summary>
		/// Drops every cached row and key, cancels in-flight work, and lets the next
		/// <see cref="EnsureRows"/> fetch again. The query version is untouched - the table owns that.
		/// </summary>
		public void Refresh()
		{
			CancelAll();
			Flush();
			_queryBusy = true;
		}

		/// <inheritdoc />
		public void CancelAll()
		{
			foreach (var cts in _inFlight.Values)
			{
				cts.Cancel();
				cts.Dispose();
			}

			_inFlight.Clear();
			_queryBusy = false;

			_debounceTimer?.Dispose();
			_debounceTimer = null;
			_debouncedDispatchDue = false;
		}

		#endregion

		#region Protected methods

		/// <summary>Fetches one block.</summary>
		/// <param name="query">What to fetch. <see cref="TableQuery{T}.Offset"/> is block-aligned and
		/// <see cref="TableQuery{T}.Limit"/> is <see cref="PageSize"/>.</param>
		/// <param name="ct">Cancelled when the block leaves the prefetch window or the query changes.</param>
		/// <returns>The page. Returning fewer rows than asked for, or a different
		/// <see cref="RowPage{T}.Start"/>, is allowed and handled.</returns>
		/// <remarks>
		/// Runs off the UI thread. Throwing is fine - the base turns a fault into a failure page - but
		/// neither the task nor its result may touch table or source state.
		/// </remarks>
		protected abstract Task<RowPage<T>> FetchAsync(TableQuery<T> query, CancellationToken ct);

		/// <summary>Identity of a resident row, for selection that survives a re-sort.</summary>
		/// <param name="item">Row to identify.</param>
		/// <returns>The key. Must be stable for the same logical row and usable as a dictionary key.</returns>
		/// <remarks>
		/// Named apart from <see cref="GetKey(int)"/> because for <c>T = int</c> the two would otherwise be
		/// the same signature at different accessibilities.
		/// </remarks>
		protected abstract object GetKeyForItem(T item);

		#endregion

		#region Private methods

		/// <summary>Abandons everything belonging to the previous query and adopts the new terms.</summary>
		private void StartNewQuery(TableQuery<T> query)
		{
			CancelAll();
			Flush();

			// Snapshot: the table hands over its live Sort collection, and these terms travel to a worker
			// thread that must not see it mutate.
			_filter = query.Filter;
			_sorts = SnapshotSorts(query.Sorts);
			_version = query.Version;
			_hasVersion = true;
			_queryBusy = true;
		}

		private void Flush()
		{
			while (_mailbox.TryDequeue(out _))
			{
			}

			_blocks.Clear();
			_keysByIndex.Clear();
			_indexByKey.Clear();
			_knownRowCount = 0;
			_totalCount = null;
			_isExhausted = false;
		}

		private static SortSpec<T>[] SnapshotSorts(IReadOnlyList<SortSpec<T>> sorts)
		{
			if (sorts.Count == 0)
			{
				return Array.Empty<SortSpec<T>>();
			}

			var copy = new SortSpec<T>[sorts.Count];
			for (var i = 0; i < copy.Length; i++)
			{
				copy[i] = sorts[i];
			}

			return copy;
		}

		/// <summary>
		/// Records a range and restarts the quiet period. The callback cannot dispatch itself - it runs on
		/// a pool thread and dispatching touches UI-thread state - so it signals a drain instead.
		/// </summary>
		private void ScheduleDispatch(int offset, int limit)
		{
			_debouncedOffset = offset;
			_debouncedLimit = limit;

			_debounceTimer ??= new Timer(_ =>
			{
				_debouncedDispatchDue = true;
				RowsAvailable?.Invoke(this, EventArgs.Empty);
			});

			_debounceTimer.Change(FetchDebounce, Timeout.InfiniteTimeSpan);
		}

		/// <summary>Issues fetches for the blocks covering a range, widened by prefetch.</summary>
		/// <param name="offset">First row the table wants.</param>
		/// <param name="limit">How many rows it wants.</param>
		private void Dispatch(int offset, int limit)
		{
			if (limit <= 0 || PageSize <= 0)
			{
				return;
			}

			var widen = Math.Max(0, PrefetchBlocks) * PageSize;
			var from = Math.Max(0, offset - widen);
			var to = offset + limit - 1 + widen;

			var firstBlock = from / PageSize;
			var lastBlock = to / PageSize;

			CancelBlocksOutside(firstBlock, lastBlock);

			for (var block = firstBlock; block <= lastBlock; block++)
			{
				if (_blocks.ContainsKey(block) || _inFlight.ContainsKey(block))
				{
					continue;
				}

				if (_mailbox.Count >= MaxPendingPages)
				{
					return;
				}

				StartFetch(block);
			}
		}

		private void StartFetch(int block)
		{
			var cts = new CancellationTokenSource();
			_inFlight[block] = cts;

			var query = new TableQuery<T>(block * PageSize, PageSize, _filter, _sorts, _version);

			_ = RunFetchAsync(block, query, cts.Token);
		}

		/// <summary>
		/// Awaits one fetch and enqueues whatever came back. Deliberately the whole of it: anything more
		/// would be a cache write off the UI thread.
		/// </summary>
		private async Task RunFetchAsync(int block, TableQuery<T> query, CancellationToken token)
		{
			RowPage<T> page;

			try
			{
				page = await FetchAsync(query, token).ConfigureAwait(false);
			}
			catch (OperationCanceledException)
			{
				return;
			}
			catch (Exception error)
			{
				page = RowPage<T>.Failure(query.Offset, error, query.Version);
			}

			_mailbox.Enqueue(new PendingPage(block, page));
			RowsAvailable?.Invoke(this, EventArgs.Empty);
		}

		private void CancelBlocksOutside(int firstBlock, int lastBlock)
		{
			List<int>? stale = null;

			foreach (var pair in _inFlight)
			{
				if (pair.Key < firstBlock || pair.Key > lastBlock)
				{
					stale ??= new List<int>();
					stale.Add(pair.Key);
				}
			}

			if (stale == null)
			{
				return;
			}

			foreach (var block in stale)
			{
				ClearInFlight(block);
			}
		}

		/// <summary>Abandons an open fetch, cancelling its token.</summary>
		private void ClearInFlight(int block)
		{
			if (!_inFlight.TryGetValue(block, out var cts))
			{
				return;
			}

			_inFlight.Remove(block);
			cts.Cancel();
			cts.Dispose();
		}

		/// <summary>
		/// Retires a fetch that already delivered. Does not cancel: the work is finished, and signalling
		/// the token would fire the consumer's cancellation callbacks after a success.
		/// </summary>
		private void RetireInFlight(int block)
		{
			if (!_inFlight.TryGetValue(block, out var cts))
			{
				return;
			}

			_inFlight.Remove(block);
			cts.Dispose();
		}

		/// <summary>
		/// Files a page's rows, keys and counts. Runs on the UI thread, which is what keeps the read path
		/// lock-free.
		/// </summary>
		private void Apply(RowPage<T> page)
		{
			var rows = page.Rows;

			for (var i = 0; i < rows.Length; i++)
			{
				var index = page.Start + i;
				Store(index, rows[i]);

				var key = GetKeyForItem(rows[i]);
				if (key != null)
				{
					_keysByIndex[index] = key;
					_indexByKey[key] = index;
				}
			}

			var reached = page.Start + rows.Length;
			if (reached > _knownRowCount)
			{
				_knownRowCount = reached;
			}

			if (page.TotalCount != null)
			{
				_totalCount = page.TotalCount;
			}

			if (page.IsExhausted)
			{
				_isExhausted = true;
				_totalCount ??= reached;
			}

			Evict();
		}

		/// <summary>
		/// Files one row into its block, creating the block if needed. Rows are placed by index rather
		/// than by position in the page, so a page that came back relocated or short still lands correctly
		/// and may span two blocks.
		/// </summary>
		private void Store(int index, T item)
		{
			var blockIndex = index / PageSize;

			if (!_blocks.TryGetValue(blockIndex, out var block))
			{
				block = new Block(blockIndex * PageSize, PageSize);
				_blocks[blockIndex] = block;
			}

			var slot = index - block.FirstIndex;
			block.Rows[slot] = item;
			block.Present[slot] = true;
			block.Tick = ++_tick;
		}

		/// <summary>
		/// Drops least-recently-read blocks down to <see cref="MaxCachedPages"/>. A linear scan per
		/// eviction, which is nothing at the handful of blocks this holds.
		/// </summary>
		private void Evict()
		{
			while (_blocks.Count > Math.Max(1, MaxCachedPages))
			{
				var oldest = -1;
				var oldestTick = long.MaxValue;

				foreach (var pair in _blocks)
				{
					if (pair.Value.Tick < oldestTick)
					{
						oldestTick = pair.Value.Tick;
						oldest = pair.Key;
					}
				}

				if (oldest < 0)
				{
					return;
				}

				_blocks.Remove(oldest);
			}
		}

		/// <summary>One cached block. Presence is tracked per row so a short or relocated page still fits.</summary>
		private sealed class Block
		{
			public int FirstIndex { get; }

			public T[] Rows { get; }

			public bool[] Present { get; }

			public long Tick { get; set; }

			public Block(int firstIndex, int size)
			{
				FirstIndex = firstIndex;
				Rows = new T[size];
				Present = new bool[size];
			}
		}

		/// <summary>
		/// A page waiting to be filed, with the block that was asked for. The page's own
		/// <see cref="RowPage{T}.Start"/> may have relocated, so it cannot identify what to un-mark.
		/// </summary>
		private readonly struct PendingPage
		{
			public int RequestedBlock { get; }

			public RowPage<T> Page { get; }

			public PendingPage(int requestedBlock, RowPage<T> page)
			{
				RequestedBlock = requestedBlock;
				Page = page;
			}
		}

		#endregion
	}
}
