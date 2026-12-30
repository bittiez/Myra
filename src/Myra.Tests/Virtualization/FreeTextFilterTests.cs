using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Myra.Graphics2D.UI;
using Myra.Graphics2D.UI.Virtualization;
using NUnit.Framework;

namespace Myra.Tests.Virtualization
{
	/// <summary>
	/// The search box over several columns. Nothing here ever tests a row - the search builds a clause, so
	/// it reaches a source the same way every other filter does.
	/// </summary>
	[TestFixture]
	public class FreeTextFilterTests
	{
		private static List<Entry> Rows() =>
			new List<Entry>
			{
				Columns.Row("The Boat", 1),
				Columns.Row("A Cart", 2),
				Columns.Row("Boat Cart", 3),
				Columns.Row("Neither", 4)
			};

		private static VirtualTable<Entry> MakeTable(out Desktop desktop)
		{
			var table = new VirtualTable<Entry>
			{
				RowSizing = RowSizing.Pixels(20),
				Overscan = 0,
				Source = new InMemoryRowSource<Entry>(Rows())
			};

			table.Columns.Add(TableColumn.Text<Entry>("Name", e => e.Name, remoteKey: "name"));
			table.Columns.Add(TableColumn.Text<Entry>("Note", e => e.Note, remoteKey: "note"));
			table.Columns.Add(TableColumn.Number<Entry, int>("Level", e => e.Level, remoteKey: "level"));

			var root = new Panel { Width = 300, Height = 200 };
			root.Widgets.Add(table);

			desktop = new Desktop
			{
				BoundsFetcher = () => new Rectangle(0, 0, 300, 200),
				Root = root
			};
			desktop.Render();

			return table;
		}

		[Test]
		public void AnEmptySearchKeepsEveryRow()
		{
			var table = MakeTable(out var desktop);

			Assert.IsNull(table.EffectiveFilter);

			table.FreeText.Value = "   ";
			desktop.Render();

			Assert.AreEqual(4, table.RowCount, "whitespace alone narrowed the table");
		}

		[Test]
		public void ASearchNarrowsTheRows()
		{
			var table = MakeTable(out var desktop);

			table.FreeText.Value = "boat";
			desktop.Render();

			Assert.AreEqual(2, table.RowCount);
		}

		/// <summary>Every term must be found, in any one column.</summary>
		[Test]
		public void EveryTermHasToBeFound()
		{
			var table = MakeTable(out var desktop);

			table.FreeText.Value = "boat cart";
			desktop.Render();

			Assert.AreEqual(1, table.RowCount, "the terms were ORed, not ANDed");
		}

		/// <summary>
		/// A term matches any one column, but not across the join between two - which is what joining a
		/// row's values into one string would allow.
		/// </summary>
		[Test]
		public void ATermMatchesOneColumnAtATime()
		{
			var rows = new List<Entry>
			{
				new Entry { Name = "sal", Note = "mon", Level = 1 }
			};

			var table = MakeTable(out var desktop);
			table.Source = new InMemoryRowSource<Entry>(rows);
			desktop.Render();

			table.FreeText.Value = "salmon";
			desktop.Render();

			Assert.AreEqual(0, table.RowCount, "a term spanned two columns");
		}

		[Test]
		public void TheColumnsSearchedCanBeNamed()
		{
			var table = MakeTable(out var desktop);
			var note = (TextColumn<Entry>)table.Columns[1];

			table.FreeText.Columns = new[] { note };
			table.FreeText.Value = "boat";
			desktop.Render();

			Assert.AreEqual(0, table.RowCount, "a column that was not named was searched anyway");
		}

		/// <summary>A column that opted out of filtering is not searched either.</summary>
		[Test]
		public void AColumnThatOptedOutIsNotSearched()
		{
			var table = MakeTable(out var desktop);

			((TextColumn<Entry>)table.Columns[0]).FilterSupport = null;
			table.FreeText.Value = "boat";
			desktop.Render();

			Assert.AreEqual(0, table.RowCount);
		}

