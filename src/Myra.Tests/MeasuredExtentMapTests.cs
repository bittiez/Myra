using System;
using System.Collections.Generic;
using Myra.Graphics2D.UI.Virtualization;
using NUnit.Framework;

namespace Myra.Tests
{
	/// <summary>
	/// The learned-height extent map: what an unmeasured row is worth, what a measured one replaces it
	/// with, and that the two stay consistent as rows are added, measured and forgotten.
	/// </summary>
	[TestFixture]
	public class MeasuredExtentMapTests
	{
		private const int Estimate = 20;

		private static MeasuredExtentMap MapOf(int rowCount, int estimate = Estimate, int minRowHeight = 1)
		{
			var map = new MeasuredExtentMap(estimate, minRowHeight);
			map.SetRowCount(rowCount);

			return map;
		}

		/// <summary>What the map should say, totalled the slow and obvious way.</summary>
		private static int NaiveOffset(IReadOnlyList<int> heights, int index, int estimate)
		{
			var sum = 0;

			for (var i = 0; i < index; i++)
			{
				sum += heights[i] > 0 ? heights[i] : estimate;
			}

			return sum;
		}

		[Test]
		public void AnUnmeasuredRowIsWorthTheEstimate()
		{
			MeasuredExtentMap map = MapOf(10);

			Assert.That(map.OffsetOf(0), Is.EqualTo(0));
			Assert.That(map.OffsetOf(4), Is.EqualTo(4 * Estimate));
			Assert.That(map.Extent, Is.EqualTo(10 * Estimate));
			Assert.That(map.MeasuredCount, Is.EqualTo(0));
		}

		[Test]
		public void AMeasuredRowReplacesItsEstimate()
		{
			MeasuredExtentMap map = MapOf(10);

			map.SetMeasuredHeight(3, 50);

			Assert.That(map.IsMeasured(3), Is.True);
			Assert.That(map.OffsetOf(3), Is.EqualTo(3 * Estimate), "rows above it are untouched");
			Assert.That(map.OffsetOf(4), Is.EqualTo(3 * Estimate + 50));
			Assert.That(map.Extent, Is.EqualTo(9 * Estimate + 50));
		}

		[Test]
		public void MeasuringReportsHowFarTheRowsBelowMoved()
		{
			MeasuredExtentMap map = MapOf(10);

			Assert.That(map.SetMeasuredHeight(2, 50), Is.EqualTo(30), "50 where 20 was assumed");
			Assert.That(map.SetMeasuredHeight(2, 35), Is.EqualTo(-15), "35 where 50 was measured");
			Assert.That(map.SetMeasuredHeight(2, 35), Is.EqualTo(0), "nothing changed");
		}

		[Test]
		public void IndexAtFindsTheRowHoldingAnOffset()
		{
			MeasuredExtentMap map = MapOf(5);

			map.SetMeasuredHeight(1, 100);

			// rows at 0, 20, 120, 140, 160
			Assert.That(map.IndexAt(0), Is.EqualTo(0));
			Assert.That(map.IndexAt(19), Is.EqualTo(0));
			Assert.That(map.IndexAt(20), Is.EqualTo(1));
			Assert.That(map.IndexAt(119), Is.EqualTo(1));
			Assert.That(map.IndexAt(120), Is.EqualTo(2));
			Assert.That(map.IndexAt(int.MaxValue), Is.EqualTo(4), "past the end clamps to the last row");
		}

		[Test]
		public void GrowingKeepsWhatWasAlreadyMeasured()
		{
			MeasuredExtentMap map = MapOf(4);

			map.SetMeasuredHeight(1, 60);
			map.SetRowCount(9);

			Assert.That(map.OffsetOf(2), Is.EqualTo(Estimate + 60));
			Assert.That(map.Extent, Is.EqualTo(8 * Estimate + 60));
			Assert.That(map.MeasuredCount, Is.EqualTo(1));
		}

		[Test]
		public void ShrinkingDropsTheMeasurementsPastTheEnd()
		{
			MeasuredExtentMap map = MapOf(10);

			map.SetMeasuredHeight(2, 60);
			map.SetMeasuredHeight(8, 90);
			map.SetRowCount(4);

			Assert.That(map.Extent, Is.EqualTo(3 * Estimate + 60));
			Assert.That(map.MeasuredCount, Is.EqualTo(1));
		}

		[Test]
		public void ClearingForTheSameRowsReseedsTheEstimateFromWhatTheyTaught()
		{
			MeasuredExtentMap map = MapOf(10);

			map.SetMeasuredHeight(0, 40);
			map.SetMeasuredHeight(1, 60);
			map.ClearMeasurements(MeasurementReset.SameRows);

			Assert.That(map.MeasuredCount, Is.EqualTo(0));
			Assert.That(map.EstimatedRowHeight, Is.EqualTo(50), "the average of what it learned");
			Assert.That(map.Extent, Is.EqualTo(10 * 50));
		}

		[Test]
		public void ClearingWithNothingLearnedKeepsTheEstimateItWasGiven()
		{
			MeasuredExtentMap map = MapOf(10);

			map.ClearMeasurements(MeasurementReset.SameRows);

			Assert.That(map.EstimatedRowHeight, Is.EqualTo(Estimate));
		}

