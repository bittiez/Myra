#nullable enable

using System;
using System.Collections.Generic;

namespace Myra.Graphics2D.UI.Virtualization
{
	/// <summary>
	/// What the table wants on screen. The source decides how to satisfy it, so
	/// <see cref="Offset"/> and <see cref="Limit"/> are advisory - a source may widen them for prefetch
	/// or ignore them outright when every row is already resident.
	/// </summary>
	/// <typeparam name="T">Row type being queried.</typeparam>
	/// <remarks>
	/// <see cref="Sorts"/> is held by reference, not copied, because one of these is built per layout
	/// pass. A source that hands the query to another thread must snapshot the list first.
	/// </remarks>
	public readonly struct TableQuery<T>
	{
		/// <summary>First row index the table wants. Never negative.</summary>
		public int Offset { get; }

		/// <summary>How many rows the table wants from <see cref="Offset"/>. Never negative.</summary>
		public int Limit { get; }

		/// <summary>Filter to apply, or null for unfiltered.</summary>
		public FilterClause<T>? Filter { get; }

		/// <summary>Sort terms in priority order. Empty for unsorted.</summary>
		public IReadOnlyList<SortSpec<T>> Sorts { get; }

		/// <summary>
		/// The table's query generation. A monotonic counter, not a timestamp: a source compares it for
		/// inequality to detect that the filter or sort changed, and stamps it onto every page it returns
		/// so late results from a superseded query can be dropped.
		/// </summary>
		public long Version { get; }

		/// <summary>Creates a query.</summary>
		/// <param name="offset">First row index the table wants.</param>
		/// <param name="limit">How many rows the table wants.</param>
		/// <param name="filter">Filter to apply, or null for unfiltered.</param>
		/// <param name="sorts">Sort terms in priority order.</param>
		/// <param name="version">The table's query generation.</param>
		/// <exception cref="ArgumentOutOfRangeException"><paramref name="offset"/> or
		/// <paramref name="limit"/> is negative.</exception>
		/// <exception cref="ArgumentNullException"><paramref name="sorts"/> is null.</exception>
		public TableQuery(int offset, int limit, FilterClause<T>? filter,
			IReadOnlyList<SortSpec<T>> sorts, long version)
		{
			if (offset < 0)
			{
				throw new ArgumentOutOfRangeException(nameof(offset), offset, "Offset cannot be negative.");
			}

			if (limit < 0)
			{
				throw new ArgumentOutOfRangeException(nameof(limit), limit, "Limit cannot be negative.");
			}

			Offset = offset;
			Limit = limit;
			Filter = filter;
			Sorts = sorts ?? throw new ArgumentNullException(nameof(sorts));
			Version = version;
		}
	}
}
