using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using Microsoft.Xna.Framework;
using Myra.Graphics2D.UI;
using Myra.Graphics2D.UI.Virtualization;
using NUnit.Framework;

namespace Myra.Tests.Virtualization
{
	[TestFixture]
	public class TableContentTests
	{
		[Test]
		public void DefaultContentNamesNothing()
		{
			TableContent content = default;

			Assert.IsTrue(content.IsEmpty);
			Assert.IsNull(content.Build());
		}

		[Test]
		public void TextConvertsImplicitlyAndBuildsALabel()
		{
			TableContent content = "no rows";

			Assert.IsFalse(content.IsEmpty);
			var widget = content.Build();
			Assert.IsInstanceOf<Label>(widget);
			Assert.AreEqual("no rows", ((Label)widget).Text);
		}

		[Test]
		public void AWidgetFactoryIsCalledEachBuild()
		{
			var built = 0;
			var content = new TableContent(() =>
			{
				built++;

				return new Label { Text = "built" };
			});

			Assert.AreEqual(0, built, "nothing is built until the table asks");
			content.Build();
			content.Build();
			Assert.AreEqual(2, built);
		}

		[Test]
		public void NullTextOrFactoryIsEmptyRatherThanAFault()
		{
			TableContent fromNullText = (string)null;

			Assert.IsTrue(fromNullText.IsEmpty);
			Assert.Throws<ArgumentNullException>(() => _ = new TableContent(null));
		}
	}

	/// <summary>
	/// The in-memory source's background rebuild, and the busy overlay the table draws over stale rows
	/// while one is in flight.
	/// </summary>
	[TestFixture]
	public class AsyncRebuildTests
	{
		private const int RowHeight = 20;
		private const int ViewportHeight = 200;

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

		private static InMemoryRowSource<Entry> Source(int rowCount, int threshold)
		{
			return new InMemoryRowSource<Entry>(MakeRows(rowCount)) { AsyncRebuildThreshold = threshold };
		}

		/// <summary>Spins the drain until the rebuild lands, so a test is not timing-sensitive.</summary>
		private static bool Settle(ITableSource<Entry> source, int timeoutMs = 4000)
		{
			var watch = Stopwatch.StartNew();
			while (source.IsBusy && watch.ElapsedMilliseconds < timeoutMs)
			{
				while (source.TryDequeuePage(out _))
				{
				}

				if (source.IsBusy)
				{
					Thread.Sleep(5);
				}
			}

			return !source.IsBusy;
		}

		#region Threshold

		[Test]
		public void BelowTheThresholdTheRebuildIsInline()
		{
			var source = Source(100, threshold: 10_000);

			source.EnsureRows(new TableQuery<Entry>(0, 20, null, Array.Empty<SortSpec<Entry>>(), 1));

			Assert.IsFalse(source.IsBusy, "a small rebuild must not go async and flash an overlay");
			Assert.AreEqual(100, source.LoadedCount);
		}

		[Test]
		public void AZeroThresholdKeepsEveryRebuildInline()
		{
			var source = Source(50_000, threshold: 0);

			source.EnsureRows(new TableQuery<Entry>(0, 20, null, Array.Empty<SortSpec<Entry>>(), 1));

			Assert.IsFalse(source.IsBusy);
			Assert.AreEqual(50_000, source.LoadedCount);
		}

		[Test]
		public void AboveTheThresholdTheRebuildGoesToThePool()
		{
			var source = Source(20_000, threshold: 1_000);

			source.EnsureRows(new TableQuery<Entry>(0, 20, null, Array.Empty<SortSpec<Entry>>(), 1));

			Assert.IsTrue(source.IsBusy);
			Assert.IsFalse(source.IsExhausted, "an unsettled view is not an empty one");

			Assert.IsTrue(Settle(source), "the rebuild never landed");
			Assert.AreEqual(20_000, source.LoadedCount);
			Assert.IsTrue(source.IsExhausted);
		}

		[Test]
		public void ReadsServeThePreviousViewWhileARebuildIsInFlight()
		{
			var source = Source(20_000, threshold: 1_000);
			source.EnsureRows(new TableQuery<Entry>(0, 20, null, Array.Empty<SortSpec<Entry>>(), 1));
			Settle(source);
			Assert.AreEqual(20_000, source.LoadedCount);

			var level = Columns.Level();
			source.EnsureRows(new TableQuery<Entry>(0, 20, level.GreaterOrEqual(19_000),
				Array.Empty<SortSpec<Entry>>(), 2));

			Assert.IsTrue(source.IsBusy);
			Assert.AreEqual(20_000, source.LoadedCount, "the stale view stays readable, which is what keeps rows on screen");

			Assert.IsTrue(Settle(source));
			Assert.AreEqual(1_000, source.LoadedCount);
		}

