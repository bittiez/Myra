using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Myra.Graphics2D;
using Microsoft.Xna.Framework.Graphics;
using Myra.Graphics2D.UI;
using Myra.Graphics2D.UI.Virtualization;
using NUnit.Framework;

namespace Myra.Tests.Virtualization
{
	/// <summary>Header row and context menu - the chrome every other fixture turns off.</summary>
	[TestFixture]
	public class VirtualTableChromeTests
	{
		private const int RowHeight = 20;
		private const int ViewportHeight = 200;
		private const int TableWidth = 300;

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

		private static VirtualTable<Entry> MakeTable(out Desktop desktop, int rowCount = 100)
		{
			var table = new VirtualTable<Entry>
			{
				RowSizing = RowSizing.Pixels(RowHeight),
				Overscan = 0,
				RowSelection = { Mode = TableSelectionMode.Multi },
				Source = new InMemoryRowSource<Entry>(MakeRows(rowCount))
			};

			table.Columns.Add(TableColumn.Text<Entry>("Name", e => e.Name, ColumnSizing.Pixels(100)));
			table.Columns.Add(TableColumn.Number<Entry, int>("Level", e => e.Level, ColumnSizing.Pixels(80)));
			table.Columns.Add(TableColumn.Image<Entry>("Icon", _ => null, ColumnSizing.Pixels(40)));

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

		/// <summary>Caption and marker sit in a stack so they travel together.</summary>
		private static Widget HeaderGroup(VirtualTable<Entry> table, int column) =>
			Header(table).GetCellForTest(column).Children[0];

		/// <summary>The caption half of a header cell, which is where the column's own text lives.</summary>
		private static Label Caption(VirtualTable<Entry> table, int column) =>
			(Label)HeaderGroup(table, column).Children[0];

		/// <summary>The marker half, which carries the sort indicator and never ellipsizes.</summary>
		private static Widget Marker(VirtualTable<Entry> table, int column) =>
			HeaderGroup(table, column).Children[1];

		/// <summary>The marker as the built-in glyph label it is until a factory replaces it.</summary>
		private static Label GlyphMarker(VirtualTable<Entry> table, int column) =>
			(Label)Marker(table, column);

		private static VirtualTableHeaderRow Header(VirtualTable<Entry> table)
		{
			var found = new List<VirtualTableHeaderRow>();
			Gather(table, found);

			return found.Count == 0 ? null : found[0];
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
		/// A whole click: press and release without moving. The release matters - a header press is only
		/// known to be a click, rather than the start of a column drag, once the button comes back up.
		/// </summary>
		private void Click(Desktop desktop, Point position, bool right = false)
		{
			_mouse.IsLeftButtonDown = false;
			_mouse.IsRightButtonDown = false;
			desktop.Render();

			_mouse.Position = position;
			if (right)
			{
				_mouse.IsRightButtonDown = true;
			}
			else
			{
				_mouse.IsLeftButtonDown = true;
			}

			desktop.Render();

			_mouse.IsLeftButtonDown = false;
			_mouse.IsRightButtonDown = false;
			desktop.Render();
		}

		#region Header

		[Test]
		public void TheHeaderIsShownByDefaultAndCarriesEveryColumnsText()
		{
			var table = MakeTable(out _);
			var header = Header(table);

			Assert.IsNotNull(header);
			Assert.IsTrue(header.Visible);

			var texts = new List<string>();
			for (var i = 0; i < 3; i++)
			{
				texts.Add(Caption(table, i).Text);
			}

			CollectionAssert.AreEqual(new[] { "Name", "Level", "Icon" }, texts);
		}

		[Test]
		public void TheHeaderLivesOutsideTheRowViewport()
		{
			// A row hanging past the top edge would otherwise stay clickable through the header.
			var table = MakeTable(out _);
			var header = Header(table);

			Assert.IsInstanceOf<VirtualTableHeaderHost>(header.Parent);
			Assert.IsTrue(((Widget)header.Parent).ClipToBounds);
		}

		[Test]
		public void TheHeaderTakesHeightFromTheRows()
		{
			var withHeader = MakeTable(out _);
			var withoutHeader = MakeTable(out _);
			withoutHeader.ShowHeader = false;
			withoutHeader.Desktop.Render();

			Assert.Less(VisibleRowCount(withHeader), VisibleRowCount(withoutHeader),
				"the header has to come out of the rows' height, not overlap them");
		}

		[Test]
		public void HidingTheHeaderGivesTheHeightBack()
		{
			var table = MakeTable(out var desktop);
			var before = VisibleRowCount(table);

			table.ShowHeader = false;
			desktop.Render();

			// The host is what hides; Myra stops rendering at an invisible widget, so the row inside it
			// keeps its own flag and is simply never reached.
			Assert.IsFalse(((Widget)Header(table).Parent).Visible);
			Assert.Greater(VisibleRowCount(table), before);
		}

		[Test]
		public void AddingAColumnRebuildsTheHeader()
		{
			var table = MakeTable(out var desktop);

			table.Columns.Add(TableColumn.Bool<Entry>("Flag", e => e.Flagged, ColumnSizing.Pixels(30)));
			desktop.Render();

			Assert.AreEqual(4, Header(table).Children.Count);
		}

		private static int VisibleRowCount(VirtualTable<Entry> table)
		{
			var rows = new List<VirtualTableRow>();
			Gather(table, rows);

			var visible = 0;
			foreach (var row in rows)
			{
				if (row.Visible && !(row is VirtualTableHeaderRow))
				{
					visible++;
				}
			}

			return visible;
		}

		[Test]
		public void TheHeaderShowsWhichColumnIsSortedAndWhichWay()
		{
			var table = MakeTable(out var desktop);
			Assert.AreEqual("Level", Caption(table, 1).Text);
			Assert.IsEmpty(GlyphMarker(table, 1).Text);

			table.Sort.Add(new SortSpec<Entry>(table.Columns[1], false));
			desktop.Render();
			Assert.AreEqual("Level", Caption(table, 1).Text, "the caption is never rewritten");
			Assert.AreEqual(table.HeaderStyle.SortMarkerAscending, GlyphMarker(table, 1).Text);

			table.Sort.Clear();
			table.Sort.Add(new SortSpec<Entry>(table.Columns[1], true));
			desktop.Render();
			Assert.AreEqual(table.HeaderStyle.SortMarkerDescending, GlyphMarker(table, 1).Text);

			table.Sort.Clear();
			desktop.Render();
			Assert.IsEmpty(GlyphMarker(table, 1).Text, "clearing the sort clears the marker");
		}

		[Test]
		public void OnlyTheSortedColumnIsMarked()
		{
			var table = MakeTable(out var desktop);

			table.Sort.Add(new SortSpec<Entry>(table.Columns[1], false));
			desktop.Render();

			Assert.IsEmpty(GlyphMarker(table, 0).Text);
		}

		[Test]
		public void AFillingColumnAsksOnlyForItsFloorAtMeasureTime()
		{
			// Asking for everything offered makes an unconstrained parent swell the table to the screen.
			// A share expands during arrange; measure only has to report something finite.
			var table = MakeTable(out var desktop);
			table.Columns[0].Sizing = ColumnSizing.Fill();
			desktop.Render();

			var unconstrained = table.Measure(new Point(int.MaxValue / 2, ViewportHeight)).X;

			Assert.Less(unconstrained, TableWidth, "an unbounded offer must not become an unbounded request");
			Assert.Greater(unconstrained, 0);
		}

		[Test]
		public void AFillingColumnStillTakesTheSpaceWhenArranged()
		{
			var table = MakeTable(out var desktop);
			table.Columns[0].Sizing = ColumnSizing.Fill();
			desktop.Render();

			var fillWidth = Header(table).GetCellForTest(0).ContainerBounds.Width;
			var fixedWidth = Header(table).GetCellForTest(1).ContainerBounds.Width;

			Assert.Greater(fillWidth, fixedWidth, "arrange is where a share actually expands");
		}

		[Test]
		public void ANarrowColumnKeepsItsSortMarker()
		{
			// The marker used to be appended to the caption, so it was the first thing the ellipsis ate -
			// a column too narrow for its own title silently lost which way it was sorted.
			var table = MakeTable(out var desktop);
			table.Columns[1].Sizing = ColumnSizing.Pixels(24);
			table.Sort.Add(new SortSpec<Entry>(table.Columns[1], true));
			desktop.Render();

			Assert.AreEqual(table.HeaderStyle.SortMarkerDescending, GlyphMarker(table, 1).Text);
			Assert.Greater(Marker(table, 1).Bounds.Width, 0, "the marker must still be laid out");
			Assert.IsNotNull(Caption(table, 1).MaxWidth, "the caption must be capped at what the marker leaves");
			Assert.Less(Caption(table, 1).MaxWidth.Value, 24);
		}

		[Test]
		public void TheMarkerSitsNextToTheCaptionNotAtTheColumnEdge()
		{
			var table = MakeTable(out var desktop);
			table.Sort.Add(new SortSpec<Entry>(table.Columns[0], false));
			desktop.Render();

			var group = HeaderGroup(table, 0);
			var slice = Header(table).GetCellForTest(0).ContainerBounds.Width;

			Assert.Less(group.Bounds.Width, slice,
				"the pair takes only the room it needs, so it can be aligned within the column");
			Assert.AreEqual(HorizontalAlignment.Left, group.HorizontalAlignment);
		}

		[Test]
		public void AColumnChoosesHowItsHeaderIsAligned()
		{
			var table = MakeTable(out var desktop);

			table.Columns[0].HeaderAlignment = HorizontalAlignment.Center;
			desktop.Render();
			Assert.AreEqual(HorizontalAlignment.Center, HeaderGroup(table, 0).HorizontalAlignment);

			table.Columns[0].HeaderAlignment = HorizontalAlignment.Right;
			desktop.Render();
			Assert.AreEqual(HorizontalAlignment.Right, HeaderGroup(table, 0).HorizontalAlignment);
		}

		/// <summary>
		/// Counts lit pixels inside <paramref name="widget"/>'s own rect.
		/// </summary>
		/// <param name="desktop">The desktop to render.</param>
		/// <param name="widget">The widget whose rect is sampled.</param>
		/// <returns>The number of non-black pixels.</returns>
		private static int InkWithin(Desktop desktop, Widget widget)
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

			var origin = widget.ToGlobal(Point.Zero);
			var rect = new Rectangle(origin.X, origin.Y, widget.Bounds.Width, widget.Bounds.Height);
			var ink = 0;

			for (var y = Math.Max(0, rect.Y); y < Math.Min(ViewportHeight, rect.Bottom); y++)
			{
				for (var x = Math.Max(0, rect.X); x < Math.Min(TableWidth, rect.Right); x++)
				{
					if (pixels[y * TableWidth + x] != Color.Black)
					{
						ink++;
					}
				}
			}

			return ink;
		}

		/// <summary>
		/// The default marker must put pixels on the screen, not merely occupy space.
		/// </summary>
		/// <remarks>
		/// It is a glyph, and a glyph the font does not carry still measures a few pixels of advance: it
		/// lays out, clips and aligns correctly while drawing nothing, so every structural assertion above
		/// passes with no indicator on screen. Only a readback tells the two apart, which is what pins
		/// <see cref="TableHeaderStyle.SortMarkerAscending"/> to glyphs Myra's own font carries.
		/// </remarks>
		[Test]
		public void TheDefaultSortMarkerIsVisibleInMyrasOwnFont()
		{
			var table = MakeTable(out var desktop);
			table.HeaderStyle.Background = null;
			table.Sort.Add(new SortSpec<Entry>(table.Columns[1], true));
			desktop.Render();

			var marked = Marker(table, 1);
			var unmarked = Marker(table, 0);

			Assert.Greater(InkWithin(desktop, marked), 0, "the sorted column's marker drew nothing");
			Assert.AreEqual(0, InkWithin(desktop, unmarked), "an unsorted column must stay bare");
		}

		/// <summary>The two directions must be told apart on screen, not just in the widget tree.</summary>
		[Test]
		public void TheTwoDirectionsDrawDifferently()
		{
			var table = MakeTable(out var desktop);
			table.HeaderStyle.Background = null;
			table.Sort.Add(new SortSpec<Entry>(table.Columns[1], false));
			desktop.Render();

			var ascending = RowWidths(desktop, Marker(table, 1));

			table.Sort.Clear();
			table.Sort.Add(new SortSpec<Entry>(table.Columns[1], true));
			desktop.Render();

			var descending = RowWidths(desktop, Marker(table, 1));

			Assert.Greater(ascending.Count, 0);
			CollectionAssert.AreNotEqual(ascending, descending, "both directions drew the same shape");
		}

		/// <summary>
		/// Lit pixels per scanline of <paramref name="widget"/>, which is the triangle's profile.
		/// </summary>
		/// <param name="desktop">The desktop to render.</param>
		/// <param name="widget">The widget whose rect is sampled.</param>
		/// <returns>One count per row, top to bottom.</returns>
		private static List<int> RowWidths(Desktop desktop, Widget widget)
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

			var origin = widget.ToGlobal(Point.Zero);
			var widths = new List<int>();

			for (var y = origin.Y; y < Math.Min(ViewportHeight, origin.Y + widget.Bounds.Height); y++)
			{
				var lit = 0;
				for (var x = origin.X; x < Math.Min(TableWidth, origin.X + widget.Bounds.Width); x++)
				{
					if (pixels[y * TableWidth + x] != Color.Black)
					{
						lit++;
					}
				}

				widths.Add(lit);
			}

			return widths;
		}

