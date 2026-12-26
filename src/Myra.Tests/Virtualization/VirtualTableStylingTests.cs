using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Myra.Graphics2D;
using Myra.Graphics2D.Brushes;
using Myra.Graphics2D.UI;
using Myra.Graphics2D.UI.Styles;
using Myra.Graphics2D.UI.Virtualization;
using NUnit.Framework;

namespace Myra.Tests.Virtualization
{
	/// <summary>
	/// Grid lines. Every assertion is a pixel readback: a brush that is configured but never reaches the
	/// renderer is exactly the failure these exist to catch.
	/// </summary>
	[TestFixture]
	public class VirtualTableStylingTests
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

		/// <summary>Whether the table would draw no dividers at all.</summary>
		private static bool IsUnruled(VirtualTable<Entry> table) =>
			table.RowStyle.Separator == null
			&& table.ColumnStyle.Separator == null
			&& table.HeaderStyle.ColumnSeparator == null
			&& table.HeaderStyle.Separator == null;

		private static bool IsRed(Color pixel) => pixel.R > 180 && pixel.G < 70 && pixel.B < 70;
		private static bool IsGreen(Color pixel) => pixel.G > 180 && pixel.R < 70 && pixel.B < 70;
		private static bool IsBlue(Color pixel) => pixel.B > 180 && pixel.R < 70 && pixel.G < 70;

		[Test]
		public void NothingIsDrawnByDefault()
		{
			var table = MakeTable(out var desktop);

			Assert.IsTrue(IsUnruled(table));

			var pixels = Pixels(desktop);
			Assert.AreEqual(0, DownColumn(pixels, Boundary(table, 1), IsRed));
			Assert.AreEqual(0, AcrossRow(pixels, RowHeight * 3, IsGreen));
		}

		/// <summary>The column rule runs down the rows, and stops at the header.</summary>
		[Test]
		public void AColumnRuleRunsDownTheRowsOnly()
		{
			var table = MakeTable(out var desktop);
			table.ColumnStyle.Separator = new LineStyle(new SolidBrush(Color.Red));
			desktop.Render();

			var pixels = Pixels(desktop);
			var header = HeaderHeight(table);

			var boundary = Boundary(table, 1);

			Assert.Greater(DownColumn(pixels, boundary, IsRed), ViewportHeight / 2,
				"the boundary between the two columns is not drawn down the rows");

			for (var y = 0; y < header; y++)
			{
				Assert.IsFalse(IsRed(pixels[y * TableWidth + boundary]),
					"the body rule reached into the header, which has a rule of its own");
			}
		}

		/// <summary>
		/// The header is divided by its own rule, so it can be ruled without ruling the rows.
		/// </summary>
		[Test]
		public void TheHeaderHasItsOwnColumnRule()
		{
			var table = MakeTable(out var desktop);
			table.HeaderStyle.ColumnSeparator = new LineStyle(new SolidBrush(Color.Red));
			desktop.Render();

			var pixels = Pixels(desktop);
			var header = HeaderHeight(table);
			var boundary = Boundary(table, 1);
			var inHeader = 0;

			for (var y = 0; y < header; y++)
			{
				if (IsRed(pixels[y * TableWidth + boundary]))
				{
					inHeader++;
				}
			}

			Assert.Greater(inHeader, header / 2, "the header is not divided");
			Assert.IsFalse(IsRed(pixels[(header + RowHeight) * TableWidth + boundary]),
				"and the rows are not, having no rule of their own");
		}

		/// <summary>A rule carries its own thickness, so the two cannot be set apart.</summary>
		[Test]
		public void ARuleIsDrawnAtItsOwnThickness()
		{
			var table = MakeTable(out var desktop);
			table.ColumnStyle.Separator = new LineStyle(new SolidBrush(Color.Red), 6);
			desktop.Render();

			var pixels = Pixels(desktop);
			var y = HeaderHeight(table) + RowHeight / 2;
			var lit = 0;

			for (var x = 90; x < 110; x++)
			{
				if (IsRed(pixels[y * TableWidth + x]))
				{
					lit++;
				}
			}

			Assert.AreEqual(6, lit);
		}

