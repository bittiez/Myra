using Myra.Graphics2D.UI.Virtualization;
using NUnit.Framework;

namespace Myra.Tests.Virtualization
{
	[TestFixture]
	public class RowVirtualizerTests
	{
		private const int RowHeight = 20;

		private static RowVirtualizer Uniform(int rowCount, int rowHeight = RowHeight)
		{
			var map = new UniformExtentMap(rowHeight);
			map.SetRowCount(rowCount);

			return new RowVirtualizer { ExtentMap = map };
		}

		#region No extent map

		[Test]
		public void WithoutAnExtentMapTheWindowIsEmpty()
		{
			var virtualizer = new RowVirtualizer();

			virtualizer.ComputeWindow(200, 2, 100, out var first, out var last);

			Assert.Less(last, first, "an empty window must report last < first");
		}

		[Test]
		public void WithoutAnExtentMapNothingIsPooledOrScrollable()
		{
			var virtualizer = new RowVirtualizer { ScrollOffset = 500 };

			Assert.AreEqual(0, virtualizer.RequiredPoolSize(200, 2));
			Assert.AreEqual(0, virtualizer.ClampOffset(500, 200));
			Assert.AreEqual(500, virtualizer.QuantizeOffset(500, ScrollUnit.Row),
				"with no heights to snap to, a row-quantized offset passes through");
		}

		#endregion

		#region ComputeWindow

		[Test]
		public void WindowCoversTheVisibleRowsWhenAlignedToARowBoundary()
		{
			var virtualizer = Uniform(100);
			virtualizer.ScrollOffset = 40;

			virtualizer.ComputeWindow(100, 0, 100, out var first, out var last);

			Assert.AreEqual(2, first);
			Assert.AreEqual(6, last, "a 100px viewport at offset 40 spans rows 2..6 inclusive of the last pixel");
		}

		[Test]
		public void WindowIncludesThePartialRowAtEachEdge()
		{
			var virtualizer = Uniform(100);
			virtualizer.ScrollOffset = 45;

			virtualizer.ComputeWindow(100, 0, 100, out var first, out var last);

			Assert.AreEqual(2, first, "row 2 is half visible at the top");
			Assert.AreEqual(7, last, "row 7 is half visible at the bottom");
		}

		[Test]
		public void OverscanWidensTheWindowOnceOnEachSide()
		{
			var virtualizer = Uniform(100);
			virtualizer.ScrollOffset = 200;

			virtualizer.ComputeWindow(100, 0, 100, out var bareFirst, out var bareLast);
			virtualizer.ComputeWindow(100, 3, 100, out var first, out var last);

			Assert.AreEqual(bareFirst - 3, first);
			Assert.AreEqual(bareLast + 3, last);
		}

		[Test]
		public void OverscanDoesNotRunPastTheStart()
		{
			var virtualizer = Uniform(100);
			virtualizer.ScrollOffset = 0;

			virtualizer.ComputeWindow(100, 5, 100, out var first, out var last);

			Assert.AreEqual(0, first);
			Assert.AreEqual(9, last);
		}

		[Test]
		public void OverscanDoesNotRunPastTheEnd()
		{
			var virtualizer = Uniform(10);
			virtualizer.ScrollOffset = 100;

			virtualizer.ComputeWindow(100, 5, 10, out var first, out var last);

			Assert.AreEqual(0, first);
			Assert.AreEqual(9, last, "the window stops at the last mapped row");
		}

		[Test]
		public void NegativeOverscanIsTreatedAsZero()
		{
			var virtualizer = Uniform(100);
			virtualizer.ScrollOffset = 200;

			virtualizer.ComputeWindow(100, 0, 100, out var zeroFirst, out var zeroLast);
			virtualizer.ComputeWindow(100, -4, 100, out var first, out var last);

			Assert.AreEqual(zeroFirst, first);
			Assert.AreEqual(zeroLast, last);
		}

		[Test]
		public void BindableMaxBelowTheRowCountCapsTheWindow()
		{
			var virtualizer = Uniform(100);
			virtualizer.ScrollOffset = 0;

			virtualizer.ComputeWindow(200, 2, 4, out var first, out var last);

			Assert.AreEqual(0, first);
			Assert.AreEqual(3, last);
		}

