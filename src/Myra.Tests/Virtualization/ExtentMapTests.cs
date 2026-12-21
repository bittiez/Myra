using System;
using System.Collections.Generic;
using Myra.Graphics2D.UI.Virtualization;
using NUnit.Framework;

namespace Myra.Tests.Virtualization
{
	[TestFixture]
	public class UniformExtentMapTests
	{
		[TestCase(0)]
		[TestCase(-1)]
		public void ConstructorRejectsNonPositiveRowHeight(int rowHeight)
		{
			Assert.Throws<ArgumentOutOfRangeException>(() => new UniformExtentMap(rowHeight));
		}

		[Test]
		public void RowHeightSetterRejectsNonPositive()
		{
			var map = new UniformExtentMap(20);

			Assert.Throws<ArgumentOutOfRangeException>(() => map.RowHeight = 0);
			Assert.AreEqual(20, map.RowHeight, "a rejected assignment must not take effect");
		}

		[Test]
		public void StartsEmpty()
		{
			var map = new UniformExtentMap(20);

			Assert.AreEqual(0, map.Count);
			Assert.AreEqual(0, map.Extent);
			Assert.AreEqual(20, map.MinRowHeight);
		}

		[Test]
		public void ExtentFollowsRowCountAndRowHeight()
		{
			var map = new UniformExtentMap(20);

			map.SetRowCount(10);
			Assert.AreEqual(200, map.Extent);

			map.RowHeight = 25;
			Assert.AreEqual(250, map.Extent, "extent must re-derive from the new row height");

			map.SetRowCount(4);
			Assert.AreEqual(100, map.Extent);
		}

		[Test]
		public void NegativeRowCountIsTreatedAsEmpty()
		{
			var map = new UniformExtentMap(20);
			map.SetRowCount(-5);

			Assert.AreEqual(0, map.Count);
			Assert.AreEqual(0, map.Extent);
		}

		[Test]
		public void OffsetOfCoversTheClosedRangeUpToCount()
		{
			var map = new UniformExtentMap(20);
			map.SetRowCount(3);

			Assert.AreEqual(0, map.OffsetOf(0));
			Assert.AreEqual(40, map.OffsetOf(2));
			Assert.AreEqual(60, map.OffsetOf(3), "OffsetOf(Count) is the extent");
			Assert.AreEqual(map.Extent, map.OffsetOf(map.Count));
		}

		[TestCase(-1)]
		[TestCase(4)]
		public void OffsetOfRejectsIndicesOutsideTheMappedRows(int index)
		{
			var map = new UniformExtentMap(20);
			map.SetRowCount(3);

			Assert.Throws<ArgumentOutOfRangeException>(() => map.OffsetOf(index));
		}

		[TestCase(0, 0)]
		[TestCase(19, 0)]
		[TestCase(20, 1)]
		[TestCase(39, 1)]
		[TestCase(40, 2)]
		[TestCase(59, 2)]
		public void IndexAtResolvesOffsetsInsideTheExtent(int offset, int expected)
		{
			var map = new UniformExtentMap(20);
			map.SetRowCount(3);

			Assert.AreEqual(expected, map.IndexAt(offset));
		}

		[Test]
		public void IndexAtClampsOutsideTheExtent()
		{
			var map = new UniformExtentMap(20);
			map.SetRowCount(3);

			Assert.AreEqual(0, map.IndexAt(-100));
			Assert.AreEqual(2, map.IndexAt(60), "the extent itself is past the last row's top");
			Assert.AreEqual(2, map.IndexAt(10000));
		}

		[Test]
		public void IndexAtOnAnEmptyMapIsZero()
		{
			var map = new UniformExtentMap(20);

			Assert.AreEqual(0, map.IndexAt(0));
			Assert.AreEqual(0, map.IndexAt(500));
		}
	}

	[TestFixture]
	public class PrefixSumExtentMapTests
	{
		private static PrefixSumExtentMap Map(IReadOnlyList<int> heights, int minRowHeight = 1,
			List<int> queried = null)
		{
			return new PrefixSumExtentMap(index =>
			{
				queried?.Add(index);
				return heights[index];
			}, minRowHeight);
		}

		[Test]
		public void ConstructorRejectsANullHeightProvider()
		{
			Assert.Throws<ArgumentNullException>(() => new PrefixSumExtentMap(null, 1));
		}

		[TestCase(0)]
		[TestCase(-1)]
		public void ConstructorRejectsNonPositiveMinRowHeight(int minRowHeight)
		{
			Assert.Throws<ArgumentOutOfRangeException>(() => new PrefixSumExtentMap(_ => 10, minRowHeight));
		}

		[Test]
		public void StartsEmpty()
		{
			var map = Map(new[] { 10, 20 });

			Assert.AreEqual(0, map.Count);
			Assert.AreEqual(0, map.Extent);
		}

