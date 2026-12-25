using System;
using System.Collections.Generic;
using System.Threading;
using Myra.Graphics2D.UI.Virtualization;
using NUnit.Framework;

namespace Myra.Tests.Virtualization
{
	[TestFixture]
	public class TableQueryTests
	{
		private static readonly SortSpec<Entry>[] NoSorts = Array.Empty<SortSpec<Entry>>();

		[Test]
		public void RejectsNegativeRanges()
		{
			Assert.Throws<ArgumentOutOfRangeException>(() => new TableQuery<Entry>(-1, 10, null, NoSorts, 1));
			Assert.Throws<ArgumentOutOfRangeException>(() => new TableQuery<Entry>(0, -1, null, NoSorts, 1));
		}

		[Test]
		public void RejectsNullSorts()
		{
			Assert.Throws<ArgumentNullException>(() => new TableQuery<Entry>(0, 10, null, null, 1));
		}

		[Test]
		public void CarriesEveryTerm()
		{
			var filter = Columns.Level().Equal(3);
			var sorts = new[] { Columns.Level().Descending() };

			var query = new TableQuery<Entry>(50, 20, filter, sorts, 7);

			Assert.AreEqual(50, query.Offset);
			Assert.AreEqual(20, query.Limit);
			Assert.AreSame(filter, query.Filter);
			Assert.AreSame(sorts, query.Sorts);
			Assert.AreEqual(7, query.Version);
		}
	}

	[TestFixture]
	public class RowPageTests
	{
		[Test]
		public void CarriesEveryField()
		{
			var rows = new[] { Columns.Row("a"), Columns.Row("b") };

			var page = new RowPage<Entry>(950, rows, 1000, true, 4);

			Assert.AreEqual(950, page.Start);
			Assert.AreSame(rows, page.Rows);
			Assert.AreEqual(1000, page.TotalCount);
			Assert.IsTrue(page.IsExhausted);
			Assert.AreEqual(4, page.Version);
			Assert.IsNull(page.Error);
		}

		[Test]
		public void RejectsImpossibleFields()
		{
			Assert.Throws<ArgumentOutOfRangeException>(() => new RowPage<Entry>(-1, Array.Empty<Entry>(), null, false, 1));
			Assert.Throws<ArgumentOutOfRangeException>(() => new RowPage<Entry>(0, Array.Empty<Entry>(), -1, false, 1));
			Assert.Throws<ArgumentNullException>(() => new RowPage<Entry>(0, null, null, false, 1));
		}

		[Test]
		public void FailureCarriesTheRequestedOffsetSoTheTableKnowsWhichBlockBroke()
		{
			var error = new InvalidOperationException("boom");

			var page = RowPage<Entry>.Failure(500, error, 9);

			Assert.AreEqual(500, page.Start);
			Assert.AreSame(error, page.Error);
			Assert.IsEmpty(page.Rows);
			Assert.IsNull(page.TotalCount);
			Assert.IsFalse(page.IsExhausted);
			Assert.AreEqual(9, page.Version);
		}

		[Test]
		public void FailureRejectsImpossibleArguments()
		{
			Assert.Throws<ArgumentOutOfRangeException>(() => RowPage<Entry>.Failure(-1, new Exception(), 1));
			Assert.Throws<ArgumentNullException>(() => RowPage<Entry>.Failure(0, null, 1));
		}

		[Test]
		public void ADefaultPageHasEmptyRowsRatherThanNull()
		{
			// TryDequeuePage assigns default on an empty mailbox, so reading it must not throw.
			RowPage<Entry> page = default;

			Assert.IsNotNull(page.Rows);
			Assert.IsEmpty(page.Rows);
		}
	}

	[TestFixture]
	public class InMemoryRowSourceTests
	{
		private static List<Entry> Rows(params (string Name, int Level)[] rows)
		{
			var list = new List<Entry>(rows.Length);
			foreach (var row in rows)
			{
				list.Add(Columns.Row(row.Name, row.Level));
			}

			return list;
		}

		private static TableQuery<Entry> Query(long version, FilterClause<Entry> filter = null,
			SortSpec<Entry>[] sorts = null) =>
			new TableQuery<Entry>(0, 100, filter, sorts ?? Array.Empty<SortSpec<Entry>>(), version);