		/// <summary>
		/// What was learned describes rows a filter may just have taken away, so it cannot be carried
		/// over as the guess for whatever is left.
		/// </summary>
		[Test]
		public void ClearingForDifferentRowsGoesBackToTheDeclaredEstimate()
		{
			MeasuredExtentMap map = MapOf(10);

			map.SetMeasuredHeight(0, 200);
			map.SetMeasuredHeight(1, 200);
			map.ClearMeasurements(MeasurementReset.DifferentRows);

			Assert.That(map.EstimatedRowHeight, Is.EqualTo(Estimate));
			Assert.That(map.Extent, Is.EqualTo(10 * Estimate));
		}

		/// <summary>
		/// A second reset cannot quietly keep a drifted estimate: the fallback is the figure the map was
		/// built with, not whatever the last re-seed left behind.
		/// </summary>
		[Test]
		public void TheFallbackIsTheOriginalEstimateEvenAfterAReseed()
		{
			MeasuredExtentMap map = MapOf(10);

			map.SetMeasuredHeight(0, 80);
			map.ClearMeasurements(MeasurementReset.SameRows);
			Assert.That(map.EstimatedRowHeight, Is.EqualTo(80));

			map.ClearMeasurements(MeasurementReset.DifferentRows);
			Assert.That(map.EstimatedRowHeight, Is.EqualTo(Estimate));
		}

		[Test]
		public void TheSmallestRowSeenBoundsThePool()
		{
			MeasuredExtentMap map = MapOf(10);

			Assert.That(map.MinRowHeight, Is.EqualTo(Estimate), "nothing measured yet");

			map.SetMeasuredHeight(0, 60);
			Assert.That(map.MinRowHeight, Is.EqualTo(Estimate), "taller than the estimate changes nothing");

			map.SetMeasuredHeight(1, 8);
			Assert.That(map.MinRowHeight, Is.EqualTo(8), "a shorter row means more rows fit");
		}

		[Test]
		public void AMeasurementBelowTheFloorIsRaisedToIt()
		{
			var map = MapOf(5, Estimate, minRowHeight: 12);

			map.SetMeasuredHeight(0, 3);

			Assert.That(map.OffsetOf(1), Is.EqualTo(12));
			Assert.That(map.MinRowHeight, Is.EqualTo(12));
		}

		[Test]
		public void OffsetOfAcceptsTheRowCountAndRejectsPastIt()
		{
			MeasuredExtentMap map = MapOf(3);

			Assert.That(map.OffsetOf(3), Is.EqualTo(map.Extent));
			Assert.Throws<ArgumentOutOfRangeException>(() => map.OffsetOf(4));
			Assert.Throws<ArgumentOutOfRangeException>(() => map.OffsetOf(-1));
		}

		[Test]
		public void MeasuringOutsideTheMappedRowsThrows()
		{
			MeasuredExtentMap map = MapOf(3);

			Assert.Throws<ArgumentOutOfRangeException>(() => map.SetMeasuredHeight(3, 10));
			Assert.Throws<ArgumentOutOfRangeException>(() => map.SetMeasuredHeight(-1, 10));
		}

		/// <summary>
		/// The prefix sums are kept in a Fenwick tree, which is the one part of this that cannot be read
		/// off the code. Measuring rows in an arbitrary order, re-measuring some and growing the map in
		/// between has to agree with totalling the heights by hand, every time.
		/// </summary>
		[Test]
		public void OffsetsAgreeWithTotallingTheHeightsByHand()
		{
			var random = new Random(20260102);
			var heights = new List<int>();
			var map = new MeasuredExtentMap(Estimate, 1);

			for (var round = 0; round < 200; round++)
			{
				if (heights.Count == 0 || random.Next(4) == 0)
				{
					var added = random.Next(1, 40);

					for (var i = 0; i < added; i++)
					{
						heights.Add(0);
					}

					map.SetRowCount(heights.Count);
				}

				var index = random.Next(heights.Count);
				var height = random.Next(1, 120);

				var delta = map.SetMeasuredHeight(index, height);
				var before = heights[index] > 0 ? heights[index] : Estimate;

				Assert.That(delta, Is.EqualTo(height - before), $"round {round}");
				heights[index] = height;

				for (var probe = 0; probe <= heights.Count; probe++)
				{
					Assert.That(map.OffsetOf(probe), Is.EqualTo(NaiveOffset(heights, probe, Estimate)),
						$"round {round}, offset of {probe}");
				}

				Assert.That(map.Extent, Is.EqualTo(NaiveOffset(heights, heights.Count, Estimate)));
			}
		}

		[Test]
		public void IndexAtIsTheInverseOfOffsetOfAcrossAMixedMap()
		{
			var random = new Random(7);
			MeasuredExtentMap map = MapOf(500);

			for (var i = 0; i < 500; i += 3)
			{
				map.SetMeasuredHeight(i, random.Next(5, 90));
			}

			for (var index = 0; index < 500; index++)
			{
				var top = map.OffsetOf(index);
				var bottom = map.OffsetOf(index + 1) - 1;

				Assert.That(map.IndexAt(top), Is.EqualTo(index), $"top of row {index}");
				Assert.That(map.IndexAt(bottom), Is.EqualTo(index), $"bottom of row {index}");
			}
		}
	}
}