		[Test]
		public void ASupersededRebuildIsDiscarded()
		{
			var source = Source(20_000, threshold: 1_000);
			var level = Columns.Level();

			source.EnsureRows(new TableQuery<Entry>(0, 20, level.GreaterOrEqual(10_000),
				Array.Empty<SortSpec<Entry>>(), 1));
			source.EnsureRows(new TableQuery<Entry>(0, 20, level.GreaterOrEqual(19_000),
				Array.Empty<SortSpec<Entry>>(), 2));

			Assert.IsTrue(Settle(source));
			Assert.AreEqual(1_000, source.LoadedCount, "the second request must win, whatever order they finish in");
		}

		[Test]
		public void MutatingTheListDuringARebuildIsSafe()
		{
			// The rebuild reads a snapshot of the references, so the consumer adding rows mid-flight
			// cannot tear the enumeration.
			var rows = MakeRows(20_000);
			var source = new InMemoryRowSource<Entry>(rows) { AsyncRebuildThreshold = 1_000 };

			source.EnsureRows(new TableQuery<Entry>(0, 20, null, Array.Empty<SortSpec<Entry>>(), 1));

			for (var i = 0; i < 500; i++)
			{
				rows.Add(Columns.Row("added " + i, i));
			}

			Assert.IsTrue(Settle(source));
			Assert.AreEqual(20_000, source.LoadedCount, "the snapshot is what the rebuild saw");
		}

		[Test]
		public void CancelAllDropsARebuildInFlight()
		{
			var source = Source(20_000, threshold: 1_000);
			source.EnsureRows(new TableQuery<Entry>(0, 20, null, Array.Empty<SortSpec<Entry>>(), 1));
			Assert.IsTrue(source.IsBusy);

			source.CancelAll();

			Assert.IsFalse(source.IsBusy);
		}

		#endregion

		#region Busy overlay

		/// <summary>
		/// Busy is driven by hand here. These assert the <b>table's</b> behaviour, and racing a real
		/// rebuild - which for an unfiltered, unsorted view is just an array copy - would only make them
		/// flaky. The source's own async path is covered above.
		/// </summary>
		private static VirtualTable<Entry> MakeTable(FakeTableSource<Entry> source, out Desktop desktop)
		{
			var table = new VirtualTable<Entry>
			{
				// Chrome has its own fixture; these are about rows.
				ShowHeader = false,
				RowSizing = RowSizing.Pixels(RowHeight),
				BusyDelay = TimeSpan.Zero,
				BusyContent = "working",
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

			return table;
		}

		private static FakeTableSource<Entry> LoadedSource(int rowCount)
		{
			var source = new FakeTableSource<Entry>
			{
				LoadedCount = rowCount,
				TotalCount = rowCount,
				IsExhausted = true
			};

			for (var i = 0; i < rowCount; i++)
			{
				source.SetRow(i, Columns.Row("row " + i, i));
			}

			return source;
		}

		private static bool HasVisibleLabel(Widget parent, string text)
		{
			if (parent is Label label && label.Visible && label.Text == text)
			{
				return true;
			}

			foreach (var child in parent.Children)
			{
				if (child.Visible && HasVisibleLabel(child, text))
				{
					return true;
				}
			}

			return false;
		}

		[Test]
		public void TheTableForwardsBusyFromItsSource()
		{
			var source = LoadedSource(20);
			var table = MakeTable(source, out _);
			Assert.IsFalse(table.IsBusy);

			source.IsBusy = true;

			Assert.IsTrue(table.IsBusy);
		}

		[Test]
		public void TheBusyOverlayAppearsOverTheRows()
		{
			var source = LoadedSource(20);
			var table = MakeTable(source, out var desktop);
			Assert.IsFalse(HasVisibleLabel(table, "working"));

			source.IsBusy = true;
			table.InvalidateArrange();
			desktop.Render();

			Assert.IsTrue(HasVisibleLabel(table, "working"));
			Assert.IsTrue(HasVisibleLabel(table, "row 0"),
				"the stale rows stay up - the overlay sits over them, it does not replace them");
		}

		[Test]
		public void TheBusyOverlayGoesAwayWhenTheWorkLands()
		{
			var source = LoadedSource(20);
			var table = MakeTable(source, out var desktop);

			source.IsBusy = true;
			table.InvalidateArrange();
			desktop.Render();
			Assert.IsTrue(HasVisibleLabel(table, "working"));

			source.IsBusy = false;
			table.InvalidateArrange();
			desktop.Render();

			Assert.IsFalse(HasVisibleLabel(table, "working"));
		}

		[Test]
		public void AShortBusySpellNeverShowsTheOverlay()
		{
			// The grace period is what keeps a two-frame rebuild from flashing an overlay.
			var source = LoadedSource(20);
			var table = MakeTable(source, out var desktop);
			table.BusyDelay = TimeSpan.FromSeconds(30);

			source.IsBusy = true;
			table.InvalidateArrange();
			desktop.Render();

			Assert.IsFalse(HasVisibleLabel(table, "working"));
		}

		[Test]
		public void BusyContentDefaultsToSomethingRatherThanNothing()
		{
			var table = new VirtualTable<Entry>();

			Assert.IsFalse(table.BusyContent.IsEmpty);
		}

		#endregion
	}
}
