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
	/// Keyboard navigation: the row cursor, what the modifiers do to the selection, and type-ahead.
	/// </summary>
	[TestFixture]
	public class VirtualTableKeyboardTests
	{
		private const int RowHeight = 20;
		private const int ViewportHeight = 200;
		private const int TableWidth = 300;
		private const int RowCount = 60;

		/// <summary>Rows the viewport shows, which is what a page step covers.</summary>
		private const int VisibleRows = ViewportHeight / RowHeight;

		private Func<MouseInfo> _originalGetter;
		private MouseInfo _mouse;
		private Desktop _desktop;

		[SetUp]
		public void SetUp()
		{
			_originalGetter = MyraEnvironment.MouseInfoGetter;
			_mouse = new MouseInfo { Position = new Point(-100, -100) };
			MyraEnvironment.MouseInfoGetter = () => _mouse;
		}

		[TearDown]
		public void TearDown()
		{
			MyraEnvironment.MouseInfoGetter = _originalGetter;
		}

		/// <summary>Holds a modifier down, which is what the table reads the modifiers from.</summary>
		private void Hold(Keys key) => _desktop.DownKeys[(int)key] = true;

		private void ReleaseAll() => Array.Clear(_desktop.DownKeys, 0, _desktop.DownKeys.Length);

		private static List<Entry> MakeRows(int count)
		{
			var rows = new List<Entry>(count);
			for (var i = 0; i < count; i++)
			{
				rows.Add(Columns.Row("row " + i, i));
			}

			return rows;
		}

		private VirtualTable<Entry> MakeTable(out Desktop desktop)
		{
			var table = new VirtualTable<Entry>
			{
				ShowHeader = false,
				RowSizing = RowSizing.Pixels(RowHeight),
				Overscan = 0,
				RowSelection = { Mode = TableSelectionMode.Multi },
				Source = new InMemoryRowSource<Entry>(MakeRows(RowCount))
			};

			table.Columns.Add(TableColumn.Text<Entry>("Name", e => e.Name, ColumnSizing.Fill()));

			var root = new Panel { Width = TableWidth, Height = ViewportHeight };
			root.Widgets.Add(table);

			desktop = new Desktop
			{
				BoundsFetcher = () => new Rectangle(0, 0, TableWidth, ViewportHeight),
				Root = root
			};
			desktop.Render();
			_desktop = desktop;

			return table;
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

		/// <summary>
		/// The cursor is brought into view against the viewport as it ends up, not as it was. A key is
		/// handled outside the layout pass, so anything that resizes the viewport before the next one -
		/// here the header arriving - would otherwise leave the row that much short of the edge.
		/// </summary>
		[Test]
		public void TheCursorLandsInsideAViewportThatResizedUnderIt()
		{
			var table = MakeTable(out var desktop);
			table.ShowHeader = false;
			desktop.Render();

			for (var i = 0; i < VisibleRows + 2; i++)
			{
				table.OnKeyDown(Keys.Down);
			}

			// The header takes its band out of the viewport after the scroll was decided.
			table.ShowHeader = true;
			desktop.Render();
			desktop.Render();

			var cursor = RowAt(table, table.FocusedRowIndex);

			Assert.IsNotNull(cursor, "the cursor row is not even bound");
			Assert.LessOrEqual(
				cursor.ContainerBounds.Bottom,
				table.ViewportHeightForTest,
				"the cursor row hangs below the viewport");
		}

		private static VirtualTableRow RowAt(VirtualTable<Entry> table, int index)
		{
			var rows = new List<VirtualTableRow>();
			GatherRows(table, rows);

			foreach (var row in rows)
			{
				if (row is not VirtualTableHeaderRow && row.RowIndex == index && row.Visible)
				{
					return row;
				}
			}

			return null;
		}

		private static void GatherRows(Widget parent, List<VirtualTableRow> found)
		{
			if (parent is VirtualTableRow row)
			{
				found.Add(row);
			}

			foreach (var child in parent.Children)
			{
				GatherRows(child, found);
			}
		}

		[Test]
		public void TheArrowsWalkTheCursorAndTakeTheSelectionWithThem()
		{
			var table = MakeTable(out _);

			table.OnKeyDown(Keys.Down);
			Assert.AreEqual(0, table.FocusedRowIndex, "the first press lands on the first row");
			CollectionAssert.AreEqual(new[] { "row 0" }, SelectedNames(table));

			table.OnKeyDown(Keys.Down);
			table.OnKeyDown(Keys.Down);
			Assert.AreEqual(2, table.FocusedRowIndex);
			CollectionAssert.AreEqual(new[] { "row 2" }, SelectedNames(table), "a plain arrow replaces the selection");

			table.OnKeyDown(Keys.Up);
			Assert.AreEqual(1, table.FocusedRowIndex);
		}

		[Test]
		public void TheCursorStopsAtBothEnds()
		{
			var table = MakeTable(out _);

			table.OnKeyDown(Keys.Up);
			table.OnKeyDown(Keys.Up);
			Assert.AreEqual(0, table.FocusedRowIndex);

			table.OnKeyDown(Keys.End);
			Assert.AreEqual(RowCount - 1, table.FocusedRowIndex);

			table.OnKeyDown(Keys.Down);
			Assert.AreEqual(RowCount - 1, table.FocusedRowIndex, "past the last row is still the last row");

			table.OnKeyDown(Keys.Home);
			Assert.AreEqual(0, table.FocusedRowIndex);
		}

		[Test]
		public void PagingMovesByWhatTheViewportShows()
		{
			var table = MakeTable(out _);

			table.OnKeyDown(Keys.PageDown);
			Assert.AreEqual(VisibleRows - 1, table.FocusedRowIndex);

			table.OnKeyDown(Keys.PageDown);
			Assert.AreEqual((VisibleRows - 1) * 2, table.FocusedRowIndex);

			table.OnKeyDown(Keys.PageUp);
			Assert.AreEqual(VisibleRows - 1, table.FocusedRowIndex);
		}

		/// <summary>
		/// The cursor has to stay on screen, and must do it by moving as little as possible.
		/// </summary>
		[Test]
		public void TheViewFollowsTheCursorByTheLeastItCan()
		{
			var table = MakeTable(out var desktop);

			for (var i = 0; i <= VisibleRows; i++)
			{
				table.OnKeyDown(Keys.Down);
				desktop.Render();
			}

			Assert.AreEqual(VisibleRows, table.FocusedRowIndex);
			Assert.AreEqual(RowHeight, table.ScrollOffset,
				"walking one row past the last visible one scrolls exactly one row");
		}

		[Test]
		public void ShiftWithAnArrowExtendsFromTheAnchor()
		{
			var table = MakeTable(out _);

			table.OnKeyDown(Keys.Down);
			table.OnKeyDown(Keys.Down);
			table.OnKeyDown(Keys.Down);

			Hold(Keys.LeftShift);
			table.OnKeyDown(Keys.Down);
			table.OnKeyDown(Keys.Down);

			CollectionAssert.AreEqual(new[] { "row 2", "row 3", "row 4" }, SelectedNames(table));
			Assert.AreEqual(4, table.FocusedRowIndex);
		}

		/// <summary>Ctrl moves the cursor alone, which is the whole reason it is not the selection.</summary>
		[Test]
		public void ControlWithAnArrowMovesTheCursorAndNotTheSelection()
		{
			var table = MakeTable(out _);

			table.OnKeyDown(Keys.Down);
			CollectionAssert.AreEqual(new[] { "row 0" }, SelectedNames(table));

			Hold(Keys.LeftControl);
			table.OnKeyDown(Keys.Down);
			table.OnKeyDown(Keys.Down);

			Assert.AreEqual(2, table.FocusedRowIndex);
			CollectionAssert.AreEqual(new[] { "row 0" }, SelectedNames(table), "the selection stayed put");
		}

		[Test]
		public void SpaceTogglesTheCursorsRow()
		{
			var table = MakeTable(out _);

			table.OnKeyDown(Keys.Down);
			Hold(Keys.LeftControl);
			table.OnKeyDown(Keys.Down);
			table.OnKeyDown(Keys.Down);
			ReleaseAll();

			table.OnKeyDown(Keys.Space);
			CollectionAssert.AreEqual(new[] { "row 0", "row 2" }, SelectedNames(table));

			table.OnKeyDown(Keys.Space);
			CollectionAssert.AreEqual(new[] { "row 0" }, SelectedNames(table), "space toggles rather than sets");
		}

		[Test]
		public void TypingJumpsToARowByName()
		{
			var table = MakeTable(out _);
			table.TypeAheadAccessor = entry => entry.Name;

			table.OnChar('r');
			Assert.AreEqual(0, table.FocusedRowIndex);

			table.OnChar('r');
			Assert.AreEqual(1, table.FocusedRowIndex, "repeating a letter walks the matches");
		}

		/// <summary>More characters narrow the search rather than walking it.</summary>
		[Test]
		public void TypingMoreCharactersNarrowsTheSearch()
		{
			var table = MakeTable(out _);
			table.TypeAheadAccessor = entry => entry.Name;

			table.OnChar('r');
			table.OnChar('o');
			table.OnChar('w');
			table.OnChar(' ');
			table.OnChar('4');
			table.OnChar('2');

			Assert.AreEqual(42, table.FocusedRowIndex);
		}

		[Test]
		public void TypingWithNoMatchLeavesTheCursorAlone()
		{
			var table = MakeTable(out _);
			table.TypeAheadAccessor = entry => entry.Name;

			table.OnKeyDown(Keys.Down);
			table.OnChar('z');

			Assert.AreEqual(0, table.FocusedRowIndex);
		}

		/// <summary>
		/// Typing does nothing until a host says what it should match against.
		/// </summary>
		/// <remarks>
		/// Off by default because a table that answers typing swallows every letter while focused, which a
		/// host with its own shortcuts has to opt into rather than inherit.
		/// </remarks>
		[Test]
		public void TypingDoesNothingWithoutAnAccessor()
		{
			var table = MakeTable(out _);

			Assert.IsNull(table.TypeAheadAccessor, "type-ahead is off until asked for");

			table.OnKeyDown(Keys.Down);
			table.OnChar('r');

			Assert.AreEqual(0, table.FocusedRowIndex, "nothing to match against, so nothing moved");
		}

		/// <summary>A host can say what typing looks a row up by.</summary>
		[Test]
		public void TheTypeAheadTextCanBeSupplied()
		{
			var table = MakeTable(out _);
			table.TypeAheadAccessor = entry => entry.Level.ToString();

			table.OnChar('7');

			Assert.AreEqual(7, table.FocusedRowIndex);
		}

		/// <summary>A gap longer than the window abandons the search rather than extending it.</summary>
		[Test]
		public void AGapLongerThanTheWindowStartsANewSearch()
		{
			var table = MakeTable(out _);
			table.TypeAheadAccessor = entry => entry.Name;
			table.TypeAheadWindow = TimeSpan.Zero;

			table.OnChar('r');
			var first = table.FocusedRowIndex;

			// Every keystroke is now its own search, so a second 'r' walks rather than seeking "rr".
			table.OnChar('r');

			Assert.AreNotEqual(first, table.FocusedRowIndex);
		}

		[Test]
		public void TurningNavigationOffSilencesTheKeyboard()
		{
			var table = MakeTable(out _);
			table.KeyboardNavigation = false;

			table.OnKeyDown(Keys.Down);
			table.OnKeyDown(Keys.End);
			table.OnChar('r');

			Assert.AreEqual(-1, table.FocusedRowIndex);
			CollectionAssert.IsEmpty(SelectedNames(table));
			Assert.IsFalse(table.AcceptsKeyboardFocus, "and the table stops taking focus");
		}

		/// <summary>
		/// A click puts the cursor where it clicked, so the keyboard carries on from the clicked row.
		/// </summary>
		/// <remarks>
		/// Without this the cursor stayed at -1 however much the mouse was used, and the first arrow press
		/// jumped to row 0 - from any row, in either direction.
		/// </remarks>
		[Test]
		public void AClickMovesTheCursorToTheClickedRow()
		{
			var table = MakeTable(out var desktop);

			ClickRow(desktop, 5);
			Assert.AreEqual(5, table.FocusedRowIndex);

			table.OnKeyDown(Keys.Down);
			Assert.AreEqual(6, table.FocusedRowIndex, "the arrow carried on from the click, not from zero");
			CollectionAssert.AreEqual(new[] { "row 6" }, SelectedNames(table));

			table.OnKeyDown(Keys.Up);
			Assert.AreEqual(5, table.FocusedRowIndex);
		}

		/// <summary>
		/// A reordering invalidates the cursor exactly as it invalidates the selection: every recorded
		/// index refers to the old order.
		/// </summary>
		[Test]
		public void AQueryChangeClearsTheCursor()
		{
			var table = MakeTable(out var desktop);

			ClickRow(desktop, 5);
			Assert.AreEqual(5, table.FocusedRowIndex);

			table.Sort.Add(new SortSpec<Entry>(table.Columns[0], true));
			desktop.Render();

			Assert.AreEqual(-1, table.FocusedRowIndex);
		}

		/// <summary>
		/// Space toggles the row and does not also start a search.
		/// </summary>
		/// <remarks>
		/// Myra maps Space to ' ' and raises both OnKeyDown and OnChar for one keystroke, so without a
		/// rule the toggle and a type-ahead for " " both fired.
		/// </remarks>
		[Test]
		public void SpaceTogglesWithoutStartingASearch()
		{
			var table = MakeTable(out var desktop);
			table.TypeAheadAccessor = entry => entry.Name;

			ClickRow(desktop, 5);
			table.OnKeyDown(Keys.Space);
			table.OnChar(' ');

			Assert.AreEqual(5, table.FocusedRowIndex, "a leading space must not move the cursor");
			CollectionAssert.IsEmpty(SelectedNames(table), "the click selected it and space toggled it off");

			// The damage a swallowed space does is to the buffer, not the cursor: nothing starts with a
			// space, so the search silently fails - and then poisons the next letter typed after it.
			table.OnChar('r');
			Assert.AreEqual(6, table.FocusedRowIndex,
				"the letter after a space starts its own search, walking on from the cursor - where a space "
				+ "left in the buffer would have made it search for \" r\" and find nothing");
		}

		/// <summary>But a space inside a search still belongs to the search.</summary>
		[Test]
		public void ASpaceInsideASearchStillCounts()
		{
			var table = MakeTable(out _);
			table.TypeAheadAccessor = entry => entry.Name;

			table.OnChar('r');
			table.OnChar('o');
			table.OnChar('w');
			table.OnChar(' ');
			table.OnChar('7');

			Assert.AreEqual(7, table.FocusedRowIndex);
		}

		/// <summary>Presses and releases over a row.</summary>
		private void ClickRow(Desktop desktop, int index)
		{
			_mouse.IsLeftButtonDown = false;
			desktop.Render();

			_mouse.Position = new Point(10, index * RowHeight + RowHeight / 2);
			_mouse.IsLeftButtonDown = true;
			desktop.Render();

			_mouse.IsLeftButtonDown = false;
			desktop.Render();
		}

		/// <summary>An empty table has nowhere to put a cursor.</summary>
		[Test]
		public void AnEmptyTableHasNoCursor()
		{
			var table = MakeTable(out var desktop);
			table.Source = new InMemoryRowSource<Entry>(new List<Entry>());
			desktop.Render();

			table.OnKeyDown(Keys.Down);
			table.OnKeyDown(Keys.End);

			Assert.AreEqual(-1, table.FocusedRowIndex);
		}
	}
}
