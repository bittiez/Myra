using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Myra.Graphics2D.UI;
using Myra.Graphics2D.UI.Virtualization;
using NUnit.Framework;

namespace Myra.Tests.Virtualization
{
	/// <summary>
	/// Drives a real table through real layout passes. These need a graphics device for the cell widgets,
	/// which the fork's headless harness provides.
	/// </summary>
	[TestFixture]
	public class VirtualTableTests
	{
		private const int RowHeight = 20;
		private const int ViewportHeight = 200;

		private Func<MouseInfo> _originalGetter;

		[SetUp]
		public void SetUp()
		{
			_originalGetter = MyraEnvironment.MouseInfoGetter;
			var mouse = new MouseInfo { Position = new Point(-100, -100) };
			MyraEnvironment.MouseInfoGetter = () => mouse;
		}

		[TearDown]
		public void TearDown()
		{
			MyraEnvironment.MouseInfoGetter = _originalGetter;
		}

		/// <summary>Walks a widget tree and gathers every descendant of a type, the subject included.</summary>
		private static List<TWidget> Collect<TWidget>(Widget parent) where TWidget : Widget
		{
			var found = new List<TWidget>();
			Gather(parent, found);

			return found;
		}

		private static void Gather<TWidget>(Widget parent, List<TWidget> found) where TWidget : Widget
		{
			if (parent is TWidget match && !(parent is VirtualTableHeaderRow))
			{
				found.Add(match);
			}

			foreach (var child in parent.Children)
			{
				Gather(child, found);
			}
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

		/// <summary>Builds a table of fixed-height rows with one text and one number column.</summary>
		private static VirtualTable<Entry> MakeTable(IList<Entry> rows, out Desktop desktop)
		{
			var table = new VirtualTable<Entry>
			{
				// Chrome has its own fixture; these are about rows.
				ShowHeader = false,
				RowSizing = RowSizing.Pixels(RowHeight),
				Source = new InMemoryRowSource<Entry>(rows)
			};

			table.Columns.Add(TableColumn.Text<Entry>("Name", e => e.Name, ColumnSizing.Fill()));
			table.Columns.Add(TableColumn.Number<Entry, int>("Level", e => e.Level, ColumnSizing.Pixels(60)));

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

		/// <summary>
		/// Pins a table's in-memory source to inline rebuilds, for tests that assert immediately after
		/// construction and cannot wait a frame for a background one.
		/// </summary>
		private static void ForceSynchronousRebuild(VirtualTable<Entry> table)
		{
			((InMemoryRowSource<Entry>)table.Source).AsyncRebuildThreshold = 0;
			table.Refresh();

			for (var child = (Widget)table; child != null; child = child.Parent)
			{
				if (child.Desktop != null)
				{
					child.Desktop.Render();

					break;
				}
			}
		}

		private static List<string> BoundNames(VirtualTable<Entry> table)
		{
			var names = new List<string>();
			foreach (var child in Collect<VirtualTableRow>(table))
			{
				if (child.Visible)
				{
					names.Add(((Label)FirstCell(child)).Text);
				}
			}

			return names;
		}

		private static Widget FirstCell(VirtualTableRow row)
		{
			foreach (var child in row.Children)
			{
				return child;
			}

			throw new InvalidOperationException("row has no cells");
		}

		private static VirtualTableViewport Viewport(VirtualTable<Entry> table)
		{
			foreach (var child in table.Children)
			{
				if (child is VirtualTableViewport viewport && !(child is VirtualTableHeaderHost))
				{
					return viewport;
				}
			}

			throw new InvalidOperationException("table has no viewport");
		}

		#region First render

		[Test]
		public void RendersTheFirstScreenfulOfRows()
		{
			var table = MakeTable(MakeRows(1000), out _);

			var names = BoundNames(table);

			Assert.IsNotEmpty(names, "nothing was bound");
			Assert.AreEqual("row 0", names[0]);
			Assert.Contains("row 9", names, "a 200px viewport of 20px rows must reach row 9");
		}

		[Test]
		public void AnEmptySourceBindsNothing()
		{
			var table = MakeTable(new List<Entry>(), out _);

			CollectionAssert.IsEmpty(BoundNames(table));
		}

		[Test]
		public void NoSourceBindsNothing()
		{
			var table = new VirtualTable<Entry> { RowSizing = RowSizing.Pixels(RowHeight) };
			table.Columns.Add(TableColumn.Text<Entry>("Name", e => e.Name));

			var root = new Panel { Width = 300, Height = ViewportHeight };
			root.Widgets.Add(table);
			var desktop = new Desktop
			{
				BoundsFetcher = () => new Rectangle(0, 0, 300, ViewportHeight),
				Root = root
			};

			Assert.DoesNotThrow(() => desktop.Render());
			CollectionAssert.IsEmpty(BoundNames(table));
		}

		#endregion

		#region Virtualization invariants

		[Test]
		public void WidgetCountIsBoundedByTheViewportNotTheRowCount()
		{
			var small = MakeTable(MakeRows(50), out _);
			var huge = MakeTable(MakeRows(400_000), out _);

			// Force the rebuild inline: past AsyncRebuildThreshold it goes to the thread pool and the pool
			// would not be sized yet when this reads it.
			ForceSynchronousRebuild(small);
			ForceSynchronousRebuild(huge);

			var smallPool = Collect<VirtualTableRow>(small).Count;
			var hugePool = Collect<VirtualTableRow>(huge).Count;

			Assert.AreEqual(smallPool, hugePool, "pool size must not track the row count");
			Assert.Less(hugePool, 30, $"a 200px viewport should hold ~15 slots, not {hugePool}");
		}

		[Test]
		public void ScrollingDoesNotMutateTheViewportsChildren()
		{
			var table = MakeTable(MakeRows(1000), out var desktop);
			var viewport = Viewport(table);

			var before = new List<Widget>();
			foreach (var child in viewport.Children)
			{
				before.Add(child);
			}

			for (var offset = 0; offset < 400; offset += 7)
			{
				table.SetScrollOffset(offset);
				desktop.Render();
			}

			var after = new List<Widget>();
			foreach (var child in viewport.Children)
			{
				after.Add(child);
			}

			CollectionAssert.AreEqual(before, after,
				"a Children mutation per scroll tick blows every ancestor's measure cache");
		}

		[Test]
		public void PoolRowsParentToTheClippingViewport()
		{
			var table = MakeTable(MakeRows(1000), out _);
			var viewport = Viewport(table);

			Assert.IsTrue(viewport.ClipToBounds, "the row host must establish the clip rect");

			var rows = Collect<VirtualTableRow>(table);
			Assert.IsNotEmpty(rows);

			foreach (var row in rows)
			{
				Assert.AreSame(viewport, row.Parent,
					"a row parented to the table would stay clickable where it is clipped away");
			}
		}

		[Test]
		public void SurplusSlotsAreParkedRatherThanRemoved()
		{
			var table = MakeTable(MakeRows(3), out _);
			var rows = Collect<VirtualTableRow>(table);

			var visible = 0;
			var parked = 0;
			foreach (var row in rows)
			{
				if (row.Visible)
				{
					visible++;
				}
				else
				{
					parked++;
					Assert.AreEqual(-1, row.RowIndex, "a parked slot must not claim a row");
				}
			}

			Assert.AreEqual(3, visible);
			Assert.Greater(parked, 0, "fewer rows than slots must leave the surplus parked, not deleted");
		}

		#endregion

		#region Scrolling

		[Test]
		public void ScrollingRebindsTheSameSlotsToNewRows()
		{
			var table = MakeTable(MakeRows(1000), out var desktop);

			table.SetScrollOffset(20 * RowHeight);
			desktop.Render();

			var names = BoundNames(table);

			Assert.Contains("row 20", names);
			CollectionAssert.DoesNotContain(names, "row 0");
		}

		[Test]
		public void TheScrollOffsetIsClampedToTheExtent()
		{
			var table = MakeTable(MakeRows(100), out var desktop);

			table.SetScrollOffset(int.MaxValue);
			desktop.Render();

			Assert.AreEqual(100 * RowHeight - ViewportHeight, table.ScrollOffset);
			Assert.Contains("row 99", BoundNames(table), "the last row must be reachable");
		}

		[Test]
		public void ContentShorterThanTheViewportDoesNotScroll()
		{
			var table = MakeTable(MakeRows(3), out var desktop);

			table.SetScrollOffset(500);
			desktop.Render();

			Assert.AreEqual(0, table.ScrollOffset);
		}

		[Test]
		public void RowQuantizationSnapsToRowBoundaries()
		{
			var rows = MakeRows(1000);
			var table = MakeTable(rows, out var desktop);
			table.ScrollUnit = ScrollUnit.Row;

			table.SetScrollOffset(47);
			desktop.Render();

			Assert.AreEqual(40, table.ScrollOffset);
		}

		[Test]
		public void TheScrollOffsetReturnsToTheTopOnAQueryChange()
		{
			var table = MakeTable(MakeRows(1000), out var desktop);
			table.SetScrollOffset(500);
			desktop.Render();
			Assert.AreEqual(500, table.ScrollOffset);

			table.Filter = Columns.Level().GreaterOrEqual(0);
			desktop.Render();

			Assert.AreEqual(0, table.ScrollOffset, "a reorder makes the old position meaningless");
		}

		#endregion

		#region Query

		[Test]
		public void RowCountIsCorrectBeforeTheNextLayoutPass()
		{
			// The trap this guards: RowCount used to report what the last layout pass bound against, so
			// reading it straight after assigning a filter gave the pre-filter number.
			var table = MakeTable(MakeRows(100), out _);
			Assert.AreEqual(100, table.RowCount);

			table.Filter = Columns.Level().GreaterOrEqual(90);

			Assert.AreEqual(10, table.RowCount, "no render has happened yet and the count must still be right");
		}

		[Test]
		public void AFilterReachesTheSourceInTheSamePass()
		{
			var table = MakeTable(MakeRows(100), out var desktop);

			table.Filter = Columns.Level().GreaterOrEqual(90);
			desktop.Render();

			var names = BoundNames(table);

			Assert.AreEqual("row 90", names[0], "the pass that applies a filter must also render it");
			Assert.AreEqual(10, names.Count);
		}

		[Test]
		public void ASortReachesTheSourceInTheSamePass()
		{
			var table = MakeTable(MakeRows(100), out var desktop);

			table.Sort.Add(Columns.Level().Descending());
			desktop.Render();

			Assert.AreEqual("row 99", BoundNames(table)[0]);
		}

		[Test]
		public void MutatingSortBumpsTheQueryVersion()
		{
			var table = MakeTable(MakeRows(10), out _);
			var before = table.QueryVersion;

			table.Sort.Add(Columns.Level().Descending());

			Assert.Greater(table.QueryVersion, before);
		}

		[Test]
		public void AColumnsComparisonDecidesItsOwnTextTests()
		{
			var rows = new List<Entry> { Columns.Row("Boat"), Columns.Row("boat") };
			var table = MakeTable(rows, out var desktop);
			var ordinal = TableColumn.Text<Entry>("Name", e => e.Name, comparison: StringComparison.Ordinal);

			table.Filter = ordinal.Contains("boat");
			desktop.Render();

			CollectionAssert.AreEqual(new[] { "boat" }, BoundNames(table));
		}

		#endregion

		#region State overlays

		[Test]
		public void AnEmptySourceShowsTheEmptyTemplateInsteadOfTheRows()
		{
			var table = new VirtualTable<Entry>
			{
				// Chrome has its own fixture; these are about rows.
				ShowHeader = false,
				RowSizing = RowSizing.Pixels(RowHeight),
				EmptyContent = new TableContent(() => new Label { Text = "nothing here" }),
				Source = new InMemoryRowSource<Entry>(new List<Entry>())
			};
			table.Columns.Add(TableColumn.Text<Entry>("Name", e => e.Name));

			var root = new Panel { Width = 300, Height = ViewportHeight };
			root.Widgets.Add(table);
			var desktop = new Desktop
			{
				BoundsFetcher = () => new Rectangle(0, 0, 300, ViewportHeight),
				Root = root
			};
			desktop.Render();

			Assert.IsFalse(Viewport(table).Visible, "the pool must be hidden wholesale behind an overlay");

			var labels = Collect<Label>(table);
			var found = false;
			foreach (var label in labels)
			{
				found |= label.Text == "nothing here" && label.Visible;
			}

			Assert.IsTrue(found, "the empty template was not shown");
		}

		[Test]
		public void RowsArrivingHideTheOverlayAgain()
		{
			var rows = new List<Entry>();
			var source = new InMemoryRowSource<Entry>(rows);

			var table = new VirtualTable<Entry>
			{
				// Chrome has its own fixture; these are about rows.
				ShowHeader = false,
				RowSizing = RowSizing.Pixels(RowHeight),
				EmptyContent = new TableContent(() => new Label { Text = "nothing here" }),
				Source = source
			};
			table.Columns.Add(TableColumn.Text<Entry>("Name", e => e.Name));

			var root = new Panel { Width = 300, Height = ViewportHeight };
			root.Widgets.Add(table);
			var desktop = new Desktop
			{
				BoundsFetcher = () => new Rectangle(0, 0, 300, ViewportHeight),
				Root = root
			};
			desktop.Render();
			Assert.IsFalse(Viewport(table).Visible);

			rows.Add(Columns.Row("first"));
			table.Refresh();
			desktop.Render();

			Assert.IsTrue(Viewport(table).Visible);
			CollectionAssert.AreEqual(new[] { "first" }, BoundNames(table));
		}

		[Test]
		public void ANullTemplateRendersNothingRatherThanThrowing()
		{
			var table = MakeTable(new List<Entry>(), out var desktop);

			Assert.DoesNotThrow(() => desktop.Render());
			Assert.IsFalse(Viewport(table).Visible);
		}

		#endregion

		#region Columns

		[Test]
		public void AddingAColumnRebuildsEveryRowsCells()
		{
			var table = MakeTable(MakeRows(100), out var desktop);
			var before = FirstVisibleRow(table).Children.Count;

			table.Columns.Add(TableColumn.Bool<Entry>("Flagged", e => e.Flagged, ColumnSizing.Pixels(20)));
			desktop.Render();

			Assert.AreEqual(before + 1, FirstVisibleRow(table).Children.Count);
		}

		[Test]
		public void RemovingAColumnRebuildsEveryRowsCells()
		{
			var table = MakeTable(MakeRows(100), out var desktop);
			var before = FirstVisibleRow(table).Children.Count;

			table.Columns.RemoveAt(1);
			desktop.Render();

			Assert.AreEqual(before - 1, FirstVisibleRow(table).Children.Count);
		}

		[Test]
		public void AFixedColumnKeepsItsWidthAndFillTakesTheRest()
		{
			var table = MakeTable(MakeRows(100), out _);
			var row = FirstVisibleRow(table);

			var cells = new List<Widget>();
			foreach (var cell in row.Children)
			{
				cells.Add(cell);
			}

			// ContainerBounds is the slice the row handed the cell; Bounds is the widget's own size inside
			// it, which for a right-aligned label is just the text.
			Assert.AreEqual(60, cells[1].ContainerBounds.Width, "the pixel column must keep its declared width");
			Assert.Greater(cells[0].ContainerBounds.Width, 0, "the fill column must get what is left");
			Assert.AreEqual(row.ActualBounds.Width,
				cells[0].ContainerBounds.Width + cells[1].ContainerBounds.Width,
				"the slices must tile the row exactly");
		}

		private static VirtualTableRow FirstVisibleRow(VirtualTable<Entry> table)
		{
			foreach (var row in Collect<VirtualTableRow>(table))
			{
				if (row.Visible)
				{
					return row;
				}
			}

			throw new InvalidOperationException("no visible row");
		}

		#endregion

		#region Sizing

		[Test]
		public void AutoRowHeightMeasuresRealWidgetsRatherThanGuessing()
		{
			var rows = MakeRows(100);
			var table = new VirtualTable<Entry>
			{
				// Chrome has its own fixture; these are about rows.
				ShowHeader = false,
				RowSizing = RowSizing.Auto(),
				Source = new InMemoryRowSource<Entry>(rows)
			};
			table.Columns.Add(TableColumn.Text<Entry>("Name", e => e.Name, ColumnSizing.Fill()));

			var root = new Panel { Width = 300, Height = ViewportHeight };
			root.Widgets.Add(table);
			var desktop = new Desktop
			{
				BoundsFetcher = () => new Rectangle(0, 0, 300, ViewportHeight),
				Root = root
			};
			desktop.Render();

			var row = FirstVisibleRow(table);

			Assert.Greater(row.Bounds.Height, 0);
			Assert.Less(row.Bounds.Height, ViewportHeight, "a sampled row height must not swallow the viewport");
		}

		[Test]
		public void PerItemSizingWithoutAProviderThrows()
		{
			var table = new VirtualTable<Entry>
			{
				// Chrome has its own fixture; these are about rows.
				ShowHeader = false,
				RowSizing = RowSizing.PerItem(),
				Source = new InMemoryRowSource<Entry>(MakeRows(10))
			};
			table.Columns.Add(TableColumn.Text<Entry>("Name", e => e.Name));

			var root = new Panel { Width = 300, Height = ViewportHeight };
			root.Widgets.Add(table);
			var desktop = new Desktop
			{
				BoundsFetcher = () => new Rectangle(0, 0, 300, ViewportHeight),
				Root = root
			};

			Assert.Throws<InvalidOperationException>(() => desktop.Render());
		}

		[Test]
		public void PerItemSizingGivesEachRowItsOwnHeight()
		{
			var rows = MakeRows(20);
			var table = new VirtualTable<Entry>
			{
				// Chrome has its own fixture; these are about rows.
				ShowHeader = false,
				RowHeightProvider = e => 10 + e.Level % 3 * 10,
				RowSizing = RowSizing.PerItem(10),
				Source = new InMemoryRowSource<Entry>(rows)
			};
			table.Columns.Add(TableColumn.Text<Entry>("Name", e => e.Name, ColumnSizing.Fill()));

			var root = new Panel { Width = 300, Height = ViewportHeight };
			root.Widgets.Add(table);
			var desktop = new Desktop
			{
				BoundsFetcher = () => new Rectangle(0, 0, 300, ViewportHeight),
				Root = root
			};
			desktop.Render();

			var heights = new List<int>();
			foreach (var row in Collect<VirtualTableRow>(table))
			{
				if (row.Visible)
				{
					heights.Add(row.Bounds.Height);
				}
			}

			CollectionAssert.Contains(heights, 10);
			CollectionAssert.Contains(heights, 20);
			CollectionAssert.Contains(heights, 30);
		}

		#endregion

		#region Markup shim

		[Test]
		public void TheNonGenericShimLoadsFromMarkup()
		{
			// Markup resolves an element to a type by simple name, and a generic type's CLR name carries a
			// backtick - not a valid XML name character - so the non-generic shim is the only reachable
			// spelling. It is reachable only because Project registers the Virtualization namespace.
			var project = Project.LoadFromXml("<Project><VirtualTable /></Project>");

			Assert.IsInstanceOf<VirtualTable>(project.Root);
			Assert.IsInstanceOf<VirtualTable<object>>(project.Root);
		}

		[Test]
		public void TheGenericTableIsNotReachableFromMarkup()
		{
			Assert.IsTrue(typeof(VirtualTable<>).Name.Contains("`"));
			Assert.Throws<System.Xml.XmlException>(
				() => System.Xml.Linq.XElement.Parse("<" + typeof(VirtualTable<>).Name + " />"));
		}

		[Test]
		public void TheNonGenericShimConstructsAndLaysOut()
		{
			var table = new VirtualTable
			{
				RowSizing = RowSizing.Pixels(RowHeight),
				Source = new InMemoryRowSource<object>(new List<object> { "a", "b" })
			};
			table.Columns.Add(TableColumn.Text<object>("Value", o => o.ToString(), ColumnSizing.Fill()));

			var root = new Panel { Width = 300, Height = ViewportHeight };
			root.Widgets.Add(table);
			var desktop = new Desktop
			{
				BoundsFetcher = () => new Rectangle(0, 0, 300, ViewportHeight),
				Root = root
			};

			Assert.DoesNotThrow(() => desktop.Render());
		}

		#endregion
	}
}
