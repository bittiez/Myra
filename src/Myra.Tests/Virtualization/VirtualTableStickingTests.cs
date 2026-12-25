using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Myra.Graphics2D.UI;
using Myra.Graphics2D.UI.Virtualization;
using NUnit.Framework;

namespace Myra.Tests.Virtualization
{
	/// <summary>
	/// Sticky edges, anchor preservation across a drain, and key-based scrolling. Rows arrive through a
	/// hand-driven source so the before-and-after of a drain is exact.
	/// </summary>
	[TestFixture]
	public class VirtualTableStickingTests
	{
		private const int RowHeight = 20;
		private const int ViewportHeight = 200;
		private const int VisibleRows = ViewportHeight / RowHeight;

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

		/// <summary>
		/// Source holding a list it can be told to grow at either end. Rows and counts are published when
		/// its page is dequeued, not when the list changes - a real source applies a page during the
		/// drain, and growing eagerly would make an append look like it had always been there.
		/// </summary>
		private sealed class GrowingSource : FakeTableSource<Entry>
		{
			private readonly List<Entry> _rows = new List<Entry>();
			private bool _publishPending;

			public void Seed(int count)
			{
				Grow(count, append: true, label: "row");
				Publish();
			}

			public void Append(int count) => Grow(count, append: true, label: "appended");

			public void Prepend(int count) => Grow(count, append: false, label: "prepended");

			public override bool TryDequeuePage(out RowPage<Entry> page)
			{
				var dequeued = base.TryDequeuePage(out page);

				if (dequeued && _publishPending)
				{
					_publishPending = false;
					Publish();
				}

				return dequeued;
			}

			private void Grow(int count, bool append, string label)
			{
				for (var i = 0; i < count; i++)
				{
					var row = Columns.Row(label + " " + i, append ? _rows.Count : -1 - i);

					if (append)
					{
						_rows.Add(row);
					}
					else
					{
						_rows.Insert(0, row);
					}
				}

				_publishPending = true;
			}

			private void Publish()
			{
				for (var i = 0; i < _rows.Count; i++)
				{
					SetRow(i, _rows[i]);
				}

				LoadedCount = _rows.Count;
				TotalCount = _rows.Count;
				IsExhausted = true;
			}
		}

