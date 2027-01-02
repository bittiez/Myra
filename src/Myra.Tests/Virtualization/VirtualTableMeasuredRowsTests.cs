using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Myra.Graphics2D.UI;
using Myra.Graphics2D.UI.Virtualization;
using NUnit.Framework;

namespace Myra.Tests.Virtualization
{
	/// <summary>
	/// Rows whose height is learned by measuring them. The table has no uniform height to work from, so
	/// what is checked here is that the rows on screen are laid out at their real heights and that the
	/// reader's place survives the heights arriving.
	/// </summary>
	[TestFixture]
	public class VirtualTableMeasuredRowsTests
	{
		private const int TableWidth = 300;
		private const int TableHeight = 220;
		private const int TextWidth = 160;
		private const int Estimate = 24;

		private const string Short = "short";
		private const string Long =
			"a much longer line that has no chance of fitting onto one row at this width and so wraps";

		private static VirtualTable<Entry> MakeTable(out Desktop desktop, int rowCount = 200,
			bool wrap = true, int textWidth = TextWidth)
		{
			var rows = new List<Entry>();

			for (var i = 0; i < rowCount; i++)
			{
				rows.Add(Columns.Row(name: i % 2 == 0 ? Short : Long, level: i));
			}

			var text = TableColumn.Text<Entry>("Name", e => e.Name, ColumnSizing.Pixels(textWidth), "name");
			text.Wrap = wrap;

			var table = new VirtualTable<Entry>
			{
				RowSizing = RowSizing.Measured(Estimate),
				Overscan = 0,
				Source = new InMemoryRowSource<Entry>(rows)
			};

			table.Columns.Add(text);

			var root = new Panel { Width = TableWidth, Height = TableHeight };
			root.Widgets.Add(table);

			desktop = new Desktop
			{
				BoundsFetcher = () => new Rectangle(0, 0, TableWidth, TableHeight),
				Root = root
			};
			desktop.Render();

			return table;
		}

		private static MeasuredExtentMap MapOf(VirtualTable<Entry> table) =>
			(MeasuredExtentMap)table.ExtentMapForTest!;

		private static System.Collections.Generic.List<VirtualTableRow> RowsOf(Widget parent)
		{
			var found = new System.Collections.Generic.List<VirtualTableRow>();

			Gather(parent, found);

			return found;
		}

		private static void Gather(Widget parent, System.Collections.Generic.List<VirtualTableRow> found)
		{
			foreach (Widget child in parent.ChildrenCopy)
			{
				// The header is a row too, and it is not one of the pooled ones.
				if (child is VirtualTableRow row and not VirtualTableHeaderRow)
				{
					found.Add(row);
				}

				Gather(child, found);
			}
		}

		/// <summary>
		/// The bind loop runs only while the viewport is visible, so a table that goes empty has to park
		/// its pool on the way out - or it keeps the shape of the very rows the filter removed.
		/// </summary>
		[Test]
		public void FilteringEverythingAwayParksTheRowsItWasShowing()
		{
			VirtualTable<Entry> table = MakeTable(out Desktop desktop);
			desktop.Render();
			desktop.Render();

			Assert.That(RowsOf(table).FindAll(row => row.Visible), Is.Not.Empty, "rows to begin with");

            table.FreeText.Value = "nothing in the table matches this";
			desktop.Render();
			desktop.Render();

			Assert.That(table.State, Is.EqualTo(TableState.Empty));
			Assert.That(RowsOf(table).FindAll(row => row.Visible), Is.Empty, "no row kept its old shape");
			Assert.That(RowsOf(table).TrueForAll(row => row.RowIndex == -1), Is.True);
		}

		[Test]
		public void RowsComeBackWhenTheFilterDoes()
		{
			VirtualTable<Entry> table = MakeTable(out Desktop desktop);

			table.FreeText.Value = "nothing in the table matches this";
			desktop.Render();
			desktop.Render();

			table.FreeText.Value = string.Empty;
			desktop.Render();
			desktop.Render();

			Assert.That(table.State, Is.EqualTo(TableState.Rows));
			Assert.That(RowsOf(table).FindAll(row => row.Visible), Is.Not.Empty);
		}

		/// <summary>
		/// The estimate is what every unmeasured row is credited with, so carrying over an average taken
		/// from rows a filter has just removed leaves the scrollbar describing a set that is not there.
		/// </summary>
		[Test]
		public void FilteringGoesBackToTheDeclaredEstimateRatherThanTheOldAverage()
		{
			VirtualTable<Entry> table = MakeTable(out Desktop desktop);
			desktop.Render();
			desktop.Render();

			Assert.That(MapOf(table).MeasuredCount, Is.GreaterThan(0), "tall rows were measured first");

			table.FreeText.Value = Short;
			desktop.Render();
			desktop.Render();

			Assert.That(MapOf(table).EstimatedRowHeight, Is.EqualTo(Estimate));
		}

		[Test]
		public void TheRowsOnScreenAreMeasuredRatherThanEstimated()
		{
			VirtualTable<Entry> table = MakeTable(out _);
			MeasuredExtentMap map = MapOf(table);

			Assert.That(map.MeasuredCount, Is.GreaterThan(0));
			Assert.That(map.IsMeasured(0), Is.True);
		}

		[Test]
		public void AWrappingRowIsTallerThanOneThatFits()
		{
			VirtualTable<Entry> table = MakeTable(out _);
			MeasuredExtentMap map = MapOf(table);

			var shortHeight = map.OffsetOf(1) - map.OffsetOf(0);
			var longHeight = map.OffsetOf(2) - map.OffsetOf(1);

			Assert.That(longHeight, Is.GreaterThan(shortHeight), "the long line wrapped onto more lines");
		}

