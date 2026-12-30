using System;
using System.Collections.Generic;
using Myra.Graphics2D.UI.Virtualization;
using NUnit.Framework;

namespace Myra.Tests.Virtualization
{
	/// <summary>
	/// Entries, the shape a filtering UI holds and a consumer stores, resolved against the columns they
	/// name.
	/// </summary>
	[TestFixture]
	public class FilterEntryTests
	{
		private static List<TableColumn<Entry>> MakeColumns() =>
			new List<TableColumn<Entry>> { Columns.Name(), Columns.Level(), Columns.Score() };

		private static Func<Entry, bool> Compile(FilterClause<Entry> clause) =>
			PredicateVisitor<Entry>.Compile(clause);

		[Test]
		public void AnEntryBecomesTheClauseItNames()
		{
			var result = FilterEntry.Of("name", FilterOperators.Contains, "boa").ToClause(MakeColumns());

			Assert.IsTrue(result.Ok);
			Assert.IsTrue(Compile(result.Clause!)(Columns.Row("The Boat")));
			Assert.IsFalse(Compile(result.Clause!)(Columns.Row("A Cart")));
		}

		/// <summary>Entries are ANDed, which is the flat model a pane edits.</summary>
		[Test]
		public void EntriesAreAnded()
		{
			var entries = new[]
			{
				FilterEntry.Of("name", FilterOperators.Contains, "boa"),
				FilterEntry.Of("level", FilterOperators.Between, "2", "8")
			};

			var result = FilterEntries.ToClause(entries, MakeColumns());

			Assert.IsTrue(result.Ok);
			Assert.IsTrue(Compile(result.Clause!)(Columns.Row("The Boat", 5)));
			Assert.IsFalse(Compile(result.Clause!)(Columns.Row("The Boat", 9)), "the second entry was dropped");
			Assert.IsFalse(Compile(result.Clause!)(Columns.Row("A Cart", 5)), "the first entry was dropped");
		}

		/// <summary>No entries is no filter, and nothing to complain about.</summary>
		[Test]
		public void NoEntriesIsNoClause()
		{
			var result = FilterEntries.ToClause(Array.Empty<FilterEntry>(), MakeColumns());

			Assert.IsNull(result.Clause);
			Assert.IsTrue(result.Ok);
		}

		/// <summary>Values arrive as a UI had them and the column converts; a test with none takes none.</summary>
		[Test]
		public void ValuesAreConvertedByTheColumn()
		{
			var typed = FilterEntry.Of("level", FilterOperators.Greater, 5).ToClause(MakeColumns());
			var text = FilterEntry.Of("level", FilterOperators.Greater, "5").ToClause(MakeColumns());
			var none = FilterEntry.Of("score", FilterOperators.IsNull).ToClause(MakeColumns());

			Assert.IsTrue(Compile(typed.Clause!)(Columns.Row(level: 7)));
			Assert.IsTrue(Compile(text.Clause!)(Columns.Row(level: 7)));
			Assert.IsTrue(Compile(none.Clause!)(Columns.Row(score: null)));
		}

		[Test]
		public void AnEntryNamingNothingIsReported()
		{
			var result = FilterEntries.ToClause(
				new[] { FilterEntry.Of("nope", FilterOperators.Contains, "x") },
				MakeColumns());

			Assert.IsFalse(result.Ok);
			Assert.IsNull(result.Clause);
			Assert.AreEqual(FilterIssueKind.UnknownColumn, result.Issues[0].Kind);
			Assert.AreEqual("nope", result.Issues[0].Entry.ColumnKey);
		}

		[Test]
		public void AnOperatorTheColumnDoesNotOfferIsReported()
		{
			var result = FilterEntries.ToClause(
				new[] { FilterEntry.Of("level", FilterOperators.Contains, "x") },
				MakeColumns());

			Assert.AreEqual(FilterIssueKind.UnknownOperator, result.Issues[0].Kind);
		}

		[Test]
		public void TheWrongNumberOfValuesIsReported()
		{
			var result = FilterEntries.ToClause(
				new[] { FilterEntry.Of("level", FilterOperators.Between, "2") },
				MakeColumns());

			Assert.AreEqual(FilterIssueKind.WrongValueCount, result.Issues[0].Kind);
		}

		/// <summary>A value the column cannot read is bad data, not an exception.</summary>
		[Test]
		public void AValueTheColumnCannotReadIsReported()
		{
			var result = FilterEntries.ToClause(
				new[] { FilterEntry.Of("level", FilterOperators.Greater, "not a number") },
				MakeColumns());

			Assert.AreEqual(FilterIssueKind.BadValue, result.Issues[0].Kind);
			Assert.IsNull(result.Clause);
		}

		/// <summary>
		/// Skip keeps what survived and says what did not, so a stored view naming a dropped column still
		/// opens. Fail keeps nothing.
		/// </summary>
		[Test]
		public void ThePolicyDecidesWhetherTheRestSurvives()
		{
			var entries = new[]
			{
				FilterEntry.Of("name", FilterOperators.Contains, "boa"),
				FilterEntry.Of("gone", FilterOperators.Contains, "x")
			};

			var skipped = FilterEntries.ToClause(entries, MakeColumns());
			var failed = FilterEntries.ToClause(entries, MakeColumns(), UnknownEntryPolicy.Fail);

			Assert.IsNotNull(skipped.Clause);
			Assert.IsTrue(Compile(skipped.Clause!)(Columns.Row("The Boat")));
			Assert.AreEqual(1, skipped.Issues.Count);

			Assert.IsNull(failed.Clause);
			Assert.AreEqual(1, failed.Issues.Count, "the failure is still reported, not just signalled");
		}

		/// <summary>A column that opted out of filtering cannot be named by an entry.</summary>
		[Test]
		public void AColumnThatOptedOutCannotBeNamed()
		{
			var columns = MakeColumns();
			columns[0].FilterSupport = null;

			var result = FilterEntry.Of("name", FilterOperators.Contains, "boa").ToClause(columns);

			Assert.AreEqual(FilterIssueKind.UnknownColumn, result.Issues[0].Kind);
		}

		[Test]
		public void EntriesAndColumnsAreRequired()
		{
			Assert.Throws<ArgumentNullException>(() => FilterEntries.ToClause(null, MakeColumns()));
			Assert.Throws<ArgumentNullException>(
				() => FilterEntries.ToClause(Array.Empty<FilterEntry>(), (IReadOnlyList<TableColumn<Entry>>)null));
		}
	}
}
