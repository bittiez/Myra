using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using Myra.Graphics2D.UI.Virtualization;
using NUnit.Framework;

namespace Myra.Tests.Virtualization
{
	/// <summary>
	/// Block fetching, dedup, prefetch, cancellation, caching, eviction and page relocation. No widgets -
	/// the source is driven directly and drained by hand.
	/// </summary>
	[TestFixture]
	public class AsyncRowSourceTests
	{
		private const int PageSize = 10;

		private static TestAsyncSource MakeSource(int serverRows = 1000, int prefetchBlocks = 0)
		{
			return new TestAsyncSource
			{
				PageSize = PageSize,
				PrefetchBlocks = prefetchBlocks,
				ServerRowCount = serverRows
			};
		}

		private static TableQuery<Entry> Query(int offset, int limit, long version = 1) =>
			new TableQuery<Entry>(offset, limit, null, Array.Empty<SortSpec<Entry>>(), version);

		/// <summary>Drains everything the source has queued, as the table's render hook would.</summary>
		private static List<RowPage<Entry>> Drain(TestAsyncSource source)
		{
			var pages = new List<RowPage<Entry>>();
			while (source.TryDequeuePage(out var page))
			{
				pages.Add(page);
			}

			return pages;
		}

		#region Dispatch

		[Test]
		public void TheBlocksCoveringTheRangeAreFetched()
		{
			var source = MakeSource();

			source.EnsureRows(Query(0, 25));

			CollectionAssert.AreEqual(new[] { 0, 10, 20 }, source.Fetched);
		}

		[Test]
		public void PrefetchWidensTheRangeBothWays()
		{
			var source = MakeSource(prefetchBlocks: 1);

			source.EnsureRows(Query(50, 10));

			CollectionAssert.AreEqual(new[] { 40, 50, 60 }, source.Fetched);
		}

		[Test]
		public void PrefetchDoesNotRunPastTheStart()
		{
			var source = MakeSource(prefetchBlocks: 2);

			source.EnsureRows(Query(0, 5));

			CollectionAssert.AreEqual(new[] { 0, 10, 20 }, source.Fetched);
		}

		[Test]
		public void AnEmptyRangeFetchesNothing()
		{
			var source = MakeSource();

			source.EnsureRows(Query(0, 0));

			CollectionAssert.IsEmpty(source.Fetched);
		}

		[Test]
		public void RepeatingARangeDoesNotRefetch()
		{
			var source = MakeSource();
			source.EnsureRows(Query(0, 25));
			Drain(source);
			source.Fetched.Clear();

			source.EnsureRows(Query(0, 25));

			CollectionAssert.IsEmpty(source.Fetched, "cached blocks must not be asked for again");
		}

		[Test]
		public void AnOpenFetchIsNotIssuedTwice()
		{
			var source = MakeSource();
			source.Manual = true;
			source.EnsureRows(Query(0, 25));
			source.Fetched.Clear();

			source.EnsureRows(Query(0, 25));

			CollectionAssert.IsEmpty(source.Fetched, "in-flight dedup is what keeps a block from arriving twice");
		}

		[Test]
		public void BlocksLeavingTheWindowAreCancelled()
		{
			var source = MakeSource();
			source.Manual = true;
			source.EnsureRows(Query(0, 10));
			CollectionAssert.AreEqual(new[] { 0 }, source.Held);

			source.EnsureRows(Query(500, 10));

			CollectionAssert.AreEqual(new[] { 500 }, source.Held, "the abandoned block must not stay open");
		}

		[Test]
		public void FetchingStopsWhileTheMailboxIsFull()
		{
			// A table in a collapsed panel never drains; without this the prefetch grows without bound.
			var source = MakeSource();
			source.MaxPendingPages = 3;

			source.EnsureRows(Query(0, 200));

			Assert.AreEqual(3, source.Fetched.Count);
		}

		#endregion

		#region Caching

		[Test]
		public void RowsAreNotReadableUntilTheyAreDrained()
		{
			var source = MakeSource();

			source.EnsureRows(Query(0, 10));

			Assert.IsFalse(source.TryGetRow(0, out _), "a page is filed on the UI thread, inside the drain");

			Drain(source);

			Assert.IsTrue(source.TryGetRow(0, out var row));
			Assert.AreEqual("row 0", row.Name);
		}

		[Test]
		public void CountsComeFromThePages()
		{
			var source = MakeSource(serverRows: 1000);

			source.EnsureRows(Query(0, 10));
			Drain(source);

			Assert.AreEqual(1000, source.TotalCount);
			Assert.AreEqual(10, source.LoadedCount);
			Assert.IsFalse(source.IsExhausted);
		}

		[Test]
		public void ExhaustionSettlesTheTotalWhenTheServerNeverReportedOne()
		{
			var source = MakeSource(serverRows: 25);
			source.ReportsTotal = false;

			source.EnsureRows(Query(20, 10));
			Drain(source);

			Assert.IsTrue(source.IsExhausted);
			Assert.AreEqual(25, source.TotalCount, "the last row of an exhausted page is the total");
		}