		private static List<string> Names(ITableSource<Entry> source)
		{
			var names = new List<string>(source.LoadedCount);
			for (var i = 0; i < source.LoadedCount; i++)
			{
				Assert.IsTrue(source.TryGetRow(i, out var row), $"row {i} should be resident");
				names.Add(row.Name);
			}

			return names;
		}

		[Test]
		public void RejectsANullList()
		{
			Assert.Throws<ArgumentNullException>(() => new InMemoryRowSource<Entry>(null));
		}

		[Test]
		public void EveryRowIsResidentBeforeAnyQuery()
		{
			var source = new InMemoryRowSource<Entry>(Rows(("a", 1), ("b", 2)));

			Assert.AreEqual(2, source.LoadedCount);
			Assert.AreEqual(2, source.TotalCount);
			Assert.IsTrue(source.IsExhausted);
			CollectionAssert.AreEqual(new[] { "a", "b" }, Names(source));
		}

		[Test]
		public void IndicesOutsideTheViewAreNotResident()
		{
			var source = new InMemoryRowSource<Entry>(Rows(("a", 1)));

			Assert.IsFalse(source.TryGetRow(-1, out _));
			Assert.IsFalse(source.TryGetRow(1, out _));
		}

		[Test]
		public void AnInlineRebuildIsPublishedLikeAnyOther()
		{
			var source = new InMemoryRowSource<Entry>(Rows(("a", 1)));
			source.EnsureRows(Query(1));

			Assert.IsTrue(source.TryDequeuePage(out var page), "the table is told of every rebuild");
			Assert.AreEqual(1, page.Rows.Length);
			Assert.IsTrue(page.IsExhausted);
			Assert.IsFalse(source.TryDequeuePage(out _), "delivery is taken once");
		}

		[Test]
		public void OnlyTheNewestRebuildIsKept()
		{
			var rows = Rows(("a", 1));
			var source = new InMemoryRowSource<Entry>(rows);
			source.EnsureRows(Query(1));

			rows.Add(Columns.Row("b", 2));
			source.Refresh();
			rows.Add(Columns.Row("c", 3));
			source.Refresh();

			Assert.IsTrue(source.TryDequeuePage(out var page));
			Assert.AreEqual(3, page.Rows.Length, "an undelivered view must not hold up the next one");
			Assert.IsFalse(source.TryDequeuePage(out _));
		}

		/// <summary>
		/// A burst of refreshes between two frames must cost one rebuild, not one each - the list is
		/// unbounded, and a filter and sort of all of it is not something to repeat for nobody.
		/// </summary>
		[Test]
		public void RefreshingSeveralTimesOverRebuildsOnce()
		{
			var rows = Rows(("a", 1), ("b", 2));
			var reads = 0;
			var source = new InMemoryRowSource<Entry>(rows)
			{
				Predicate = _ =>
				{
					reads++;

					return true;
				}
			};

			source.EnsureRows(Query(1));
			Assert.IsTrue(source.TryDequeuePage(out _));
			reads = 0;

			source.Refresh();
			source.Refresh();
			source.Refresh();
			Assert.AreEqual(0, reads, "nothing has needed the view yet");

			Assert.IsTrue(source.TryDequeuePage(out _));
			Assert.AreEqual(rows.Count, reads, "one pass over the list, not one per refresh");
		}

		[Test]
		public void EveryRebuildSignalsThatAViewIsWaiting()
		{
			var source = new InMemoryRowSource<Entry>(Rows(("a", 1)));
			var signals = 0;
			EventHandler handler = (_, _) => signals++;

			source.RowsAvailable += handler;
			source.EnsureRows(Query(1));
			source.Refresh();
			source.RowsAvailable -= handler;

			Assert.AreEqual(2, signals);
		}

		[Test]
		public void CancelAllDoesNothing()
		{
			var source = new InMemoryRowSource<Entry>(Rows(("a", 1)));

			source.CancelAll();

			Assert.AreEqual(1, source.LoadedCount);
		}

		#region Filtering

		[Test]
		public void TotalCountReportsMatchingRowsUnderAFilter()
		{
			var source = new InMemoryRowSource<Entry>(Rows(("a", 1), ("b", 5), ("c", 9)));

			source.EnsureRows(Query(1, Columns.Level().GreaterOrEqual(5)));

			Assert.AreEqual(2, source.TotalCount);
			CollectionAssert.AreEqual(new[] { "b", "c" }, Names(source));
		}