		/// <summary>
		/// Sorting a column must not change how much room its caption has.
		/// </summary>
		/// <remarks>
		/// The marker's width used to be held back only while the column was sorted, so a header that sat
		/// just inside its column ellipsized the moment it was first sorted - and a caption losing a few
		/// pixels loses most of its text, since the ellipsis glyph has to fit too.
		/// </remarks>
		[Test]
		public void TheCaptionKeepsTheSameRoomSortedOrNot()
		{
			var table = MakeTable(out var desktop);
			var unsorted = Caption(table, 1).MaxWidth;

			Assert.IsNotNull(unsorted, "the marker's room is held back before anything is sorted");

			table.Sort.Add(new SortSpec<Entry>(table.Columns[1], true));
			desktop.Render();
			Assert.AreEqual(unsorted, Caption(table, 1).MaxWidth, "sorting moved the caption's budget");

			table.Sort.Clear();
			table.Sort.Add(new SortSpec<Entry>(table.Columns[1], false));
			desktop.Render();
			Assert.AreEqual(unsorted, Caption(table, 1).MaxWidth, "direction moved the caption's budget");

			table.Sort.Clear();
			desktop.Render();
			Assert.AreEqual(unsorted, Caption(table, 1).MaxWidth, "clearing the sort moved it back");
		}