		private static VirtualTable<Entry> MakeTable(GrowingSource source, out Desktop desktop)
		{
			var table = new VirtualTable<Entry>
			{
				// Chrome has its own fixture; these are about rows.
				ShowHeader = false,
				RowSizing = RowSizing.Pixels(RowHeight),

				// Overscan binds rows outside the viewport, and these tests read the topmost bound row.
				Overscan = 0,
				Source = source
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

			// One settling drain. Assigning a source suppresses anchoring until that query's own rows have
			// landed, so without this every test would do its first append on the suppressed drain.
			Deliver(source, table, desktop);

			return table;
		}

		/// <summary>
		/// Rows arriving must not move the width the table asks for. A host that sizes itself to its
		/// content re-measures on every change, so a desired width that drifts with the row set resizes
		/// the whole window each time rows land.
		/// </summary>
		[Test]
		public void GrowingTheRowSetDoesNotMoveTheDesiredWidth()
		{
			var source = new GrowingSource();
			source.Seed(1000);

			var table = MakeTable(source, out var desktop);
			table.ShowHeader = true;
			table.Columns.Add(TableColumn.Number<Entry, int>("Level", e => e.Level, ColumnSizing.Pixels(70)));
			table.Columns.Add(TableColumn.Text<Entry>("Flag", e => e.Name, ColumnSizing.Pixels(50)));
			desktop.Render();

			// The offer a content-sized host makes: far more than the columns want.
			var offer = new Point(2000, ViewportHeight);
			var seeded = table.Measure(offer).X;

			source.Prepend(5);
			Deliver(source, table, desktop);
			Assert.AreEqual(seeded, table.Measure(offer).X, "prepending rows changed the width");

			source.Append(20);
			Deliver(source, table, desktop);
			Assert.AreEqual(seeded, table.Measure(offer).X, "appending rows changed the width");
		}

		/// <summary>Signals the mailbox and lets the table drain, as a real arrival would.</summary>
		private static void Deliver(GrowingSource source, VirtualTable<Entry> table, Desktop desktop)
		{
			source.Enqueue(new RowPage<Entry>(0, Array.Empty<Entry>(), source.TotalCount, true, table.QueryVersion));
			desktop.Render();
			desktop.Render();
		}

		private static string TopRowName(VirtualTable<Entry> table)
		{
			var found = new List<VirtualTableRow>();
			Gather(table, found);

			VirtualTableRow top = null;
			foreach (var row in found)
			{
				if (row.Visible && (top == null || row.RowIndex < top.RowIndex))
				{
					top = row;
				}
			}

			foreach (var cell in top.Children)
			{
				return ((Label)cell).Text;
			}

			throw new InvalidOperationException("row has no cells");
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

		#region Engagement

		[Test]
		public void StickingIsOffByDefault()
		{
			var source = new GrowingSource();
			source.Seed(100);
			var table = MakeTable(source, out _);

			Assert.AreEqual(StickEdges.None, table.StickEdges);
			Assert.IsFalse(table.IsSticking);
		}

		[Test]
		public void ParkingAtAFollowedEdgeEngagesIt()
		{
			var source = new GrowingSource();
			source.Seed(100);
			var table = MakeTable(source, out var desktop);
			table.StickEdges = StickEdges.End;

			table.ScrollToEnd();
			desktop.Render();

			Assert.IsTrue(table.IsSticking);
		}

		[Test]
		public void ScrollingAwayDisengagesAndComingBackReEngages()
		{
			var source = new GrowingSource();
			source.Seed(100);
			var table = MakeTable(source, out var desktop);
			table.StickEdges = StickEdges.End;

			table.ScrollToEnd();
			desktop.Render();
			Assert.IsTrue(table.IsSticking);

			table.SetScrollOffset(500);
			desktop.Render();
			Assert.IsFalse(table.IsSticking, "scrolling away must let go on its own");

			table.ScrollToEnd();
			desktop.Render();
			Assert.IsTrue(table.IsSticking, "and returning must take hold again");
		}

		[Test]
		public void TheThresholdDecidesHowCloseCountsAsAtTheEdge()
		{
			var source = new GrowingSource();
			source.Seed(100);
			var table = MakeTable(source, out var desktop);
			table.StickEdges = StickEdges.Start;
			table.StickThresholdPx = 4;

			table.SetScrollOffset(3);
			desktop.Render();
			Assert.IsTrue(table.IsSticking);

			table.SetScrollOffset(5);
			desktop.Render();
			Assert.IsFalse(table.IsSticking);
		}

		[Test]
		public void FollowingTheStartIgnoresTheBottom()
		{
			var source = new GrowingSource();
			source.Seed(100);
			var table = MakeTable(source, out var desktop);
			table.StickEdges = StickEdges.Start;

			table.ScrollToEnd();
			desktop.Render();

			Assert.IsFalse(table.IsSticking);
		}

		#endregion

		#region Following

		[Test]
		public void StickingToTheEndFollowsAnAppend()
		{
			var source = new GrowingSource();
			source.Seed(100);
			var table = MakeTable(source, out var desktop);
			table.StickEdges = StickEdges.End;
			table.ScrollToEnd();
			desktop.Render();
			var before = table.ScrollOffset;

			source.Append(20);
			Deliver(source, table, desktop);

			Assert.Greater(table.ScrollOffset, before, "the view should have followed the new rows down");
			Assert.AreEqual(120 * RowHeight - ViewportHeight, table.ScrollOffset);
		}

		[Test]
		public void NotStickingLeavesTheViewWhereItIs()
		{
			var source = new GrowingSource();
			source.Seed(100);
			var table = MakeTable(source, out var desktop);
			table.SetScrollOffset(500);
			desktop.Render();

			source.Append(20);
			Deliver(source, table, desktop);

			Assert.AreEqual(500, table.ScrollOffset, "an append past the end moves nothing above the viewport");
		}

		[Test]
		public void PrependingDoesNotRaiseRowsAppended()
		{
			// The count grows either way, so a count alone cannot tell the two apart - the tell is the top
			// row having moved down.
			var source = new GrowingSource();
			source.Seed(100);
			var table = MakeTable(source, out var desktop);
			table.SetScrollOffset(20 * RowHeight);
			desktop.Render();

			RowsChangedEventArgs reported = null;
			table.RowsAppended += (_, args) => reported = args;

			source.Prepend(5);
			Deliver(source, table, desktop);

			Assert.IsNull(reported, "rows inserted above the viewport were not appended");
		}

		[Test]
		public void AnAppendRaisesRowsAppendedWithItsRange()
		{
			var source = new GrowingSource();
			source.Seed(100);
			var table = MakeTable(source, out var desktop);

			RowsChangedEventArgs reported = null;
			table.RowsAppended += (_, args) => reported = args;

			source.Append(20);
			Deliver(source, table, desktop);

			Assert.IsNotNull(reported);
			Assert.AreEqual(100, reported.Start);
			Assert.AreEqual(20, reported.Count);
		}

		#endregion

		#region Anchoring

		[Test]
		public void RowsArrivingAboveTheViewportKeepTheTopRowInPlace()
		{
			// Without this the view would appear to jump: the same pixel offset now shows different rows.
			var source = new GrowingSource();
			source.Seed(100);
			var table = MakeTable(source, out var desktop);

			table.SetScrollOffset(20 * RowHeight);
			desktop.Render();
			var anchorName = TopRowName(table);
			Assert.AreEqual("row 20", anchorName);

			source.Prepend(5);
			Deliver(source, table, desktop);

			Assert.AreEqual(anchorName, TopRowName(table), "the row at the top must still be at the top");
			Assert.AreEqual(25 * RowHeight, table.ScrollOffset);
		}

		[Test]
		public void StickingBeatsAnchoring()
		{
			var source = new GrowingSource();
			source.Seed(100);
			var table = MakeTable(source, out var desktop);
			table.StickEdges = StickEdges.Start;
			table.ScrollToStart();
			desktop.Render();
			Assert.IsTrue(table.IsSticking);

			source.Prepend(5);
			Deliver(source, table, desktop);

			Assert.AreEqual(0, table.ScrollOffset, "parked at the top means following the top");
			Assert.AreEqual("prepended 4", TopRowName(table));
		}

		[Test]
		public void AQueryChangeReturnsToTheTopRatherThanAnchoring()
		{
			var source = new GrowingSource();
			source.Seed(100);
			var table = MakeTable(source, out var desktop);
			table.SetScrollOffset(20 * RowHeight);
			desktop.Render();

			table.Filter = Columns.Level().GreaterOrEqual(0);
			desktop.Render();

			Assert.AreEqual(0, table.ScrollOffset, "a reorder makes the old position meaningless");
		}

		[Test]
		public void ASortDoesNotAnchorTheOldTopRowToItsNewPosition()
		{
			// The bug: a descending sort re-pinned the row that had been on top, which is now near the
			// bottom - so sorting scrolled there instead of returning to the top.
			var source = new GrowingSource();
			source.Seed(100);
			var table = MakeTable(source, out var desktop);
			table.SetScrollOffset(10 * RowHeight);
			desktop.Render();

			table.Sort.Add(Columns.Level().Descending());
			desktop.Render();
			Deliver(source, table, desktop);

			Assert.AreEqual(0, table.ScrollOffset, "a sort returns to the top and stays there");
		}

		[Test]
		public void AnchoringKeepsThePositionWithinThePartiallyScrolledRow()
		{
			// Anchoring to the row's top edge alone shifted the view by however much of that row was
			// already hidden, which read as scrolling up by one row.
			var source = new GrowingSource();
			source.Seed(100);
			var table = MakeTable(source, out var desktop);

			const int fraction = 7;
			table.SetScrollOffset(20 * RowHeight + fraction);
			desktop.Render();

			source.Prepend(5);
			Deliver(source, table, desktop);

			Assert.AreEqual(25 * RowHeight + fraction, table.ScrollOffset,
				"the view must land exactly where it was relative to the anchor row");
		}

		#endregion

		#region Scrolling to a key

		[Test]
		public void ScrollingToAKnownKeyLandsOnItsRow()
		{
			var source = new GrowingSource();
			source.Seed(100);
			var table = MakeTable(source, out var desktop);

			var key = source.GetKey(40);
			Assert.IsTrue(table.TryScrollToKey(key));
			desktop.Render();

			Assert.AreEqual(40 * RowHeight, table.ScrollOffset);
			Assert.AreEqual("row 40", TopRowName(table));
		}

		[Test]
		public void ScrollingToAnUnknownKeyReportsFailureAndMovesNothing()
		{
			var source = new GrowingSource();
			source.Seed(100);
			var table = MakeTable(source, out var desktop);
			table.SetScrollOffset(100);
			desktop.Render();

			Assert.IsFalse(table.TryScrollToKey(Columns.Row("ghost")));
			Assert.IsFalse(table.TryScrollToKey(null));
			Assert.AreEqual(100, table.ScrollOffset);
		}

		[Test]
		public void ScrollingToAKeyIsClampedLikeAnyOtherOffset()
		{
			var source = new GrowingSource();
			source.Seed(VisibleRows + 2);
			var table = MakeTable(source, out var desktop);

			Assert.IsTrue(table.TryScrollToKey(source.GetKey(VisibleRows + 1)));
			desktop.Render();

			Assert.AreEqual((VisibleRows + 2) * RowHeight - ViewportHeight, table.ScrollOffset);
		}

		#endregion
		#region In-memory source

		private static List<Entry> SeedRows(int count)
		{
			var rows = new List<Entry>(count);
			for (var i = 0; i < count; i++)
			{
				rows.Add(Columns.Row("row " + i, i));
			}

			return rows;
		}

		private static void Prepend(List<Entry> rows, int count)
		{
			for (var i = 0; i < count; i++)
			{
				rows.Insert(0, Columns.Row("prepended " + i, -1 - i));
			}
		}

		private static void Append(List<Entry> rows, int count)
		{
			for (var i = 0; i < count; i++)
			{
				rows.Add(Columns.Row("appended " + i, 1000 + i));
			}
		}

		/// <summary>
		/// Builds a table over a list the test mutates directly. The row count stays well below
		/// <see cref="InMemoryRowSource{T}.AsyncRebuildThreshold"/>, so every rebuild here is an inline one.
		/// </summary>
		private static VirtualTable<Entry> MakeInMemoryTable(List<Entry> rows, out Desktop desktop,
			out InMemoryRowSource<Entry> source)
		{
			source = new InMemoryRowSource<Entry>(rows) { KeySelector = e => ((Entry)e).Name };

			var table = new VirtualTable<Entry>
			{
				ShowHeader = false,
				RowSizing = RowSizing.Pixels(RowHeight),
				Overscan = 0,
				Source = source
			};
			table.Columns.Add(TableColumn.Text<Entry>("Name", e => e.Name, ColumnSizing.Fill()));

			var root = new Panel { Width = 300, Height = ViewportHeight };
			root.Widgets.Add(table);

			desktop = new Desktop
			{
				BoundsFetcher = () => new Rectangle(0, 0, 300, ViewportHeight),
				Root = root
			};

			// Two passes to settle: assigning a source suppresses anchoring until that query's own rows
			// have been taken delivery of.
			desktop.Render();
			desktop.Render();

			return table;
		}

		[Test]
		public void AnInlineRebuildFollowsTheEndEdge()
		{
			var rows = SeedRows(100);
			var table = MakeInMemoryTable(rows, out var desktop, out var source);
			table.StickEdges = StickEdges.End;
			table.ScrollToEnd();
			desktop.Render();

			Append(rows, 20);
			source.Refresh();

			// Two passes: with nothing else dirty the drain happens in render, and the offset it sets is
			// clamped by the pass that follows.
			desktop.Render();
			desktop.Render();

			Assert.AreEqual(120 * RowHeight - ViewportHeight, table.ScrollOffset);
		}

		/// <summary>
		/// The same append with a layout pass already due. An inline rebuild hands its view over on the
		/// thread that mutated the list, so the arrange that runs before the next render would otherwise
		/// lay the new rows out first and leave nothing at the edge to follow.
		/// </summary>
		[Test]
		public void AnInlineRebuildFollowsTheEndEdgeWithALayoutPassDue()
		{
			var rows = SeedRows(100);
			var table = MakeInMemoryTable(rows, out var desktop, out var source);
			table.StickEdges = StickEdges.End;
			table.ScrollToEnd();
			desktop.Render();

			Append(rows, 20);
			source.Refresh();
			table.InvalidateArrange();
			desktop.Render();

			Assert.AreEqual(120 * RowHeight - ViewportHeight, table.ScrollOffset);
		}

		[Test]
		public void AnInlineRebuildKeepsTheTopRowInPlace()
		{
			var rows = SeedRows(100);
			var table = MakeInMemoryTable(rows, out var desktop, out var source);
			table.SetScrollOffset(20 * RowHeight);
			desktop.Render();
			Assert.AreEqual("row 20", TopRowName(table));

			Prepend(rows, 5);
			source.Refresh();
			desktop.Render();

			Assert.AreEqual("row 20", TopRowName(table));
			Assert.AreEqual(25 * RowHeight, table.ScrollOffset);
		}

		/// <summary>
		/// A query version change suppresses anchoring until that version's rows land, and taking delivery
		/// is what lifts it. An inline rebuild that never reported in would leave it suppressed for good.
		/// </summary>
		[Test]
		public void AnInlineRebuildLiftsTheAnchorSuppressionASortImposes()
		{
			var rows = SeedRows(100);
			var table = MakeInMemoryTable(rows, out var desktop, out var source);

			table.Sort.Add(new SortSpec<Entry>(Columns.Level(), false));
			desktop.Render();

			table.SetScrollOffset(20 * RowHeight);
			desktop.Render();
			Assert.AreEqual("row 20", TopRowName(table));

			Prepend(rows, 5);
			source.Refresh();
			desktop.Render();

			Assert.AreEqual("row 20", TopRowName(table), "anchoring must be back after the sort's own rows");
			Assert.AreEqual(25 * RowHeight, table.ScrollOffset);
		}

		[Test]
		public void AnInlineRebuildRaisesRowsAppendedWithItsRange()
		{
			var rows = SeedRows(100);
			var table = MakeInMemoryTable(rows, out var desktop, out var source);

			RowsChangedEventArgs reported = null;
			table.RowsAppended += (_, args) => reported = args;

			Append(rows, 20);
			source.Refresh();
			desktop.Render();

			Assert.IsNotNull(reported);
			Assert.AreEqual(100, reported.Start);
			Assert.AreEqual(20, reported.Count);
		}

		#endregion
	}
}
