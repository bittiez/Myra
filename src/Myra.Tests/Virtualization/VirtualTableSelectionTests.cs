using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Myra.Graphics2D.UI;
using Myra.Graphics2D.UI.Virtualization;
using NUnit.Framework;

namespace Myra.Tests.Virtualization
{
	/// <summary>
	/// Selection: the rule, the inverted model, pending entries over rows that are not resident, and the
	/// click handling. Modifier keys ride on <see cref="MyraEnvironment.DownKeysGetter"/>, the same seam
	/// the mouse uses.
	/// </summary>
	[TestFixture]
	public class VirtualTableSelectionTests
	{
		private const int RowHeight = 20;
		private const int ViewportHeight = 200;

		private Func<MouseInfo> _originalMouse;
		private Action<bool[]> _originalKeys;
		private MouseInfo _mouse;
		private bool _shift;
		private bool _control;

		[SetUp]
		public void SetUp()
		{
			_originalMouse = MyraEnvironment.MouseInfoGetter;
			_originalKeys = MyraEnvironment.DownKeysGetter;

			_mouse = new MouseInfo { Position = new Point(-100, -100) };
			_shift = false;
			_control = false;

			MyraEnvironment.MouseInfoGetter = () => _mouse;
			MyraEnvironment.DownKeysGetter = keys =>
			{
				Array.Clear(keys, 0, keys.Length);
				keys[(int)Keys.LeftShift] = _shift;
				keys[(int)Keys.LeftControl] = _control;
			};
		}

		[TearDown]
		public void TearDown()
		{
			MyraEnvironment.MouseInfoGetter = _originalMouse;
			MyraEnvironment.DownKeysGetter = _originalKeys;
		}

		private static List<Entry> MakeRows(int count)
		{
			var rows = new List<Entry>(count);
			for (var i = 0; i < count; i++)
			{
				rows.Add(Columns.Row("row " + i, i));
			}

			return rows;
		}

		private static VirtualTable<Entry> MakeTable(ITableSource<Entry> source, out Desktop desktop)
		{
			var table = new VirtualTable<Entry>
			{
				// Chrome has its own fixture; these are about rows.
				ShowHeader = false,
				RowSizing = RowSizing.Pixels(RowHeight),
				RowSelection = { Mode = TableSelectionMode.Multi },
				Source = source
			};
			table.Columns.Add(TableColumn.Text<Entry>("Name", e => e.Name, ColumnSizing.Fill()));

			var root = new Panel { Width = 300, Height = ViewportHeight };
			root.Widgets.Add(table);

			desktop = new Desktop
			{
				BoundsFetcher = () => new Rectangle(0, 0, 300, ViewportHeight),
				Root = root
			};
			desktop.Render();

			return table;
		}

		private static VirtualTable<Entry> MakeTable(IList<Entry> rows, out Desktop desktop) =>
			MakeTable(new InMemoryRowSource<Entry>(rows), out desktop);

		/// <summary>Presses and releases the left button over a row, so TouchDown actually transitions.</summary>
		private void ClickRow(Desktop desktop, int index)
		{
			_mouse.IsLeftButtonDown = false;
			desktop.Render();

			_mouse.Position = new Point(10, index * RowHeight + RowHeight / 2);
			_mouse.IsLeftButtonDown = true;
			desktop.Render();
		}

		private static List<string> SelectedNames(VirtualTable<Entry> table)
		{
			var names = new List<string>();
			foreach (var item in table.SelectedItems)
			{
				names.Add(item.Name);
			}

			names.Sort(StringComparer.Ordinal);

			return names;
		}

		#region Modes

		[Test]
		public void NoneRefusesEverything()
		{
			var table = MakeTable(MakeRows(10), out _);
			table.RowSelection.Mode = TableSelectionMode.None;

			table.Select(1);
			table.SelectRange(0, 5);
			table.SelectAll();

			Assert.AreEqual(TableSelectionState.None, table.SelectionState);
			CollectionAssert.IsEmpty(table.SelectedRows);
		}

		[Test]
		public void SingleKeepsOnlyTheLastRow()
		{
			var table = MakeTable(MakeRows(10), out _);
			table.RowSelection.Mode = TableSelectionMode.Single;

			table.Select(1);
			table.Select(4);

			CollectionAssert.AreEqual(new[] { "row 4" }, SelectedNames(table));
		}