		/// <summary>The reserve is a real width, not a token, and leaves the caption the rest.</summary>
		[Test]
		public void TheReserveIsTheWiderOfTheTwoMarkersPlusItsGap()
		{
			var table = MakeTable(out var desktop);
			table.Sort.Add(new SortSpec<Entry>(table.Columns[1], true));
			desktop.Render();

			var slice = Header(table).GetCellForTest(1).ContainerBounds.Width;
			var marker = Marker(table, 1).Measure(new Point(int.MaxValue / 2, int.MaxValue / 2)).X;
			var padding = table.HeaderStyle.Padding.Width;

			Assert.AreEqual(slice - marker - padding, Caption(table, 1).MaxWidth);
			Assert.Greater(marker, 0);
		}

		/// <summary>
		/// A host can supply its own indicator, which is the answer for one whose font carries no arrow.
		/// </summary>
		[Test]
		public void AFactorySuppliesTheMarkerInsteadOfTheGlyph()
		{
			var table = MakeTable(out var desktop);
			var built = new List<(bool Descending, int Rank)>();

			table.SortMarkerFactory = (spec, rank) =>
			{
				built.Add((spec.Descending, rank));

				return new SortMarkerWidget { Descending = spec.Descending };
			};

			table.Sort.Add(new SortSpec<Entry>(table.Columns[1], true));
			desktop.Render();

			Assert.IsInstanceOf<SortMarkerWidget>(Marker(table, 1));
			Assert.IsTrue(((SortMarkerWidget)Marker(table, 1)).Descending);
			CollectionAssert.AreEqual(new[] { (true, 0) }, built);

			// A second pass over an unchanged sort must not rebuild it.
			desktop.Render();
			Assert.AreEqual(1, built.Count, "the factory ran again for a sort that had not moved");

			// The gap to the caption is the header's, not the host's.
			Assert.AreEqual(5, Marker(table, 1).Margin.Left);
		}