		[Test]
		public void RowsThatWereNeverShownStillCountAsTheEstimate()
		{
			VirtualTable<Entry> table = MakeTable(out _);
			MeasuredExtentMap map = MapOf(table);

			Assert.That(map.MeasuredCount, Is.LessThan(map.Count), "the whole table was not measured");
			Assert.That(map.IsMeasured(map.Count - 1), Is.False);
		}

		[Test]
		public void WithoutWrappingEveryRowMeasuresTheSame()
		{
			VirtualTable<Entry> table = MakeTable(out _, wrap: false);
			MeasuredExtentMap map = MapOf(table);

			var first = map.OffsetOf(1) - map.OffsetOf(0);
			var second = map.OffsetOf(2) - map.OffsetOf(1);

			Assert.That(second, Is.EqualTo(first));
		}

		/// <summary>
		/// The point of the anchor: scrolling into rows that have never been measured changes the heights
		/// above the viewport, and the row the reader is on must not slide out from under them.
		/// </summary>
		[Test]
		public void TheTopRowStaysTheTopRowAsHeightsAreLearned()
		{
			VirtualTable<Entry> table = MakeTable(out Desktop desktop);

			table.ScrollToIndex(60);
			desktop.Render();

			MeasuredExtentMap map = MapOf(table);
			var topIndex = map.IndexAt(table.ScrollOffset);

			// A second pass measures the rows around it; nothing the reader sees may move.
			desktop.Render();

			Assert.That(MapOf(table).IndexAt(table.ScrollOffset), Is.EqualTo(topIndex));
		}

		[Test]
		public void ScrollingDownAndBackLandsOnTheSameRow()
		{
			VirtualTable<Entry> table = MakeTable(out Desktop desktop);

			table.ScrollToIndex(120);
			desktop.Render();
			desktop.Render();

			var atDepth = MapOf(table).IndexAt(table.ScrollOffset);

			table.ScrollToStart();
			desktop.Render();
			table.ScrollToIndex(atDepth);
			desktop.Render();

			Assert.That(MapOf(table).IndexAt(table.ScrollOffset), Is.EqualTo(atDepth));
		}

		[Test]
		public void TheExtentGrowsPastTheEstimateOnceTallRowsAreSeen()
		{
			VirtualTable<Entry> table = MakeTable(out _);
			MeasuredExtentMap map = MapOf(table);

			Assert.That(map.Extent, Is.GreaterThan(map.Count * Estimate),
				"the wrapped rows are taller than the estimate they replaced");
		}

		/// <summary>
		/// A column resized changes what the text wraps into, so every height learned at the old width is
		/// wrong. The map is emptied and re-seeded from what it had learned.
		/// </summary>
		[Test]
		public void ResizingAColumnForgetsTheHeightsItLearned()
		{
			VirtualTable<Entry> table = MakeTable(out Desktop desktop);
			MeasuredExtentMap before = MapOf(table);

			var learnedEstimate = before.Extent / before.Count;

			((TextColumn<Entry>)table.Columns[0]).Sizing = ColumnSizing.Pixels(TextWidth / 2);
			desktop.Render();

			MeasuredExtentMap after = MapOf(table);

			Assert.That(after.EstimatedRowHeight, Is.Not.EqualTo(Estimate),
				"the estimate was re-seeded from what the old width taught it");
			Assert.That(after.EstimatedRowHeight, Is.GreaterThanOrEqualTo(learnedEstimate / 2));
		}

		/// <summary>
		/// The journal's own behaviour: parked at the bottom, rows arriving must pull the view down. The
		/// end of the extent is an estimate until the last rows have been measured, so this is the case
		/// most at risk from the estimate being wrong.
		/// </summary>
		[Test]
		public void AViewParkedAtTheEndFollowsRowsThatArrive()
		{
			var rows = new List<Entry>();

			for (var i = 0; i < 100; i++)
			{
				rows.Add(Columns.Row(name: i % 2 == 0 ? Short : Long, level: i));
			}

			var text = TableColumn.Text<Entry>("Name", e => e.Name, ColumnSizing.Pixels(TextWidth), "name");
			text.Wrap = true;

			var source = new InMemoryRowSource<Entry>(rows);
			var table = new VirtualTable<Entry>
			{
				RowSizing = RowSizing.Measured(Estimate),
				Overscan = 0,
				StickEdges = StickEdges.End,
				Source = source
			};

			table.Columns.Add(text);

			var root = new Panel { Width = TableWidth, Height = TableHeight };
			root.Widgets.Add(table);

			var desktop = new Desktop
			{
				BoundsFetcher = () => new Rectangle(0, 0, TableWidth, TableHeight),
				Root = root
			};

			desktop.Render();
			table.ScrollToEnd();
			desktop.Render();
			desktop.Render();

			rows.Add(Columns.Row(name: Long, level: 100));
			source.Refresh();
			desktop.Render();
			desktop.Render();

			MeasuredExtentMap map = MapOf(table);
			var lastVisible = map.IndexAt(table.ScrollOffset + TableHeight - 1);

			Assert.That(lastVisible, Is.EqualTo(map.Count - 1), "the view followed the new row down");
		}

		[Test]
		public void NarrowerColumnsMakeRowsTaller()
		{
			VirtualTable<Entry> wide = MakeTable(out _, textWidth: 240);
			VirtualTable<Entry> narrow = MakeTable(out _, textWidth: 90);

			var wideLong = MapOf(wide).OffsetOf(2) - MapOf(wide).OffsetOf(1);
			var narrowLong = MapOf(narrow).OffsetOf(2) - MapOf(narrow).OffsetOf(1);

			Assert.That(narrowLong, Is.GreaterThan(wideLong));
		}
	}
}