		/// <summary>And only at a boundary, not at the table's own trailing edge.</summary>
		[Test]
		public void NoColumnLineSitsOnTheTablesOwnEdge()
		{
			var table = MakeTable(out var desktop);
			table.ColumnStyle.Separator = new LineStyle(new SolidBrush(Color.Red));
			desktop.Render();

			var pixels = Pixels(desktop);

			Assert.AreEqual(0, DownColumn(pixels, TrailingEdge(table), IsRed),
				"the last column's trailing edge is the table's");
			Assert.AreEqual(0, DownColumn(pixels, 50, IsRed), "nothing is drawn mid-column");
		}

		[Test]
		public void RowLinesSitUnderEachRow()
		{
			var table = MakeTable(out var desktop);
			table.RowStyle.Separator = new LineStyle(new SolidBrush(Color.Lime));
			desktop.Render();

			var pixels = Pixels(desktop);

			// Read the row's own position on screen rather than computing it from the header: the header's
			// height is a style value, and ContainerBounds is local to the widget.
			var first = FirstRow(table);
			var top = first.ToGlobal(Point.Zero).Y;
			var height = first.ContainerBounds.Height;

			// The first visible row specifically: its separator used to be dropped, because a pool row's
			// bounds are relative to the viewport and were compared against a table-relative threshold.
			Assert.Greater(AcrossRow(pixels, top + height - 1, IsGreen), TableWidth / 2,
				"the first row's lower edge is not drawn");
			Assert.AreEqual(0, AcrossRow(pixels, top + height / 2, IsGreen), "nothing is drawn mid-row");
		}

		/// <summary>
		/// Row lines must not stray above the viewport: the header is not a row and owns that space.
		/// </summary>
		[Test]
		public void RowLinesStayInsideTheViewport()
		{
			var table = MakeTable(out var desktop);
			table.RowStyle.Separator = new LineStyle(new SolidBrush(Color.Lime));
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
			table.HeaderStyle.Separator = new LineStyle(new SolidBrush(Color.Blue));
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
			table.HeaderStyle.Separator = new LineStyle(new SolidBrush(Color.Blue));
			table.ShowHeader = false;
			desktop.Render();

			var pixels = Pixels(desktop);

			for (var y = 0; y < ViewportHeight; y++)
			{
				Assert.AreEqual(0, AcrossRow(pixels, y, IsBlue));
			}
		}

		/// <summary>Padding insets what a cell draws, without moving the column boundary.</summary>
		[Test]
		public void CellPaddingInsetsTheCellsContent()
		{
			var table = MakeTable(out var desktop);
			var before = Caption(table, 0).ToGlobal(Point.Zero).X;

			table.ColumnStyle.Padding = new Thickness(12, 0, 0, 0);
			desktop.Render();
			desktop.Render();

			Assert.AreEqual(before, Caption(table, 0).ToGlobal(Point.Zero).X,
				"the header is not a data cell");
			Assert.AreEqual(12, FirstRowCellPadding(table).Left);
		}

		/// <summary>Header padding is independent of the cells beneath it.</summary>
		[Test]
		public void HeaderPaddingIsSeparateFromCellPadding()
		{
			var table = MakeTable(out var desktop);

			table.HeaderStyle.Padding = new Thickness(9, 0, 0, 0);
			desktop.Render();
			desktop.Render();

			var cells = FirstRowCellPadding(table).Left;

			Assert.AreEqual(9, HeaderCellPadding(table).Left);
			Assert.AreEqual(cells, FirstRowCellPadding(table).Left, "the rows were not asked to move");
			Assert.AreNotEqual(9, cells, "and did not follow the header");
		}

		private static Thickness HeaderCellPadding(VirtualTable<Entry> table)
		{
			var found = new List<VirtualTableHeaderRow>();
			Gather(table, found);

			return found[0].GetCellForTest(0).Padding;
		}

