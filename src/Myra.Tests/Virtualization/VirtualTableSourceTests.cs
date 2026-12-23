using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Myra.Graphics2D.UI;
using Myra.Graphics2D.UI.Virtualization;
using NUnit.Framework;

namespace Myra.Tests.Virtualization
{
	/// <summary>
	/// The table's side of the source contract: lifetime, the mailbox drain, placeholders and the
	/// unknown-count pad. Driven by <see cref="FakeTableSource{T}"/> rather than real data.
	/// </summary>
	[TestFixture]
	public class VirtualTableSourceTests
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

		private static VirtualTable<Entry> MakeTable(FakeTableSource<Entry> source, out Desktop desktop,
			out Panel root)
		{
			var table = new VirtualTable<Entry>
			{
				// Chrome has its own fixture; these are about rows.
				ShowHeader = false,
				RowSizing = RowSizing.Pixels(RowHeight),
				Source = source
			};
			table.Columns.Add(TableColumn.Text<Entry>("Name", e => e.Name, ColumnSizing.Fill()));

			root = new Panel { Width = 300, Height = ViewportHeight };
			root.Widgets.Add(table);

			desktop = new Desktop
			{
				BoundsFetcher = () => new Rectangle(0, 0, 300, ViewportHeight),
				Root = root
			};
			desktop.Render();

			return table;
		}

		private static List<string> BoundTexts(Widget parent)
		{
			var texts = new List<string>();
			Gather(parent, texts);

			return texts;
		}

		private static void Gather(Widget parent, List<string> texts)
		{
			if (parent is VirtualTableRow row && !(parent is VirtualTableHeaderRow) && row.Visible)
			{
				foreach (var cell in row.Children)
				{
					texts.Add(((Label)cell).Text);

					break;
				}
			}

			foreach (var child in parent.Children)
			{
				Gather(child, texts);
			}
		}

		#region Lifetime

		[Test]
		public void AssigningASourceSubscribesOnlyOnceTheTableIsAttached()
		{
			var source = new FakeTableSource<Entry> { LoadedCount = 0, IsExhausted = true };
			var table = new VirtualTable<Entry> { Source = source };

			Assert.AreEqual(0, source.SubscriberCount, "a detached table has nothing to drain into");

			var root = new Panel { Width = 300, Height = ViewportHeight };
			root.Widgets.Add(table);
			_ = new Desktop
			{
				BoundsFetcher = () => new Rectangle(0, 0, 300, ViewportHeight),
				Root = root
			};

			Assert.AreEqual(1, source.SubscriberCount);
		}

		[Test]
		public void DetachingUnsubscribesAndCancels()
		{
			var source = new FakeTableSource<Entry> { LoadedCount = 0, IsExhausted = true };
			var table = MakeTable(source, out _, out var root);
			Assert.AreEqual(1, source.SubscriberCount);

			root.Widgets.Remove(table);

			Assert.AreEqual(0, source.SubscriberCount,
				"a source outlives the table, so its event would keep the removed table reachable");
			Assert.GreaterOrEqual(source.CancelCount, 1);
		}

		[Test]
		public void ReattachingSubscribesAgainWithoutDoubling()
		{
			var source = new FakeTableSource<Entry> { LoadedCount = 0, IsExhausted = true };
			var table = MakeTable(source, out _, out var root);

			root.Widgets.Remove(table);
			root.Widgets.Add(table);

			Assert.AreEqual(1, source.SubscriberCount);
		}

		[Test]
		public void ReplacingTheSourceDetachesTheOldOne()
		{
			var first = new FakeTableSource<Entry> { LoadedCount = 0, IsExhausted = true };
			var table = MakeTable(first, out _, out _);

			var second = new FakeTableSource<Entry> { LoadedCount = 0, IsExhausted = true };
			table.Source = second;

			Assert.AreEqual(0, first.SubscriberCount);
			Assert.AreEqual(1, second.SubscriberCount);
			Assert.GreaterOrEqual(first.CancelCount, 1);
		}

		#endregion

		#region Query delivery

		[Test]
		public void TheFirstPassAsksForAScreenfulRatherThanNothing()
		{
			var source = new FakeTableSource<Entry> { LoadedCount = 0, IsExhausted = false };
			MakeTable(source, out _, out _);

			Assert.IsNotEmpty(source.Queries);
			Assert.Greater(source.Queries[0].Limit, 0,
				"with no previous window the table must still ask for a first screenful");
		}

