#nullable enable

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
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
	/// Past <see cref="AsyncRebuildThreshold"/> rows that view is rebuilt on the thread pool and delivered
	/// through the mailbox, and reads keep serving the previous view meanwhile. Below it the rebuild
	/// happens inline, where it is cheaper than a frame of overlay.
	/// </para>
	/// </summary>
	/// <typeparam name="T">Row type the source supplies.</typeparam>
	public class InMemoryRowSource<T> : ITableSource<T>
	{
		private static readonly Func<T, object> ReferenceKeySelector = static item => item!;

		private readonly IList<T> _items;
		private readonly ConcurrentQueue<Rebuilt> _mailbox = new ConcurrentQueue<Rebuilt>();

		private Func<T, object> _keySelector = ReferenceKeySelector;
		private Func<T, bool>? _predicate;

		private T[] _view = Array.Empty<T>();
		private Dictionary<object, int>? _keyIndex;
		private bool _viewValid;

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
		/// going async for it would only flash a busy overlay for no reason.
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

		/// <summary>Raised when a background rebuild has a view ready to swap in.</summary>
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
		/// Swaps in a view a background rebuild finished. Results from a superseded request are discarded.
		/// </summary>
		/// <param name="page">The rebuilt view, as a single exhausted page.</param>
		/// <returns>False when nothing is waiting.</returns>
		public bool TryDequeuePage(out RowPage<T> page)
		{
			while (_mailbox.TryDequeue(out var rebuilt))
			{
				if (rebuilt.Generation != _generation)
				{
					continue;
				}

				_view = rebuilt.View;
				_viewValid = true;
				_keyIndex = null;
				_generationInFlight = 0;

				page = new RowPage<T>(0, rebuilt.View, rebuilt.View.Length, true, _termsVersion);

				return true;
			}

			page = default;

			return false;
		}

		/// <summary>
		/// Re-reads the list. This is how a consumer reports that it added, removed or reordered rows -
		/// nothing else notices, since the list is referenced rather than observed.
		/// </summary>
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
		/// Marks the view stale and, past the threshold, dispatches the rebuild. Below it nothing is
		/// dispatched and the next read rebuilds inline.
		/// </summary>
		private void RequestRebuild()
		{
			_generation++;
			_keyIndex = null;

			if (AsyncRebuildThreshold <= 0 || _items.Count < AsyncRebuildThreshold)
			{
				_generationInFlight = 0;
				_viewValid = false;

				return;
			}

			// Everything the rebuild reads is captured here, on this thread. The list is the consumer's
			// and they may add to it at any moment; the filter, sorts and predicate are all settable. A
			// worker reading any of them live would tear.
			var request = new Request(
				SnapshotItems(),
				_predicate,
				_filter,
				_sorts,
				_generation);

			_generationInFlight = _generation;

			// The view is left alone, so reads keep serving the previous one until this lands.
			_viewValid = true;

			Task.Run(() => RunRebuild(request));
		}

		private void RunRebuild(Request request)
		{
			var view = Sorted(Filtered(request), request.Sorts);

			_mailbox.Enqueue(new Rebuilt(request.Generation, view));
			RowsAvailable?.Invoke(this, EventArgs.Empty);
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

		/// <summary>Rebuilds the view inline if nothing has been dispatched to do it.</summary>
		private void EnsureView()
		{
			if (_viewValid)
			{
				return;
			}

			var request = new Request(SnapshotItems(), _predicate, _filter, _sorts, _generation);

			// Assigned only on success: a throwing accessor should keep surfacing, not settle into
			// silently serving the previous view.
			_view = Sorted(Filtered(request), request.Sorts);
			_viewValid = true;
			_keyIndex = null;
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

		/// <summary>A finished view waiting to be swapped in.</summary>
		private readonly struct Rebuilt
		{
			public int Generation { get; }

			public T[] View { get; }

			public Rebuilt(int generation, T[] view)
			{
				Generation = generation;
				View = view;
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
