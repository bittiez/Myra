#nullable enable

using System;
using System.Collections.Generic;

namespace Myra.Graphics2D.UI.Virtualization
{
	/// <summary>
	/// What is selected, as a rule rather than a list: either "these keys" or "everything except these
	/// keys". Complete and O(1) to answer even across millions of rows that were never loaded, which no
	/// materialized list can be.
	/// <para>
	/// An immutable snapshot. Mutate through the table; taking one of these copies the key set.
	/// </para>
	/// </summary>
	public sealed class TableSelection
	{
		/// <summary>
		/// False when <see cref="Keys"/> lists what is selected, true when it lists what is not.
		/// </summary>
		public bool IsInverted { get; }

		/// <summary>Keys the rule includes or excludes, per <see cref="IsInverted"/>.</summary>
		public IReadOnlyCollection<object> Keys { get; }

		/// <summary>
		/// How many rows are selected, or null when inverted over a source whose total is unknown -
		/// reported as unknown rather than guessed.
		/// </summary>
		public int? Count { get; }

		/// <summary>
		/// Filter that was active when the snapshot was taken, as a <c>FilterClause&lt;T&gt;</c>, or null.
		/// Typed as <see cref="object"/> because the snapshot itself is not generic, which is what lets it
		/// cross a boundary that does not know the row type.
		/// </summary>
		public object? Scope { get; }

		/// <summary>Sort that was active when the snapshot was taken, as a <c>SortSpec&lt;T&gt;[]</c>.</summary>
		public object? ScopeSort { get; }

		/// <summary>Creates a snapshot.</summary>
		/// <param name="isInverted">Whether <paramref name="keys"/> excludes rather than includes.</param>
		/// <param name="keys">Keys the rule names.</param>
		/// <param name="count">How many rows are selected, or null when not knowable.</param>
		/// <param name="scope">Filter active at the time.</param>
		/// <param name="scopeSort">Sort active at the time.</param>
		/// <exception cref="ArgumentNullException"><paramref name="keys"/> is null.</exception>
		public TableSelection(bool isInverted, IReadOnlyCollection<object> keys, int? count,
			object? scope, object? scopeSort)
		{
			Keys = keys ?? throw new ArgumentNullException(nameof(keys));
			IsInverted = isInverted;
			Count = count;
			Scope = scope;
			ScopeSort = scopeSort;
		}
	}
}