		/// <summary>Both keys of a multi-column sort are marked, each told its rank.</summary>
		[Test]
		public void AMultiColumnSortMarksEveryKeyWithItsRank()
		{
			var table = MakeTable(out var desktop);
			var ranks = new Dictionary<int, int>();

			table.SortMarkerFactory = (spec, rank) =>
			{
				ranks[spec.Descending ? 1 : 0] = rank;

				return new SortMarkerWidget { Descending = spec.Descending };
			};

			table.Sort.Add(new SortSpec<Entry>(table.Columns[0], false));
			table.Sort.Add(new SortSpec<Entry>(table.Columns[1], true));
			desktop.Render();

			Assert.IsTrue(Marker(table, 0).Visible);
			Assert.IsTrue(Marker(table, 1).Visible);
			Assert.AreEqual(0, ranks[0], "the primary key is rank zero");
			Assert.AreEqual(1, ranks[1]);
		}

		/// <summary>Clearing the factory puts every column back on the built-in glyph.</summary>
		[Test]
		public void ClearingTheFactoryRestoresTheGlyph()
		{
			var table = MakeTable(out var desktop);
			table.SortMarkerFactory = (spec, _) => new SortMarkerWidget { Descending = spec.Descending };
			table.Sort.Add(new SortSpec<Entry>(table.Columns[1], true));
			desktop.Render();
			Assert.IsInstanceOf<SortMarkerWidget>(Marker(table, 1));

			table.SortMarkerFactory = null;
			desktop.Render();

			Assert.AreEqual(table.HeaderStyle.SortMarkerDescending, GlyphMarker(table, 1).Text);
		}

