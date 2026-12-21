using System;
using Myra.Graphics2D.UI.Virtualization;
using NUnit.Framework;

namespace Myra.Tests.Virtualization
{
	/// <summary>
	/// Covers width resolution on its own, with no widgets: the ordering is GridLayout's, and the two
	/// places it deliberately differs are the ones worth pinning.
	/// </summary>
	[TestFixture]
	public class ColumnWidthsTests
	{
		private static int Resolve(int availableWidth, out int[] widths, int[] autoWidths,
			params ColumnSizing[] sizings)
		{
			widths = new int[sizings.Length];

			return ColumnWidths.Resolve(sizings, autoWidths ?? new int[sizings.Length], availableWidth, widths);
		}

		[Test]
		public void FixedColumnsKeepTheirDeclaredWidth()
		{
			var total = Resolve(500, out var widths, null,
				ColumnSizing.Pixels(100), ColumnSizing.Pixels(60));

			Assert.AreEqual(new[] { 100, 60 }, widths);
			Assert.AreEqual(160, total, "nothing claims the slack without a part or fill column");
		}

		[Test]
		public void AutoColumnsTakeTheirSampledWidth()
		{
			Resolve(500, out var widths, new[] { 42, 17 },
				ColumnSizing.Auto(), ColumnSizing.Auto());

			Assert.AreEqual(new[] { 42, 17 }, widths);
		}

		[Test]
		public void FillTakesWhateverTheFixedColumnsLeave()
		{
			Resolve(300, out var widths, null,
				ColumnSizing.Fill(), ColumnSizing.Pixels(60));

			Assert.AreEqual(new[] { 240, 60 }, widths);
		}

		[Test]
		public void PartColumnsSplitTheRemainderByWeight()
		{
			Resolve(400, out var widths, null,
				ColumnSizing.Pixels(100), ColumnSizing.Part(1), ColumnSizing.Part(3));

			Assert.AreEqual(100, widths[0]);
			Assert.AreEqual(75, widths[1]);
			Assert.AreEqual(225, widths[2]);
		}

		[Test]
		public void AFillColumnDoesNotDiluteThePartShares()
		{
			// GridLayout counts its Fill proportion (default weight 1) into the Part total it never pays
			// from, so one Part beside one Fill splits evenly there. Here Part is paid in full first.
			Resolve(400, out var widths, null,
				ColumnSizing.Part(1), ColumnSizing.Fill());

			Assert.AreEqual(400, widths[0], "the single part column claims the whole remainder");
			Assert.AreEqual(0, widths[1], "and fill gets what is left of it, which is nothing");
		}

		[Test]
		public void EveryFillColumnIsPaidNotJustTheFirst()
		{
			// GridLayout breaks after the first fill column and leaves the rest at their measured width.
			Resolve(300, out var widths, null,
				ColumnSizing.Fill(), ColumnSizing.Fill(), ColumnSizing.Pixels(100));

			Assert.AreEqual(100, widths[0]);
			Assert.AreEqual(100, widths[1]);
			Assert.AreEqual(100, widths[2]);
		}

		[Test]
		public void TheRoundingRemainderGoesToTheLastFillSoTheWidthsAddUp()
		{
			var total = Resolve(100, out var widths, null,
				ColumnSizing.Fill(), ColumnSizing.Fill(), ColumnSizing.Fill());

			Assert.AreEqual(100, total, "the slices must tile the available width exactly");
			Assert.AreEqual(new[] { 33, 33, 34 }, widths);
		}

		[Test]
		public void FixedColumnsMayOverflowTheAvailableWidth()
		{
			var total = Resolve(100, out var widths, null,
				ColumnSizing.Pixels(200), ColumnSizing.Fill());

			Assert.AreEqual(200, widths[0], "a declared width is not negotiable");
			Assert.AreEqual(0, widths[1], "there is nothing left for fill to take");
			Assert.AreEqual(200, total, "the overflow is what drives the horizontal scrollbar");
		}

		[Test]
		public void PartColumnsGetNothingWhenThereIsNoSlack()
		{
			Resolve(50, out var widths, null,
				ColumnSizing.Pixels(100), ColumnSizing.Part(1));

			Assert.AreEqual(new[] { 100, 0 }, widths);
		}

		[Test]
		public void NoColumnsResolveToNothing()
		{
			var total = Resolve(300, out var widths, null);

			Assert.IsEmpty(widths);
			Assert.AreEqual(0, total);
		}

		[Test]
		public void ANegativePixelWidthIsFlooredAtZero()
		{
			var sizings = new[] { new ColumnSizing { Type = ColumnSizingType.Pixels, Value = -50 } };
			var widths = new int[1];

			ColumnWidths.Resolve(sizings, new int[1], 300, widths);

			Assert.AreEqual(0, widths[0]);
		}

		[Test]
		public void RejectsMissingOrUndersizedArrays()
		{
			var sizings = new[] { ColumnSizing.Fill(), ColumnSizing.Fill() };

			Assert.Throws<ArgumentNullException>(() => ColumnWidths.Resolve(null, new int[2], 100, new int[2]));
			Assert.Throws<ArgumentNullException>(() => ColumnWidths.Resolve(sizings, null, 100, new int[2]));
			Assert.Throws<ArgumentNullException>(() => ColumnWidths.Resolve(sizings, new int[2], 100, null));
			Assert.Throws<ArgumentException>(() => ColumnWidths.Resolve(sizings, new int[2], 100, new int[1]));
			Assert.Throws<ArgumentException>(() => ColumnWidths.Resolve(sizings, new int[1], 100, new int[2]));
		}
	}
}
