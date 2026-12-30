#nullable enable

using System;
using System.Collections.Generic;

namespace Myra.Graphics2D.UI.Virtualization
{
	/// <summary>
	/// One row of a filtering UI: a column, a test it offers, and the values typed into it. The shape a
	/// pane edits and a consumer stores, as opposed to <see cref="FilterClause{T}"/>, which is what the
	/// table runs.
	/// </summary>
	/// <param name="ColumnKey">The column's <see cref="TableColumn{T}.RemoteKey"/>.</param>
	/// <param name="Operator">
	/// A <see cref="FilterOperator{T}.Name"/> that column offers. <see cref="FilterOperators"/> names the
	/// built-in ones.
	/// </param>
	/// <param name="Values">
	/// One per entry in the operator's <see cref="FilterOperator{T}.Values"/>, as a UI collected them -
	/// typically text, which the column converts.
	/// </param>
	/// <remarks>
	/// Flat on purpose: one entry per row, all of them ANDed. Both grids this follows keep their pane's
	/// model flat while their engine is a tree, because a per-column pane cannot render an arbitrary one.
	/// Anything that is not flat belongs in <see cref="VirtualTable{T}.BaseFilter"/>.
	/// <para>
	/// There is no way back from a clause to an entry, and deliberately none: a clause does not record
	/// which operator built it, so <c>between</c> and an <c>and</c> of two comparisons are the same thing
	/// once built. A UI restoring itself restores from entries.
	/// </para>
	/// </remarks>
	public readonly record struct FilterEntry(
		string ColumnKey,
		string Operator,
		IReadOnlyList<object?> Values
	)
	{
		/// <summary>An entry with no values, for a test that takes none.</summary>
		/// <param name="columnKey">The column's remote key.</param>
		/// <param name="operatorName">Name of the test.</param>
		/// <returns>The entry.</returns>
		public static FilterEntry Of(string columnKey, string operatorName) =>
			new FilterEntry(columnKey, operatorName, Array.Empty<object?>());

		/// <summary>An entry with one value.</summary>
		/// <param name="columnKey">The column's remote key.</param>
		/// <param name="operatorName">Name of the test.</param>
		/// <param name="value">The value.</param>
		/// <returns>The entry.</returns>
		public static FilterEntry Of(string columnKey, string operatorName, object? value) =>
			new FilterEntry(columnKey, operatorName, new[] { value });

		/// <summary>An entry with two values, for a range.</summary>
		/// <param name="columnKey">The column's remote key.</param>
		/// <param name="operatorName">Name of the test.</param>
		/// <param name="first">The first value.</param>
		/// <param name="second">The second value.</param>
		/// <returns>The entry.</returns>
		public static FilterEntry Of(string columnKey, string operatorName, object? first, object? second) =>
			new FilterEntry(columnKey, operatorName, new[] { first, second });
	}

	/// <summary>Why an entry could not be turned into a clause.</summary>
	public enum FilterIssueKind
	{
		/// <summary>No column answers to the entry's key, or the one that does cannot be filtered.</summary>
		UnknownColumn,

		/// <summary>The column does not offer that test.</summary>
		UnknownOperator,

		/// <summary>The test wants a different number of values.</summary>
		WrongValueCount,

		/// <summary>A value does not read as the column's type.</summary>
		BadValue
	}

	/// <summary>One entry that did not survive, and why.</summary>
	/// <param name="Entry">The entry.</param>
	/// <param name="Kind">What was wrong with it.</param>
	/// <param name="Detail">What to tell someone about it.</param>
	public readonly record struct FilterIssue(FilterEntry Entry, FilterIssueKind Kind, string Detail);

	/// <summary>What an entry list came to.</summary>
	/// <typeparam name="T">Row type the clause tests.</typeparam>
	public sealed class FilterEntryResult<T>
	{
		/// <summary>The entries ANDed, or null when none of them survived.</summary>
		public FilterClause<T>? Clause { get; }

		/// <summary>Entries that did not survive. Populated whatever the policy was.</summary>
		public IReadOnlyList<FilterIssue> Issues { get; }

		/// <summary>Whether every entry survived.</summary>
		public bool Ok => Issues.Count == 0;

		/// <summary>Creates a result.</summary>
		/// <param name="clause">The composed clause, or null.</param>
		/// <param name="issues">Entries that did not survive.</param>
		internal FilterEntryResult(FilterClause<T>? clause, IReadOnlyList<FilterIssue> issues)
		{
			Clause = clause;
			Issues = issues;
		}
	}

	/// <summary>What to do with an entry that cannot be turned into a clause.</summary>
	public enum UnknownEntryPolicy
	{
		/// <summary>Leave it out and report it. A stored view naming a dropped column still opens.</summary>
		Skip,

		/// <summary>Produce no clause at all, and report why.</summary>
		Fail
	}
}