		/// <summary>
		/// The caption's cap is net of the header's padding, which it sits inside.
		/// </summary>
		/// <remarks>
		/// Counting the column's full width spends padding the caption does not have, which lets it grow
		/// past what the cell shows and push the sort marker out of view - the thing the reservation
		/// exists to prevent.
		/// </remarks>
		[Test]
		public void TheCaptionsCapAllowsForTheHeadersPadding()
		{
			var table = MakeTable(out var desktop);
			table.HeaderStyle.Padding = default(Thickness);
			table.Sort.Add(new SortSpec<Entry>(table.Columns[1], true));
			desktop.Render();

			var unpadded = Caption(table, 1).MaxWidth;

			table.HeaderStyle.Padding = new Thickness(10, 0, 10, 0);
			desktop.Render();
			desktop.Render();

			Assert.AreEqual(unpadded - 20, Caption(table, 1).MaxWidth,
				"the caption kept spending room the padding had taken");
		}

		/// <summary>
		/// The clicked row is named separately from the rows the menu acts on.
		/// </summary>
		/// <remarks>
		/// Under <see cref="ContextMenuSelectionMode.UseSelection"/> a right-click inside a selection
		/// keeps the whole of it, so a menu offering "copy this one" alongside "delete all five" needs to
		/// tell the two apart.
		/// </remarks>
		[Test]
		public void TheClickedRowIsNamedApartFromTheSelection()
		{
			var table = MakeTable(out var desktop);
			TableContextMenuContext<Entry> captured = default;

			table.RowSelection.Mode = TableSelectionMode.Multi;
			table.SelectRange(1, 3);

			table.ContextMenu.Factory = context =>
			{
				captured = context;

				return new Panel();
			};

			Click(desktop, RowPoint(table, 2), right: true);

			Assert.AreEqual(3, captured.Rows.Count, "the selection survived the click");
			Assert.AreEqual(2, captured.Target.Index, "and the clicked row is still identifiable");
		}

		/// <summary>The menu knows which column was clicked, and where.</summary>
		[Test]
		public void TheMenuKnowsItsColumnAndPosition()
		{
			var table = MakeTable(out var desktop);
			TableContextMenuContext<Entry> captured = default;

			table.ContextMenu.Factory = context =>
			{
				captured = context;

				return new Panel();
			};

			var point = RowPoint(table, 2);
			point.X = 150;
			Click(desktop, point, right: true);

			Assert.AreSame(table.Columns[1], captured.Column, "150px lands in the second column");
			Assert.AreEqual(point, captured.ClickPositionGlobal);
			Assert.AreEqual(point.X, captured.ClickPositionLocal.X, "the table sits at the desktop origin here");
		}

		/// <summary>The offset shifts the menu from the pointer.</summary>
		[Test]
		public void TheMenuOpensAtTheOffsetFromTheClick()
		{
			var table = MakeTable(out var desktop);
			table.ContextMenu.Factory = _ => new Panel { Width = 40, Height = 40 };

			Click(desktop, RowPoint(table, 2), right: true);
			var plain = desktop.ContextMenu.Left;

			table.ContextMenu.Offset = new Point(7, 0);
			Click(desktop, RowPoint(table, 2), right: true);

			Assert.AreEqual(plain + 7, desktop.ContextMenu.Left);
		}

