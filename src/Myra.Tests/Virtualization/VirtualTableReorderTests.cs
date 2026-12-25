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
	/// Column reorder: a header press that travels becomes a drag, one that does not stays a sort.
	/// </summary>
	[TestFixture]
	public class VirtualTableReorderTests
	{
		private const int RowHeight = 20;
		private const int ViewportHeight = 200;
		private const int TableWidth = 400;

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

		private static VirtualTable<Entry> MakeTable(out Desktop desktop, bool withSelection = false)
		{
			var table = new VirtualTable<Entry>
			{
				RowSizing = RowSizing.Pixels(RowHeight),
				Overscan = 0,
				RowSelection = { ShowColumn = withSelection },
				Source = new InMemoryRowSource<Entry>(MakeRows(20))
			};

			// Pinned long, so a test that means to be a click cannot become a grab because a render was
			// slow. The tests about the hold set it themselves.
			table.ReorderGrabDelay = TimeSpan.FromMinutes(1);

			table.Columns.Add(TableColumn.Text<Entry>("A", e => e.Name, ColumnSizing.Pixels(80)));
			table.Columns.Add(TableColumn.Text<Entry>("B", e => e.Name, ColumnSizing.Pixels(80)));
			table.Columns.Add(TableColumn.Text<Entry>("C", e => e.Name, ColumnSizing.Pixels(80)));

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

		private static string Order(VirtualTable<Entry> table)
		{
			var order = string.Empty;
			foreach (var column in table.Columns)
			{
				order += column.Header;
			}

			return order;
		}

		/// <summary>
		/// Centre of the header cell showing <paramref name="header"/>. Measured from the header itself, so
		/// the selection column's own width never has to be guessed at.
		/// </summary>
		private static int HeaderCentre(VirtualTable<Entry> table, string header)
		{
			var found = new List<VirtualTableHeaderRow>();
			Gather(table, found);

			var slot = table.RowSelection.ShowColumn ? 1 : 0;
			foreach (var column in table.Columns)
			{
				if (column.Header == header)
				{
					break;
				}

				slot++;
			}

			var cell = found[0].GetCellForTest(slot);

			return cell.ToGlobal(Point.Zero).X + cell.ContainerBounds.Width / 2;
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

		/// <summary>Presses at <paramref name="fromX"/> in the header, drags to <paramref name="toX"/>, releases.</summary>
		private void Drag(Desktop desktop, int fromX, int toX)
		{
			_mouse.IsLeftButtonDown = false;
			_mouse.Position = new Point(fromX, 5);
			desktop.Render();

			_mouse.IsLeftButtonDown = true;
			desktop.Render();

			_mouse.Position = new Point(toX, 5);
			desktop.Render();

			_mouse.IsLeftButtonDown = false;
			desktop.Render();
		}

		[Test]
		public void DraggingAHeaderToTheRightMovesItsColumn()
		{
			var table = MakeTable(out var desktop);
			Assert.AreEqual("ABC", Order(table));

			Drag(desktop, HeaderCentre(table, "A"), HeaderCentre(table, "C"));

			Assert.AreEqual("BCA", Order(table));
		}

		[Test]
		public void DraggingAHeaderToTheLeftMovesItsColumn()
		{
			var table = MakeTable(out var desktop);

			// Into A's left half, not its centre: the centre is the tie point of the midpoint rule.
			Drag(desktop, HeaderCentre(table, "C"), HeaderCentre(table, "A") - 20);

			Assert.AreEqual("CAB", Order(table));
		}

		/// <summary>
		/// A column's midpoint decides which side of it a drop lands on, which is what lets a drop between
		/// two columns be aimed at all.
		/// </summary>
		[Test]
		public void AColumnsMidpointDecidesWhichSideADropLandsOn()
		{
			var left = MakeTable(out var leftDesktop);
			Drag(leftDesktop, HeaderCentre(left, "C"), HeaderCentre(left, "B") - 20);
			Assert.AreEqual("ACB", Order(left), "the left half puts it before B");

			var right = MakeTable(out var rightDesktop);
			Drag(rightDesktop, HeaderCentre(right, "C"), HeaderCentre(right, "B") + 20);
			Assert.AreEqual("ABC", Order(right), "the right half puts it after B, where it already was");

			var past = MakeTable(out var pastDesktop);
			Drag(pastDesktop, HeaderCentre(past, "A"), HeaderCentre(past, "B") + 20);
			Assert.AreEqual("BAC", Order(past), "and after B is a real move for a column from its left");
		}

		/// <summary>
		/// A press that does not travel is a click, and a header click sorts.
		/// </summary>
		[Test]
		public void APressThatDoesNotTravelStillSorts()
		{
			var table = MakeTable(out var desktop);
			var centre = HeaderCentre(table, "B");

			Drag(desktop, centre, centre + 1);

			Assert.AreEqual("ABC", Order(table), "a one-pixel wobble must not move a column");
			Assert.AreEqual(1, table.Sort.Count);
			Assert.AreSame(table.Columns[1], table.Sort[0].Column);
		}

		/// <summary>A drag is not a click, so it must not also sort the column it moved.</summary>
		[Test]
		public void ADragDoesNotAlsoSort()
		{
			var table = MakeTable(out var desktop);

			Drag(desktop, HeaderCentre(table, "A"), HeaderCentre(table, "C"));

			CollectionAssert.IsEmpty(table.Sort);
		}

		[Test]
		public void ReorderCanBeTurnedOff()
		{
			var table = MakeTable(out var desktop);
			table.ReorderableColumns = false;

			Drag(desktop, HeaderCentre(table, "A"), HeaderCentre(table, "C"));

			Assert.AreEqual("ABC", Order(table));
		}

		/// <summary>
		/// Turning reorder off must not take the header's sort with it.
		/// </summary>
		/// <remarks>
		/// The sort runs off the record the press leaves behind, so bailing out of arming because the
		/// column cannot move left the release with nothing to sort.
		/// </remarks>
		[Test]
		public void TurningReorderOffLeavesTheHeaderSortWorking()
		{
			var table = MakeTable(out var desktop);
			table.ReorderableColumns = false;
			var centre = HeaderCentre(table, "B");

			Drag(desktop, centre, centre);
			Assert.AreEqual(1, table.Sort.Count, "a header click must still sort with reorder off");
			Assert.AreSame(table.Columns[1], table.Sort[0].Column);

			Drag(desktop, centre, centre);
			Assert.IsTrue(table.Sort[0].Descending, "and must still cycle");
		}

		/// <summary>
		/// A drag that goes nowhere still ends as a click, so an aborted reorder sorts rather than
		/// swallowing the gesture.
		/// </summary>
		[Test]
		public void TheGrabbedColumnIsMarkedOnAHeldPress()
		{
			var table = MakeTable(out var desktop);
			table.DraggedColumn = new SolidBrush(Color.Lime);
			table.ReorderGrabDelay = TimeSpan.Zero;

			Assert.AreEqual(0, MarkedColumns(desktop), "nothing is grabbed, so nothing is marked");

			var centre = HeaderCentre(table, "B");
			_mouse.IsLeftButtonDown = false;
			_mouse.Position = new Point(centre, 5);
			desktop.Render();
			_mouse.IsLeftButtonDown = true;
			desktop.Render();

			Assert.AreNotEqual(0, MarkedColumns(desktop), "a held press must show which column it grabbed");

			_mouse.IsLeftButtonDown = false;
			desktop.Render();

			Assert.AreEqual(0, MarkedColumns(desktop), "the mark goes with the press");
		}

		/// <summary>The hold has to elapse, or a plain click flashes the mark.</summary>
		[Test]
		public void TheMarkWaitsForTheHoldToElapse()
		{
			var table = MakeTable(out var desktop);
			table.DraggedColumn = new SolidBrush(Color.Lime);
			table.ReorderGrabDelay = TimeSpan.FromMinutes(1);

			var centre = HeaderCentre(table, "B");
			_mouse.IsLeftButtonDown = false;
			_mouse.Position = new Point(centre, 5);
			desktop.Render();
			_mouse.IsLeftButtonDown = true;
			desktop.Render();

			Assert.AreEqual(0, MarkedColumns(desktop), "the hold had not elapsed");

			_mouse.Position = new Point(centre + 40, 5);
			desktop.Render();

			Assert.AreNotEqual(0, MarkedColumns(desktop), "an actual drag marks it regardless of the hold");
		}

		/// <summary>A column that cannot move is never marked as grabbed.</summary>
		[Test]
		public void AColumnThatCannotMoveIsNeverMarked()
		{
			var table = MakeTable(out var desktop);
			table.DraggedColumn = new SolidBrush(Color.Lime);
			table.ReorderGrabDelay = TimeSpan.Zero;
			table.ReorderableColumns = false;

			var centre = HeaderCentre(table, "B");
			_mouse.IsLeftButtonDown = false;
			_mouse.Position = new Point(centre, 5);
			desktop.Render();
			_mouse.IsLeftButtonDown = true;
			desktop.Render();

			Assert.AreEqual(0, MarkedColumns(desktop));
		}

		/// <summary>
		/// A press held past the grab delay has taken the column, so releasing it is neither a move nor a
		/// click.
		/// </summary>
		/// <remarks>
		/// The alternative - sorting on that release - is what made the mark a lie: the column was shown as
		/// grabbed while the release was still going to sort it.
		/// </remarks>
		[Test]
		public void AHeldPressTakesTheColumnAndReleasingItSortsNothing()
		{
			var table = MakeTable(out var desktop);
			table.ReorderGrabDelay = TimeSpan.Zero;
			var centre = HeaderCentre(table, "B");

			_mouse.IsLeftButtonDown = false;
			_mouse.Position = new Point(centre, 5);
			desktop.Render();

			_mouse.IsLeftButtonDown = true;
			desktop.Render();
			Assert.IsTrue(table.IsReorderingColumn, "the hold has elapsed, so the column is taken");

			_mouse.IsLeftButtonDown = false;
			desktop.Render();

			CollectionAssert.IsEmpty(table.Sort, "a grabbed column must not sort when it is let go");
			Assert.AreEqual("ABC", Order(table), "and must not move either, having been aimed nowhere");
		}

		/// <summary>A press released before the hold elapses is still a click.</summary>
		[Test]
		public void APressReleasedBeforeTheHoldStillSorts()
		{
			var table = MakeTable(out var desktop);
			table.ReorderGrabDelay = TimeSpan.FromMinutes(1);
			var centre = HeaderCentre(table, "B");

			_mouse.IsLeftButtonDown = false;
			_mouse.Position = new Point(centre, 5);
			desktop.Render();

			_mouse.IsLeftButtonDown = true;
			desktop.Render();
			Assert.IsFalse(table.IsReorderingColumn);

			_mouse.IsLeftButtonDown = false;
			desktop.Render();

			Assert.AreEqual(1, table.Sort.Count);
			Assert.AreSame(table.Columns[1], table.Sort[0].Column);
		}

		/// <summary>Taking hold of a column must not stop it being dragged afterwards.</summary>
		[Test]
		public void AHeldColumnCanStillBeDragged()
		{
			var table = MakeTable(out var desktop);
			table.ReorderGrabDelay = TimeSpan.Zero;

			var from = HeaderCentre(table, "A");
			var to = HeaderCentre(table, "C");

			_mouse.IsLeftButtonDown = false;
			_mouse.Position = new Point(from, 5);
			desktop.Render();
			_mouse.IsLeftButtonDown = true;
			desktop.Render();

			_mouse.Position = new Point(to, 5);
			desktop.Render();
			_mouse.IsLeftButtonDown = false;
			desktop.Render();

			Assert.AreEqual("BCA", Order(table));
		}

		/// <summary>Leftmost x carrying the grab mark's colour, or 0 when it is nowhere.</summary>
		private static int MarkedColumns(Desktop desktop) => FirstMatchingColumn(desktop,
			pixel => pixel.G > 200 && pixel.R < 60);

		/// <summary>
		/// The selection column is not in <see cref="VirtualTable{T}.Columns"/>, so there is no element to
		/// move and nowhere for it to go.
		/// </summary>
		[Test]
		public void TheSelectionColumnCannotBeDragged()
		{
			var table = MakeTable(out var desktop, withSelection: true);

			Drag(desktop, 10, HeaderCentre(table, "C"));

			Assert.AreEqual("ABC", Order(table));
			Assert.IsTrue(table.RowSelection.ShowColumn);
		}

		/// <summary>Nor can a column be dropped in front of it.</summary>
		[Test]
		public void NoColumnCanBeDroppedBeforeTheSelectionColumn()
		{
			var table = MakeTable(out var desktop, withSelection: true);

			Drag(desktop, HeaderCentre(table, "C"), 2);

			Assert.AreEqual("CAB", Order(table), "the drop lands after the selection column, not before it");
		}

		/// <summary>With the selection column shown, a drop still lands where the cursor says.</summary>
		[Test]
		public void TheOffsetDoesNotShiftTheDropTarget()
		{
			var table = MakeTable(out var desktop, withSelection: true);

			Drag(desktop, HeaderCentre(table, "A"), HeaderCentre(table, "C"));

			Assert.AreEqual("BCA", Order(table));
		}

		/// <summary>The drag is reported while it lasts, so a host can dim or ghost the column.</summary>
		[Test]
		public void ADragIsReportedWhileItLasts()
		{
			var table = MakeTable(out var desktop);
			var from = HeaderCentre(table, "A");

			_mouse.IsLeftButtonDown = false;
			_mouse.Position = new Point(from, 5);
			desktop.Render();
			Assert.IsFalse(table.IsReorderingColumn);

			_mouse.IsLeftButtonDown = true;
			desktop.Render();
			Assert.IsFalse(table.IsReorderingColumn, "a press alone is not yet a drag");

			_mouse.Position = new Point(from + 40, 5);
			desktop.Render();
			Assert.IsTrue(table.IsReorderingColumn);

			_mouse.IsLeftButtonDown = false;
			desktop.Render();
			Assert.IsFalse(table.IsReorderingColumn);
		}

		/// <summary>A press below the header is a row click, not the start of a column drag.</summary>
		[Test]
		public void APressInTheBodyNeverStartsADrag()
		{
			var table = MakeTable(out var desktop);

			_mouse.IsLeftButtonDown = false;
			_mouse.Position = new Point(HeaderCentre(table, "A"), ViewportHeight / 2);
			desktop.Render();

			_mouse.IsLeftButtonDown = true;
			desktop.Render();

			_mouse.Position = new Point(HeaderCentre(table, "C"), ViewportHeight / 2);
			desktop.Render();

			Assert.IsFalse(table.IsReorderingColumn);

			_mouse.IsLeftButtonDown = false;
			desktop.Render();

			Assert.AreEqual("ABC", Order(table));
		}

		/// <summary>The indicator only paints mid-drag, and only where the drop would land.</summary>
		[Test]
		public void TheDropIndicatorPaintsAtTheTargetBoundary()
		{
			var table = MakeTable(out var desktop);
			table.DropIndicator = new LineStyle(new SolidBrush(Color.Red), 2);

			var from = HeaderCentre(table, "A");

			Assert.AreEqual(0, IndicatorColumns(desktop), "nothing is dragging, so nothing is drawn");

			_mouse.IsLeftButtonDown = false;
			_mouse.Position = new Point(from, 5);
			desktop.Render();
			_mouse.IsLeftButtonDown = true;
			desktop.Render();
			_mouse.Position = new Point(HeaderCentre(table, "C"), 5);
			desktop.Render();

			Assert.AreNotEqual(0, IndicatorColumns(desktop), "a drag in progress must mark its target");

			_mouse.IsLeftButtonDown = false;
			desktop.Render();

			Assert.AreEqual(0, IndicatorColumns(desktop), "the mark goes with the drag");
		}

		/// <summary>Leftmost x carrying the indicator's colour, or 0 when it is nowhere.</summary>
		private static int IndicatorColumns(Desktop desktop) => FirstMatchingColumn(desktop,
			pixel => pixel.R > 200 && pixel.G < 60);

		/// <summary>
		/// Leftmost x on the table's middle scanline whose pixel satisfies <paramref name="match"/>.
		/// </summary>
		/// <param name="desktop">The desktop to render.</param>
		/// <param name="match">Colour test.</param>
		/// <returns>The position, or 0 when nothing matches.</returns>
		private static int FirstMatchingColumn(Desktop desktop, Func<Color, bool> match)
		{
			var device = MyraEnvironment.GraphicsDevice;
			var pixels = new Color[TableWidth * ViewportHeight];

			using (var target = new Microsoft.Xna.Framework.Graphics.RenderTarget2D(device, TableWidth, ViewportHeight))
			{
				device.SetRenderTarget(target);
				device.Clear(Color.Black);
				desktop.Render();
				device.SetRenderTarget(null);
				target.GetData(pixels);
			}

			for (var x = 0; x < TableWidth; x++)
			{
				if (match(pixels[(ViewportHeight / 2) * TableWidth + x]))
				{
					return x;
				}
			}

			return 0;
		}
	}
}