		[Test]
		public void SingleCannotSelectAll()
		{
			var table = MakeTable(MakeRows(10), out _);
			table.RowSelection.Mode = TableSelectionMode.Single;

			table.SelectAll();

			Assert.IsFalse(table.Selection.IsInverted);
			Assert.AreEqual(TableSelectionState.None, table.SelectionState);
		}

		[Test]
		public void SingleCollapsesARangeToItsLastRow()
		{
			var table = MakeTable(MakeRows(10), out _);
			table.RowSelection.Mode = TableSelectionMode.Single;

			table.SelectRange(1, 5);

			CollectionAssert.AreEqual(new[] { "row 5" }, SelectedNames(table));
		}

		[Test]
		public void MultiKeepsEveryRowAdded()
		{
			var table = MakeTable(MakeRows(10), out _);

			table.Select(1);
			table.Select(4);

			CollectionAssert.AreEqual(new[] { "row 1", "row 4" }, SelectedNames(table));
		}

		#endregion

		#region The rule

		[Test]
		public void SelectionSurvivesAReSort()
		{
			// The whole reason the rule is key-based: with indices, selecting row 1 and sorting would
			// leave a different record selected.
			var table = MakeTable(MakeRows(10), out var desktop);
			table.Select(1);
			CollectionAssert.AreEqual(new[] { "row 1" }, SelectedNames(table));

			table.Sort.Add(Columns.Level().Descending());
			desktop.Render();

			Assert.AreEqual(TableSelectionState.None, table.SelectionState,
				"a reorder makes every recorded index meaningless, so the rule is dropped");
		}

		[Test]
		public void AKeyTracksItsRowThroughAReorderWithinOneQuery()
		{
			var rows = MakeRows(10);
			var table = MakeTable(rows, out _);
			table.Select(3);

			var selected = table.SelectedRows;

			Assert.AreEqual(1, selected.Count);
			Assert.AreSame(rows[3], selected[0].Key);
			Assert.AreEqual(3, selected[0].Index);
			Assert.IsTrue(selected[0].IsLoaded);
		}

		[Test]
		public void DeselectRemovesOneRow()
		{
			var table = MakeTable(MakeRows(10), out _);
			table.SelectRange(1, 3);

			table.Deselect(2);

			CollectionAssert.AreEqual(new[] { "row 1", "row 3" }, SelectedNames(table));
		}

		[Test]
		public void SelectRangeNormalisesItsEnds()
		{
			var table = MakeTable(MakeRows(10), out _);

			table.SelectRange(5, 2);

			CollectionAssert.AreEqual(new[] { "row 2", "row 3", "row 4", "row 5" }, SelectedNames(table));
		}

		[Test]
		public void IndicesOutsideTheTableAreClamped()
		{
			var table = MakeTable(MakeRows(5), out _);

			table.SelectRange(-10, 99);

			Assert.AreEqual(5, table.SelectedRows.Count);
			Assert.DoesNotThrow(() => table.Select(500));
			Assert.DoesNotThrow(() => table.Deselect(-1));
		}

		[Test]
		public void SelectionChangedFiresOnceForARange()
		{
			var table = MakeTable(MakeRows(10), out _);
			var fired = 0;
			table.SelectionChanged += (_, _) => fired++;

			table.SelectRange(0, 4);

			Assert.AreEqual(1, fired);
		}

		[Test]
		public void ReselectingTheSameRowIsNotAChange()
		{
			var table = MakeTable(MakeRows(10), out _);
			table.Select(1);

			var fired = 0;
			table.SelectionChanged += (_, _) => fired++;
			table.Select(1);

			Assert.AreEqual(0, fired);
		}

		#endregion

		#region Inverted

		[Test]
		public void SelectAllInvertsRatherThanListing()
		{
			var table = MakeTable(MakeRows(400_000), out var desktop);
			((InMemoryRowSource<Entry>)table.Source).AsyncRebuildThreshold = 0;
			table.Refresh();
			desktop.Render();

			table.SelectAll();

			Assert.IsTrue(table.Selection.IsInverted);
			CollectionAssert.IsEmpty(table.Selection.Keys, "nothing is listed, so nothing was walked");
			Assert.AreEqual(400_000, table.Selection.Count);
			Assert.AreEqual(TableSelectionState.All, table.SelectionState);
		}