		private static Thickness FirstRowCellPadding(VirtualTable<Entry> table)
		{
			var rows = new List<VirtualTableRow>();
			Gather(table, rows);

			foreach (var row in rows)
			{
				if (row is not VirtualTableHeaderRow && row.RowIndex == 0)
				{
					return row.GetCell(0).Padding;
				}
			}

			throw new InvalidOperationException("no bound row");
		}

		/// <summary>The caption of a header cell, for checking it did not move.</summary>
		private static Widget Caption(VirtualTable<Entry> table, int column)
		{
			var found = new List<VirtualTableHeaderRow>();
			Gather(table, found);

			return found[0].GetCellForTest(column).Children[0];
		}

		/// <summary>A column may carry a text style of its own, overriding the table's.</summary>
		[Test]
		public void AColumnCanOverrideTheTablesTextStyle()
		{
			var table = MakeTable(out var desktop);
			table.ColumnStyle.TextStyle = new LabelStyle { TextColor = Color.White };
			desktop.Render();

			table.Columns[1].TextStyle = new LabelStyle { TextColor = Color.Magenta };
			desktop.Render();
			desktop.Render();

			Assert.AreEqual(Color.White, FirstRowCell(table, 0).TextColor, "the table's style still applies");
			Assert.AreEqual(Color.Magenta, FirstRowCell(table, 1).TextColor, "the column's own wins");

			table.Columns[1].TextStyle = null;
			desktop.Render();
			desktop.Render();

			Assert.AreEqual(Color.White, FirstRowCell(table, 1).TextColor, "clearing it falls back");
		}

		/// <summary>Padding survives the text style, which carries a padding of its own.</summary>
		[Test]
		public void ATextStyleDoesNotClobberCellPadding()
		{
			var table = MakeTable(out var desktop);

			table.ColumnStyle.Padding = new Thickness(7, 0, 0, 0);
			table.ColumnStyle.TextStyle = new LabelStyle { TextColor = Color.White };
			desktop.Render();
			desktop.Render();

			Assert.AreEqual(7, FirstRowCellPadding(table).Left);
		}

		private static Label FirstRowCell(VirtualTable<Entry> table, int column)
		{
			var rows = new List<VirtualTableRow>();
			Gather(table, rows);

			foreach (var row in rows)
			{
				if (row is not VirtualTableHeaderRow && row.RowIndex == 0)
				{
					return (Label)row.GetCell(column);
				}
			}

			throw new InvalidOperationException("no bound row");
		}

		/// <summary>A column's own alignment wins over the table's, which wins over the column's default.</summary>
		[Test]
		public void AlignmentResolvesColumnThenTableThenDefault()
		{
			var table = MakeTable(out var desktop);

			Assert.AreEqual(HorizontalAlignment.Left, FirstRowCell(table, 0).HorizontalAlignment,
				"a text column reads left by default");

			table.ColumnStyle.HorizontalAlignment = HorizontalAlignment.Center;
			desktop.Render();
			desktop.Render();
			Assert.AreEqual(HorizontalAlignment.Center, FirstRowCell(table, 0).HorizontalAlignment,
				"the table's default applies where the column says nothing");

			table.Columns[0].HorizontalAlignment = HorizontalAlignment.Right;
			desktop.Render();
			desktop.Render();
			Assert.AreEqual(HorizontalAlignment.Right, FirstRowCell(table, 0).HorizontalAlignment,
				"the column's own wins");

			table.Columns[0].HorizontalAlignment = null;
			table.ColumnStyle.HorizontalAlignment = null;
			desktop.Render();
			desktop.Render();
			Assert.AreEqual(HorizontalAlignment.Left, FirstRowCell(table, 0).HorizontalAlignment,
				"clearing both falls back to the column's own default");
		}

