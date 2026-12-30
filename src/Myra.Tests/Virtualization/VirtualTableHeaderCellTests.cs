using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Myra.Graphics2D.UI;
using Myra.Graphics2D.UI.Virtualization;
using NUnit.Framework;

namespace Myra.Tests.Virtualization
{
	/// <summary>
	/// Consumer-built header cells. The division that matters throughout: a cell that kept the table's
	/// caption stays driven by the header, one that dropped it answers for itself.
	/// </summary>
	[TestFixture]
	public class VirtualTableHeaderCellTests
	{
		private const int RowHeight = 20;
		private const int ViewportHeight = 200;
		private const int TableWidth = 300;

		private static List<Entry> MakeRows(int count)
		{
			var rows = new List<Entry>(count);
			for (var i = 0; i < count; i++)
			{
				rows.Add(Columns.Row("row " + i, i));
			}

			return rows;
		}

		private static VirtualTable<Entry> MakeTable(out Desktop desktop, ColumnSizing? nameSizing = null)
		{
			var table = new VirtualTable<Entry>
			{
				RowSizing = RowSizing.Pixels(RowHeight),
				Overscan = 0,
				Source = new InMemoryRowSource<Entry>(MakeRows(20))
			};

			table.Columns.Add(TableColumn.Text<Entry>("Name", e => e.Name, nameSizing ?? ColumnSizing.Pixels(100)));
			table.Columns.Add(TableColumn.Number<Entry, int>("Level", e => e.Level, ColumnSizing.Pixels(80)));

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

		/// <summary>The widget a column's header cell actually holds, inside the table's padded panel.</summary>
		private static Widget Content(VirtualTable<Entry> table, int column) =>
			Header(table).GetCellForTest(column).Children[0];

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

		[Test]
		public void TheFactoryIsHandedEveryColumnOnce()
		{
			var table = MakeTable(out var desktop);
			var seen = new List<(string Header, int Index, bool HasCaption, bool HasMarker)>();

			table.HeaderCellFactory = context =>
			{
				seen.Add((context.Column.Header, context.Index, context.Caption != null, context.SortMarker != null));

				return context.Caption;
			};

			desktop.Render();

			CollectionAssert.AreEqual(
				new[] { ("Name", 0, true, true), ("Level", 1, true, true) },
				seen);

			// And not again on a pass that changed nothing.
			desktop.Render();
			Assert.AreEqual(2, seen.Count, "the factory ran again for an unchanged column set");
		}

		/// <summary>What the factory returns is what the cell shows.</summary>
		[Test]
		public void TheReturnedWidgetIsTheCell()
		{
			var table = MakeTable(out var desktop);
			var mine = new Panel();

			table.HeaderCellFactory = _ => mine;
			desktop.Render();

			Assert.AreSame(mine, Content(table, 0));
		}

		/// <summary>
		/// A cell that put the caption inside something is still the header's to write to - the text it
		/// shows and the cap that ellipsizes it both keep arriving.
		/// </summary>
		[Test]
		public void ACellKeepingTheCaptionStaysDrivenByTheHeader()
		{
			var table = MakeTable(out var desktop);

			table.HeaderCellFactory = context =>
			{
				var wrapper = new HorizontalStackPanel();

				wrapper.Widgets.Add(context.Caption);
				wrapper.Widgets.Add(new Label { Text = "*" });

				return wrapper;
			};

			desktop.Render();

			var caption = (Label)((Container)Content(table, 0)).Widgets[0];

			Assert.AreEqual("Name", caption.Text);
			Assert.IsNotNull(caption.MaxWidth, "nothing would ellipsize the caption");
			Assert.Less(caption.MaxWidth, 100, "the cap allows for neither padding nor marker");
		}

		/// <summary>
		/// A cell that dropped the caption is measured whole, there being no caption left to size an
		/// <see cref="ColumnSizingType.Auto"/> column by.
		/// </summary>
		[Test]
		public void ACellWithoutTheCaptionIsMeasuredWholeForAnAutoColumn()
		{
			var table = MakeTable(out var desktop, ColumnSizing.Auto());

			table.HeaderCellFactory = context => context.Index == 0
				? new Label { Text = "a header far wider than any row's name", Wrap = false }
				: context.Caption;

			desktop.Render();

			var wide = Header(table).GetCellForTest(0).Bounds.Width;

			table.HeaderCellFactory = context => context.Index == 0
				? new Label { Text = "x", Wrap = false }
				: context.Caption;

			desktop.Render();

			Assert.Greater(wide, Header(table).GetCellForTest(0).Bounds.Width,
				"the auto column was sized by something other than the cell it shows");
		}

		/// <summary>
		/// An auto column fits what a decorating cell added beside the caption, not just the caption. The
		/// caption is capped to the width the column already has, so measuring under that cap answers with
		/// the number being computed and the extra silently overflows.
		/// </summary>
		[Test]
		public void AnAutoColumnFitsWhatADecoratingCellAdded()
		{
			var table = MakeTable(out var desktop, ColumnSizing.Auto());

			table.HeaderCellFactory = context => context.Caption;
			desktop.Render();
			var plain = Header(table).GetCellForTest(0).Bounds.Width;

			table.HeaderCellFactory = context =>
			{
				var wrapper = new HorizontalStackPanel();

				wrapper.Widgets.Add(context.Caption);
				wrapper.Widgets.Add(new Label { Text = "**********", Wrap = false });

				return wrapper;
			};

			desktop.Render();

			Assert.Greater(Header(table).GetCellForTest(0).Bounds.Width, plain,
				"the column did not grow for what the cell put beside the caption");
		}

		/// <summary>
		/// A column's width does not move when its sort does. The marker's width follows the sort - an
		/// ascending glyph, a wider descending one, nothing when unsorted - so a measure that counted the
		/// live marker resized the column under every header click.
		/// </summary>
		[Test]
		public void SortingAColumnDoesNotResizeIt()
		{
			var table = MakeTable(out var desktop, ColumnSizing.Auto());

			table.HeaderCellFactory = context =>
			{
				var wrapper = new HorizontalStackPanel();

				wrapper.Widgets.Add(context.Caption);
				wrapper.Widgets.Add(new Label { Text = "**", Wrap = false });

				if (context.SortMarker != null)
				{
					wrapper.Widgets.Add(context.SortMarker);
				}

				return wrapper;
			};

			desktop.Render();
			var unsorted = Header(table).GetCellForTest(0).Bounds.Width;

			table.Sort.Add(new SortSpec<Entry>(table.Columns[0], false));
			desktop.Render();
			var ascending = Header(table).GetCellForTest(0).Bounds.Width;

			table.Sort.Clear();
			table.Sort.Add(new SortSpec<Entry>(table.Columns[0], true));
			desktop.Render();

			Assert.AreEqual(unsorted, ascending, "sorting the column changed its width");
			Assert.AreEqual(unsorted, Header(table).GetCellForTest(0).Bounds.Width,
				"reversing the sort changed its width");
		}

		/// <summary>
		/// The sort marker is swapped wherever the cell put it, not in the stack the table would have
		/// used - otherwise a cell taking the marker somewhere of its own never follows the sort.
		/// </summary>
		[Test]
		public void AMarkerTakenElsewhereStillFollowsTheSort()
		{
			var table = MakeTable(out var desktop);

			table.SortMarkerFactory = (spec, _) => new SortMarkerWidget { Descending = spec.Descending };
			table.HeaderCellFactory = context =>
			{
				var wrapper = new HorizontalStackPanel();

				wrapper.Widgets.Add(context.SortMarker);
				wrapper.Widgets.Add(context.Caption);

				return wrapper;
			};

			desktop.Render();
			table.Sort.Add(new SortSpec<Entry>(table.Columns[0], true));
			desktop.Render();

			var marker = ((Container)Content(table, 0)).Widgets[0];

			Assert.IsInstanceOf<SortMarkerWidget>(marker, "the marker was swapped in the table's own stack");
			Assert.IsTrue(((SortMarkerWidget)marker).Descending);
		}

		/// <summary>The context says how the column was sorted when the cell was built.</summary>
		[Test]
		public void TheContextCarriesTheSortTheCellWasBornWith()
		{
			var table = MakeTable(out var desktop);
			var sorts = new List<SortSpec<Entry>?>();

			table.Sort.Add(new SortSpec<Entry>(table.Columns[1], true));
			desktop.Render();

			table.HeaderCellFactory = context =>
			{
				sorts.Add(context.Sort);

				return context.Caption;
			};

			desktop.Render();

			Assert.IsNull(sorts[0]);
			Assert.AreSame(table.Columns[1], sorts[1].Value.Column);
			Assert.IsTrue(sorts[1].Value.Descending);
		}

		/// <summary>Clearing the factory puts the built-in cell back.</summary>
		[Test]
		public void ClearingTheFactoryRestoresTheBuiltInCell()
		{
			var table = MakeTable(out var desktop);

			table.HeaderCellFactory = _ => new Panel();
			desktop.Render();
			Assert.IsNotInstanceOf<HorizontalStackPanel>(Content(table, 0));

			table.HeaderCellFactory = null;
			desktop.Render();

			var group = (Container)Content(table, 0);

			Assert.IsInstanceOf<HorizontalStackPanel>(group);
			Assert.AreEqual("Name", ((Label)group.Widgets[0]).Text);
		}

		/// <summary>
		/// A selection column's header is the select-all box, which belongs to
		/// <see cref="TableRowSelection{T}.CheckFactory"/> rather than here.
		/// </summary>
		[Test]
		public void TheSelectionColumnsHeaderIsNotBuiltHere()
		{
			var table = MakeTable(out var desktop);
			var columns = new List<string>();

			table.RowSelection.Mode = TableSelectionMode.Multi;
			table.RowSelection.ShowColumn = true;
			table.HeaderCellFactory = context =>
			{
				columns.Add(context.Column.Header);

				return context.Caption;
			};

			desktop.Render();

			CollectionAssert.DoesNotContain(columns, string.Empty);
			Assert.AreEqual(2, columns.Count, "the select-all cell went through the factory");
		}

		[Test]
		public void AFactoryReturningNothingSaysSo()
		{
			var table = MakeTable(out var desktop);

			table.HeaderCellFactory = _ => null;

			Assert.Throws<InvalidOperationException>(() => desktop.Render());
		}
	}
}