		[Test]
		public void TheOperatorAndParserAreTheConsumersToChoose()
		{
			var table = MakeTable(out var desktop);

			table.FreeText.Op = TextOp.StartsWith;
			table.FreeText.Value = "boat";
			desktop.Render();

			Assert.AreEqual(1, table.RowCount, "only one row starts with it");

			table.FreeText.Op = TextOp.Contains;
			table.FreeText.Parser = value => value.Split(',', StringSplitOptions.RemoveEmptyEntries);
			table.FreeText.Value = "boat,cart";
			desktop.Render();

			Assert.AreEqual(1, table.RowCount, "the comma split did not take");
		}

		/// <summary>
		/// The builder is handed terms and columns and returns a clause - it never sees a row, which is
		/// what lets a search reach a source that holds rows this process has never loaded.
		/// </summary>
		[Test]
		public void TheClauseBuilderCanBeReplaced()
		{
			var table = MakeTable(out var desktop);
			var seen = new List<FreeTextContext<Entry>>();

			table.FreeText.ClauseBuilder = context =>
			{
				seen.Add(context);

				return context.Columns[0].Equal(context.Terms[0]);
			};

			table.FreeText.Value = "Neither";
			desktop.Render();

			Assert.AreEqual(1, seen.Count);
			CollectionAssert.AreEqual(new[] { "Neither" }, seen[0].Terms);
			Assert.AreEqual(TextOp.Contains, seen[0].Op);
			Assert.AreEqual(1, table.RowCount);
		}

		/// <summary>A builder declining to build searches nothing.</summary>
		[Test]
		public void AClauseBuilderCanDecline()
		{
			var table = MakeTable(out var desktop);

			table.FreeText.ClauseBuilder = _ => null;
			table.FreeText.Value = "boat";
			desktop.Render();

			Assert.IsNull(table.EffectiveFilter);
			Assert.AreEqual(4, table.RowCount);
		}

		/// <summary>The search is a third input, ANDed with the other two.</summary>
		[Test]
		public void TheSearchComposesWithTheOtherFilters()
		{
			var table = MakeTable(out var desktop);
			var level = (TableColumn<Entry, int>)table.Columns[2];

			table.BaseFilter = level.GreaterOrEqual(2);
			table.Filter = level.LessOrEqual(3);
			table.FreeText.Value = "cart";
			desktop.Render();

			Assert.AreEqual(2, table.RowCount);

			table.FreeText.Value = "boat";
			desktop.Render();

			Assert.AreEqual(1, table.RowCount, "the search did not narrow what the others left");
		}

		/// <summary>Typing is a filter change like any other, and the composite event says so.</summary>
		[Test]
		public void TypingRaisesTheCompositeEventOnly()
		{
			var table = MakeTable(out _);
			var filterChanges = 0;
			var effectiveChanges = 0;

			table.FilterChanged += (_, _) => filterChanges++;
			table.EffectiveFilterChanged += (_, _) => effectiveChanges++;

			table.FreeText.Value = "boat";

			Assert.AreEqual(0, filterChanges, "a pane heard about a search box it does not own");
			Assert.AreEqual(1, effectiveChanges);

			table.FreeText.Value = "boat";
			Assert.AreEqual(1, effectiveChanges, "an unchanged search was reported anyway");
		}

		[Test]
		public void ASearchClauseNeedsColumnsAndTerms()
		{
			var column = Columns.Name();

			Assert.Throws<ArgumentException>(
				() => new FreeTextClause<Entry>(Array.Empty<TextColumn<Entry>>(), new[] { "a" }, TextOp.Contains));
			Assert.Throws<ArgumentException>(
				() => new FreeTextClause<Entry>(new[] { column }, Array.Empty<string>(), TextOp.Contains));
			Assert.Throws<ArgumentNullException>(
				() => new FreeTextClause<Entry>(null, new[] { "a" }, TextOp.Contains));
			Assert.Throws<ArgumentNullException>(() => new FreeTextFilter<Entry>().Value = null);
		}
	}
}