		[Test]
		public void AClauseCarriesItsOwnComparison()
		{
			var ordinal = TableColumn.Text<Entry>("Name", e => e.Name, comparison: StringComparison.Ordinal);
			var source = new InMemoryRowSource<Entry>(Rows(("Boat", 1), ("boat", 2)));

			source.EnsureRows(Query(1, ordinal.Contains("BOAT")));
			Assert.AreEqual(0, source.LoadedCount, "an ordinal comparison must not match either row");

			source.EnsureRows(Query(2, ordinal.Contains("BOAT", StringComparison.OrdinalIgnoreCase)));
			Assert.AreEqual(2, source.LoadedCount);
		}

		[Test]
		public void ThePredicateIsConjoinedWithTheQueryFilter()
		{
			var source = new InMemoryRowSource<Entry>(Rows(("alpha", 1), ("beta", 5), ("gamma", 9)))
			{
				Predicate = e => e.Name.StartsWith("b", StringComparison.Ordinal)
			};

			source.EnsureRows(Query(1, Columns.Level().GreaterOrEqual(5)));

			CollectionAssert.AreEqual(new[] { "beta" }, Names(source));
		}

		[Test]
		public void ChangingThePredicateRebuildsWithoutAVersionBump()
		{
			var source = new InMemoryRowSource<Entry>(Rows(("a", 1), ("b", 2)));
			source.EnsureRows(Query(1));
			Assert.AreEqual(2, source.LoadedCount);

			source.Predicate = e => e.Level > 1;

			Assert.AreEqual(1, source.LoadedCount);
		}

		#endregion

		#region Sorting

		[Test]
		public void SortsByOneColumnInEitherDirection()
		{
			var source = new InMemoryRowSource<Entry>(Rows(("a", 2), ("b", 3), ("c", 1)));

			source.EnsureRows(Query(1, sorts: new[] { Columns.Level().Ascending() }));
			CollectionAssert.AreEqual(new[] { "c", "a", "b" }, Names(source));

			source.EnsureRows(Query(2, sorts: new[] { Columns.Level().Descending() }));
			CollectionAssert.AreEqual(new[] { "b", "a", "c" }, Names(source));
		}

		[Test]
		public void SortTermsApplyInPriorityOrder()
		{
			var source = new InMemoryRowSource<Entry>(
				Rows(("bravo", 1), ("alpha", 2), ("delta", 1), ("charlie", 2)));

			source.EnsureRows(Query(1, sorts: new[]
			{
				Columns.Level().Descending(),
				Columns.Name().Ascending()
			}));

			CollectionAssert.AreEqual(new[] { "alpha", "charlie", "bravo", "delta" }, Names(source));
		}

		[Test]
		public void AColumnThatCannotBeOrderedIsSkipped()
		{
			var image = TableColumn.Image<Entry>("Icon", _ => null);
			var source = new InMemoryRowSource<Entry>(Rows(("a", 2), ("b", 1)));

			source.EnsureRows(Query(1, sorts: new[] { new SortSpec<Entry>(image, false), Columns.Level().Ascending() }));

			CollectionAssert.AreEqual(new[] { "b", "a" }, Names(source),
				"the image term contributes nothing and the level term still applies");
		}

		[Test]
		public void SortingByOnlyUnorderableColumnsLeavesTheOrderAlone()
		{
			var image = TableColumn.Image<Entry>("Icon", _ => null);
			var source = new InMemoryRowSource<Entry>(Rows(("a", 2), ("b", 1)));

			source.EnsureRows(Query(1, sorts: new[] { new SortSpec<Entry>(image, false) }));

			CollectionAssert.AreEqual(new[] { "a", "b" }, Names(source));
		}

		[Test]
		public void ADefaultSortSpecIsIgnoredRatherThanThrowing()
		{
			var source = new InMemoryRowSource<Entry>(Rows(("a", 2), ("b", 1)));

			source.EnsureRows(Query(1, sorts: new[] { default(SortSpec<Entry>), Columns.Level().Ascending() }));

			CollectionAssert.AreEqual(new[] { "b", "a" }, Names(source));
		}

