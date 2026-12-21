#nullable enable

using System;
using System.Collections.Generic;

namespace Myra.Graphics2D.UI.Virtualization
{
	/// <summary>
	/// Source over a list the consumer already holds. Every row is resident, so nothing is ever
	/// asynchronous and the mailbox stays empty.
	/// <para>
	/// The list is referenced, not copied: the consumer owns it and may keep mutating it, but the source
	/// only re-reads it on <see cref="Refresh"/>. Filtering and sorting produce a separate view, so the
	/// indices every read member takes are view indices, not positions in the original list.
	/// </para>
	/// </summary>
	/// <typeparam name="T">Row type the source supplies.</typeparam>
	public class InMemoryRowSource<T> : ITableSource<T>
	{
		private static readonly Func<T, object> ReferenceKeySelector = static item => item!;

		private readonly IList<T> _items;

		private Func<T, object> _keySelector = ReferenceKeySelector;
		private Func<T, bool>? _predicate;

		private T[] _view = Array.Empty<T>();
		private Dictionary<object, int>? _keyIndex;
		private bool _viewValid;

		private FilterClause<T>? _filter;
		private SortSpec<T>[] _sorts = Array.Empty<SortSpec<T>>();
		private long _termsVersion;
		private bool _hasTerms;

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
				Invalidate();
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

		/// <inheritdoc />
		public bool IsExhausted => true;

		/// <summary>Creates a source over a list.</summary>
		/// <param name="items">Rows to show. Referenced, not copied.</param>
		/// <exception cref="ArgumentNullException"><paramref name="items"/> is null.</exception>
		public InMemoryRowSource(IList<T> items)
		{
			_items = items ?? throw new ArgumentNullException(nameof(items));
		}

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
		/// Does no work beyond noting the query: the offset and limit are meaningless when every row is
		/// resident, and the view is rebuilt lazily on the next read rather than here.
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

			Invalidate();
		}

		/// <inheritdoc />
		/// <returns>Always false - nothing here is ever asynchronous.</returns>
		public bool TryDequeuePage(out RowPage<T> page)
		{
			page = default;

			return false;
		}

		/// <summary>Never raised, so a subscription is discarded rather than stored.</summary>
		public event EventHandler? RowsAvailable
		{
			add { }
			remove { }
		}

		/// <summary>
		/// Re-reads the list. This is how a consumer reports that it added, removed or reordered rows -
		/// nothing else notices, since the list is referenced rather than observed.
		/// </summary>
		public void Refresh() => Invalidate();

		/// <inheritdoc />
		/// <remarks>Does nothing - there is never anything in flight.</remarks>
		public void CancelAll()
		{
		}

		private void Invalidate()
		{
			_viewValid = false;
			_keyIndex = null;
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

		/// <summary>Rebuilds the filtered and sorted view if anything has invalidated it.</summary>
		private void EnsureView()
		{
			if (_viewValid)
			{
				return;
			}

			// Assigned only on success: a throwing accessor should keep surfacing, not settle into
			// silently serving the previous view.
			_view = Sorted(Filtered());
			_viewValid = true;
		}

		private T[] Filtered()
		{
			var predicate = _predicate;
			var filter = _filter == null ? null : PredicateVisitor<T>.Compile(_filter);

			if (predicate == null && filter == null)
			{
				var all = new T[_items.Count];
				_items.CopyTo(all, 0);

				return all;
			}

			var kept = new List<T>(_items.Count);
			for (var i = 0; i < _items.Count; i++)
			{
				var item = _items[i];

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
		/// <returns>The ordered view, or <paramref name="view"/> itself when there is nothing to order by.</returns>
		private T[] Sorted(T[] view)
		{
			if (view.Length < 2)
			{
				return view;
			}

			var comparer = BuildComparer();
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
		/// <returns>The comparer, or null when no term contributes one.</returns>
		private IComparer<T>? BuildComparer()
		{
			if (_sorts.Length == 0)
			{
				return null;
			}

			var parts = new List<IComparer<T>>(_sorts.Length);
			for (var i = 0; i < _sorts.Length; i++)
			{
				var column = _sorts[i].Column;
				if (column == null)
				{
					continue;
				}

				var comparer = column.CreateComparer(_sorts[i].Descending);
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
	}
}