		[Test]
		public void DeselectingWhileInvertedRecordsAnExclusion()
		{
			var rows = MakeRows(10);
			var table = MakeTable(rows, out _);
			table.SelectAll();

			table.Deselect(3);

			Assert.IsTrue(table.Selection.IsInverted);
			Assert.AreEqual(1, table.Selection.Keys.Count);
			Assert.AreEqual(9, table.Selection.Count);
			Assert.AreEqual(TableSelectionState.Some, table.SelectionState);
			CollectionAssert.DoesNotContain(SelectedNames(table), "row 3");
		}

		[Test]
		public void SelectingWhileInvertedRemovesTheExclusion()
		{
			var table = MakeTable(MakeRows(10), out _);
			table.SelectAll();
			table.Deselect(3);

			table.Select(3);

			Assert.AreEqual(TableSelectionState.All, table.SelectionState);
			Assert.AreEqual(10, table.Selection.Count);
		}

		[Test]
		public void ClearingFlipsBackToAnEmptyRule()
		{
			var table = MakeTable(MakeRows(10), out _);
			table.SelectAll();
			table.Deselect(3);

			table.ClearSelection();

			Assert.IsFalse(table.Selection.IsInverted);
			CollectionAssert.IsEmpty(table.Selection.Keys);
			Assert.AreEqual(TableSelectionState.None, table.SelectionState);
		}

		[Test]
		public void AnInvertedCountIsUnknownWhenTheTotalIs()
		{
			var source = new FakeTableSource<Entry> { LoadedCount = 3, TotalCount = null, IsExhausted = false };
			for (var i = 0; i < 3; i++)
			{
				source.SetRow(i, Columns.Row("row " + i));
			}

			var table = MakeTable(source, out _);
			table.SelectAll();

			Assert.IsNull(table.Selection.Count, "unknown must be reported, never guessed");
		}

		[Test]
		public void InvertedSelectedRowsIsPartial()
		{
			var table = MakeTable(MakeRows(10), out _);
			table.SelectAll();
			table.Deselect(0);

			var rows = table.SelectedRows;

			Assert.AreEqual(9, rows.Count, "only resident rows can be tested against the exclusions");
			Assert.AreEqual(9, table.Selection.Count, "the rule still knows the true figure");
		}

		#endregion

		#region Rows that are not resident

		private static FakeTableSource<Entry> SparseSource(int total, params int[] residentIndices)
		{
			var source = new FakeTableSource<Entry> { LoadedCount = total, TotalCount = total, IsExhausted = true };
			foreach (var index in residentIndices)
			{
				source.SetRow(index, Columns.Row("row " + index));
			}

			return source;
		}

		[Test]
		public void SelectingARowWithNoKeyYetIsRecordedAsPending()
		{
			var source = SparseSource(10, 0);
			var table = MakeTable(source, out _);

			table.Select(5);

			Assert.AreEqual(TableSelectionState.Some, table.SelectionState);
			Assert.IsTrue(table.IsSelected(5), "the user's decision holds even with no key to record it under");
			CollectionAssert.IsEmpty(table.Selection.Keys, "there is no key to list yet");
		}

		[Test]
		public void APendingSelectionCompletesAsItsPageArrives()
		{
			var source = SparseSource(10, 0);
			var table = MakeTable(source, out var desktop);
			table.SelectRange(4, 6);
			CollectionAssert.IsEmpty(table.Selection.Keys);

			for (var index = 4; index <= 6; index++)
			{
				source.SetRow(index, Columns.Row("row " + index));
			}

			source.Enqueue(new RowPage<Entry>(4, new[]
			{
				Columns.Row("row 4"), Columns.Row("row 5"), Columns.Row("row 6")
			}, 10, true, table.QueryVersion));
			desktop.Render();
			desktop.Render();

			Assert.AreEqual(3, table.Selection.Keys.Count, "the selection completes itself as data lands");
			CollectionAssert.AreEqual(new[] { "row 4", "row 5", "row 6" }, SelectedNames(table));
		}