		[Test]
		public void AShortPageIsFiledAtItsOwnLength()
		{
			var source = MakeSource(serverRows: 25);

			source.EnsureRows(Query(20, 10));
			Drain(source);

			Assert.IsTrue(source.TryGetRow(24, out _));
			Assert.IsFalse(source.TryGetRow(25, out _));
		}

		[Test]
		public void ARelocatedPageIsFiledWhereItSaysItStarts()
		{
			// Asking for row 500,000 of a thousand-row source correctly comes back as row 950 onwards.
			var source = MakeSource();
			source.Manual = true;
			source.EnsureRows(Query(500, 10));

			var relocated = new RowPage<Entry>(950, new[] { Columns.Row("relocated", 950) }, 1000, true, 1);
			source.Complete(500, relocated);
			Drain(source);

			Assert.IsFalse(source.TryGetRow(500, out _), "nothing was filed at the offset that was asked for");
			Assert.IsTrue(source.TryGetRow(950, out var row));
			Assert.AreEqual("relocated", row.Name);
		}

		[Test]
		public void APageSpanningTwoBlocksLandsInBoth()
		{
			var source = MakeSource();
			source.Manual = true;
			source.EnsureRows(Query(0, 10));

			var rows = new[] { Columns.Row("a", 8), Columns.Row("b", 9), Columns.Row("c", 10) };
			source.Complete(0, new RowPage<Entry>(8, rows, 1000, false, 1));
			Drain(source);

			Assert.IsTrue(source.TryGetRow(9, out _));
			Assert.IsTrue(source.TryGetRow(10, out _), "the overspill must land in the next block");
		}

		#endregion

		#region Eviction

		[Test]
		public void PayloadsAreEvictedDownToTheCap()
		{
			var source = MakeSource();
			source.MaxCachedPages = 2;

			for (var offset = 0; offset < 50; offset += PageSize)
			{
				source.EnsureRows(Query(offset, PageSize));
				Drain(source);
			}

			Assert.IsFalse(source.TryGetRow(0, out _), "the oldest block should be gone");
			Assert.IsTrue(source.TryGetRow(40, out _), "the newest block should be held");
		}

		[Test]
		public void EvictionDoesNotShrinkTheKnownRowCount()
		{
			// The table derives its extent from this; a figure that shrank on eviction would make the
			// scrollbar jump while the user scrolls.
			var source = MakeSource();
			source.MaxCachedPages = 1;
			source.ReportsTotal = false;

			for (var offset = 0; offset < 50; offset += PageSize)
			{
				source.EnsureRows(Query(offset, PageSize));
				Drain(source);
			}

			Assert.AreEqual(50, source.LoadedCount);
		}

		[Test]
		public void KeysSurvivePayloadEviction()
		{
			// Evicting a key would silently drop a member of a selection made thousands of rows ago.
			var source = MakeSource();
			source.MaxCachedPages = 1;

			source.EnsureRows(Query(0, PageSize));
			Drain(source);
			var key = source.GetKey(0);
			Assert.IsNotNull(key);

			source.EnsureRows(Query(100, PageSize));
			Drain(source);

			Assert.IsFalse(source.TryGetRow(0, out _), "the payload should be gone");
			Assert.AreEqual(key, source.GetKey(0), "but its key must not be");
			Assert.IsTrue(source.TryGetIndexOf(key, out var index));
			Assert.AreEqual(0, index);
		}

		[Test]
		public void ReadingABlockKeepsItFromBeingEvictedFirst()
		{
			var source = MakeSource();
			source.MaxCachedPages = 2;

			source.EnsureRows(Query(0, PageSize));
			Drain(source);
			source.EnsureRows(Query(10, PageSize));
			Drain(source);

			source.TryGetRow(0, out _);

			source.EnsureRows(Query(20, PageSize));
			Drain(source);

			Assert.IsTrue(source.TryGetRow(0, out _), "the block just read must outlive the untouched one");
			Assert.IsFalse(source.TryGetRow(10, out _));
		}

		#endregion

		#region Query versions

		[Test]
		public void ANewVersionFlushesEverythingAndRefetches()
		{
			var source = MakeSource();
			source.EnsureRows(Query(0, PageSize, 1));
			Drain(source);
			Assert.IsTrue(source.TryGetRow(0, out _));
			source.Fetched.Clear();

			source.EnsureRows(Query(0, PageSize, 2));

			Assert.IsFalse(source.TryGetRow(0, out _), "the cache belongs to the old query");
			Assert.IsNull(source.GetKey(0), "and so do its keys");
			Assert.AreEqual(0, source.LoadedCount);
			CollectionAssert.AreEqual(new[] { 0 }, source.Fetched);
		}

