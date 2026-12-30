using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Myra.Graphics2D.Brushes;
using Myra.Graphics2D.UI;
using Myra.Graphics2D.UI.Virtualization;
using NUnit.Framework;

namespace Myra.Tests.Virtualization
{
	/// <summary>
	/// Wheel, thumb drag, track paging, row hover painting and the centred state overlay - the parts that
	/// only exist once something actually drives the widget with a mouse.
	/// </summary>
	[TestFixture]
	public class VirtualTableScrollingTests
	{
		private const int RowHeight = 20;
		private const int ViewportHeight = 200;

		private Func<MouseInfo> _originalGetter;
		private MouseInfo _mouse;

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

		private static List<Entry> MakeRows(int count)
		{
			var rows = new List<Entry>(count);
			for (var i = 0; i < count; i++)
			{
				rows.Add(Columns.Row("row " + i, i));
			}

			return rows;
		}

		private static VirtualTable<Entry> MakeTable(int rowCount, out Desktop desktop)
		{
			var table = new VirtualTable<Entry>
			{
				// Chrome has its own fixture; these are about rows.
				ShowHeader = false,
				RowSizing = RowSizing.Pixels(RowHeight),
				RowSelection = { Mode = TableSelectionMode.Multi },
				Source = new InMemoryRowSource<Entry>(MakeRows(rowCount))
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

		private void Wheel(Desktop desktop, int notches)
		{
			_mouse.Position = new Point(10, 50);
			desktop.Render();

			_mouse.Wheel += notches * 120;
			desktop.Render();
		}

		#region Wheel

		[Test]
		public void TheWheelScrollsTheView()
		{
			var table = MakeTable(1000, out var desktop);

			Wheel(desktop, -1);

			Assert.AreEqual(table.ScrollMultiplier * RowHeight, table.ScrollOffset,
				"one notch moves ScrollMultiplier rows");
		}

		[Test]
		public void TheWheelScrollsBackUp()
		{
			var table = MakeTable(1000, out var desktop);
			Wheel(desktop, -4);
			var down = table.ScrollOffset;

			Wheel(desktop, 1);

			Assert.Less(table.ScrollOffset, down);
		}

		[Test]
		public void TheWheelIsNotClaimedWhenEverythingFits()
		{
			// Otherwise a table that needs no scrolling swallows the wheel from whatever is behind it.
			var table = MakeTable(3, out _);

			Assert.IsFalse(table.AcceptsMouseWheel);
		}

		[Test]
		public void TheWheelIsClaimedWhenThereIsSomewhereToGo()
		{
			var table = MakeTable(1000, out _);

			Assert.IsTrue(table.AcceptsMouseWheel);
		}

		#endregion

		#region Thumb drag

		/// <summary>Presses on a point, moves to another, releases - one full drag.</summary>
		private void Drag(Desktop desktop, Point from, Point to)
		{
			_mouse.IsLeftButtonDown = false;
			_mouse.Position = from;
			desktop.Render();

			_mouse.IsLeftButtonDown = true;
			desktop.Render();

			_mouse.Position = to;
			desktop.Render();

			_mouse.IsLeftButtonDown = false;
			desktop.Render();
		}

		/// <summary>
		/// A point on the vertical thumb while the view is at the top. The thumb is anchored to the track's
		/// top there and is at least the knob image tall, so the second pixel is inside it - whereas a few
		/// pixels lower lands on the track and pages instead of dragging.
		/// </summary>
		private static Point ThumbGrip() => new Point(300 - 8, 2);

		[Test]
		public void AThumbDragIsMeasuredFromWhereItStarted()
		{
			// Absolute, not accumulated per move: dragging down then back to the start must land exactly
			// where it began, with no rounding drift from the thumb-to-offset mapping.
			var table = MakeTable(1000, out var desktop);
			var start = ThumbGrip();

			_mouse.IsLeftButtonDown = false;
			_mouse.Position = start;
			desktop.Render();

			_mouse.IsLeftButtonDown = true;
			desktop.Render();

			_mouse.Position = new Point(start.X, 150);
			desktop.Render();
			Assert.Greater(table.ScrollOffset, 0, "the drag did not move the view");

			_mouse.Position = start;
			desktop.Render();
			Assert.AreEqual(0, table.ScrollOffset);

			_mouse.IsLeftButtonDown = false;
			desktop.Render();
		}

		[Test]
		public void ClickingTheTrackBelowTheThumbPagesDown()
		{
			var table = MakeTable(1000, out var desktop);

			_mouse.IsLeftButtonDown = false;
			_mouse.Position = new Point(300 - 8, ViewportHeight - 4);
			desktop.Render();
			_mouse.IsLeftButtonDown = true;
			desktop.Render();

			Assert.AreEqual(ViewportHeight, table.ScrollOffset, "a track click moves one viewport");
		}

		[Test]
		public void ScrollBarInputIsNotAlsoASelection()
		{
			var table = MakeTable(1000, out var desktop);

			Drag(desktop, ThumbGrip(), new Point(300 - 8, 120));

			Assert.AreEqual(TableSelectionState.None, table.SelectionState,
				"scroll input must be consumed before selection sees it");
		}

		#endregion

		#region Row painting

		private static VirtualTableRow RowAt(VirtualTable<Entry> table, int index)
		{
			var found = new List<VirtualTableRow>();
			Gather(table, found);

			foreach (var row in found)
			{
				if (row.RowIndex == index)
				{
					return row;
				}
			}

			throw new InvalidOperationException($"row {index} is not bound");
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

		[Test]
		public void AnUnselectedRowGetsAHoverBrush()
		{
			var table = MakeTable(1000, out var desktop);
			table.RowStyle.HoverBackground = new SolidBrush(Color.Teal);
			desktop.Render();

			Assert.AreSame(table.RowStyle.HoverBackground, RowAt(table, 1).OverBackground);
		}

		[Test]
		public void HoveringASelectedRowKeepsTheSelectionColour()
		{
			// The bug this guards: with a distinct hover brush on a selected row, hovering it made it look
			// unselected, and the selection colour only appeared once the mouse left.
			var table = MakeTable(1000, out var desktop);
			table.RowStyle.SelectedBackground = new SolidBrush(Color.Navy);
			table.RowStyle.SelectedHoverBackground = null;
			table.Select(1);
			desktop.Render();

			var row = RowAt(table, 1);

			Assert.AreSame(table.RowStyle.SelectedBackground, row.Background);
			Assert.AreSame(table.RowStyle.SelectedBackground, row.OverBackground,
				"a null hover brush must fall back to the selection colour, not to nothing");
		}

		[Test]
		public void AnExplicitSelectionHoverBrushIsUsed()
		{
			var table = MakeTable(1000, out var desktop);
			table.RowStyle.SelectedBackground = new SolidBrush(Color.Navy);
			table.RowStyle.SelectedHoverBackground = new SolidBrush(Color.RoyalBlue);
			table.Select(1);
			desktop.Render();

			Assert.AreSame(table.RowStyle.SelectedHoverBackground, RowAt(table, 1).OverBackground);
		}

		[Test]
		public void TheDefaultSkinGivesRowsAHoverBrushAndNoSelectionHoverBrush()
		{
			var table = MakeTable(1000, out _);

			Assert.IsNotNull(table.RowStyle.SelectedBackground);
			Assert.IsNotNull(table.RowStyle.HoverBackground, "unselected rows must highlight on hover");
			Assert.IsNull(table.RowStyle.SelectedHoverBackground,
				"a selected row keeps its colour on hover unless a consumer says otherwise");
		}

		#endregion

		#region State overlay

		[Test]
		public void TheStateOverlayIsCentred()
		{
			var table = new VirtualTable<Entry>
			{
				// Chrome has its own fixture; these are about rows.
				ShowHeader = false,
				RowSizing = RowSizing.Pixels(RowHeight),
				EmptyContent = TableTemplates.Text("No rows."),
				Source = new InMemoryRowSource<Entry>(new List<Entry>())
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

			var overlay = FindOverlayLabel(table, out var host);

			Assert.IsNotNull(overlay, "the empty template was not added");
			Assert.AreEqual(HorizontalAlignment.Center, overlay.HorizontalAlignment);
			Assert.AreEqual(VerticalAlignment.Center, overlay.VerticalAlignment);
			Assert.Greater(host.Bounds.Height, overlay.Bounds.Height,
				"the host fills the table so a background can cover it, with the message centred inside");
		}

		/// <summary>The overlay message, and the host panel that fills the table behind it.</summary>
		private static Label FindOverlayLabel(Widget table, out Widget host)
		{
			foreach (var child in table.Children)
			{
				foreach (var grandchild in child.Children)
				{
					if (grandchild is Label label)
					{
						host = child;

						return label;
					}
				}
			}

			host = null;

			return null;
		}

		[Test]
		public void AnOverlayCanPaintTheTableBehindIt()
		{
			var table = new VirtualTable<Entry>
			{
				ShowHeader = false,
				RowSizing = RowSizing.Pixels(RowHeight),
				EmptyContent = TableTemplates.Text("No rows."),
				OverlayBackground = new SolidBrush(Color.DarkSlateGray),
				Source = new InMemoryRowSource<Entry>(new List<Entry>())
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

			Assert.IsNotNull(FindOverlayLabel(table, out var host));
			Assert.AreSame(table.OverlayBackground, host.Background);
			Assert.AreEqual(ViewportHeight, host.Bounds.Height, "the brush has to cover the whole table");
		}

		#endregion
	}
}
