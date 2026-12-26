using System;
using Myra.Graphics2D.UI.Virtualization;
using NUnit.Framework;

namespace Myra.Tests.Virtualization
{
	/// <summary>
	/// The column x-axis. Nine places in the table resolve a position to a column or a column to a
	/// position through this, so its edge cases are all of theirs.
	/// </summary>
	[TestFixture]
	public class ColumnAxisTests
	{
		private static readonly int[] Widths = { 10, 20, 30 };

		private static ColumnAxis Axis(int origin = 0, int scrollOffset = 0) =>
			new ColumnAxis(Widths, Widths.Length, origin, scrollOffset);

		[Test]
		public void RejectsNullWidths()
		{
			Assert.Throws<ArgumentNullException>(() => new ColumnAxis(null, 0, 0, 0));
		}

		[Test]
		public void CountsNoMoreColumnsThanThereAreWidths()
		{
			Assert.AreEqual(3, new ColumnAxis(Widths, 10, 0, 0).Count);
			Assert.AreEqual(0, new ColumnAxis(Widths, -1, 0, 0).Count);
		}

		[Test]
		public void AColumnStartsWhereEveryColumnBeforeItEnds()
		{
			var axis = Axis();

			Assert.AreEqual(0, axis.LeftOf(0));
			Assert.AreEqual(10, axis.LeftOf(1));
			Assert.AreEqual(30, axis.LeftOf(2));
			Assert.AreEqual(60, axis.LeftOf(3), "the count is the trailing edge");
			Assert.AreEqual(60, axis.LeftOf(9), "and nothing past it goes further");
		}

		[Test]
		public void TheOriginMovesEveryColumnWithIt()
		{
			var axis = Axis(origin: 4);

			Assert.AreEqual(4, axis.LeftOf(0));
			Assert.AreEqual(14, axis.LeftOf(1));
			Assert.AreEqual(1, axis.IndexAt(20), "the position of a column moved with it");
			Assert.IsTrue(axis.Contains(4, 0));
			Assert.IsFalse(axis.Contains(3, 0), "left of the origin is left of every column");
		}

		[Test]
		public void ScrollingTakesTheAxisLeft()
		{
			var axis = Axis(scrollOffset: 15);

			Assert.AreEqual(-15, axis.LeftOf(0));
			Assert.AreEqual(-5, axis.LeftOf(1));
			Assert.AreEqual(1, axis.IndexAt(0), "the second column is under the leading edge now");
		}

		[Test]
		public void APositionOffEitherEndBelongsToNoColumn()
		{
			var axis = Axis();

			Assert.AreEqual(-1, axis.IndexAt(-1));
			Assert.AreEqual(-1, axis.IndexAt(60), "the trailing edge is past the last column");
			Assert.AreEqual(2, axis.IndexAt(59));
		}

		[Test]
		public void AColumnContainsOnlyItsOwnSpan()
		{
			var axis = Axis();

			Assert.IsTrue(axis.Contains(10, 1));
			Assert.IsTrue(axis.Contains(29, 1));
			Assert.IsFalse(axis.Contains(9, 1));
			Assert.IsFalse(axis.Contains(30, 1), "that pixel belongs to the next column");
			Assert.IsFalse(axis.Contains(10, 9), "a column off the axis contains nothing");
			Assert.IsFalse(axis.Contains(10, -1));
		}

		[Test]
		public void AnEdgeIsFoundFromEitherSideWithinTheTolerance()
		{
			var axis = Axis();

			Assert.AreEqual(0, axis.EdgeNear(8, 2), "approaching the first column's right edge");
			Assert.AreEqual(0, axis.EdgeNear(12, 2), "and leaving it");
			Assert.AreEqual(-1, axis.EdgeNear(15, 2), "the middle of a column is not an edge");
			Assert.AreEqual(2, axis.EdgeNear(60, 0), "the trailing edge is the last column's");
		}

		[Test]
		public void ADropLandsOnTheNearerSideOfAColumn()
		{
			var axis = Axis();

			Assert.AreEqual(0, axis.NearestBoundary(0));
			Assert.AreEqual(0, axis.NearestBoundary(4), "still the first column's near half");
			Assert.AreEqual(1, axis.NearestBoundary(5), "its midpoint hands over to the next boundary");
			Assert.AreEqual(3, axis.NearestBoundary(100), "past everything is the trailing boundary");
		}
	}
}