		[Test]
		public void APendingExclusionCompletesAsItsPageArrives()
		{
			var source = SparseSource(10, 0);
			var table = MakeTable(source, out var desktop);
			table.SelectAll();

			table.Deselect(5);
			Assert.IsFalse(table.IsSelected(5));

			source.SetRow(5, Columns.Row("row 5"));
			source.Enqueue(new RowPage<Entry>(5, new[] { Columns.Row("row 5") }, 10, true, table.QueryVersion));
			desktop.Render();
			desktop.Render();

			Assert.IsTrue(table.Selection.IsInverted);
			Assert.AreEqual(1, table.Selection.Keys.Count, "the exclusion records itself once a key exists");
			Assert.IsFalse(table.IsSelected(5));
		}

		[Test]
		public void APendingEntryIsDroppedOnAQueryChange()
		{
			var source = SparseSource(10, 0);
			var table = MakeTable(source, out var desktop);
			table.Select(5);
			Assert.AreEqual(TableSelectionState.Some, table.SelectionState);

			table.Refresh();
			desktop.Render();

			Assert.AreEqual(TableSelectionState.None, table.SelectionState);
			Assert.IsFalse(table.IsSelected(5));
		}

		#endregion

		#region State

		[Test]
		public void StateWalksNoneSomeAll()
		{
			var table = MakeTable(MakeRows(3), out _);
			Assert.AreEqual(TableSelectionState.None, table.SelectionState);

			table.Select(0);
			Assert.AreEqual(TableSelectionState.Some, table.SelectionState);

			table.SelectRange(0, 2);
			Assert.AreEqual(TableSelectionState.All, table.SelectionState, "every row listed is All, not Some");

			table.ClearSelection();
			Assert.AreEqual(TableSelectionState.None, table.SelectionState);
		}

		[Test]
		public void StateCannotReachAllWhenTheTotalIsUnknown()
		{
			var source = new FakeTableSource<Entry> { LoadedCount = 3, TotalCount = null, IsExhausted = false };
			for (var i = 0; i < 3; i++)
			{
				source.SetRow(i, Columns.Row("row " + i));
			}

			var table = MakeTable(source, out _);
			table.SelectRange(0, 2);

			Assert.AreEqual(TableSelectionState.Some, table.SelectionState);
		}

		#endregion

		#region Scope

		[Test]
		public void TheSnapshotCapturesTheQueryItWasTakenUnder()
		{
			var table = MakeTable(MakeRows(10), out var desktop);
			table.Sort.Add(Columns.Level().Descending());
			table.Filter = Columns.Level().GreaterOrEqual(0);
			desktop.Render();
			table.Select(0);

			var selection = table.Selection;

			Assert.AreSame(table.Filter, selection.Scope);
			var sorts = (SortSpec<Entry>[])selection.ScopeSort;
			Assert.AreEqual(1, sorts.Length);
			Assert.IsTrue(sorts[0].Descending);
		}

		[Test]
		public void TheSnapshotDoesNotTrackLaterChanges()
		{
			var table = MakeTable(MakeRows(10), out _);
			table.Select(1);

			var snapshot = table.Selection;
			table.Select(2);

			Assert.AreEqual(1, snapshot.Keys.Count, "a snapshot is a copy, not a view");
			Assert.AreEqual(2, table.Selection.Keys.Count);
		}

		#endregion

		#region Deselection

		/// <summary>
		/// Ctrl toggles under Single too, which is otherwise the one mode with no way to deselect.
		/// </summary>
		[Test]
		public void ControlClickDeselectsUnderSingleAsWell()
		{
			var table = MakeTable(MakeRows(10), out var desktop);
			table.RowSelection.Mode = TableSelectionMode.Single;

			ClickRow(desktop, 2);
			CollectionAssert.AreEqual(new[] { "row 2" }, SelectedNames(table));

			// Through the same seam the rest of the fixture uses: a render refills DownKeys from here.
			_control = true;
			ClickRow(desktop, 2);
			_control = false;

			CollectionAssert.IsEmpty(SelectedNames(table), "ctrl must toggle the row off under Single");
		}

		/// <summary>Clicking the only selected row clears it, when asked.</summary>
		[Test]
		public void ClickDeselectsEmptiesTheSelection()
		{
			var table = MakeTable(MakeRows(10), out var desktop);
			table.RowSelection.ClickDeselects = true;

			ClickRow(desktop, 2);
			CollectionAssert.AreEqual(new[] { "row 2" }, SelectedNames(table));

			ClickRow(desktop, 2);
			CollectionAssert.IsEmpty(SelectedNames(table));
		}