		/// <summary>A column type that reads better elsewhere says so, without the table knowing why.</summary>
		[Test]
		public void AColumnTypeCarriesItsOwnDefaultAlignment()
		{
			var table = MakeTable(out var desktop);
			table.Columns.Add(TableColumn.Number<Entry, int>("Level", e => e.Level, ColumnSizing.Pixels(60)));
			desktop.Render();
			desktop.Render();

			Assert.AreEqual(HorizontalAlignment.Right, FirstRowCell(table, 2).HorizontalAlignment,
				"numbers read right-aligned");
		}

		/// <summary>A caption told where to sit stays there whatever its cells do.</summary>
		[Test]
		public void AHeaderToldWhereToSitStaysThere()
		{
			var table = MakeTable(out var desktop);
			table.Columns[0].HeaderAlignment = HorizontalAlignment.Center;
			table.Columns[0].HorizontalAlignment = HorizontalAlignment.Right;
			desktop.Render();
			desktop.Render();

			Assert.AreEqual(HorizontalAlignment.Center, HeaderGroup(table, 0).HorizontalAlignment);
			Assert.AreEqual(HorizontalAlignment.Right, FirstRowCell(table, 0).HorizontalAlignment);
		}

		/// <summary>Vertical resolves the same way, and defaults to centred.</summary>
		[Test]
		public void VerticalAlignmentResolvesTheSameWay()
		{
			var table = MakeTable(out var desktop);

			Assert.AreEqual(VerticalAlignment.Center, FirstRowCell(table, 0).VerticalAlignment);

			table.ColumnStyle.VerticalAlignment = VerticalAlignment.Top;
			desktop.Render();
			desktop.Render();
			Assert.AreEqual(VerticalAlignment.Top, FirstRowCell(table, 0).VerticalAlignment);

			table.Columns[0].VerticalAlignment = VerticalAlignment.Bottom;
			desktop.Render();
			desktop.Render();
			Assert.AreEqual(VerticalAlignment.Bottom, FirstRowCell(table, 0).VerticalAlignment);
		}

		/// <summary>
		/// Captions sit left whatever their cells do, and follow them only when asked.
		/// </summary>
		/// <remarks>
		/// A header that silently tracked its column would move when a consumer right-aligned a number
		/// column, which is rarely what is wanted of a caption. Null is the opt-in.
		/// </remarks>
		[Test]
		public void CaptionsSitLeftUntilToldToFollowTheirCells()
		{
			var table = MakeTable(out var desktop);
			table.Columns.Add(TableColumn.Number<Entry, int>("Level", e => e.Level, ColumnSizing.Pixels(60)));
			table.Columns.Add(TableColumn.Bool<Entry>("Flag", e => e.Level > 0, ColumnSizing.Pixels(60)));
			desktop.Render();
			desktop.Render();

			Assert.AreEqual(HorizontalAlignment.Left, HeaderGroup(table, 0).HorizontalAlignment, "text");
			Assert.AreEqual(HorizontalAlignment.Left, HeaderGroup(table, 2).HorizontalAlignment,
				"a number column's caption still reads left");
			Assert.AreEqual(HorizontalAlignment.Left, HeaderGroup(table, 3).HorizontalAlignment, "bool");

			table.Columns[2].HeaderAlignment = null;
			desktop.Render();
			desktop.Render();

			Assert.AreEqual(HorizontalAlignment.Right, HeaderGroup(table, 2).HorizontalAlignment,
				"null is the opt-in to following the cells");
		}

		/// <summary>The selection column's header is a check box, so it sits over the ones beneath it.</summary>
		[Test]
		public void TheSelectionColumnsHeaderFollowsItsChecks()
		{
			var table = MakeTable(out var desktop);
			table.RowSelection.ShowColumn = true;
			desktop.Render();
			desktop.Render();

			Assert.AreEqual(HorizontalAlignment.Center, HeaderGroup(table, 0).HorizontalAlignment);
		}

