using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Myra.Graphics2D;
using Myra.Graphics2D.Brushes;
using Myra.Graphics2D.UI;
using Myra.Graphics2D.UI.Virtualization;
using NUnit.Framework;

namespace Myra.Tests.Virtualization
{
	/// <summary>
	/// What the pointer promises. Each state names what the next press or release would do, so a cursor
	/// that disagrees with the gesture is the bug these catch.
	/// </summary>
	[TestFixture]
	public class VirtualTableCursorTests
	{
		private const int RowHeight = 20;
		private const int ViewportHeight = 200;
		private const int TableWidth = 400;

		private Func<MouseInfo> _originalGetter;
		private MouseCursorType _originalDefault;
		private MouseInfo _mouse;

		[SetUp]
		public void SetUp()
		{
			_originalGetter = MyraEnvironment.MouseInfoGetter;
			_originalDefault = MyraEnvironment.DefaultMouseCursorType;
			_mouse = new MouseInfo { Position = new Point(-100, -100) };
			MyraEnvironment.MouseInfoGetter = () => _mouse;
		}

		[TearDown]
		public void TearDown()
		{
			MyraEnvironment.MouseInfoGetter = _originalGetter;
			MyraEnvironment.DefaultMouseCursorType = _originalDefault;
			MyraEnvironment.MouseCursorType = _originalDefault;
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

		private static VirtualTable<Entry> MakeTable(out Desktop desktop, ITableSource<Entry> source = null)
		{
			var table = new VirtualTable<Entry>
			{
				RowSizing = RowSizing.Pixels(RowHeight),
				Overscan = 0,
				Source = source ?? new InMemoryRowSource<Entry>(MakeRows(40))
			};

			table.Columns.Add(TableColumn.Text<Entry>("A", e => e.Name, ColumnSizing.Pixels(100)));
			table.Columns.Add(TableColumn.Text<Entry>("B", e => e.Name, ColumnSizing.Pixels(100)));
			table.Columns.Add(TableColumn.Image<Entry>("Icon", _ => null, ColumnSizing.Pixels(60)));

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

		/// <summary>Moves the pointer and lets the table report a cursor for where it landed.</summary>
		private void MoveTo(Desktop desktop, VirtualTable<Entry> table, int x, int y)
		{
			_mouse.Position = new Point(x, y);
			desktop.Render();
			table.OnMouseMoved();
		}

		private static int HeaderHeight(VirtualTable<Entry> table)
		{
			var found = new List<VirtualTableHeaderRow>();
			Gather(table, found);

			return found[0].ContainerBounds.Height;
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

		/// <summary>
		/// Everything that resolves a position to a column reads one axis, so a row border moves the
		/// boundary a resize grabs along with the cells it moved.
		/// </summary>
		[Test]
		public void ARowBorderMovesTheResizeBoundaryWithTheCells()
		{
			var table = MakeTable(out var desktop);
			table.RowStyle.FocusOutline = new BorderStyle(new SolidBrush(Color.Lime), new Thickness(4));
			desktop.Render();
			desktop.Render();

			// The first column's right edge is the border's 4 plus its own 100.
			MoveTo(desktop, table, 104, HeaderHeight(table) / 2);

			Assert.AreEqual(MouseCursorType.SizeWE, MyraEnvironment.MouseCursorType);

			// Within the grab zone of where the edge would be without the border, and outside the zone of
			// where it actually is.
			MoveTo(desktop, table, 96, HeaderHeight(table) / 2);

			Assert.AreNotEqual(MouseCursorType.SizeWE, MyraEnvironment.MouseCursorType,
				"the grab zone stayed where it was before the border moved the columns");
		}

		[Test]
		public void AResizeHandleSaysSoBeforeTheDrag()
		{
			var table = MakeTable(out var desktop);

			MoveTo(desktop, table, 100, HeaderHeight(table) / 2);

			Assert.AreEqual(MouseCursorType.SizeWE, MyraEnvironment.MouseCursorType);
		}

		/// <summary>A sortable header offers a pointer; one that cannot be ordered by does not.</summary>
		[Test]
		public void OnlyASortableHeaderOffersAPointer()
		{
			var table = MakeTable(out var desktop);
			var y = HeaderHeight(table) / 2;

			MoveTo(desktop, table, 40, y);
			Assert.AreEqual(MouseCursorType.Hand, MyraEnvironment.MouseCursorType, "column A can be sorted");

			MoveTo(desktop, table, 230, y);
			Assert.AreNotEqual(MouseCursorType.Hand, MyraEnvironment.MouseCursorType,
				"an image column has no comparer, so clicking it sorts nothing");
		}

		[Test]
		public void HeaderSortTurnedOffTakesThePointerWithIt()
		{
			var table = MakeTable(out var desktop);
			table.SortOnHeaderClick = false;

			MoveTo(desktop, table, 40, HeaderHeight(table) / 2);

			Assert.AreNotEqual(MouseCursorType.Hand, MyraEnvironment.MouseCursorType);
		}

		[Test]
		public void TheBodyKeepsTheDefaultCursor()
		{
			var table = MakeTable(out var desktop);

			MoveTo(desktop, table, 40, ViewportHeight / 2);

			Assert.AreEqual(MyraEnvironment.DefaultMouseCursorType, MyraEnvironment.MouseCursorType);
		}

		/// <summary>A source that is working says so, rather than looking idle.</summary>
		[Test]
		public void ABusySourceShowsTheWaitCursor()
		{
			var busy = new BusySource();
			var table = MakeTable(out var desktop, busy);

			MoveTo(desktop, table, 40, ViewportHeight / 2);

			Assert.AreEqual(MouseCursorType.Wait, MyraEnvironment.MouseCursorType);
		}

		/// <summary>Dragging a column says where it is going - or that it is going nowhere.</summary>
		[Test]
		public void ADragThatWouldChangeNothingSaysSo()
		{
			var table = MakeTable(out var desktop);
			var y = HeaderHeight(table) / 2;

			// Grab column A well inside it, clear of B's resize handle.
			_mouse.IsLeftButtonDown = false;
			MoveTo(desktop, table, 40, y);
			_mouse.IsLeftButtonDown = true;
			desktop.Render();

			// Still over its own slot: releasing here would move nothing.
			MoveTo(desktop, table, 55, y);
			Assert.IsTrue(table.IsReorderingColumn);
			Assert.AreEqual(MouseCursorType.No, MyraEnvironment.MouseCursorType);

			// Past B's midpoint, so the release would actually reorder.
			MoveTo(desktop, table, 190, y);
			Assert.AreEqual(MouseCursorType.SizeAll, MyraEnvironment.MouseCursorType);

			_mouse.IsLeftButtonDown = false;
			desktop.Render();
		}

		/// <summary>A source permanently mid-fetch.</summary>
		private sealed class BusySource : FakeTableSource<Entry>
		{
			public BusySource()
			{
				for (var i = 0; i < 40; i++)
				{
					SetRow(i, Columns.Row("row " + i, i));
				}

				LoadedCount = 40;
				TotalCount = 40;
				IsBusy = true;
			}
		}
	}
}