		[Test]
		public void TiedRowsKeepTheirOriginalOrderAndDoNotReshuffleOnRebuild()
		{
			var rows = new List<Entry>();
			for (var i = 0; i < 64; i++)
			{
				rows.Add(Columns.Row("row " + i, i % 2));
			}

			var source = new InMemoryRowSource<Entry>(rows);
			var sorts = new[] { Columns.Level().Ascending() };

			source.EnsureRows(Query(1, sorts: sorts));
			var first = Names(source);

			source.Refresh();
			var second = Names(source);

			CollectionAssert.AreEqual(first, second, "an unstable sort would reorder the ties");
			Assert.AreEqual("row 0", first[0]);
			Assert.AreEqual("row 2", first[1], "ties must keep their position in the unsorted view");
		}

		#endregion

		#region Query versions

		[Test]
		public void RepeatingAVersionDoesNotReapplyTheTerms()
		{
			var source = new InMemoryRowSource<Entry>(Rows(("a", 1), ("b", 5)));
			source.EnsureRows(Query(1, Columns.Level().GreaterOrEqual(5)));
			Assert.AreEqual(1, source.LoadedCount);

			source.EnsureRows(Query(1, filter: null));

			Assert.AreEqual(1, source.LoadedCount, "the same version must not pick up different terms");
		}

		[Test]
		public void ANewVersionAppliesTheNewTerms()
		{
			var source = new InMemoryRowSource<Entry>(Rows(("a", 1), ("b", 5)));
			source.EnsureRows(Query(1, Columns.Level().GreaterOrEqual(5)));

			source.EnsureRows(Query(2, filter: null));

			Assert.AreEqual(2, source.LoadedCount);
		}

		[Test]
		public void SortTermsAreSnapshotSoLaterMutationCannotReachThem()
		{
			var source = new InMemoryRowSource<Entry>(Rows(("a", 2), ("b", 1)));
			var sorts = new List<SortSpec<Entry>> { Columns.Level().Ascending() };

			source.EnsureRows(new TableQuery<Entry>(0, 100, null, sorts, 1));
			sorts.Clear();

			CollectionAssert.AreEqual(new[] { "b", "a" }, Names(source),
				"the view must build from the terms as they were when the version changed");
		}

		#endregion

		#region Refresh

		[Test]
		public void RefreshPicksUpListMutations()
		{
			var rows = Rows(("a", 1));
			var source = new InMemoryRowSource<Entry>(rows);
			Assert.AreEqual(1, source.LoadedCount);

			rows.Add(Columns.Row("b", 2));
			Assert.AreEqual(1, source.LoadedCount, "the list is referenced, not observed");

			source.Refresh();

			Assert.AreEqual(2, source.LoadedCount);
		}

		[Test]
		public void RefreshKeepsTheActiveFilterAndSort()
		{
			var rows = Rows(("a", 9), ("b", 1));
			var source = new InMemoryRowSource<Entry>(rows);
			source.EnsureRows(Query(1, Columns.Level().GreaterOrEqual(5), new[] { Columns.Level().Descending() }));

			rows.Add(Columns.Row("c", 7));
			source.Refresh();

			CollectionAssert.AreEqual(new[] { "a", "c" }, Names(source));
		}

		#endregion

		#region Keys

		[Test]
		public void TheDefaultKeyIsTheRowItself()
		{
			var rows = Rows(("a", 1), ("b", 2));
			var source = new InMemoryRowSource<Entry>(rows);

			Assert.AreSame(rows[0], source.GetKey(0));
			Assert.IsTrue(source.TryGetIndexOf(rows[1], out var index));
			Assert.AreEqual(1, index);
		}

		[Test]
		public void KeysFollowTheViewNotTheSourceList()
		{
			var rows = Rows(("a", 2), ("b", 1));
			var source = new InMemoryRowSource<Entry>(rows);

			source.EnsureRows(Query(1, sorts: new[] { Columns.Level().Ascending() }));

			Assert.IsTrue(source.TryGetIndexOf(rows[0], out var index));
			Assert.AreEqual(1, index, "row 'a' sorted to the bottom");
			Assert.AreSame(rows[1], source.GetKey(0));
		}

		[Test]
		public void ACustomKeySelectorIsUsedForBothDirections()
		{
			var source = new InMemoryRowSource<Entry>(Rows(("a", 1), ("b", 2)))
			{
				KeySelector = e => e.Name
			};

			Assert.AreEqual("b", source.GetKey(1));
			Assert.IsTrue(source.TryGetIndexOf("b", out var index));
			Assert.AreEqual(1, index);
		}