		/// <summary>
		/// A header margin pushes the rows down, rather than letting them draw under the gap.
		/// </summary>
		/// <remarks>
		/// Padding could not do this: it sits inside the border and under the background, so it moves the
		/// caption without moving the header's lower edge.
		/// </remarks>
		[Test]
		public void AHeaderMarginMovesTheRowsDown()
		{
			var table = MakeTable(out var desktop);
			desktop.Render();

			var before = FirstRow(table).ToGlobal(Point.Zero).Y;

			table.HeaderStyle.Margin = new Thickness(0, 0, 0, 8);
			desktop.Render();
			desktop.Render();

			Assert.AreEqual(before + 8, FirstRow(table).ToGlobal(Point.Zero).Y,
				"the rows did not make room for the gap");
		}

		/// <summary>A row margin insets each row inside the band it was given, which does not move.</summary>
		[Test]
		public void ARowMarginInsetsTheRowWithoutMovingIt()
		{
			var table = MakeTable(out var desktop);
			table.RowStyle.Margin = new Thickness(0, 2, 0, 2);
			desktop.Render();
			desktop.Render();

			var first = FirstRow(table);
			var second = SecondRow(table);

			Assert.AreEqual(new Thickness(0, 2, 0, 2), first.Margin);
			Assert.AreEqual(RowHeight, second.ToGlobal(Point.Zero).Y - first.ToGlobal(Point.Zero).Y,
				"the bands keep their pitch, so scrolling is unaffected");
		}

		/// <summary>The pool row showing row 1.</summary>
		private static VirtualTableRow SecondRow(VirtualTable<Entry> table)
		{
			var rows = new List<VirtualTableRow>();
			Gather(table, rows);

			foreach (var row in rows)
			{
				if (row is not VirtualTableHeaderRow && row.RowIndex == 1)
				{
					return row;
				}
			}

			throw new InvalidOperationException("no second row");
		}

		/// <summary>The header cell carries the style's padding, so captions are not flush with dividers.</summary>
		[Test]
		public void HeaderCellsCarryTheStylesPadding()
		{
			var table = MakeTable(out var desktop);

			table.HeaderStyle.Padding = new Thickness(6, 2, 6, 2);
			desktop.Render();
			desktop.Render();

			Assert.AreEqual(new Thickness(6, 2, 6, 2), HeaderCellPadding(table));
		}

		/// <summary>
		/// An auto column fits its own caption, not just its values.
		/// </summary>
		/// <remarks>
		/// The sampler measures rows. A column whose values are narrow and whose title is not would
		/// otherwise auto-size to the values and ellipsize the title - the one thing an auto column exists
		/// to avoid.
		/// </remarks>
		[Test]
		public void AnAutoColumnFitsItsHeaderNotJustItsValues()
		{
			var table = MakeTable(out var desktop);
			table.Columns.Add(TableColumn.Text<Entry>("A considerably longer caption", _ => "x",
				ColumnSizing.Auto()));
			desktop.Render();
			desktop.Render();

			var slice = Header(table).GetCellForTest(2).ContainerBounds.Width;
			var caption = (Label)HeaderGroup(table, 2).Children[0];

			Assert.IsFalse(caption.MaxWidth.HasValue && caption.MaxWidth.Value < CaptionNaturalWidth(caption),
				"the caption is capped below its own width, so it will ellipsize");
			Assert.Greater(slice, 100, "a one-character value did not drag the column down to its own width");
		}

		/// <summary>And a wide value still wins when it is the wider of the two.</summary>
		[Test]
		public void AnAutoColumnStillFitsItsWidestValue()
		{
			var rows = new List<Entry> { Columns.Row(new string('x', 60), 0) };
			var table = new VirtualTable<Entry>
			{
				RowSizing = RowSizing.Pixels(RowHeight),
				Overscan = 0,
				Source = new InMemoryRowSource<Entry>(rows)
			};
			table.Columns.Add(TableColumn.Text<Entry>("A", e => e.Name, ColumnSizing.Auto()));

			var root = new Panel { Width = TableWidth, Height = ViewportHeight };
			root.Widgets.Add(table);

			var desktop = new Desktop
			{
				BoundsFetcher = () => new Rectangle(0, 0, TableWidth, ViewportHeight),
				Root = root
			};
			desktop.Render();
			desktop.Render();

			Assert.Greater(Header(table).GetCellForTest(0).ContainerBounds.Width, 100,
				"a one-letter caption shrank a column full of long values");
		}

