using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Myra.Graphics2D.UI.Styles;
using Myra.Graphics2D.UI;
using Myra.Graphics2D.UI.Virtualization;
using NUnit.Framework;

namespace Myra.Tests.Virtualization
{
	/// <summary>
	/// The selection column: a mark per row and a tri-state select-all in the header, driven by the
	/// table rather than by the column, since membership is a question about a row's index.
	/// </summary>
	[TestFixture]
	public class VirtualTableSelectionColumnTests
	{
		private const int RowHeight = 20;
		private const int ViewportHeight = 200;
		private const int TableWidth = 300;
		private const int RowCount = 50;

		private Func<MouseInfo> _originalGetter;
		private Action<bool[]> _originalKeys;
		private MouseInfo _mouse;
		private bool _shift;

		[SetUp]
		public void SetUp()
		{
			_originalGetter = MyraEnvironment.MouseInfoGetter;
			_originalKeys = MyraEnvironment.DownKeysGetter;
			_mouse = new MouseInfo { Position = new Point(-100, -100) };
			_shift = false;

			MyraEnvironment.MouseInfoGetter = () => _mouse;

			// A render repolls the modifiers, and a click is three of them, so the state has to live here
			// rather than in the desktop's array.
			MyraEnvironment.DownKeysGetter = keys =>
			{
				Array.Clear(keys, 0, keys.Length);
				keys[(int)Keys.LeftShift] = _shift;
			};
		}