		/// <summary>
		/// Acting on the menu and closing it leaves the table as it was.
		/// </summary>
		[Test]
		public void ClosingTheMenuFromInsideItLeavesTheTableWorking()
		{
			var table = MakeTable(out var desktop);
			Button item = null;

			table.ContextMenu.Factory = _ =>
			{
				var panel = new VerticalStackPanel();

				item = new Button { Content = new Label { Text = "Report" } };
				item.Click += (_, _) =>
				{
					// What a host does from a menu item: read the table and repaint its own chrome before
					// closing. RowCount pushes a query at the source, from outside the arrange pass.
					var seen = table.RowCount;
					((Label)item.Content).Text = "Reported " + seen;

					desktop.HideContextMenu();
				};
				panel.Widgets.Add(item);

				return panel;
			};

			var widths = new[] { ColumnWidth(table, 0), ColumnWidth(table, 1), ColumnWidth(table, 2) };

			Click(desktop, RowPoint(table, 2), right: true);
			Assert.IsNotNull(desktop.ContextMenu, "the menu never opened");

			Click(desktop, item.ToGlobal(new Point(4, 4)));
			Assert.IsNull(desktop.ContextMenu, "the menu never closed");

			desktop.Render();

			CollectionAssert.AreEqual(
				widths,
				new[] { ColumnWidth(table, 0), ColumnWidth(table, 1), ColumnWidth(table, 2) },
				"the column widths moved");

			Click(desktop, RowPoint(table, 3), right: true);
			Assert.IsNotNull(desktop.ContextMenu, "a later right-click no longer opens a menu");
		}

		/// <summary>
		/// A right-click moves the cursor as a left-click does.
		/// </summary>
		/// <remarks>
		/// Without it the focus outline stays on whatever was clicked before while the highlight moves to
		/// the right-clicked row - most visible under <see cref="ContextMenuSelectionMode.CollapseToRow"/>,
		/// where the selection collapses and the outline does not follow.
		/// </remarks>
		[Test]
		public void ARightClickMovesTheCursorToo()
		{
			var table = MakeTable(out var desktop);
			table.ContextMenu.SelectionMode = ContextMenuSelectionMode.CollapseToRow;
			table.ContextMenu.Factory = _ => new Panel();

			Click(desktop, RowPoint(table, 1));
			Assert.AreEqual(1, table.FocusedRowIndex);

			Click(desktop, RowPoint(table, 4), right: true);

			Assert.AreEqual(4, table.FocusedRowIndex, "the cursor was left behind on the old row");
		}

		[Test]
		public void HeaderCellsClipToTheirColumn()
		{
			// Header labels were the one cell kind left unclipped, so narrow columns drew their captions
			// over each other.
			var table = MakeTable(out _);

			foreach (var cell in Header(table).Children)
			{
				Assert.IsTrue(cell.ClipToBounds);
			}

			Assert.IsTrue(Caption(table, 0).AutoEllipsisMethod != FontStashSharp.RichText.AutoEllipsisMethod.None,
				"the caption is the half that gives way");
		}

		[Test]
		public void MeasuringDoesNotShrinkTheTableTowardsItsOwnScrollbar()
		{
			// The desired width used to be derived from the width just offered, less the gutter, so a
			// parent that sizes to content lost the gutter's width on every re-measure.
			var table = MakeTable(out _);
			var offered = new Point(TableWidth, ViewportHeight);

			var first = table.Measure(offered).X;
			var second = table.Measure(offered).X;
			var third = table.Measure(new Point(first, ViewportHeight)).X;

			Assert.AreEqual(first, second);
			Assert.AreEqual(first, third, "measuring against its own answer must not shrink it again");
			Assert.Less(first, TableWidth, "three fixed columns want less than the window");
		}

		[Test]
		public void TheVerticalTrackSpansTheRowsNotTheHeader()
		{
			// A track taller than the viewport it scrolls maps the thumb to the wrong place, and a drag
			// straying over the header snaps back.
			var table = MakeTable(out _);
			var header = Header(table);

			Assert.GreaterOrEqual(table.VerticalScrollFrameForTest.Top, header.Bounds.Height,
				"the track must start below the header");
		}

		#endregion

		#region Header click to sort

		private static Point HeaderCell(VirtualTable<Entry> table, int column)
		{
			var header = Header(table);
			var left = 0;
			var index = 0;

			foreach (var cell in header.Children)
			{
				if (index == column)
				{
					// Centre, not the left edge: a point within ResizeHandleWidth of a boundary is a resize
					// grab, not a header click.
					return new Point(left + cell.ContainerBounds.Width / 2, cell.ContainerBounds.Height / 2);
				}

				left += cell.ContainerBounds.Width;
				index++;
			}

			throw new ArgumentOutOfRangeException(nameof(column));
		}

		[Test]
		public void ClickingAHeaderCyclesAscendingDescendingOff()
		{
			var table = MakeTable(out var desktop);
			var cell = HeaderCell(table, 1);

			Click(desktop, cell);
			Assert.AreEqual(1, table.Sort.Count);
			Assert.AreSame(table.Columns[1], table.Sort[0].Column);
			Assert.IsFalse(table.Sort[0].Descending);

			Click(desktop, cell);
			Assert.AreEqual(1, table.Sort.Count);
			Assert.IsTrue(table.Sort[0].Descending);

			Click(desktop, cell);
			CollectionAssert.IsEmpty(table.Sort, "the third click clears it");
		}

