#nullable enable

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Myra.Graphics2D.UI.Virtualization
{
	/// <summary>
	/// Source over a list the consumer already holds. Every row is resident, so nothing is ever fetched.
	/// <para>
	/// The list is referenced, not copied: the consumer owns it and may keep mutating it, but the source
	/// only re-reads it on <see cref="Refresh"/>. Filtering and sorting produce a separate view, so the
	/// indices every read member takes are view indices, not positions in the original list.
	/// </para>
	/// <para>
	/// Every rebuild is delivered through the mailbox, so a table hears about a change the same way either
	/// side of <see cref="AsyncRebuildThreshold"/>. Only where the work happens differs: past the threshold
	/// on the thread pool, with reads serving the previous view until <see cref="TryDequeuePage"/> takes
	/// delivery; below it on whichever of the next read or the next delivery comes first.
	/// </para>
	/// </summary>
	/// <typeparam name="T">Row type the source supplies.</typeparam>
	public class InMemoryRowSource<T> : ITableSource<T>, ITableTermsSource<T>
	{
		private static readonly Func<T, object> ReferenceKeySelector = static item => item!;

		private readonly IList<T> _items;

		private Func<T, object> _keySelector = ReferenceKeySelector;
		private Func<T, bool>? _predicate;

		private T[] _view = Array.Empty<T>();
		private Dictionary<object, int>? _keyIndex;
		private bool _viewValid;

		/// <inheritdoc />
		/// <remarks>
		/// Walks every item, so the cost is the whole list rather than a page of it - asked when a list of
		/// values is opened, not while one is being scrolled. Values keep the order they are first met in:
		/// a list of <see cref="object"/> has no ordering of its own to sort by, and whoever is showing
		/// them knows what they are.
		/// </remarks>
		public ValueTask<IReadOnlyList<object?>> GetTermsAsync(TableColumn<T> column, CancellationToken token)
		{
			if (column == null)
			{
				throw new ArgumentNullException(nameof(column));
			}

			var seen = new HashSet<object?>();
			var terms = new List<object?>();

			for (var i = 0; i < _items.Count; i++)
			{
				token.ThrowIfCancellationRequested();

				var value = column.GetValue(_items[i]);
				if (seen.Add(value))
				{
					terms.Add(value);
				}
			}

			return new ValueTask<IReadOnlyList<object?>>(terms);
		}

		/// <summary>
		/// A view the pool has finished, waiting to be taken delivery of. One slot rather than a queue:
		/// every rebuild supersedes the last, so holding more than the newest would only pin dead copies.
		/// </summary>
		private Rebuilt? _pending;

		/// <summary>
		/// Whether an inline rebuild is still owed a delivery. The work itself is left to whichever of the
		/// next read or the next delivery comes first, so a consumer that refreshes several times between
		/// two frames pays for one rebuild rather than all of them.
		/// </summary>
		private bool _deliveryDue;

		private FilterClause<T>? _filter;
		private SortSpec<T>[] _sorts = Array.Empty<SortSpec<T>>();
		private long _termsVersion;
		private bool _hasTerms;

		private int _generation;
		private int _generationInFlight;

		#region Public accessors

		/// <summary>
		/// Rows beyond which a rebuild moves to the thread pool. Zero keeps every rebuild inline.
		/// </summary>
		/// <remarks>
		/// A threshold rather than always-async because a small rebuild finishes well inside a frame, and
		/// going async for it would only flash a busy overlay for no reason. Purely a performance knob:
		/// delivery does not change with it.
		/// </remarks>
		public int AsyncRebuildThreshold { get; set; } = 10_000;

		/// <summary>
		/// Identity of a row, for selection that survives a re-sort. Defaults to the row itself, which is
		/// reference equality for a class and value equality for a struct. Assigning null restores that.
		/// </summary>
		public Func<T, object> KeySelector
		{
			get => _keySelector;

			set
			{
				_keySelector = value ?? ReferenceKeySelector;
				_keyIndex = null;
			}
		}

		/// <summary>
		/// Extra row test, conjoined with the query's filter. For conditions that have no clause form -
		/// a closure over outside state, say - and therefore cannot travel to a remote source.
		/// </summary>
		public Func<T, bool>? Predicate
		{
			get => _predicate;

			set
			{
				_predicate = value;
				RequestRebuild();
			}
		}

		/// <inheritdoc />
		public int LoadedCount
		{
			get
			{
				EnsureView();

				return _view.Length;
			}
		}

		/// <inheritdoc />
		public int? TotalCount => LoadedCount;

		/// <summary>
		/// True once the view is settled. False while a rebuild is in flight, so the table shows its
		/// loading state rather than reporting an empty list as final.
		/// </summary>
		public bool IsExhausted => _generationInFlight == 0;

		/// <inheritdoc />
		public bool IsBusy => _generationInFlight != 0;

		/// <summary>
		/// Raised when a rebuilt view is waiting in the mailbox.
		/// </summary>
		/// <remarks>
		/// Runs on whichever thread built it - the pool past <see cref="AsyncRebuildThreshold"/>, otherwise
		/// the caller that mutated the source, which may be inside a layout pass. Signal only; do not touch
		/// widgets from it.
		/// </remarks>
		public event EventHandler? RowsAvailable;

		#endregion

		#region Ctor

		/// <summary>Creates a source over a list.</summary>
		/// <param name="items">Rows to show. Referenced, not copied.</param>
		/// <exception cref="ArgumentNullException"><paramref name="items"/> is null.</exception>
		public InMemoryRowSource(IList<T> items)
		{
			_items = items ?? throw new ArgumentNullException(nameof(items));
		}

		#endregion

		#region Public methods

		/// <inheritdoc />
		public bool TryGetRow(int index, out T item)
		{
			EnsureView();

			if (index < 0 || index >= _view.Length)
			{
				item = default!;

				return false;
			}

			item = _view[index];

			return true;
		}

		/// <inheritdoc />
		/// <remarks>A null row has no key, the same answer as a row outside the view.</remarks>
		public object? GetKey(int index)
		{
			EnsureView();

			return index < 0 || index >= _view.Length ? null : _keySelector(_view[index]);
		}

		/// <inheritdoc />
		/// <remarks>Duplicate keys resolve to the first row that carries one.</remarks>
		public bool TryGetIndexOf(object key, out int index)
		{
			index = 0;

			if (key == null)
			{
				return false;
			}

			EnsureView();
			_keyIndex ??= BuildKeyIndex();

			return _keyIndex.TryGetValue(key, out index);
		}

		/// <inheritdoc />
		/// <remarks>
		/// The offset and limit are meaningless when every row is resident. All this does is notice a
		/// query change and request a rebuild.
		/// </remarks>
		public void EnsureRows(TableQuery<T> query)
		{
			if (_hasTerms && query.Version == _termsVersion)
			{
				return;
			}

			_hasTerms = true;
			_termsVersion = query.Version;
			_filter = query.Filter;
			_sorts = Snapshot(query.Sorts);

			RequestRebuild();
		}

		/// <summary>
		/// Swaps in a rebuilt view. Results from a superseded request are discarded.
		/// </summary>
		/// <param name="page">The rebuilt view, as a single exhausted page.</param>
		/// <returns>False when nothing is waiting.</returns>
		public bool TryDequeuePage(out RowPage<T> page)
		{
			var rebuilt = Interlocked.Exchange(ref _pending, null);

			if (rebuilt != null && rebuilt.Generation == _generation)
			{
				_generationInFlight = 0;

				if (rebuilt.Error != null)
				{
					page = RowPage<T>.Failure(0, rebuilt.Error, _termsVersion);

					return true;
				}

				Install(rebuilt.View);
				page = new RowPage<T>(0, rebuilt.View, rebuilt.View.Length, true, _termsVersion);

				return true;
			}

			if (!_deliveryDue)
			{
				page = default;

				return false;
			}

			// An inline rebuild owes a delivery, and may not have been built yet: the read here is what
			// builds it. Cleared first, so a throwing accessor is not re-thrown at every later delivery.
			_deliveryDue = false;
			EnsureView();

			page = new RowPage<T>(0, _view, _view.Length, true, _termsVersion);

			return true;
		}

		/// <summary>
		/// Re-reads the list. This is how a consumer reports that it added, removed or reordered rows -
		/// nothing else notices, since the list is referenced rather than observed.
		/// </summary>
		/// <remarks>
		/// Past <see cref="AsyncRebuildThreshold"/> rows the new view only reaches reads once
		/// <see cref="TryDequeuePage"/> has taken delivery of it; below it the next read answers from it.
		/// </remarks>
		public void Refresh() => RequestRebuild();

		/// <summary>
		/// Abandons a rebuild in flight. The work itself runs to completion - it is a CPU loop with
		/// nothing to interrupt - but its result is dropped on arrival.
		/// </summary>
		public void CancelAll()
		{
			if (_generationInFlight == 0)
			{
				return;
			}

			_generation++;
			_generationInFlight = 0;
		}

		#endregion

		#region Private methods

		/// <summary>
		/// Marks a rebuild due and, past the threshold, dispatches it. Either way the table is signalled,
		/// so it comes and takes delivery.
		/// </summary>
		private void RequestRebuild()
		{
			_generation++;
			_keyIndex = null;

			if (AsyncRebuildThreshold <= 0 || _items.Count < AsyncRebuildThreshold)
			{
				_generationInFlight = 0;
				_viewValid = false;
				_deliveryDue = true;
				RowsAvailable?.Invoke(this, EventArgs.Empty);

				return;
			}

			// Everything the rebuild reads is captured here, on this thread, and only here - an inline
			// rebuild reads it all live, on the thread that owns it. The list is the consumer's and they
			// may add to it at any moment; the filter, sorts and predicate are all settable. A worker
			// reading any of them live would tear.
			var request = new Request(
				SnapshotItems(),
				_predicate,
				_filter,
				_sorts,
				_generation);

			_generationInFlight = _generation;
			_viewValid = true;

			// This delivery stands in for any the inline path still owed: both would hand over a view of
			// the same list under the same terms.
			_deliveryDue = false;

			Task.Run(() => RunRebuild(request));
		}

		/// <summary>Rebuilds on the thread pool and publishes the result, failure included.</summary>
		private void RunRebuild(Request request)
		{
			Rebuilt rebuilt;

			try
			{
				rebuilt = new Rebuilt(request.Generation, Sorted(Filtered(request), request.Sorts));
			}
			catch (Exception error)
			{
				// Nothing awaits this task, so an escaping exception would be dropped and the table left
				// waiting on a view that is never coming. An inline rebuild needs none of this: it throws
				// at whoever set the accessor that broke.
				rebuilt = new Rebuilt(request.Generation, error);
			}

			Publish(rebuilt);
			RowsAvailable?.Invoke(this, EventArgs.Empty);
		}

		/// <summary>
		/// Puts a finished view in the mailbox, over one still waiting there.
		/// </summary>
		/// <remarks>
		/// The generation test is what keeps a slow worker from overwriting a newer view with its own
		/// stale one, which a plain assignment would do and the table could not detect.
		/// </remarks>
		private void Publish(Rebuilt rebuilt)
		{
			while (true)
			{
				var current = _pending;

				if (current != null && current.Generation >= rebuilt.Generation)
				{
					return;
				}

				if (Interlocked.CompareExchange(ref _pending, rebuilt, current) == current)
				{
					return;
				}
			}
		}

		/// <summary>Makes a view the one reads answer from.</summary>
		private void Install(T[] view)
		{
			_view = view;
			_viewValid = true;
			_keyIndex = null;
		}

		private T[] SnapshotItems()
		{
			var copy = new T[_items.Count];
			_items.CopyTo(copy, 0);

			return copy;
		}

		private static SortSpec<T>[] Snapshot(IReadOnlyList<SortSpec<T>> sorts)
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

		/// <summary>Rebuilds the view if one is due and nothing has built it yet.</summary>
		private void EnsureView()
		{
			if (_viewValid)
			{
				return;
			}

			var request = new Request(SnapshotItems(), _predicate, _filter, _sorts, _generation);

			// Installed only on success: a throwing accessor should keep surfacing, not settle into
			// silently serving an empty view.
			Install(Sorted(Filtered(request), request.Sorts));
		}

		private static T[] Filtered(Request request)
		{
			var items = request.Items;
			var predicate = request.Predicate;
			var filter = request.Filter == null ? null : PredicateVisitor<T>.Compile(request.Filter);

			if (predicate == null && filter == null)
			{
				return items;
			}

			var kept = new List<T>(items.Length);
			for (var i = 0; i < items.Length; i++)
			{
				var item = items[i];

				if (predicate != null && !predicate(item))
				{
					continue;
				}

				if (filter != null && !filter(item))
				{
					continue;
				}

				kept.Add(item);
			}

			return kept.ToArray();
		}

		/// <summary>
		/// Orders a view. Position in the unsorted view breaks every remaining tie, which is what makes
		/// the result stable: <see cref="Array.Sort{TItem}(TItem[], Comparison{TItem})"/> is not, and an
		/// unstable order would reshuffle tied rows on every rebuild.
		/// </summary>
		/// <param name="view">Filtered view to order.</param>
		/// <param name="sorts">Terms to order by.</param>
		/// <returns>The ordered view, or <paramref name="view"/> itself when there is nothing to order by.</returns>
		private static T[] Sorted(T[] view, SortSpec<T>[] sorts)
		{
			if (view.Length < 2)
			{
				return view;
			}

			var comparer = BuildComparer(sorts);
			if (comparer == null)
			{
				return view;
			}

			var order = new int[view.Length];
			for (var i = 0; i < order.Length; i++)
			{
				order[i] = i;
			}

			Array.Sort(order, (left, right) =>
			{
				var result = comparer.Compare(view[left], view[right]);

				return result != 0 ? result : left.CompareTo(right);
			});

			var sorted = new T[view.Length];
			for (var i = 0; i < sorted.Length; i++)
			{
				sorted[i] = view[order[i]];
			}

			return sorted;
		}

		/// <summary>Composes the sort terms, dropping any column that cannot be ordered.</summary>
		/// <param name="sorts">Terms to compose.</param>
		/// <returns>The comparer, or null when no term contributes one.</returns>
		private static IComparer<T>? BuildComparer(SortSpec<T>[] sorts)
		{
			if (sorts.Length == 0)
			{
				return null;
			}

			var parts = new List<IComparer<T>>(sorts.Length);
			for (var i = 0; i < sorts.Length; i++)
			{
				var column = sorts[i].Column;
				if (column == null)
				{
					continue;
				}

				var comparer = column.CreateComparer(sorts[i].Descending);
				if (comparer != null)
				{
					parts.Add(comparer);
				}
			}

			return parts.Count switch
			{
				0 => null,
				1 => parts[0],
				_ => new CompositeComparer(parts.ToArray())
			};
		}

		private Dictionary<object, int> BuildKeyIndex()
		{
			var map = new Dictionary<object, int>(_view.Length);
			for (var i = 0; i < _view.Length; i++)
			{
				var key = _keySelector(_view[i]);
				if (key != null)
				{
					map.TryAdd(key, i);
				}
			}

			return map;
		}

		/// <summary>Everything one rebuild reads, captured on the UI thread before it is dispatched.</summary>
		private readonly struct Request
		{
			public T[] Items { get; }

			public Func<T, bool>? Predicate { get; }

			public FilterClause<T>? Filter { get; }

			public SortSpec<T>[] Sorts { get; }

			public int Generation { get; }

			public Request(T[] items, Func<T, bool>? predicate, FilterClause<T>? filter,
				SortSpec<T>[] sorts, int generation)
			{
				Items = items;
				Predicate = predicate;
				Filter = filter;
				Sorts = sorts;
				Generation = generation;
			}
		}

		/// <summary>A finished rebuild waiting to be swapped in, or the exception that ended it.</summary>
		private sealed class Rebuilt
		{
			public int Generation { get; }

			public T[] View { get; }

			public Exception? Error { get; }

			public Rebuilt(int generation, T[] view)
			{
				Generation = generation;
				View = view;
			}

			public Rebuilt(int generation, Exception error)
			{
				Generation = generation;
				View = Array.Empty<T>();
				Error = error;
			}
		}

		/// <summary>Applies several comparers in priority order.</summary>
		private sealed class CompositeComparer : IComparer<T>
		{
			private readonly IComparer<T>[] _parts;

			public CompositeComparer(IComparer<T>[] parts)
			{
				_parts = parts;
			}

			public int Compare(T? x, T? y)
			{
				for (var i = 0; i < _parts.Length; i++)
				{
					var result = _parts[i].Compare(x!, y!);
					if (result != 0)
					{
						return result;
					}
				}

				return 0;
			}
		}

		#endregion
	}
}