		[TearDown]
		public void TearDown()
		{
			MyraEnvironment.MouseInfoGetter = _originalGetter;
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

		private static VirtualTable<Entry> MakeTable(out Desktop desktop,
			Action<TableRowSelection<Entry>> configure = null)
		{
			var table = new VirtualTable<Entry>
			{
				RowSizing = RowSizing.Pixels(RowHeight),
				Overscan = 0,
				RowSelection = { Mode = TableSelectionMode.Multi },
				Source = new InMemoryRowSource<Entry>(MakeRows(RowCount))
			};

			configure?.Invoke(table.RowSelection);
			table.RowSelection.ShowColumn = true;
			table.Columns.Add(TableColumn.Text<Entry>("Name", e => e.Name, ColumnSizing.Fill()));
			table.Columns.Add(TableColumn.Number<Entry, int>("Level", e => e.Level, ColumnSizing.Pixels(60)));

			var root = new Panel { Width = TableWidth, Height = ViewportHeight };
			root.Widgets.Add(table);

			desktop = new Desktop
			{
				BoundsFetcher = () => new Rectangle(0, 0, TableWidth, ViewportHeight),
				Root = root
			};
			desktop.Render();

			return table;
		}

		private static void Gather<TWidget>(Widget parent, List<TWidget> found) where TWidget : Widget
		{
			if (parent is TWidget match)
			{
				found.Add(match);
			}

			foreach (var child in parent.Children)
			{
				Gather(child, found);
			}
		}

		private static VirtualTableHeaderRow Header(VirtualTable<Entry> table)
		{
			var found = new List<VirtualTableHeaderRow>();
			Gather(table, found);

			return found.Count == 0 ? null : found[0];
		}

		/// <summary>The select-all box, which lives in the header's selection-column cell.</summary>
		private static TableCheckBox<Entry> HeaderCheck(VirtualTable<Entry> table) =>
			(TableCheckBox<Entry>)Header(table).GetCellForTest(0).Children[0];

		/// <summary>The mark in the pool slot showing <paramref name="index"/>.</summary>
		private static TableCheckBox<Entry> RowCheck(VirtualTable<Entry> table, int index)
		{
			var rows = new List<VirtualTableRow>();
			Gather(table, rows);

			foreach (var row in rows)
			{
				if (row is not VirtualTableHeaderRow && row.RowIndex == index)
				{
					return (TableCheckBox<Entry>)row.GetCell(0);
				}
			}

			return null;
		}

		[Test]
		public void TheHeaderBoxFollowsTheSelectionThroughAllThreeStates()
		{
			var table = MakeTable(out var desktop);
			Assert.AreEqual(CheckState.Unchecked, HeaderCheck(table).State);

			table.Select(3);
			desktop.Render();
			Assert.AreEqual(CheckState.Indeterminate, HeaderCheck(table).State);

			table.SelectAll();
			desktop.Render();
			Assert.AreEqual(CheckState.Checked, HeaderCheck(table).State);

			table.ClearSelection();
			desktop.Render();
			Assert.AreEqual(CheckState.Unchecked, HeaderCheck(table).State);
		}

		/// <summary>An inverted selection with exclusions is partial, not whole.</summary>
		[Test]
		public void SelectAllThenDeselectingOneReadsAsPartial()
		{
			var table = MakeTable(out var desktop);

			table.SelectAll();
			table.Deselect(2);
			desktop.Render();

			Assert.AreEqual(CheckState.Indeterminate, HeaderCheck(table).State);
		}

		[Test]
		public void EachRowsMarkFollowsThatRow()
		{
			var table = MakeTable(out var desktop);

			table.Select(1);
			desktop.Render();

			Assert.AreEqual(CheckState.Checked, RowCheck(table, 1).State, "the selected row is marked");
			Assert.AreEqual(CheckState.Unchecked, RowCheck(table, 0).State, "its neighbour is not");
		}

		/// <summary>
		/// The mark has to survive recycling: a pool slot that scrolls from a selected row to an
		/// unselected one must repaint, and nothing in the column's own Bind can do that.
		/// </summary>
		[Test]
		public void AMarkIsRepaintedWhenItsSlotRebinds()
		{
			var table = MakeTable(out var desktop);

			table.Select(0);
			desktop.Render();
			Assert.AreEqual(CheckState.Checked, RowCheck(table, 0).State);

			table.ScrollToIndex(RowCount - 1);
			desktop.Render();
			desktop.Render();

			var rows = new List<VirtualTableRow>();
			Gather(table, rows);

			foreach (var row in rows)
			{
				if (row is VirtualTableHeaderRow || !row.Visible || row.RowIndex < 0)
				{
					continue;
				}

				Assert.AreEqual(CheckState.Unchecked, ((TableCheckBox<Entry>)row.GetCell(0)).State,
					"a recycled slot kept the mark of the row it used to show");
			}
		}

		/// <summary>Nothing to select means nothing to offer: the boxes hide rather than lie.</summary>
		[Test]
		public void TheBoxesHideWhenSelectionIsOff()
		{
			var table = MakeTable(out var desktop);

			table.RowSelection.Mode = TableSelectionMode.None;
			desktop.Render();

			Assert.IsFalse(HeaderCheck(table).Visible);
			Assert.IsFalse(RowCheck(table, 0).Visible);
		}

		/// <summary>Single-select has no "all" to offer, so the header box goes.</summary>
		[Test]
		public void TheHeaderBoxHidesInSingleSelect()
		{
			var table = MakeTable(out var desktop);

			table.RowSelection.Mode = TableSelectionMode.Single;
			desktop.Render();

			Assert.IsFalse(HeaderCheck(table).Visible);
			Assert.IsTrue(RowCheck(table, 0).Visible, "a row still shows whether it is the selected one");
		}

		/// <summary>
		/// The column is the table's, not the collection's: turning it on must shift no index the
		/// consumer holds.
		/// </summary>
		[Test]
		public void ShowingTheColumnLeavesTheConsumersCollectionAlone()
		{
			var table = MakeTable(out var desktop);

			Assert.AreEqual(2, table.Columns.Count, "the selection column must not enter Columns");
			Assert.AreEqual("Name", table.Columns[0].Header, "the consumer's first column is still theirs");

			table.RowSelection.ShowColumn = false;
			desktop.Render();

			Assert.AreEqual(2, table.Columns.Count);
			Assert.AreEqual("Name", table.Columns[0].Header);
		}

		/// <summary>Turning it off takes the whole column with it, header cell included.</summary>
		[Test]
		public void TurningItOffRemovesTheColumn()
		{
			var table = MakeTable(out var desktop);
			var withColumn = Header(table).Children.Count;

			table.RowSelection.ShowColumn = false;
			desktop.Render();

			Assert.AreEqual(withColumn - 1, Header(table).Children.Count);
			Assert.AreEqual("Name", ((Label)Header(table).GetCellForTest(0).Children[0].Children[0]).Text,
				"the consumer's first column took the leading slot back");
		}

		/// <summary>
		/// The column's width comes from the skin, which is the only place it can differ between a 1x and a
		/// 2x stylesheet.
		/// </summary>
		[Test]
		public void TheColumnIsAsWideAsTheSkinSaysItIs()
		{
			var original = Stylesheet.Current;

			try
			{
				var skin = original.Clone();
				skin.VirtualTableStyle.SelectionColumnWidth = 50;
				Stylesheet.Current = skin;

				var table = MakeTable(out _);

				Assert.AreEqual(50, Header(table).GetCellForTest(0).ContainerBounds.Width);
			}
			finally
			{
				Stylesheet.Current = original;
			}
		}

		/// <summary>Widths line up with the laid-out set, not with the consumer's collection.</summary>
		[Test]
		public void TheColumnTakesItsOwnSliceOfTheWidth()
		{
			var table = MakeTable(out var desktop);

			var check = Header(table).GetCellForTest(0).ContainerBounds.Width;
			var name = Header(table).GetCellForTest(1).ContainerBounds.Width;
			var level = Header(table).GetCellForTest(2).ContainerBounds.Width;

			Assert.Greater(check, 0);
			Assert.AreEqual(60, level, "a fixed column keeps its width beside the selection column");
			Assert.Greater(name, check, "the filling column still takes what is left");
			Assert.AreEqual(Header(table).ContainerBounds.Width, check + name + level,
				"the slices must account for the whole header, gutter excluded");
			Assert.Less(check + name + level, TableWidth, "the vertical gutter is still outside the columns");
		}

		/// <summary>
		/// The tooltip is the only place an unknowable count can be stated, so it must not invent one.
		/// </summary>
		[Test]
		public void AnUnknowableCountIsSaidInWordsNotGuessed()
		{
			var table = MakeTable(out var desktop);
			table.Source = new UnknownTotalSource();
			desktop.Render();

			table.SelectAll();
			desktop.Render();

			Assert.AreEqual(table.SelectionUnknownCountText, HeaderCheck(table).Tooltip);

			table.ClearSelection();
			table.Select(1);
			desktop.Render();

			Assert.AreEqual(string.Format(table.SelectionCountFormat, 1), HeaderCheck(table).Tooltip);
		}

		/// <summary>
		/// A whole click: press and release without moving. The release matters for header cells - a press
		/// there is only known to be a click once the button comes back up.
		/// </summary>
		private void Click(Desktop desktop, VirtualTable<Entry> table, int x, int y)
		{
			_mouse.IsLeftButtonDown = false;
			desktop.Render();

			_mouse.Position = new Point(x, y);
			_mouse.IsLeftButtonDown = true;
			desktop.Render();

			_mouse.IsLeftButtonDown = false;
			desktop.Render();
		}

		/// <summary>Clicking the header's box selects everything, and again clears it.</summary>
		[Test]
		public void TheHeaderBoxTogglesEverything()
		{
			var table = MakeTable(out var desktop);
			var headerCentre = Header(table).GetCellForTest(0).ContainerBounds.Width / 2;

			Click(desktop, table, headerCentre, 2);
			Assert.AreEqual(TableSelectionState.All, table.SelectionState);

			Click(desktop, table, headerCentre, 2);
			Assert.AreEqual(TableSelectionState.None, table.SelectionState);
		}

		/// <summary>
		/// A row's box toggles that row alone. The ordinary row click replaces the selection, so without
		/// the column consuming the touch, ticking a second row would have unticked the first.
		/// </summary>
		[Test]
		public void ARowBoxTogglesOnlyThatRow()
		{
			var table = MakeTable(out var desktop);
			var centre = Header(table).GetCellForTest(0).ContainerBounds.Width / 2;
			var headerHeight = Header(table).ContainerBounds.Height;

			Click(desktop, table, centre, headerHeight + RowHeight / 2);
			Click(desktop, table, centre, headerHeight + RowHeight + RowHeight / 2);

			Assert.IsTrue(table.IsSelected(0), "the first row lost its tick when the second was ticked");
			Assert.IsTrue(table.IsSelected(1));

			Click(desktop, table, centre, headerHeight + RowHeight / 2);
			Assert.IsFalse(table.IsSelected(0), "clicking a ticked box must untick it");
			Assert.IsTrue(table.IsSelected(1));
		}

		/// <summary>
		/// Under Single the box moves the selection rather than adding to it. A box that could tick two
		/// rows at once would be saying the mode is something it is not.
		/// </summary>
		[Test]
		public void UnderSingleARowBoxMovesTheSelection()
		{
			var table = MakeTable(out var desktop);
			table.RowSelection.Mode = TableSelectionMode.Single;
			desktop.Render();

			var centre = Header(table).GetCellForTest(0).ContainerBounds.Width / 2;
			var headerHeight = Header(table).ContainerBounds.Height;

			Click(desktop, table, centre, headerHeight + RowHeight / 2);
			Click(desktop, table, centre, headerHeight + RowHeight + RowHeight / 2);

			Assert.IsFalse(table.IsSelected(0), "the first row kept its tick under a single selection");
			Assert.IsTrue(table.IsSelected(1));

			Click(desktop, table, centre, headerHeight + RowHeight + RowHeight / 2);

			Assert.AreEqual(TableSelectionState.None, table.SelectionState, "unticking the only row leaves nothing selected");
		}

		/// <summary>
		/// Shift-clicking a box takes the range, as it does on a row - it was toggling the one row, which
		/// is what ctrl means.
		/// </summary>
		[Test]
		public void ShiftClickingARowBoxTakesTheRange()
		{
			var table = MakeTable(out var desktop);
			var centre = Header(table).GetCellForTest(0).ContainerBounds.Width / 2;
			var headerHeight = Header(table).ContainerBounds.Height;

			Click(desktop, table, centre, headerHeight + RowHeight / 2);

			_shift = true;
			Click(desktop, table, centre, headerHeight + RowHeight * 3 + RowHeight / 2);
			_shift = false;

			Assert.IsTrue(table.IsSelected(0));
			Assert.IsTrue(table.IsSelected(1), "the rows between the anchor and the click were skipped");
			Assert.IsTrue(table.IsSelected(2));
			Assert.IsTrue(table.IsSelected(3));
		}

		/// <summary>
		/// The box takes the skin's whole check style, not just its two images - the frame is a background
		/// in Myra's own style, and the hover state comes with it.
		/// </summary>
		[Test]
		public void ARowBoxWearsTheSkinsCheckStyle()
		{
			var table = MakeTable(out _);
			var style = Stylesheet.Current.CheckBoxStyle.ImageStyle;
			var check = RowCheck(table, 0);

			Assert.AreSame(style.Background, check.Background, "the frame is missing");
			Assert.AreSame(style.OverBackground, check.OverBackground, "nothing would react to the pointer");
		}

		/// <summary>
		/// A consumer's own box, built once per pooled cell and told what to show on every bind - so it
		/// sees the row it is marking, and sees it again when the cell is recycled into another row.
		/// </summary>
		[Test]
		public void AConsumersOwnBoxIsUsedAndToldItsRow()
		{
			var built = 0;

			var table = MakeTable(out var desktop, selection =>
			{
				selection.CheckFactory = kind =>
				{
					built++;

					return new ProbeCheck { Kind = kind };
				};
			});

			var header = (ProbeCheck)HeaderCheck(table);
			var row = (ProbeCheck)RowCheck(table, 2);

			Assert.AreEqual(TableCheckKind.SelectAll, header.Kind);
			Assert.AreEqual(TableCheckKind.Row, row.Kind);
			Assert.AreEqual("row 2", row.Last.Item.Name, "the box was not told which row it marks");
			Assert.AreEqual(2, row.Last.RowIndex);
			Assert.IsTrue(row.Last.HasItem);
			Assert.IsFalse(header.Last.HasItem, "the select-all belongs to no row");

			var afterFirstPass = built;
			table.SetScrollOffset(RowHeight * 10);
			desktop.Render();
			desktop.Render();

			Assert.AreEqual(afterFirstPass, built, "scrolling built new boxes instead of recycling them");
		}

		/// <summary>The state still arrives through the default path when nothing is overridden.</summary>
		[Test]
		public void AConsumersOwnBoxStillShowsTheSelection()
		{
			var table = MakeTable(out var desktop, selection => selection.CheckFactory = _ => new ProbeCheck());

			table.Select(1);
			desktop.Render();
			desktop.Render();

			Assert.AreEqual(CheckState.Checked, RowCheck(table, 1).State);
			Assert.AreEqual(CheckState.Unchecked, RowCheck(table, 0).State);
		}

		/// <summary>
		/// The factory can be swapped on a live table - the bed does exactly that - so the boxes already
		/// built have to be replaced rather than left as whatever built them.
		/// </summary>
		[Test]
		public void SwappingTheFactoryRebuildsTheBoxes()
		{
			var table = MakeTable(out var desktop);
			Assert.IsNotInstanceOf<ProbeCheck>(RowCheck(table, 0), "the built-in box is the starting point");

			table.RowSelection.CheckFactory = _ => new ProbeCheck();
			desktop.Render();
			desktop.Render();

			Assert.IsInstanceOf<ProbeCheck>(RowCheck(table, 0), "the rows kept the old boxes");
			Assert.IsInstanceOf<ProbeCheck>(HeaderCheck(table), "the header kept the old box");

			table.RowSelection.CheckFactory = null;
			desktop.Render();
			desktop.Render();

			Assert.IsNotInstanceOf<ProbeCheck>(RowCheck(table, 0), "clearing it did not put the built-in back");
		}

		/// <summary>Records what the table pushed, and keeps the default behaviour underneath.</summary>
		private sealed class ProbeCheck : TableCheckBox<Entry>
		{
			public TableCheckKind Kind { get; init; }

			public TableCheckContext<Entry> Last { get; private set; }

			public override void Bind(in TableCheckContext<Entry> context)
			{
				Last = context;
				base.Bind(context);
			}
		}

		/// <summary>A click outside the column is an ordinary row click, which replaces the selection.</summary>
		[Test]
		public void AClickOutsideTheColumnStillReplacesTheSelection()
		{
			var table = MakeTable(out var desktop);
			var centre = Header(table).GetCellForTest(0).ContainerBounds.Width / 2;
			var headerHeight = Header(table).ContainerBounds.Height;
			var outside = TableWidth - 20;

			Click(desktop, table, centre, headerHeight + RowHeight / 2);
			Click(desktop, table, outside, headerHeight + RowHeight + RowHeight / 2);

			Assert.IsFalse(table.IsSelected(0), "a plain row click must still clear the rest");
			Assert.IsTrue(table.IsSelected(1));
		}

		/// <summary>
		/// Clicking a header must sort the column that was clicked.
		/// </summary>
		/// <remarks>
		/// Every internal column index counts the selection column; the consumer's collection does not. A
		/// hit test that forgot the offset sorts the column next to the one under the cursor.
		/// </remarks>
		[Test]
		public void SortingStillTargetsTheClickedColumn()
		{
			var table = MakeTable(out var desktop);
			var headerHeight = Header(table).ContainerBounds.Height;
			var levelCentre = Header(table).GetCellForTest(2).ToGlobal(Point.Zero).X + 10;

			Click(desktop, table, levelCentre, headerHeight / 2);

			Assert.AreEqual(1, table.Sort.Count);
			Assert.AreSame(table.Columns[1], table.Sort[0].Column, "the wrong column took the sort");
		}

		/// <summary>Dragging a boundary must resize the column to its left, offset included.</summary>
		[Test]
		public void ResizingStillTargetsTheDraggedColumn()
		{
			var table = MakeTable(out var desktop);
			var before = Header(table).GetCellForTest(2).ContainerBounds.Width;
			var selectionWidth = Header(table).GetCellForTest(0).ContainerBounds.Width;
			var boundary = Header(table).GetCellForTest(2).ToGlobal(Point.Zero);
			var height = Header(table).ContainerBounds.Height;

			DragBy(desktop, new Point(boundary.X + before, height / 2), 30);

			Assert.AreEqual(before + 30, Header(table).GetCellForTest(2).ContainerBounds.Width);
			Assert.AreEqual(selectionWidth, Header(table).GetCellForTest(0).ContainerBounds.Width,
				"the selection column must not have been the one resized");
		}

		/// <summary>Drags the boundary at <paramref name="from"/> horizontally.</summary>
		private void DragBy(Desktop desktop, Point from, int deltaX)
		{
			_mouse.IsLeftButtonDown = false;
			_mouse.Position = from;
			desktop.Render();

			_mouse.IsLeftButtonDown = true;
			desktop.Render();

			_mouse.Position = new Point(from.X + deltaX, from.Y);
			desktop.Render();

			_mouse.IsLeftButtonDown = false;
			desktop.Render();
		}

		/// <summary>A source that has rows but cannot say how many in total.</summary>
		private sealed class UnknownTotalSource : FakeTableSource<Entry>
		{
			public UnknownTotalSource()
			{
				for (var i = 0; i < 10; i++)
				{
					SetRow(i, Columns.Row("row " + i, i));
				}

				LoadedCount = 10;
				TotalCount = null;
				IsExhausted = false;
			}
		}
	}
}
