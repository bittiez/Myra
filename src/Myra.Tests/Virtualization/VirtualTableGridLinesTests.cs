using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Myra.Graphics2D.Brushes;
using Myra.Graphics2D.UI;
using Myra.Graphics2D.UI.Virtualization;
using NUnit.Framework;

namespace Myra.Tests.Virtualization
{
	/// <summary>
	/// Grid lines. Every assertion is a pixel readback: a brush that is configured but never reaches the
	/// renderer is exactly the failure these exist to catch.
	/// </summary>
	[TestFixture]
	public class VirtualTableGridLinesTests
	{
		private const int RowHeight = 20;
		private const int ViewportHeight = 200;
		private const int TableWidth = 300;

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

		private static List<Entry> MakeRows(int count)
		{
			var rows = new List<Entry>(count);
			for (var i = 0; i < count; i++)
			{
				rows.Add(Columns.Row("row " + i, i));
			}

			return rows;
		}

		private static VirtualTable<Entry> MakeTable(out Desktop desktop)
		{
			var table = new VirtualTable<Entry>
			{
				RowSizing = RowSizing.Pixels(RowHeight),
				Overscan = 0,
				Source = new InMemoryRowSource<Entry>(MakeRows(100))
			};

			table.Columns.Add(TableColumn.Text<Entry>("A", e => e.Name, ColumnSizing.Pixels(100)));
			table.Columns.Add(TableColumn.Text<Entry>("B", e => e.Name, ColumnSizing.Pixels(100)));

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

		private static Color[] Pixels(Desktop desktop)
		{
			var device = MyraEnvironment.GraphicsDevice;
			var pixels = new Color[TableWidth * ViewportHeight];

			using (var target = new RenderTarget2D(device, TableWidth, ViewportHeight))
			{
				device.SetRenderTarget(target);
				device.Clear(Color.Black);
				desktop.Render();
				device.SetRenderTarget(null);
				target.GetData(pixels);
			}

			return pixels;
		}

		/// <summary>Counts pixels of a colour down a column of the render.</summary>
		private static int DownColumn(Color[] pixels, int x, Func<Color, bool> match)
		{
			var count = 0;
			for (var y = 0; y < ViewportHeight; y++)
			{
				if (match(pixels[y * TableWidth + x]))
				{
					count++;
				}
			}

			return count;
		}

		/// <summary>Counts pixels of a colour across a row of the render.</summary>
		private static int AcrossRow(Color[] pixels, int y, Func<Color, bool> match)
		{
			var count = 0;
			for (var x = 0; x < TableWidth; x++)
			{
				if (match(pixels[y * TableWidth + x]))
				{
					count++;
				}
			}

			return count;
		}

		private static bool IsRed(Color pixel) => pixel.R > 180 && pixel.G < 70 && pixel.B < 70;
		private static bool IsGreen(Color pixel) => pixel.G > 180 && pixel.R < 70 && pixel.B < 70;
		private static bool IsBlue(Color pixel) => pixel.B > 180 && pixel.R < 70 && pixel.G < 70;

		[Test]
		public void NothingIsDrawnByDefault()
		{
			var table = MakeTable(out var desktop);

			Assert.IsTrue(table.GridLines.IsEmpty);

			var pixels = Pixels(desktop);
			Assert.AreEqual(0, DownColumn(pixels, 100, IsRed));
			Assert.AreEqual(0, AcrossRow(pixels, RowHeight * 3, IsGreen));
		}

		/// <summary>A column line runs the height of the table, header included.</summary>
		[Test]
		public void AColumnLineRunsTheFullHeight()
		{
			var table = MakeTable(out var desktop);
			table.GridLines.ColumnBrush = new SolidBrush(Color.Red);
			desktop.Render();

			var pixels = Pixels(desktop);

			Assert.Greater(DownColumn(pixels, 100, IsRed), ViewportHeight / 2,
				"the boundary between the two columns is not drawn down the table");
		}

		/// <summary>And only at a boundary, not at the table's own trailing edge.</summary>
		[Test]
		public void NoColumnLineSitsOnTheTablesOwnEdge()
		{
			var table = MakeTable(out var desktop);
			table.GridLines.ColumnBrush = new SolidBrush(Color.Red);
			desktop.Render();

			var pixels = Pixels(desktop);

			Assert.AreEqual(0, DownColumn(pixels, 200, IsRed), "the last column's trailing edge is the table's");
			Assert.AreEqual(0, DownColumn(pixels, 50, IsRed), "nothing is drawn mid-column");
		}

		[Test]
		public void RowLinesSitUnderEachRow()
		{
			var table = MakeTable(out var desktop);
			table.GridLines.RowBrush = new SolidBrush(Color.Lime);
			desktop.Render();

			var pixels = Pixels(desktop);
			var header = HeaderHeight(table);

			Assert.Greater(AcrossRow(pixels, header + RowHeight - 1, IsGreen), TableWidth / 2,
				"the first row's lower edge is not drawn");
			Assert.AreEqual(0, AcrossRow(pixels, header + RowHeight / 2, IsGreen), "nothing is drawn mid-row");
		}

		/// <summary>
		/// Row lines must not stray above the viewport: the header is not a row and owns that space.
		/// </summary>
		[Test]
		public void RowLinesStayInsideTheViewport()
		{
			var table = MakeTable(out var desktop);
			table.GridLines.RowBrush = new SolidBrush(Color.Lime);
			desktop.Render();

			var pixels = Pixels(desktop);

			for (var y = 0; y < HeaderHeight(table); y++)
			{
				Assert.AreEqual(0, AcrossRow(pixels, y, IsGreen), "a row line reached into the header");
			}
		}

		[Test]
		public void TheHeaderLineSitsUnderTheHeader()
		{
			var table = MakeTable(out var desktop);
			table.GridLines.HeaderBrush = new SolidBrush(Color.Blue);
			desktop.Render();

			var pixels = Pixels(desktop);
			var header = HeaderHeight(table);

			Assert.Greater(AcrossRow(pixels, header - 1, IsBlue), TableWidth / 2);
			Assert.AreEqual(0, AcrossRow(pixels, header + RowHeight, IsBlue), "nothing is drawn in the body");
		}

		/// <summary>No header, no line under it.</summary>
		[Test]
		public void TheHeaderLineGoesWithTheHeader()
		{
			var table = MakeTable(out var desktop);
			table.GridLines.HeaderBrush = new SolidBrush(Color.Blue);
			table.ShowHeader = false;
			desktop.Render();

			var pixels = Pixels(desktop);

			for (var y = 0; y < ViewportHeight; y++)
			{
				Assert.AreEqual(0, AcrossRow(pixels, y, IsBlue));
			}
		}

		/// <summary>Height of the header on screen, read from its own cell.</summary>
		private static int HeaderHeight(VirtualTable<Entry> table)
		{
			var found = new List<VirtualTableHeaderRow>();
			Gather(table, found);

			return found.Count == 0 ? 0 : found[0].ContainerBounds.Height;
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
	}
}