		/// <summary>Natural width of a caption, free of whatever cap the column put on it.</summary>
		private static int CaptionNaturalWidth(Label caption)
		{
			var gauge = new Label { Wrap = false, Text = caption.Text, Font = caption.Font };

			return gauge.Measure(new Point(int.MaxValue / 2, int.MaxValue / 2)).X;
		}

		private static VirtualTableHeaderRow Header(VirtualTable<Entry> table)
		{
			var found = new List<VirtualTableHeaderRow>();
			Gather(table, found);

			return found[0];
		}

		/// <summary>
		/// The focus outline reserves its space on every row, not only the one wearing it.
		/// </summary>
		/// <remarks>
		/// A row is laid out inside its own border, so an outline only the cursor row carried would shift
		/// that row's cells and leave the columns misaligned against every other row - and would reflow on
		/// every arrow press.
		/// </remarks>
		[Test]
		public void TheFocusOutlineCostsEveryRowTheSameSpace()
		{
			var table = MakeTable(out var desktop);
			table.RowStyle.FocusOutline = new BorderStyle(new SolidBrush(Color.Lime), new Thickness(2));
			table.FocusedRowIndex = 0;
			desktop.Render();
			desktop.Render();

			var focused = FirstRow(table);
			var other = SecondRow(table);

			Assert.AreEqual(new Thickness(2), focused.BorderThickness);
			Assert.AreEqual(new Thickness(2), other.BorderThickness, "an unfocused row reserves it too");

			Assert.IsNotNull(focused.Border, "the cursor row is the one that paints it");
			Assert.IsNull(other.Border);

			Assert.AreEqual(
				focused.GetCell(0).ContainerBounds.Width,
				other.GetCell(0).ContainerBounds.Width,
				"the columns stopped lining up between rows");
		}

		/// <summary>
		/// A row lays its cells out inside its own border, so the columns have to be measured against what
		/// that leaves - and the header has to start in the same place, or every value sits beside its
		/// caption instead of under it.
		/// </summary>
		[Test]
		public void ABorderedRowsCellsLineUpWithTheirCaptions()
		{
			var table = MakeTable(out var desktop);
			table.Columns.Add(TableColumn.Text<Entry>("Fill", e => e.Name, ColumnSizing.Fill()));
			table.RowStyle.FocusOutline = new BorderStyle(new SolidBrush(Color.Lime), new Thickness(4));
			desktop.Render();
			desktop.Render();

			var header = HeaderOf(table);
			var row = FirstRow(table);

			// Each cell's own space, not the row's: a widget's bounds are local to it, so a caption and a
			// value only compare once both are in the screen's coordinates.
			for (var column = 0; column < 3; column++)
			{
				Assert.AreEqual(
					Left(header.GetCellForTest(column)),
					Left(row.GetCell(column)),
					"column " + column + " does not sit under its caption");
			}
		}

		/// <summary>
		/// The columns must fit the row that holds them: a fill column measured against the table's width
		/// overhangs the row's inside by the border, and its right edge is the part that is lost.
		/// </summary>
		[Test]
		public void ABorderedRowsCellsFillItsInsideExactly()
		{
			var table = MakeTable(out var desktop);
			table.Columns.Add(TableColumn.Text<Entry>("Fill", e => e.Name, ColumnSizing.Fill()));
			table.RowStyle.FocusOutline = new BorderStyle(new SolidBrush(Color.Lime), new Thickness(4));
			desktop.Render();
			desktop.Render();

			var row = FirstRow(table);
			var inside = row.ActualBounds;
			var last = row.GetCell(2).ContainerBounds;

			// The band the rows and the header share, which is the table less its scrollbar gutter. Taken
			// from the header's host so it owes nothing to the column arithmetic under test.
			var band = HeaderOf(table).Parent.ContainerBounds.Width;

			Assert.AreEqual(band, row.ContainerBounds.Width,
				"the columns were measured against more than the rows have, so they overflow");
			Assert.AreEqual(inside.Right, last.Right, "the last column overhangs the row");
			Assert.AreEqual(
				inside.Width,
				row.GetCell(0).ContainerBounds.Width + row.GetCell(1).ContainerBounds.Width + last.Width,
				"the columns do not tile the row's inside");
		}