		[Test]
		public void ClickingADifferentHeaderReplacesTheSort()
		{
			var table = MakeTable(out var desktop);

			Click(desktop, HeaderCell(table, 1));
			Click(desktop, HeaderCell(table, 0));

			Assert.AreEqual(1, table.Sort.Count, "a header click is a single-column gesture");
			Assert.AreSame(table.Columns[0], table.Sort[0].Column);
		}

		[Test]
		public void ClickingAnUnorderableHeaderDoesNothing()
		{
			var table = MakeTable(out var desktop);

			Click(desktop, HeaderCell(table, 2));

			CollectionAssert.IsEmpty(table.Sort, "an image column has no ordering to cycle");
		}

		[Test]
		public void ClickingAHeaderDoesNotSelectARow()
		{
			var table = MakeTable(out var desktop);

			Click(desktop, HeaderCell(table, 0));

			Assert.AreEqual(TableSelectionState.None, table.SelectionState);
		}

		[Test]
		public void HeaderClickSortingCanBeTurnedOff()
		{
			var table = MakeTable(out var desktop);
			table.SortOnHeaderClick = false;

			Click(desktop, HeaderCell(table, 1));

			CollectionAssert.IsEmpty(table.Sort);
		}

		#endregion

		#region Context menu

		private static Point RowPoint(VirtualTable<Entry> table, int visibleOffset)
		{
			var header = Header(table);
			var headerHeight = header != null && header.Visible ? header.Bounds.Height : 0;

			return new Point(10, headerHeight + visibleOffset * RowHeight + RowHeight / 2);
		}

		[Test]
		public void RightClickingARowOpensTheMenuWithThatRow()
		{
			var table = MakeTable(out var desktop);
			IReadOnlyList<SelectedRow<Entry>> captured = null;
			table.ContextMenu.Factory = context =>
			{
				captured = context.Rows;

				return new Panel();
			};

			Click(desktop, RowPoint(table, 2), right: true);

			Assert.IsNotNull(captured, "the menu factory was never called");
			Assert.AreEqual(1, captured.Count);
			Assert.AreEqual(2, captured[0].Index);
			Assert.IsNotNull(desktop.ContextMenu);
		}

		[Test]
		public void RightClickingInsideTheSelectionKeepsIt()
		{
			var table = MakeTable(out var desktop);
			table.SelectRange(1, 4);
			desktop.Render();

			IReadOnlyList<SelectedRow<Entry>> captured = null;
			table.ContextMenu.Factory = context =>
			{
				captured = context.Rows;

				return new Panel();
			};

			Click(desktop, RowPoint(table, 3), right: true);

			Assert.AreEqual(4, captured.Count, "Explorer keeps a selection you right-click inside");
		}

		[Test]
		public void RightClickingOutsideTheSelectionReplacesIt()
		{
			var table = MakeTable(out var desktop);
			table.SelectRange(1, 4);
			desktop.Render();

			IReadOnlyList<SelectedRow<Entry>> captured = null;
			table.ContextMenu.Factory = context =>
			{
				captured = context.Rows;

				return new Panel();
			};

			Click(desktop, RowPoint(table, 8), right: true);

			Assert.AreEqual(1, captured.Count);
			Assert.AreEqual(8, captured[0].Index);
		}

		[Test]
		public void CollapseToRowAlwaysReducesToTheClickedRow()
		{
			var table = MakeTable(out var desktop);
			table.ContextMenu.SelectionMode = ContextMenuSelectionMode.CollapseToRow;
			table.SelectRange(1, 4);
			desktop.Render();

			IReadOnlyList<SelectedRow<Entry>> captured = null;
			table.ContextMenu.Factory = context =>
			{
				captured = context.Rows;

				return new Panel();
			};

			Click(desktop, RowPoint(table, 3), right: true);

			Assert.AreEqual(1, captured.Count);
			Assert.AreEqual(3, captured[0].Index);
		}

		[Test]
		public void TheCapturedRowsAreASnapshot()
		{
			// A pool slot rebinds under an open menu, so a menu holding row widgets would act on whatever
			// those slots show later.
			var table = MakeTable(out var desktop);
			IReadOnlyList<SelectedRow<Entry>> captured = null;
			table.ContextMenu.Factory = context =>
			{
				captured = context.Rows;

				return new Panel();
			};

			Click(desktop, RowPoint(table, 2), right: true);
			var key = captured[0].Key;

			table.ScrollToEnd();
			desktop.Render();

			Assert.AreSame(key, captured[0].Key, "the snapshot must not follow the pool");
		}

