#nullable enable

using System;
using System.Collections.Generic;

namespace Myra.Graphics2D.UI.Virtualization
{
	/// <summary>Turns what a filtering UI holds into what the table runs.</summary>
	public static class FilterEntries
	{
		/// <summary>
		/// The clause a list of entries stands for: each resolved against its column, all of them ANDed.
		/// </summary>
		/// <typeparam name="T">Row type the clause tests.</typeparam>
		/// <param name="entries">Entries to resolve. Empty produces a null clause and no issues.</param>
		/// <param name="columns">Columns to resolve them against.</param>
		/// <param name="policy">What to do with an entry that will not resolve.</param>
		/// <returns>The clause and whatever did not survive.</returns>
		/// <exception cref="ArgumentNullException"><paramref name="entries"/> or <paramref name="columns"/> is null.</exception>
		/// <remarks>
		/// Nothing throws for bad input: a stored view naming a column that has since been dropped is bad
		/// data, not a programming error, and the caller is the one who can decide what to say about it.
		/// </remarks>
		public static FilterEntryResult<T> ToClause<T>(
			IReadOnlyList<FilterEntry> entries,
			IReadOnlyList<TableColumn<T>> columns,
			UnknownEntryPolicy policy = UnknownEntryPolicy.Skip
		)
		{
			if (entries == null)
			{
				throw new ArgumentNullException(nameof(entries));
			}

			if (columns == null)
			{
				throw new ArgumentNullException(nameof(columns));
			}

			var issues = new List<FilterIssue>();
			FilterClause<T>? composed = null;

			for (var i = 0; i < entries.Count; i++)
			{
				var clause = Resolve(entries[i], columns, issues);
				if (clause == null)
				{
					continue;
				}

				composed = composed == null ? clause : composed & clause;
			}

			if (issues.Count > 0 && policy == UnknownEntryPolicy.Fail)
			{
				return new FilterEntryResult<T>(null, issues);
			}

			return new FilterEntryResult<T>(composed, issues);
		}

		/// <summary>The clause one entry stands for.</summary>
		/// <typeparam name="T">Row type the clause tests.</typeparam>
		/// <param name="entry">Entry to resolve.</param>
		/// <param name="columns">Columns to resolve it against.</param>
		/// <returns>The clause and whatever was wrong with the entry.</returns>
		/// <exception cref="ArgumentNullException"><paramref name="columns"/> is null.</exception>
		public static FilterEntryResult<T> ToClause<T>(
			this FilterEntry entry,
			IReadOnlyList<TableColumn<T>> columns
		) =>
			ToClause(new[] { entry }, columns);

		/// <summary>
		/// Resolves one entry, recording why if it will not.
		/// </summary>
		/// <typeparam name="T">Row type the clause tests.</typeparam>
		/// <param name="entry">Entry to resolve.</param>
		/// <param name="columns">Columns to resolve it against.</param>
		/// <param name="issues">Collected failures.</param>
		/// <returns>The clause, or null.</returns>
		private static FilterClause<T>? Resolve<T>(
			FilterEntry entry,
			IReadOnlyList<TableColumn<T>> columns,
			List<FilterIssue> issues)
		{
			var column = Find(entry.ColumnKey, columns);
			if (column == null)
			{
				issues.Add(new FilterIssue(
					entry,
					FilterIssueKind.UnknownColumn,
					$"No filterable column is keyed '{entry.ColumnKey}'."));

				return null;
			}

			var op = column.FilterSupport!.Find(entry.Operator);
			if (op == null)
			{
				issues.Add(new FilterIssue(
					entry,
					FilterIssueKind.UnknownOperator,
					$"'{entry.ColumnKey}' does not offer '{entry.Operator}'."));

				return null;
			}

			var values = entry.Values ?? Array.Empty<object?>();
			if (values.Count != op.Values.Count)
			{
				issues.Add(new FilterIssue(
					entry,
					FilterIssueKind.WrongValueCount,
					$"'{entry.Operator}' takes {op.Values.Count} value(s), not {values.Count}."));

				return null;
			}

			try
			{
				return op.CreateClause(values);
			}
			catch (Exception error) when (
				error is FormatException or InvalidCastException or ArgumentException or OverflowException)
			{
				// Only the conversions a value can fail: anything else is the operator's own bug and has no
				// business being reported as bad data.
				issues.Add(new FilterIssue(entry, FilterIssueKind.BadValue, error.Message));

				return null;
			}
		}

		/// <summary>The filterable column answering to a key.</summary>
		/// <typeparam name="T">Row type.</typeparam>
		/// <param name="key">Key to look for.</param>
		/// <param name="columns">Columns to search.</param>
		/// <returns>The column, or null.</returns>
		private static TableColumn<T>? Find<T>(string key, IReadOnlyList<TableColumn<T>> columns)
		{
			for (var i = 0; i < columns.Count; i++)
			{
				if (columns[i].IsFilterable
					&& string.Equals(columns[i].RemoteKey, key, StringComparison.Ordinal))
				{
					return columns[i];
				}
			}

			return null;
		}
	}
}