		/// <summary>A widget's left edge in the screen's coordinates.</summary>
		private static int Left(Widget widget) => widget.ToGlobal(Point.Zero).X;

		/// <summary>
		/// Where a column starts on screen. Read off the cells rather than assumed: a row's border moves
		/// every column with it, and a hard-coded boundary would only be testing the default skin.
		/// </summary>
		private static int Boundary(VirtualTable<Entry> table, int column) =>
			Left(FirstRow(table).GetCell(column));

		/// <summary>Where the last column ends on screen.</summary>
		private static int TrailingEdge(VirtualTable<Entry> table)
		{
			var last = FirstRow(table).GetCell(1);

			return Left(last) + last.ContainerBounds.Width;
		}

		private static VirtualTableHeaderRow HeaderOf(VirtualTable<Entry> table)
		{
			var found = new List<VirtualTableHeaderRow>();
			Gather(table, found);

			return found[0];
		}

		/// <summary>
		/// Columns wider than the viewport scroll sideways, and the row has to be wide enough for all of
		/// them plus its own border - a row sized to the columns alone cuts the last one short.
		/// </summary>
		[Test]
		public void ABorderedRowHoldsEveryColumnWhenTheyOverflow()
		{
			const int border = 4;
			const int columns = 100 + 100 + 150;

			var table = MakeTable(out var desktop);
			table.Columns.Add(TableColumn.Text<Entry>("C", e => e.Name, ColumnSizing.Pixels(150)));
			table.RowStyle.FocusOutline = new BorderStyle(new SolidBrush(Color.Lime), new Thickness(border));
			desktop.Render();
			desktop.Render();

			var row = FirstRow(table);

			Assert.AreEqual(columns, row.ActualBounds.Width, "the row's inside does not hold every column");
			Assert.AreEqual(columns + border * 2, row.ContainerBounds.Width);
		}

		/// <summary>
		/// A host that sizes itself to the table has to be told about the border too, or it hands back a
		/// width the columns then have to share with it.
		/// </summary>
		[Test]
		public void ABorderCountsTowardsTheWidthTheTableAsksFor()
		{
			const int border = 4;
			var offer = new Point(2000, ViewportHeight);

			var table = MakeTable(out var desktop);
			table.RowStyle.FocusOutline = null;
			desktop.Render();

			var bare = table.Measure(offer).X;

			table.RowStyle.FocusOutline = new BorderStyle(new SolidBrush(Color.Lime), new Thickness(border));
			desktop.Render();
			desktop.Render();

			Assert.AreEqual(bare + border * 2, table.Measure(offer).X);
		}

		/// <summary>
		/// The skin ships a focus outline, which every row reserves, so the skin's row height has to allow
		/// for it - otherwise the default table squeezes its own text.
		/// </summary>
		[Test]
		public void TheDefaultRowHeightLeavesACellTheRoomItAsksFor()
		{
			var table = new VirtualTable<Entry>
			{
				Overscan = 0,
				Source = new InMemoryRowSource<Entry>(MakeRows(50))
			};
			table.Columns.Add(TableColumn.Text<Entry>("A", e => e.Name, ColumnSizing.Fill()));

			var root = new Panel { Width = TableWidth, Height = ViewportHeight };
			root.Widgets.Add(table);

			var desktop = new Desktop
			{
				BoundsFetcher = () => new Rectangle(0, 0, TableWidth, ViewportHeight),
				Root = root
			};
			desktop.Render();
			desktop.Render();

			var cell = FirstRow(table).GetCell(0);

			Assert.IsNotNull(table.RowStyle.FocusOutline, "the skin stopped shipping an outline");
			Assert.AreEqual(cell.Measure(new Point(TableWidth, ViewportHeight)).Y, cell.ContainerBounds.Height,
				"the row's border ate into the text's own height");
			Assert.AreEqual(
				table.RowStyle.DefaultHeight,
				FirstRow(table).ContainerBounds.Height,
				"a default row is the height the skin says it is");
		}

