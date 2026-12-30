using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Myra.Graphics2D.UI;
using Myra.Graphics2D.UI.Virtualization;
using NUnit.Framework;

namespace Myra.Tests.Virtualization
{
	/// <summary>
	/// The table's filter surface: the two inputs, what the source is handed, and what a reader can ask
	/// back about one column.
	/// </summary>
	[TestFixture]
	public class VirtualTableFilterApiTests
	{
		private static List<Entry> MakeRows()
		{
			var rows = new List<Entry>();
			for (var i = 0; i < 20; i++)
			{
				rows.Add(Columns.Row("row " + i, i));
			}

			return rows;
		}

		private static VirtualTable<Entry> MakeTable(out Desktop desktop)
		{
			var table = new VirtualTable<Entry>
			{
				RowSizing = RowSizing.Pixels(20),
				Overscan = 0,
				Source = new InMemoryRowSource<Entry>(MakeRows())
			};

			table.Columns.Add(TableColumn.Text<Entry>("Name", e => e.Name, remoteKey: "name"));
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
		public void TheEffectiveFilterIsTheTwoInputsTogether()
		{
			var table = MakeTable(out _);
			var level = (TableColumn<Entry, int>)table.Columns[1];

			Assert.IsNull(table.EffectiveFilter, "neither input is set");

			table.BaseFilter = level.GreaterOrEqual(5);
			Assert.AreSame(table.BaseFilter, table.EffectiveFilter, "one input alone is the whole filter");

			table.Filter = level.Less(15);
			Assert.IsInstanceOf<AndClause<Entry>>(table.EffectiveFilter);

			table.BaseFilter = null;
			Assert.AreSame(table.Filter, table.EffectiveFilter);
		}

		/// <summary>Composed once and kept, or a source comparing filters would see a new one each pass.</summary>
		[Test]
		public void TheEffectiveFilterIsTheSameObjectUntilSomethingMoves()
		{
			var table = MakeTable(out _);
			var level = (TableColumn<Entry, int>)table.Columns[1];

			table.BaseFilter = level.GreaterOrEqual(5);
			table.Filter = level.Less(15);

			var first = table.EffectiveFilter;

			Assert.AreSame(first, table.EffectiveFilter);

			table.Filter = level.Less(10);
			Assert.AreNotSame(first, table.EffectiveFilter);
		}

		/// <summary>
		/// Three properties, three events. The pane's event must not fire for a filter the pane cannot see.
		/// </summary>
		[Test]
		public void EachInputRaisesItsOwnEventAndTheCompositeOne()
		{
			var table = MakeTable(out _);
			var level = (TableColumn<Entry, int>)table.Columns[1];

			var baseChanges = 0;
			var filterChanges = 0;
			var effectiveChanges = 0;

			table.BaseFilterChanged += (_, _) => baseChanges++;
			table.FilterChanged += (_, _) => filterChanges++;
			table.EffectiveFilterChanged += (_, _) => effectiveChanges++;

			table.BaseFilter = level.GreaterOrEqual(5);

			Assert.AreEqual(1, baseChanges);
			Assert.AreEqual(0, filterChanges, "a pane heard about a filter it cannot see");
			Assert.AreEqual(1, effectiveChanges);

			table.Filter = level.Less(15);

			Assert.AreEqual(1, baseChanges);
			Assert.AreEqual(1, filterChanges);
			Assert.AreEqual(2, effectiveChanges);

			table.Filter = table.Filter;
			Assert.AreEqual(1, filterChanges, "an unchanged filter was reported anyway");
		}

		/// <summary>Both inputs reach the rows, not just the one a pane wrote.</summary>
		[Test]
		public void BothInputsNarrowTheRows()
		{
			var table = MakeTable(out var desktop);
			var level = (TableColumn<Entry, int>)table.Columns[1];

			table.BaseFilter = level.GreaterOrEqual(5);
			desktop.Render();
			Assert.AreEqual(15, table.RowCount);

			table.Filter = level.Less(10);
			desktop.Render();
			Assert.AreEqual(5, table.RowCount, "the two were not ANDed on the way to the source");
		}

		[Test]
		public void AColumnsOwnClausesCanBeFoundAgain()
		{
			var table = MakeTable(out _);
			var name = (TextColumn<Entry>)table.Columns[0];
			var level = (TableColumn<Entry, int>)table.Columns[1];

			var contains = name.Contains("row 1");
			var low = level.GreaterOrEqual(5);
			var high = level.Less(15);

			table.BaseFilter = low;
			table.Filter = contains & high;

			CollectionAssert.AreEqual(new[] { contains }, table.ClausesFor(name));
			CollectionAssert.AreEquivalent(new FilterClause<Entry>[] { low, high }, table.ClausesFor(level));
		}

		/// <summary>A column nothing tests has no clauses, and the question is legal to ask.</summary>
		[Test]
		public void AnUnfilteredColumnHasNoClauses()
		{
			var table = MakeTable(out _);
			var name = (TextColumn<Entry>)table.Columns[0];

			CollectionAssert.IsEmpty(table.ClausesFor(name));

			table.Filter = ((TableColumn<Entry, int>)table.Columns[1]).Less(5);
			CollectionAssert.IsEmpty(table.ClausesFor(name));

			Assert.Throws<ArgumentNullException>(() => table.ClausesFor(null));
		}

		/// <summary>Leaves are found however deep the tree puts them.</summary>
		[Test]
		public void ClausesAreFoundUnderAnyComposition()
		{
			var table = MakeTable(out _);
			var level = (TableColumn<Entry, int>)table.Columns[1];
			var inner = level.Equal(3);

			table.Filter = !(inner | level.Equal(4));

			Assert.AreEqual(2, table.ClausesFor(level).Count, "a nested leaf was missed");
			CollectionAssert.Contains(table.ClausesFor(level), inner);
		}

		/// <summary>
		/// An error the table could not have seen still shows its error content, and clears again.
		/// </summary>
		[Test]
		public void AnErrorCanBeDrivenFromOutside()
		{
			var table = MakeTable(out var desktop);
			var fetchFailures = 0;
			var states = new List<TableState>();

			table.FetchFailed += (_, _) => fetchFailures++;
			table.StateChanged += (_, args) => states.Add(args.NewValue);

			Assert.AreEqual(TableState.Rows, table.State);

			table.ShowError(new InvalidOperationException("bad filter"));
			desktop.Render();

			Assert.AreEqual(TableState.Error, table.State);
			Assert.AreEqual(0, fetchFailures, "nothing fetched, so nothing failed to");
			CollectionAssert.Contains(states, TableState.Error);

			table.ClearError();
			desktop.Render();

			Assert.AreEqual(TableState.Rows, table.State);
			Assert.Throws<ArgumentNullException>(() => table.ShowError(null));
		}
	}
}