		[Test]
		public void TheQueryCarriesTheVersionAndTerms()
		{
			var source = new FakeTableSource<Entry> { LoadedCount = 10, TotalCount = 10, IsExhausted = true };
			var table = MakeTable(source, out var desktop, out _);

			source.Queries.Clear();
			table.Filter = Columns.Level().GreaterOrEqual(1);
			desktop.Render();

			Assert.IsNotEmpty(source.Queries);
			var query = source.Queries[source.Queries.Count - 1];
			Assert.AreEqual(table.QueryVersion, query.Version);
			Assert.AreSame(table.Filter, query.Filter);
		}

		[Test]
		public void RefreshReachesTheSource()
		{
			var source = new FakeTableSource<Entry> { LoadedCount = 0, IsExhausted = true };
			var table = MakeTable(source, out _, out _);

			table.Refresh();

			Assert.AreEqual(1, source.RefreshCount);
		}

		#endregion

		#region Placeholders and the pad

		[Test]
		public void RowsWithNoDataYetRenderAsPlaceholders()
		{
			var source = new FakeTableSource<Entry> { LoadedCount = 0, TotalCount = 100, IsExhausted = false };
			source.SetRow(0, Columns.Row("first"));
			source.SetRow(1, Columns.Row("second"));

			var table = MakeTable(source, out _, out _);
			var texts = BoundTexts(table);

			Assert.AreEqual("first", texts[0]);
			Assert.AreEqual("second", texts[1]);
			Assert.AreEqual(TableColumn<Entry>.PlaceholderText, texts[2],
				"a row whose page has not landed reads as provisional, not as empty and not as stale");
		}

		[Test]
		public void AnUnknownCountLeavesHeadroomPastTheLoadedEdge()
		{
			// Without the pad the extent stops at the last loaded row and nothing ever triggers the next
			// fetch - the scrollbar simply bottoms out.
			var source = new FakeTableSource<Entry> { LoadedCount = 3, TotalCount = null, IsExhausted = false };
			for (var i = 0; i < 3; i++)
			{
				source.SetRow(i, Columns.Row("row " + i));
			}

			var table = MakeTable(source, out var desktop, out _);

			table.SetScrollOffset(1000);
			desktop.Render();

			Assert.Greater(table.ScrollOffset, 0, "the pad must make the loaded edge scrollable past");
		}

		[Test]
		public void AnExhaustedSourceHasNoHeadroom()
		{
			var source = new FakeTableSource<Entry> { LoadedCount = 3, TotalCount = null, IsExhausted = true };
			for (var i = 0; i < 3; i++)
			{
				source.SetRow(i, Columns.Row("row " + i));
			}

			var table = MakeTable(source, out var desktop, out _);

			table.SetScrollOffset(1000);
			desktop.Render();

			Assert.AreEqual(0, table.ScrollOffset, "three rows in a 200px viewport cannot scroll at all");
		}

		#endregion

		#region State overlays