		[Test]
		public void APageFromASupersededQueryIsDropped()
		{
			var source = MakeSource();
			source.Manual = true;
			source.EnsureRows(Query(0, PageSize, 1));

			source.EnsureRows(Query(0, PageSize, 2));
			source.Complete(0, source.BuildPage(0, PageSize, 1));

			var pages = Drain(source);

			CollectionAssert.IsEmpty(pages, "a late page from the previous filter must not be handed on");
			Assert.IsFalse(source.TryGetRow(0, out _));
		}

		[Test]
		public void AVersionChangeCancelsWhatIsOpen()
		{
			var source = MakeSource();
			source.Manual = true;
			source.EnsureRows(Query(0, PageSize, 1));
			CollectionAssert.AreEqual(new[] { 0 }, source.Held);

			source.EnsureRows(Query(0, PageSize, 2));

			CollectionAssert.AreEqual(new[] { 0 }, source.Held, "the refetch opened a new one");
			Assert.AreEqual(2, source.Fetched.Count);
		}

		#endregion

		#region Failures

		[Test]
		public void AFailedFetchIsHandedOnAndCachesNothing()
		{
			var source = MakeSource();
			source.Manual = true;
			source.EnsureRows(Query(0, PageSize));

			var error = new InvalidOperationException("boom");
			source.Fail(0, error);
			var pages = Drain(source);

			Assert.AreEqual(1, pages.Count);
			Assert.AreSame(error, pages[0].Error);
			Assert.AreEqual(0, pages[0].Start, "the failure carries the offset that was asked for");
			Assert.IsFalse(source.TryGetRow(0, out _));
		}

		[Test]
		public void AFailedBlockCanBeRetried()
		{
			var source = MakeSource();
			source.Manual = true;
			source.EnsureRows(Query(0, PageSize));
			source.Fail(0, new Exception("boom"));
			Drain(source);
			source.Fetched.Clear();

			source.EnsureRows(Query(0, PageSize));

			CollectionAssert.AreEqual(new[] { 0 }, source.Fetched, "the block must not stay marked in flight");
		}

		#endregion

		#region Refresh and teardown

		[Test]
		public void RefreshFlushesButKeepsTheQuery()
		{
			var source = MakeSource();
			source.EnsureRows(Query(0, PageSize, 7));
			Drain(source);
			source.Fetched.Clear();

			source.Refresh();
			Assert.IsFalse(source.TryGetRow(0, out _));

			source.EnsureRows(Query(0, PageSize, 7));

			CollectionAssert.AreEqual(new[] { 0 }, source.Fetched,
				"the same version must still refetch once the cache is gone");
		}

		[Test]
		public void CancelAllStopsOpenFetchesWithoutFlushing()
		{
			var source = MakeSource();
			source.EnsureRows(Query(0, PageSize));
			Drain(source);

			source.Manual = true;
			source.EnsureRows(Query(100, PageSize));
			CollectionAssert.AreEqual(new[] { 100 }, source.Held);

			source.CancelAll();

			CollectionAssert.IsEmpty(source.Held);
			Assert.IsTrue(source.TryGetRow(0, out _), "already-cached rows are untouched");
		}

		[Test]
		public void ChangingThePageSizeDropsTheCache()
		{
			// Block keys are derived from the page size, so every cached block is mis-keyed afterwards.
			var source = MakeSource();
			source.EnsureRows(Query(0, PageSize));
			Drain(source);
			Assert.IsTrue(source.TryGetRow(0, out _));

			source.PageSize = 20;

			Assert.IsFalse(source.TryGetRow(0, out _));
			Assert.AreEqual(0, source.LoadedCount);
		}

		[Test]
		public void ADeliveredFetchIsRetiredWithoutBeingCancelled()
		{
			// Signalling the token after a success would fire the consumer's cancellation callbacks for a
			// fetch that actually completed.
			var source = MakeSource();
			var cancelledAfterDelivery = false;

			source.Manual = true;
			source.EnsureRows(Query(0, PageSize));
			source.OnCancelled = _ => cancelledAfterDelivery = true;
			source.Complete(0, source.BuildPage(0, PageSize, 1));
			Drain(source);

			Assert.IsTrue(source.TryGetRow(0, out _), "the page was delivered");
			Assert.IsFalse(cancelledAfterDelivery);
		}

		#endregion

		#region Debounce

		[Test]
		public void DebouncingHoldsTheFetchUntilTheRangeSettles()
		{
			var source = MakeSource();
			source.FetchDebounce = TimeSpan.FromMilliseconds(60);

			source.EnsureRows(Query(0, PageSize));
			source.EnsureRows(Query(50, PageSize));
			source.EnsureRows(Query(100, PageSize));

			CollectionAssert.IsEmpty(source.Fetched, "nothing should go out while the range is still moving");

			var watch = Stopwatch.StartNew();
			while (source.Fetched.Count == 0 && watch.ElapsedMilliseconds < 2000)
			{
				Thread.Sleep(10);
				Drain(source);
			}

			CollectionAssert.AreEqual(new[] { 100 }, source.Fetched, "only the range it settled on is fetched");
		}

		#endregion
	}
}