		[Test]
		public void BindableMaxAboveTheRowCountStillStopsAtTheExtentMap()
		{
			// Guards the one way rowCount and bindableMax can drift: an index past the map has no offset,
			// so binding it would throw out of OffsetOf.
			var virtualizer = Uniform(10);
			virtualizer.ScrollOffset = 0;

			virtualizer.ComputeWindow(1000, 2, 500, out var first, out var last);

			Assert.AreEqual(0, first);
			Assert.AreEqual(9, last);
		}

		[Test]
		public void TheUnknownCountPadIsBindableOnceTheMapCoversIt()
		{
			// rowCount 10 loaded, pad of 5, map sized to bindableMax as the table does.
			const int bindableMax = 15;
			var map = new UniformExtentMap(RowHeight);
			map.SetRowCount(bindableMax);
			var virtualizer = new RowVirtualizer { ExtentMap = map, ScrollOffset = 200 };

			virtualizer.ComputeWindow(100, 0, bindableMax, out var first, out var last);

			Assert.AreEqual(10, first);
			Assert.AreEqual(14, last, "pad rows must be reachable, or nothing ever triggers the next fetch");
		}

		[TestCase(0)]
		[TestCase(-10)]
		public void AZeroHeightViewportBindsNothing(int viewportHeight)
		{
			var virtualizer = Uniform(100);

			virtualizer.ComputeWindow(viewportHeight, 2, 100, out var first, out var last);

			Assert.Less(last, first);
		}

		[Test]
		public void AZeroBindableMaxBindsNothing()
		{
			var virtualizer = Uniform(100);

			virtualizer.ComputeWindow(200, 2, 0, out var first, out var last);

			Assert.Less(last, first);
		}

		[Test]
		public void AnEmptyExtentMapBindsNothing()
		{
			var virtualizer = Uniform(0);

			virtualizer.ComputeWindow(200, 2, 100, out var first, out var last);

			Assert.Less(last, first);
		}

		[Test]
		public void WindowTracksVariableRowHeights()
		{
			var heights = new[] { 10, 50, 10, 50, 10, 50 };
			var map = new PrefixSumExtentMap(index => heights[index], 10);
			map.SetRowCount(heights.Length);
			var virtualizer = new RowVirtualizer { ExtentMap = map, ScrollOffset = 55 };

			// Offsets: 0, 10, 60, 70, 120, 130; extent 180. Rows 55..94 are row 1 (10..59) through row 3 (70..119).
			virtualizer.ComputeWindow(40, 0, heights.Length, out var first, out var last);

			Assert.AreEqual(1, first);
			Assert.AreEqual(3, last);
		}

		#endregion

		#region RequiredPoolSize

		[Test]
		public void PoolCoversAMisalignedViewportPlusOverscan()
		{
			var virtualizer = Uniform(100);

			// 100px of 20px rows spans 5 rows, plus 1 for misalignment, plus 2 overscan either side.
			Assert.AreEqual(6, virtualizer.RequiredPoolSize(100, 0));
			Assert.AreEqual(10, virtualizer.RequiredPoolSize(100, 2));
		}

		[Test]
		public void PoolRoundsAPartialRowUp()
		{
			var virtualizer = Uniform(100);

			Assert.AreEqual(7, virtualizer.RequiredPoolSize(101, 0), "101px needs 6 rows of coverage plus 1");
		}

		[Test]
		public void PoolIsSizedFromTheSmallestRowNotTheAverage()
		{
			var heights = new[] { 10, 100, 100, 100 };
			var map = new PrefixSumExtentMap(index => heights[index], 10);
			map.SetRowCount(heights.Length);
			var virtualizer = new RowVirtualizer { ExtentMap = map };

			Assert.AreEqual(11, virtualizer.RequiredPoolSize(100, 0),
				"scrolling into the 10px rows must not need more slots than exist");
		}

		[Test]
		public void PoolIsEmptyForAZeroHeightViewport()
		{
			var virtualizer = Uniform(100);

			Assert.AreEqual(0, virtualizer.RequiredPoolSize(0, 2));
			Assert.AreEqual(0, virtualizer.RequiredPoolSize(-50, 2));
		}