		[Test]
		public void NoRowsAndNotExhaustedIsLoadingNotEmpty()
		{
			var source = new FakeTableSource<Entry> { LoadedCount = 0, TotalCount = null, IsExhausted = false };

			var table = new VirtualTable<Entry>
			{
				// Chrome has its own fixture; these are about rows.
				ShowHeader = false,
				RowSizing = RowSizing.Pixels(RowHeight),
				LoadingContent = new TableContent(() => new Label { Text = "loading" }),
				EmptyContent = new TableContent(() => new Label { Text = "empty" }),
				Source = source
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

			Assert.IsTrue(HasVisibleLabel(table, "loading"),
				"the pad inflates the bindable maximum here, so gating on it would hide Loading");
			Assert.IsFalse(HasVisibleLabel(table, "empty"));
		}

		[Test]
		public void NoRowsAndExhaustedIsEmpty()
		{
			var source = new FakeTableSource<Entry> { LoadedCount = 0, TotalCount = 0, IsExhausted = true };

			var table = new VirtualTable<Entry>
			{
				// Chrome has its own fixture; these are about rows.
				ShowHeader = false,
				RowSizing = RowSizing.Pixels(RowHeight),
				LoadingContent = new TableContent(() => new Label { Text = "loading" }),
				EmptyContent = new TableContent(() => new Label { Text = "empty" }),
				Source = source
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

			Assert.IsTrue(HasVisibleLabel(table, "empty"));
			Assert.IsFalse(HasVisibleLabel(table, "loading"));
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

		#endregion

		#region Mailbox

		[Test]
		public void APageLandingRebindsOnTheNextFrame()
		{
			var source = new FakeTableSource<Entry> { LoadedCount = 0, TotalCount = 100, IsExhausted = false };
			var table = MakeTable(source, out var desktop, out _);
			Assert.AreEqual(TableColumn<Entry>.PlaceholderText, BoundTexts(table)[0]);

			source.SetRow(0, Columns.Row("arrived"));
			source.Enqueue(new RowPage<Entry>(0, new[] { Columns.Row("arrived") }, 100, false, table.QueryVersion));
			desktop.Render();
			desktop.Render();

			Assert.AreEqual("arrived", BoundTexts(table)[0]);
		}

		[Test]
		public void APageFromASupersededQueryIsDropped()
		{
			var source = new FakeTableSource<Entry> { LoadedCount = 0, TotalCount = 100, IsExhausted = false };
			var table = MakeTable(source, out var desktop, out _);

			var loaded = 0;
			table.RowsLoaded += (_, _) => loaded++;

			source.Enqueue(new RowPage<Entry>(0, Array.Empty<Entry>(), 100, false, table.QueryVersion - 1));
			desktop.Render();
			desktop.Render();

			Assert.AreEqual(0, loaded, "a late page from the previous filter must not bind under the new one");
		}

		[Test]
		public void AVisibleFailureBlanksTheTable()
		{
			var source = new FakeTableSource<Entry> { LoadedCount = 10, TotalCount = 10, IsExhausted = true };
			for (var i = 0; i < 10; i++)
			{
				source.SetRow(i, Columns.Row("row " + i));
			}

			var table = MakeTable(source, out var desktop, out _);
			table.ErrorContent = new TableContent(() => new Label { Text = "broken" });

			TableErrorEventArgs reported = null;
			table.FetchFailed += (_, args) => reported = args;

			var error = new InvalidOperationException("boom");
			source.Enqueue(RowPage<Entry>.Failure(0, error, table.QueryVersion));
			desktop.Render();
			desktop.Render();

			Assert.AreSame(error, reported?.Error);
			Assert.AreSame(error, table.LastError);
			Assert.IsTrue(HasVisibleLabel(table, "broken"));
		}

		[Test]
		public void APrefetchFailureIsReportedButKeepsTheTableRendering()
		{
			var source = new FakeTableSource<Entry> { LoadedCount = 10, TotalCount = 10, IsExhausted = true };
			for (var i = 0; i < 10; i++)
			{
				source.SetRow(i, Columns.Row("row " + i));
			}

			var table = MakeTable(source, out var desktop, out _);
			table.ErrorContent = new TableContent(() => new Label { Text = "broken" });

			TableErrorEventArgs reported = null;
			table.FetchFailed += (_, args) => reported = args;

			source.Enqueue(RowPage<Entry>.Failure(5000, new Exception("prefetch"), table.QueryVersion));
			desktop.Render();
			desktop.Render();

			Assert.IsNotNull(reported, "every failure is reported");
			Assert.IsNull(table.LastError, "a block the user cannot see must not blank a healthy table");
			Assert.IsFalse(HasVisibleLabel(table, "broken"));
			CollectionAssert.Contains(BoundTexts(table), "row 0");
		}

		[Test]
		public void RefreshClearsTheErrorState()
		{
			var source = new FakeTableSource<Entry> { LoadedCount = 10, TotalCount = 10, IsExhausted = true };
			for (var i = 0; i < 10; i++)
			{
				source.SetRow(i, Columns.Row("row " + i));
			}

			var table = MakeTable(source, out var desktop, out _);
			source.Enqueue(RowPage<Entry>.Failure(0, new Exception("boom"), table.QueryVersion));
			desktop.Render();
			desktop.Render();
			Assert.IsNotNull(table.LastError);

			table.Refresh();
			desktop.Render();

			Assert.IsNull(table.LastError);
			CollectionAssert.Contains(BoundTexts(table), "row 0");
		}

		#endregion
	}
}