		[Test]
		public void ClearingTheKeySelectorRestoresTheRowItself()
		{
			var rows = Rows(("a", 1));
			var source = new InMemoryRowSource<Entry>(rows) { KeySelector = e => e.Name };
			Assert.AreEqual("a", source.GetKey(0));

			source.KeySelector = null;

			Assert.AreSame(rows[0], source.GetKey(0));
		}

		[Test]
		public void AnUnknownOrNullKeyIsNotFound()
		{
			var source = new InMemoryRowSource<Entry>(Rows(("a", 1)));

			Assert.IsFalse(source.TryGetIndexOf(null, out _));
			Assert.IsFalse(source.TryGetIndexOf(Columns.Row("ghost"), out _));
		}

		[Test]
		public void KeysOutsideTheViewHaveNoKey()
		{
			var source = new InMemoryRowSource<Entry>(Rows(("a", 1)));

			Assert.IsNull(source.GetKey(-1));
			Assert.IsNull(source.GetKey(1));
		}

		[Test]
		public void DuplicateKeysResolveToTheFirstRow()
		{
			var source = new InMemoryRowSource<Entry>(Rows(("same", 1), ("same", 2)))
			{
				KeySelector = e => e.Name
			};

			Assert.IsTrue(source.TryGetIndexOf("same", out var index));
			Assert.AreEqual(0, index);
		}

		[Test]
		public void ANullRowHasNoKey()
		{
			var source = new InMemoryRowSource<Entry>(new List<Entry> { null, Columns.Row("a") });

			Assert.IsNull(source.GetKey(0));
			Assert.IsTrue(source.TryGetIndexOf(source.GetKey(1), out var index));
			Assert.AreEqual(1, index);
		}

		[Test]
		public void BoxedValueKeysCompareByValue()
		{
			var source = new InMemoryRowSource<int>(new List<int> { 10, 20, 30 });

			Assert.IsTrue(source.TryGetIndexOf(20, out var index));
			Assert.AreEqual(1, index);
		}

		[Test]
		public void TheKeyIndexFollowsAReSort()
		{
			var source = new InMemoryRowSource<Entry>(Rows(("a", 2), ("b", 1)))
			{
				KeySelector = e => e.Name
			};

			source.EnsureRows(Query(1, sorts: new[] { Columns.Level().Ascending() }));
			Assert.IsTrue(source.TryGetIndexOf("a", out var ascending));
			Assert.AreEqual(1, ascending);

			source.EnsureRows(Query(2, sorts: new[] { Columns.Level().Descending() }));
			Assert.IsTrue(source.TryGetIndexOf("a", out var descending));
			Assert.AreEqual(0, descending);
		}

		#endregion

		[Test]
		public void AThrowingAccessorKeepsSurfacingRatherThanServingStaleRows()
		{
			var source = new InMemoryRowSource<Entry>(Rows(("a", 1), ("b", 2)));
			source.EnsureRows(Query(1));
			Assert.AreEqual(2, source.LoadedCount);

			source.Predicate = _ => throw new InvalidOperationException("broken");

			Assert.Throws<InvalidOperationException>(() => _ = source.LoadedCount);
			Assert.Throws<InvalidOperationException>(() => _ = source.LoadedCount,
				"a second read must not quietly fall back to the previous view");
		}

		[Test]
		public void AThrowingAccessorOnThePoolSurfacesAsAFailedPage()
		{
			var rows = new List<Entry>();
			for (var i = 0; i < 16; i++)
			{
				rows.Add(Columns.Row("row " + i, i));
			}

			var source = new InMemoryRowSource<Entry>(rows) { AsyncRebuildThreshold = 8 };
			var waiting = new ManualResetEventSlim();
			source.RowsAvailable += (_, _) => waiting.Set();

			source.Predicate = _ => throw new InvalidOperationException("broken");

			Assert.IsTrue(waiting.Wait(TimeSpan.FromSeconds(5)), "the rebuild should have reported in");
			Assert.IsTrue(source.TryDequeuePage(out var page));
			Assert.IsInstanceOf<InvalidOperationException>(page.Error);
			Assert.IsFalse(source.IsBusy, "a failed rebuild is still a finished one");
		}
	}
}