		[Test]
		public void PoolAlwaysCoversTheWindowItIsAskedToFill()
		{
			var virtualizer = Uniform(1000);

			for (var viewportHeight = 1; viewportHeight <= 400; viewportHeight++)
			{
				for (var overscan = 0; overscan <= 3; overscan++)
				{
					var slots = virtualizer.RequiredPoolSize(viewportHeight, overscan);

					for (var offset = 0; offset < 200; offset++)
					{
						virtualizer.ScrollOffset = offset;
						virtualizer.ComputeWindow(viewportHeight, overscan, 1000, out var first, out var last);

						Assert.GreaterOrEqual(slots, last - first + 1,
							$"pool of {slots} cannot hold window {first}..{last} " +
							$"(viewport {viewportHeight}, overscan {overscan}, offset {offset})");
					}
				}
			}
		}

		#endregion

		#region QuantizeOffset

		[Test]
		public void PixelQuantizationPassesTheOffsetThrough()
		{
			var virtualizer = Uniform(100);

			Assert.AreEqual(47, virtualizer.QuantizeOffset(47, ScrollUnit.Pixel));
		}

		[Test]
		public void RowQuantizationSnapsDownToTheRowTop()
		{
			var virtualizer = Uniform(100);

			Assert.AreEqual(40, virtualizer.QuantizeOffset(47, ScrollUnit.Row));
			Assert.AreEqual(40, virtualizer.QuantizeOffset(40, ScrollUnit.Row));
			Assert.AreEqual(20, virtualizer.QuantizeOffset(39, ScrollUnit.Row));
		}

		[TestCase(ScrollUnit.Pixel)]
		[TestCase(ScrollUnit.Row)]
		public void NegativeOffsetsQuantizeToZero(ScrollUnit unit)
		{
			var virtualizer = Uniform(100);

			Assert.AreEqual(0, virtualizer.QuantizeOffset(-5, unit));
		}

		[Test]
		public void RowQuantizationOnAnEmptyMapPassesThrough()
		{
			var virtualizer = Uniform(0);

			Assert.AreEqual(47, virtualizer.QuantizeOffset(47, ScrollUnit.Row));
		}

		[Test]
		public void RowQuantizationPastTheExtentSnapsToTheLastRow()
		{
			var virtualizer = Uniform(5);

			Assert.AreEqual(80, virtualizer.QuantizeOffset(10000, ScrollUnit.Row));
		}

		#endregion

		#region ClampOffset

		[Test]
		public void ContentShorterThanTheViewportIsNotScrollable()
		{
			var virtualizer = Uniform(3);

			Assert.AreEqual(0, virtualizer.ClampOffset(0, 200));
			Assert.AreEqual(0, virtualizer.ClampOffset(500, 200));
		}

		[Test]
		public void ContentExactlyFillingTheViewportIsNotScrollable()
		{
			var virtualizer = Uniform(10);

			Assert.AreEqual(0, virtualizer.ClampOffset(500, 200));
		}

		[Test]
		public void TheLastOffsetPutsTheEndOfTheContentAtTheViewportBottom()
		{
			var virtualizer = Uniform(100);

			Assert.AreEqual(1800, virtualizer.ClampOffset(99999, 200));
			Assert.AreEqual(1800, virtualizer.ClampOffset(1800, 200));
			Assert.AreEqual(1799, virtualizer.ClampOffset(1799, 200));
		}

		[Test]
		public void TheLastRowIsFullyReachableWhenTheViewportIsNotARowMultiple()
		{
			// The regression this guards: clamping to a row boundary instead of Extent - viewportHeight
			// leaves the bottom of the last row permanently unreachable.
			var virtualizer = Uniform(100);
			const int viewportHeight = 190;

			var maxOffset = virtualizer.ClampOffset(int.MaxValue, viewportHeight);

			Assert.AreEqual(1810, maxOffset);
			Assert.AreEqual(2000, maxOffset + viewportHeight, "the viewport bottom must reach the extent");
		}

		[Test]
		public void NegativeOffsetsClampToZero()
		{
			var virtualizer = Uniform(100);

			Assert.AreEqual(0, virtualizer.ClampOffset(-500, 200));
		}

		[Test]
		public void ANegativeViewportHeightIsTreatedAsZero()
		{
			var virtualizer = Uniform(100);

			Assert.AreEqual(2000, virtualizer.ClampOffset(99999, -10), "the whole extent is then scrollable");
		}

		#endregion
	}
}