		[Test]
		public void OffsetsAreTheRunningSumOfHeights()
		{
			var map = Map(new[] { 10, 20, 30, 40 });
			map.SetRowCount(4);

			Assert.AreEqual(0, map.OffsetOf(0));
			Assert.AreEqual(10, map.OffsetOf(1));
			Assert.AreEqual(30, map.OffsetOf(2));
			Assert.AreEqual(60, map.OffsetOf(3));
			Assert.AreEqual(100, map.OffsetOf(4));
			Assert.AreEqual(100, map.Extent);
		}

		[TestCase(-1)]
		[TestCase(5)]
		public void OffsetOfRejectsIndicesOutsideTheMappedRows(int index)
		{
			var map = Map(new[] { 10, 20, 30, 40 });
			map.SetRowCount(4);

			Assert.Throws<ArgumentOutOfRangeException>(() => map.OffsetOf(index));
		}

		[TestCase(0, 0)]
		[TestCase(9, 0)]
		[TestCase(10, 1)]
		[TestCase(29, 1)]
		[TestCase(30, 2)]
		[TestCase(59, 2)]
		[TestCase(60, 3)]
		[TestCase(99, 3)]
		public void IndexAtResolvesOffsetsInsideTheExtent(int offset, int expected)
		{
			var map = Map(new[] { 10, 20, 30, 40 });
			map.SetRowCount(4);

			Assert.AreEqual(expected, map.IndexAt(offset));
		}

		[Test]
		public void IndexAtClampsOutsideTheExtent()
		{
			var map = Map(new[] { 10, 20, 30, 40 });
			map.SetRowCount(4);

			Assert.AreEqual(0, map.IndexAt(-100));
			Assert.AreEqual(3, map.IndexAt(100));
			Assert.AreEqual(3, map.IndexAt(10000));
		}

		[Test]
		public void IndexAtOnAnEmptyMapIsZero()
		{
			var map = Map(new[] { 10 });

			Assert.AreEqual(0, map.IndexAt(0));
			Assert.AreEqual(0, map.IndexAt(500));
		}

		[Test]
		public void GrowthQueriesOnlyTheRowsItAdds()
		{
			var queried = new List<int>();
			var map = Map(new[] { 10, 20, 30, 40, 50 }, queried: queried);

			map.SetRowCount(2);
			CollectionAssert.AreEqual(new[] { 0, 1 }, queried);

			queried.Clear();
			map.SetRowCount(5);
			CollectionAssert.AreEqual(new[] { 2, 3, 4 }, queried, "already-mapped rows must not be re-queried");
			Assert.AreEqual(150, map.Extent);
		}

		[Test]
		public void ReSettingTheSameCountQueriesNothing()
		{
			var queried = new List<int>();
			var map = Map(new[] { 10, 20, 30 }, queried: queried);
			map.SetRowCount(3);

			queried.Clear();
			map.SetRowCount(3);

			CollectionAssert.IsEmpty(queried);
		}

		[Test]
		public void ShrinkingTruncatesTheExtentAndRegrowthReQueries()
		{
			var queried = new List<int>();
			var map = Map(new[] { 10, 20, 30, 40 }, queried: queried);
			map.SetRowCount(4);

			map.SetRowCount(2);
			Assert.AreEqual(2, map.Count);
			Assert.AreEqual(30, map.Extent);

			queried.Clear();
			map.SetRowCount(4);
			CollectionAssert.AreEqual(new[] { 2, 3 }, queried, "rows that left the map must be read again");
			Assert.AreEqual(100, map.Extent);
		}

		[Test]
		public void NegativeRowCountIsTreatedAsEmpty()
		{
			var map = Map(new[] { 10, 20 });
			map.SetRowCount(2);

			map.SetRowCount(-3);

			Assert.AreEqual(0, map.Count);
			Assert.AreEqual(0, map.Extent);
		}

		[Test]
		public void HeightsBelowMinRowHeightAreRaisedToIt()
		{
			var map = Map(new[] { 4, 30, 0 }, minRowHeight: 10);
			map.SetRowCount(3);

			Assert.AreEqual(10, map.OffsetOf(1), "a 4px row must still occupy MinRowHeight");
			Assert.AreEqual(40, map.OffsetOf(2));
			Assert.AreEqual(50, map.Extent, "a 0px row must still occupy MinRowHeight");
			Assert.AreEqual(10, map.MinRowHeight);
		}

		[Test]
		public void GrowsPastItsInitialCapacity()
		{
			const int rows = 10000;
			var heights = new int[rows];
			for (var i = 0; i < rows; i++)
			{
				heights[i] = 1 + i % 7;
			}

			var map = Map(heights);
			map.SetRowCount(rows);

			var expected = 0;
			for (var i = 0; i < rows; i++)
			{
				Assert.AreEqual(expected, map.OffsetOf(i));
				expected += heights[i];
			}

			Assert.AreEqual(expected, map.Extent);
			Assert.AreEqual(rows - 1, map.IndexAt(expected - 1));
		}
	}
}