		[Test]
		public void NoFactoryMeansNoMenu()
		{
			var table = MakeTable(out var desktop);

			Click(desktop, RowPoint(table, 2), right: true);

			Assert.IsNull(desktop.ContextMenu);
		}

		[Test]
		public void ARightClickBelowTheLastRowOpensNothing()
		{
			var table = MakeTable(out var desktop, rowCount: 2);
			table.ContextMenu.Factory = _ => new Panel();

			Click(desktop, RowPoint(table, 7), right: true);

			Assert.IsNull(desktop.ContextMenu);
		}

		#endregion

		#region Column resize

		/// <summary>Point on the boundary between two columns, in the header.</summary>
		private static Point Boundary(VirtualTable<Entry> table, int column)
		{
			var header = Header(table);
			var left = 0;
			var index = 0;

			foreach (var cell in header.Children)
			{
				left += cell.ContainerBounds.Width;

				if (index == column)
				{
					return new Point(left, cell.ContainerBounds.Height / 2);
				}

				index++;
			}

			throw new ArgumentOutOfRangeException(nameof(column));
		}

		private static int ColumnWidth(VirtualTable<Entry> table, int column)
		{
			var index = 0;
			foreach (var cell in Header(table).Children)
			{
				if (index == column)
				{
					return cell.ContainerBounds.Width;
				}

				index++;
			}

			throw new ArgumentOutOfRangeException(nameof(column));
		}

		/// <summary>Presses on a point, moves by a delta, releases.</summary>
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

		[Test]
		public void DraggingABoundaryResizesTheColumnBeforeIt()
		{
			var table = MakeTable(out var desktop);
			Assert.AreEqual(100, ColumnWidth(table, 0));

			DragBy(desktop, Boundary(table, 0), 40);

			Assert.AreEqual(140, ColumnWidth(table, 0));
			Assert.AreEqual(80, ColumnWidth(table, 1), "the next column keeps its own width");
		}

		[Test]
		public void DraggingLeftNarrowsIt()
		{
			var table = MakeTable(out var desktop);

			DragBy(desktop, Boundary(table, 0), -30);

			Assert.AreEqual(70, ColumnWidth(table, 0));
		}

		[Test]
		public void AColumnCannotBeDraggedNarrowerThanTheMinimum()
		{
			// Any narrower and its boundary becomes impossible to grab again.
			var table = MakeTable(out var desktop);

			DragBy(desktop, Boundary(table, 0), -500);

			Assert.AreEqual(table.MinColumnWidth, ColumnWidth(table, 0));
		}

		[Test]
		public void AResizeSettlesTheColumnOnAnExactWidth()
		{
			var table = MakeTable(out var desktop);
			table.Columns[0].Sizing = ColumnSizing.Fill();
			desktop.Render();
			Assert.AreEqual(ColumnSizingType.Fill, table.Columns[0].Sizing.Type);

			DragBy(desktop, Boundary(table, 0), 10);

			Assert.AreEqual(ColumnSizingType.Pixels, table.Columns[0].Sizing.Type,
				"a share cannot survive being given an exact width");
		}

		[Test]
		public void DraggingABoundaryDoesNotAlsoSortOrSelect()
		{
			var table = MakeTable(out var desktop);

			DragBy(desktop, Boundary(table, 0), 20);

			CollectionAssert.IsEmpty(table.Sort, "a boundary grab must be consumed before the header click");
			Assert.AreEqual(TableSelectionState.None, table.SelectionState);
		}

		[Test]
		public void ResizingCanBeTurnedOff()
		{
			var table = MakeTable(out var desktop);
			table.ResizableColumns = false;

			DragBy(desktop, Boundary(table, 0), 40);

			Assert.AreEqual(100, ColumnWidth(table, 0));
		}

		[Test]
		public void ABoundaryGrabIsReportedWhileItLasts()
		{
			var table = MakeTable(out var desktop);
			var start = Boundary(table, 0);

			_mouse.IsLeftButtonDown = false;
			_mouse.Position = start;
			desktop.Render();
			Assert.IsFalse(table.IsResizingColumn);

			_mouse.IsLeftButtonDown = true;
			desktop.Render();
			Assert.IsTrue(table.IsResizingColumn);

			_mouse.IsLeftButtonDown = false;
			desktop.Render();
			Assert.IsFalse(table.IsResizingColumn);
		}

		#endregion
	}
}