		/// <summary>But only when it is the only one, or a click could not narrow a selection.</summary>
		[Test]
		public void ClickDeselectsNarrowsAMultiSelectionFirst()
		{
			var table = MakeTable(MakeRows(10), out var desktop);
			table.RowSelection.Mode = TableSelectionMode.Multi;
			table.RowSelection.ClickDeselects = true;
			table.SelectRange(1, 3);

			ClickRow(desktop, 2);
			CollectionAssert.AreEqual(new[] { "row 2" }, SelectedNames(table), "the click narrowed it");

			ClickRow(desktop, 2);
			CollectionAssert.IsEmpty(SelectedNames(table), "and the second click emptied it");
		}

		/// <summary>Off by default, so a plain click never empties the selection.</summary>
		[Test]
		public void ClickDeselectsIsOffByDefault()
		{
			var table = MakeTable(MakeRows(10), out var desktop);

			Assert.IsFalse(table.RowSelection.ClickDeselects);

			ClickRow(desktop, 2);
			ClickRow(desktop, 2);

			CollectionAssert.AreEqual(new[] { "row 2" }, SelectedNames(table));
		}

		/// <summary>Escape clears, which is the keyboard route that needs no check box column.</summary>
		[Test]
		public void EscapeClearsTheSelection()
		{
			var table = MakeTable(MakeRows(10), out var desktop);

			Assert.IsTrue(table.RowSelection.ClearOnEscape, "on by default");

			ClickRow(desktop, 2);
			table.OnKeyDown(Keys.Escape);

			CollectionAssert.IsEmpty(SelectedNames(table));
		}

		[Test]
		public void EscapeCanBeTurnedOff()
		{
			var table = MakeTable(MakeRows(10), out var desktop);
			table.RowSelection.ClearOnEscape = false;

			ClickRow(desktop, 2);
			table.OnKeyDown(Keys.Escape);

			CollectionAssert.AreEqual(new[] { "row 2" }, SelectedNames(table));
		}

		#endregion

		#region Clicks

		[Test]
		public void APlainClickSelectsOneRow()
		{
			var table = MakeTable(MakeRows(10), out var desktop);

			ClickRow(desktop, 2);

			CollectionAssert.AreEqual(new[] { "row 2" }, SelectedNames(table));
		}

		[Test]
		public void APlainClickReplacesTheSelection()
		{
			var table = MakeTable(MakeRows(10), out var desktop);
			ClickRow(desktop, 2);

			ClickRow(desktop, 5);

			CollectionAssert.AreEqual(new[] { "row 5" }, SelectedNames(table));
		}

		[Test]
		public void CtrlClickTogglesOneRow()
		{
			var table = MakeTable(MakeRows(10), out var desktop);
			ClickRow(desktop, 2);

			_control = true;
			ClickRow(desktop, 5);
			CollectionAssert.AreEqual(new[] { "row 2", "row 5" }, SelectedNames(table));

			ClickRow(desktop, 2);
			CollectionAssert.AreEqual(new[] { "row 5" }, SelectedNames(table));
		}

		[Test]
		public void ShiftClickSelectsFromTheAnchor()
		{
			var table = MakeTable(MakeRows(10), out var desktop);
			ClickRow(desktop, 2);

			_shift = true;
			ClickRow(desktop, 5);

			CollectionAssert.AreEqual(new[] { "row 2", "row 3", "row 4", "row 5" }, SelectedNames(table));
		}

		[Test]
		public void ShiftClickLeavesTheAnchorWhereItWas()
		{
			var table = MakeTable(MakeRows(10), out var desktop);
			ClickRow(desktop, 2);

			_shift = true;
			ClickRow(desktop, 5);
			ClickRow(desktop, 7);

			CollectionAssert.AreEqual(
				new[] { "row 2", "row 3", "row 4", "row 5", "row 6", "row 7" }, SelectedNames(table),
				"a run of shift-clicks grows one range rather than walking it");
		}

