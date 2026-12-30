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

		/// <summary>
		/// On commit, a filter is edited without the source hearing about it. The per-property events mean
		/// "edited"; the composite one means "applied", and under this mode the two stop coinciding.
		/// </summary>
		[Test]
		public void OnCommitHoldsAFilterBackUntilItIsCommitted()
		{
			var table = MakeTable(out var desktop);
			var level = (TableColumn<Entry, int>)table.Columns[1];
			var edits = 0;
			var applications = 0;

			table.FilterApply = FilterApplyMode.OnCommit;
			table.FilterChanged += (_, _) => edits++;
			table.EffectiveFilterChanged += (_, _) => applications++;

			table.Filter = level.Less(5);
			desktop.Render();

			Assert.AreEqual(20, table.RowCount, "the source was given a filter nobody committed");
			Assert.IsTrue(table.HasPendingFilter);
			Assert.AreEqual(1, edits);
			Assert.AreEqual(0, applications, "an uncommitted edit reported itself as applied");

			table.CommitFilter();
			desktop.Render();

			Assert.AreEqual(5, table.RowCount);
			Assert.IsFalse(table.HasPendingFilter);
			Assert.AreEqual(1, applications);
		}

		/// <summary>Several edits commit as one.</summary>
		[Test]
		public void EditsAccumulateIntoOneApplication()
		{
			var table = MakeTable(out var desktop);
			var level = (TableColumn<Entry, int>)table.Columns[1];

			table.FilterApply = FilterApplyMode.OnCommit;

			table.Filter = level.Less(15);
			table.BaseFilter = level.GreaterOrEqual(5);
			table.FreeText.Value = "row 1";
			desktop.Render();

			Assert.AreEqual(20, table.RowCount);

			table.CommitFilter();
			desktop.Render();

			Assert.AreEqual(5, table.RowCount, "rows 10 to 14: levels 5 to 14 that also contain 'row' and '1'");
		}

		/// <summary>Committing nothing does nothing, rather than restarting the query for no reason.</summary>
		[Test]
		public void CommittingNothingIsNotAnApplication()
		{
			var table = MakeTable(out _);
			var applications = 0;

			table.FilterApply = FilterApplyMode.OnCommit;
			table.EffectiveFilterChanged += (_, _) => applications++;

			table.CommitFilter();

			Assert.AreEqual(0, applications);
			Assert.IsFalse(table.HasPendingFilter);
		}

		/// <summary>Going back to live applies what was waiting, so nothing is left stranded.</summary>
		[Test]
		public void LeavingCommitModeAppliesWhatWasWaiting()
		{
			var table = MakeTable(out var desktop);
			var level = (TableColumn<Entry, int>)table.Columns[1];

			table.FilterApply = FilterApplyMode.OnCommit;
			table.Filter = level.Less(5);
			desktop.Render();
			Assert.AreEqual(20, table.RowCount);

			table.FilterApply = FilterApplyMode.Live;
			desktop.Render();

			Assert.AreEqual(5, table.RowCount);
			Assert.IsFalse(table.HasPendingFilter);
		}

		/// <summary>Live is the default and nothing is ever pending under it.</summary>
		[Test]
		public void LiveAppliesAsChangesAreMade()
		{
			var table = MakeTable(out var desktop);
			var level = (TableColumn<Entry, int>)table.Columns[1];

			Assert.AreEqual(FilterApplyMode.Live, table.FilterApply);

			table.Filter = level.Less(5);
			desktop.Render();

			Assert.AreEqual(5, table.RowCount);
			Assert.IsFalse(table.HasPendingFilter);
		}

		/// <summary>
		/// A selection is keyed, so it survives a filter on its own. Clearing it is the simpler contract
		/// when a selection drives an action, and off is what AG Grid does.
		/// </summary>
		[Test]
		public void AFilterClearsTheSelectionOnlyWhenAsked()
		{
			var table = MakeTable(out var desktop);
			var level = (TableColumn<Entry, int>)table.Columns[1];

			table.RowSelection.Mode = TableSelectionMode.Multi;
			table.Select(0);
			table.Select(1);
			desktop.Render();
			Assert.AreEqual(2, table.Selection.Count);

			table.Filter = level.Less(15);
			desktop.Render();
			Assert.AreEqual(2, table.Selection.Count, "the selection went without being asked to");

			table.RowSelection.ClearOnFilter = true;
			table.Filter = level.Less(10);
			desktop.Render();

			Assert.AreEqual(TableSelectionState.None, table.SelectionState);
		}

		/// <summary>
		/// An inverted selection goes whatever the setting says: it means "everything except these", and
		/// what everything means has just changed under it.
		/// </summary>
		[Test]
		public void AnInvertedSelectionNeverSurvivesAFilter()
		{
			var table = MakeTable(out var desktop);
			var level = (TableColumn<Entry, int>)table.Columns[1];

			table.RowSelection.Mode = TableSelectionMode.Multi;
			table.RowSelection.ClearOnFilter = false;
			table.SelectAll();
			desktop.Render();
			Assert.AreEqual(TableSelectionState.All, table.SelectionState);

			table.Filter = level.Less(15);
			desktop.Render();

			Assert.AreEqual(TableSelectionState.None, table.SelectionState);
		}

		/// <summary>An uncommitted edit has not filtered anything, so it has no business clearing.</summary>
		[Test]
		public void AnUncommittedEditDoesNotClearTheSelection()
		{
			var table = MakeTable(out var desktop);
			var level = (TableColumn<Entry, int>)table.Columns[1];

			table.RowSelection.Mode = TableSelectionMode.Multi;
			table.RowSelection.ClearOnFilter = true;
			table.FilterApply = FilterApplyMode.OnCommit;
			table.Select(0);
			desktop.Render();

			table.Filter = level.Less(5);
			Assert.AreNotEqual(TableSelectionState.None, table.SelectionState);

			table.CommitFilter();
			Assert.AreEqual(TableSelectionState.None, table.SelectionState);
		}
	}
}