		/// <summary>No outline configured, no space taken.</summary>
		[Test]
		public void NoOutlineCostsNothing()
		{
			var table = MakeTable(out var desktop);
			table.RowStyle.FocusOutline = null;
			table.FocusedRowIndex = 0;
			desktop.Render();
			desktop.Render();

			Assert.AreEqual(default(Thickness), FirstRow(table).BorderThickness);
		}

		/// <summary>
		/// A style change that rebuilds the cells must re-measure the auto widths it threw away.
		/// </summary>
		/// <remarks>
		/// The arrays are reallocated whenever the cells are dirty, which zeroes every auto width. A
		/// caller that dirtied the cells without asking for a re-sample collapsed every auto column to
		/// the minimum width.
		/// </remarks>
		[Test]
		public void AStyleChangeDoesNotCollapseAutoColumns()
		{
			var table = MakeTable(out var desktop);
			table.Columns.Add(TableColumn.Text<Entry>("A longer caption", _ => "x", ColumnSizing.Auto()));
			desktop.Render();
			desktop.Render();

			var before = Header(table).GetCellForTest(2).ContainerBounds.Width;
			Assert.Greater(before, table.MinColumnWidth, "the column did not auto-size to begin with");

			table.HeaderStyle.Margin = new Thickness(0, 0, 0, 6);
			desktop.Render();
			desktop.Render();

			Assert.AreEqual(before, Header(table).GetCellForTest(2).ContainerBounds.Width,
				"the auto width was thrown away and never measured again");
		}

		/// <summary>
		/// An automatic row height allows for the border every row carries.
		/// </summary>
		/// <remarks>
		/// The sampler measures a stand-in row. One without the border measured short, and every real row
		/// then squeezed its content into a box two pixels smaller than it had asked for.
		/// </remarks>
		[Test]
		public void AnAutoRowHeightAllowsForTheRowsBorder()
		{
			var table = new VirtualTable<Entry>
			{
				Overscan = 0,
				Source = new InMemoryRowSource<Entry>(MakeRows(50))
			};
			table.Columns.Add(TableColumn.Text<Entry>("A", e => e.Name, ColumnSizing.Fill()));

			var root = new Panel { Width = TableWidth, Height = ViewportHeight };
			root.Widgets.Add(table);

			var desktop = new Desktop
			{
				BoundsFetcher = () => new Rectangle(0, 0, TableWidth, ViewportHeight),
				Root = root
			};
			table.RowStyle.FocusOutline = null;
			desktop.Render();
			desktop.Render();

			var bare = FirstRow(table).ContainerBounds.Height;

			table.RowStyle.FocusOutline = new BorderStyle(new SolidBrush(Color.Lime), new Thickness(3));
			desktop.Render();
			desktop.Render();

			Assert.AreEqual(bare + 6, FirstRow(table).ContainerBounds.Height,
				"the rows did not grow to carry the outline they now reserve");
		}

		/// <summary>The pool row showing row 0.</summary>
		private static VirtualTableRow FirstRow(VirtualTable<Entry> table)
		{
			var rows = new List<VirtualTableRow>();
			Gather(table, rows);

			foreach (var row in rows)
			{
				if (row is not VirtualTableHeaderRow && row.RowIndex == 0)
				{
					return row;
				}
			}

			throw new InvalidOperationException("no bound row");
		}

		private static Widget HeaderGroup(VirtualTable<Entry> table, int column)
		{
			var found = new List<VirtualTableHeaderRow>();
			Gather(table, found);

			return found[0].GetCellForTest(column).Children[0];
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