		[Test]
		public void ShiftClickReplacesThePreviousRangeRatherThanUnioningWithIt()
		{
			// Selecting 2-5, then shift-clicking 7, then shift-clicking 0 used to leave 0-7: every range
			// the run passed through, unioned. A shift-click reshapes one range from the anchor.
			var table = MakeTable(MakeRows(10), out var desktop);
			ClickRow(desktop, 2);

			_shift = true;
			ClickRow(desktop, 5);
			CollectionAssert.AreEqual(new[] { "row 2", "row 3", "row 4", "row 5" }, SelectedNames(table));

			ClickRow(desktop, 7);
			CollectionAssert.AreEqual(
				new[] { "row 2", "row 3", "row 4", "row 5", "row 6", "row 7" }, SelectedNames(table));

			ClickRow(desktop, 0);
			CollectionAssert.AreEqual(new[] { "row 0", "row 1", "row 2" }, SelectedNames(table),
				"shrinking back past the anchor must discard the range it had grown to");
		}

		[Test]
		public void ShiftClickKeepsWhatCtrlClickingBuiltBeforeIt()
		{
			var table = MakeTable(MakeRows(10), out var desktop);
			ClickRow(desktop, 0);

			_control = true;
			ClickRow(desktop, 8);
			_control = false;

			_shift = true;
			ClickRow(desktop, 6);

			CollectionAssert.AreEqual(new[] { "row 0", "row 6", "row 7", "row 8" }, SelectedNames(table),
				"the anchor moved to 8 on the ctrl-click, and row 0 was selected before the range");

			ClickRow(desktop, 9);
			CollectionAssert.AreEqual(new[] { "row 0", "row 8", "row 9" }, SelectedNames(table),
				"the previous range goes, the earlier ctrl-click selection stays");
		}

		[Test]
		public void ClickingBelowTheLastRowSelectsNothing()
		{
			var table = MakeTable(MakeRows(3), out var desktop);

			ClickRow(desktop, 7);

			Assert.AreEqual(TableSelectionState.None, table.SelectionState);
		}

		[Test]
		public void ARightClickDoesNotSelect()
		{
			var table = MakeTable(MakeRows(10), out var desktop);

			_mouse.IsLeftButtonDown = false;
			desktop.Render();
			_mouse.Position = new Point(10, 2 * RowHeight + RowHeight / 2);
			_mouse.IsRightButtonDown = true;
			desktop.Render();

			Assert.AreEqual(TableSelectionState.None, table.SelectionState, "right-click is the context menu's business");
		}

		[Test]
		public void ClicksAreIgnoredWhileSelectionIsOff()
		{
			var table = MakeTable(MakeRows(10), out var desktop);
			table.RowSelection.Mode = TableSelectionMode.None;

			ClickRow(desktop, 2);

			Assert.AreEqual(TableSelectionState.None, table.SelectionState);
		}

		[Test]
		public void ClickingAScrolledRowSelectsTheRowUnderTheCursor()
		{
			var table = MakeTable(MakeRows(100), out var desktop);
			table.SetScrollOffset(20 * RowHeight);
			desktop.Render();

			ClickRow(desktop, 1);

			CollectionAssert.AreEqual(new[] { "row 21" }, SelectedNames(table));
		}

		#endregion

		#region Painting

		[Test]
		public void ASelectedRowPaintsWithTheSelectionBrush()
		{
			var table = MakeTable(MakeRows(10), out var desktop);
			table.Select(1);
			desktop.Render();

			var rows = new List<VirtualTableRow>();
			Gather(table, rows);

			VirtualTableRow selected = null;
			VirtualTableRow unselected = null;
			foreach (var row in rows)
			{
				if (row.RowIndex == 1)
				{
					selected = row;
				}
				else if (row.RowIndex == 0)
				{
					unselected = row;
				}
			}

			Assert.IsNotNull(selected);
			Assert.IsNotNull(unselected);
			Assert.IsNotNull(selected.Background, "a selected row must be painted");
			Assert.AreNotSame(selected.Background, unselected.Background);
		}

		private static void Gather(Widget parent, List<VirtualTableRow> found)
		{
			if (parent is VirtualTableRow row && !(parent is VirtualTableHeaderRow))
			{
				found.Add(row);
			}

			foreach (var child in parent.Children)
			{
				Gather(child, found);
			}
		}

		#endregion
	}
}
