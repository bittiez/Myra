using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Myra.Graphics2D.UI;
using Myra.Graphics2D.UI.Virtualization;
using NUnit.Framework;

namespace Myra.Tests.Virtualization
{
	/// <summary>
	/// Scrolling sideways, where the header and the rows have to agree. They are placed in different parts
	/// of one arrange pass, so an offset settled between the two leaves them a pass apart.
	/// </summary>
	[TestFixture]
	public class VirtualTableHorizontalScrollTests
	{
		private const int TableWidth = 500;
		private const int NameWidth = 900;

		private static VirtualTable<Entry> MakeTable(out Desktop desktop)
		{
			var rows = new List<Entry>();
			for (var i = 0; i < 100; i++)
			{
				rows.Add(Columns.Row("row " + i, i));
			}

			var table = new VirtualTable<Entry>
			{
				RowSizing = RowSizing.Pixels(20),
				Overscan = 0,
				Source = new InMemoryRowSource<Entry>(rows)
			};

			table.Columns.Add(
				TableColumn.Text<Entry>("Name", e => e.Name, ColumnSizing.Pixels(NameWidth), "name"));
			table.Columns.Add(
				TableColumn.Number<Entry, int>("Level", e => e.Level, ColumnSizing.Pixels(92), "level"));

			var root = new Panel { Width = TableWidth, Height = 200 };
			root.Widgets.Add(table);

			desktop = new Desktop
			{
				BoundsFetcher = () => new Rectangle(0, 0, TableWidth, 200),
				Root = root
			};
			desktop.Render();

			return table;
		}

		private static VirtualTableHeaderRow Header(VirtualTable<Entry> table)
		{
			var found = new List<VirtualTableHeaderRow>();
			Gather(table, found);

			return found[0];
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

		/// <summary>An offset past the last column is pulled back to it.</summary>
		[Test]
		public void TheOffsetStopsAtTheLastColumn()
		{
			var table = MakeTable(out var desktop);

			table.SetHorizontalOffset(100_000);
			desktop.Render();

			Assert.Greater(table.HorizontalOffset, 0, "nothing scrolled at all");
			Assert.Less(table.HorizontalOffset, NameWidth, "the view ran past the columns it shows");
		}

		/// <summary>
		/// The header sits where the offset says, in the same pass. It is placed before the offset used to
		/// be clamped, so it carried on sliding after the rows had stopped at the last column.
		/// </summary>
		[Test]
		public void TheHeaderIsPlacedAtTheOffsetTheRowsUse()
		{
			var table = MakeTable(out var desktop);

			table.SetHorizontalOffset(100_000);
			desktop.Render();

			var header = Header(table);
			var placed = -header.ToGlobal(Point.Zero).X;

			Assert.LessOrEqual(System.Math.Abs(placed - table.HorizontalOffset), 2,
				$"the header is at {placed} while the rows are at {table.HorizontalOffset}");
		}

		/// <summary>Scrolling back to the start puts the header back under its columns.</summary>
		[Test]
		public void TheHeaderReturnsWithTheRows()
		{
			var table = MakeTable(out var desktop);

			table.SetHorizontalOffset(100_000);
			desktop.Render();
			table.SetHorizontalOffset(0);
			desktop.Render();

			Assert.AreEqual(0, table.HorizontalOffset);
			Assert.LessOrEqual(System.Math.Abs(Header(table).ToGlobal(Point.Zero).X), 2);
		}
	}
}
