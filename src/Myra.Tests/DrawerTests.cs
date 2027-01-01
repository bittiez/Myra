using Myra.Graphics2D;
using Myra.Graphics2D.UI;
using Myra.Graphics2D.UI.Styles;
using Myra.Utility;
using NUnit.Framework;

#if MONOGAME || FNA
using Microsoft.Xna.Framework;
#else
using System.Drawing;
#endif

namespace Myra.Tests
{
	/// <summary>
	/// The drawer's sizing and collapse, measured directly. A closed drawer must measure zero on its own
	/// axis - that is what hands the space back to whatever shares it.
	/// </summary>
	[TestFixture]
	public class DrawerTests
	{
		private const int Offered = 400;
		private const int PaneWidth = 190;
		private const int PaneHeight = 120;

		private static Drawer DrawerWithPane(DrawerPlacement placement)
		{
			return new Drawer
			{
				Placement = placement,
				Content = new Panel { Width = PaneWidth, Height = PaneHeight }
			};
		}

		private static Point Measure(Drawer drawer) =>
			drawer.Measure(new Point(Offered, Offered));

		[Test]
		public void OpenAutoTakesTheContentSize()
		{
			var drawer = DrawerWithPane(DrawerPlacement.Right);

			Assert.AreEqual(new Point(PaneWidth, PaneHeight), Measure(drawer));
		}

		[Test]
		public void PixelsOverridesTheContentSize()
		{
			var drawer = DrawerWithPane(DrawerPlacement.Right);
			drawer.Size = DrawerSizing.Pixels(64);

			Assert.AreEqual(64, Measure(drawer).X);
		}

		/// <summary>A fraction is of what the parent offers, which is the one denominator measure knows.</summary>
		[Test]
		public void FractionTakesAShareOfTheOfferedSpace()
		{
			var drawer = DrawerWithPane(DrawerPlacement.Right);
			drawer.Size = DrawerSizing.Fraction(0.3f);

			Assert.AreEqual(120, Measure(drawer).X);
		}

		/// <summary>"Up to 30%" is auto sizing under a fractional cap.</summary>
		[Test]
		public void ClosedKeepsNoneOfItsOwnFrame()
		{
			var drawer = DrawerWithPane(DrawerPlacement.Right);

			drawer.Padding = new Thickness(4);
			drawer.BorderThickness = new Thickness(1);
			drawer.Margin = new Thickness(2);
			drawer.IsOpen = false;

			Assert.That(Measure(drawer), Is.EqualTo(Mathematics.PointZero));
		}

		[Test]
		public void OpenKeepsItsOwnFrame()
		{
			var drawer = DrawerWithPane(DrawerPlacement.Right);

			drawer.Size = DrawerSizing.Pixels(100);
			drawer.Padding = new Thickness(4);

			Assert.That(Measure(drawer).X, Is.EqualTo(108));
		}

		[Test]
		public void MinSizeLiftsASizeBelowIt()
		{
			var drawer = DrawerWithPane(DrawerPlacement.Right);

			drawer.Size = DrawerSizing.Fraction(0.1f);
			drawer.MinSize = DrawerSizing.Pixels(150);

			Assert.That(Measure(drawer).X, Is.EqualTo(150));
		}

		[Test]
		public void MinSizeLeavesALargerSizeAlone()
		{
			var drawer = DrawerWithPane(DrawerPlacement.Right);

			drawer.Size = DrawerSizing.Pixels(300);
			drawer.MinSize = DrawerSizing.Pixels(150);

			Assert.That(Measure(drawer).X, Is.EqualTo(300));
		}

		[Test]
		public void MinSizeWinsOverALowerCap()
		{
			var drawer = DrawerWithPane(DrawerPlacement.Right);

			drawer.Size = DrawerSizing.Pixels(300);
			drawer.MaxSize = DrawerSizing.Pixels(100);
			drawer.MinSize = DrawerSizing.Pixels(150);

			Assert.That(Measure(drawer).X, Is.EqualTo(150));
		}

		[Test]
		public void ClosedIgnoresMinSize()
		{
			var drawer = DrawerWithPane(DrawerPlacement.Right);

			drawer.MinSize = DrawerSizing.Pixels(150);
			drawer.IsOpen = false;

			Assert.That(Measure(drawer).X, Is.EqualTo(0));
		}

		[Test]
		public void MaxSizeCapsAutoSizing()
		{
			var drawer = DrawerWithPane(DrawerPlacement.Right);
			drawer.MaxSize = DrawerSizing.Fraction(0.25f);

			Assert.AreEqual(100, Measure(drawer).X);
		}

		[Test]
		public void MaxSizeLeavesContentNarrowerThanTheCapAlone()
		{
			var drawer = DrawerWithPane(DrawerPlacement.Right);
			drawer.MaxSize = DrawerSizing.Fraction(0.9f);

			Assert.AreEqual(PaneWidth, Measure(drawer).X);
		}

		/// <summary>Sizing applies to the axis the placement opens on, and only that one.</summary>
		[Test]
		public void VerticalPlacementSizesTheVerticalAxis()
		{
			var drawer = DrawerWithPane(DrawerPlacement.Bottom);
			drawer.Size = DrawerSizing.Fraction(0.5f);

			var size = Measure(drawer);

			Assert.AreEqual(200, size.Y);
			Assert.AreEqual(PaneWidth, size.X);
		}

		[Test]
		public void ClosedMeasuresZero()
		{
			var drawer = DrawerWithPane(DrawerPlacement.Right);
			drawer.Size = DrawerSizing.Pixels(PaneWidth);
			drawer.IsOpen = false;

			Assert.AreEqual(Mathematics.PointZero, Measure(drawer));
		}

		[Test]
		public void ReopeningRestoresTheSize()
		{
			var drawer = DrawerWithPane(DrawerPlacement.Right);

			drawer.IsOpen = false;
			Measure(drawer);
			drawer.IsOpen = true;

			Assert.AreEqual(PaneWidth, Measure(drawer).X);
		}

		[Test]
		public void EmptyDrawerMeasuresZero()
		{
			var drawer = new Drawer { Size = DrawerSizing.Pixels(PaneWidth) };

			Assert.AreEqual(Mathematics.PointZero, Measure(drawer));
		}

		[Test]
		public void ToggleRaisesOpenedAndClosedOnce()
		{
			var drawer = DrawerWithPane(DrawerPlacement.Right);
			var opened = 0;
			var closed = 0;

			drawer.Opened += (s, a) => opened++;
			drawer.Closed += (s, a) => closed++;

			drawer.Toggle();
			drawer.Toggle();

			Assert.AreEqual(1, opened);
			Assert.AreEqual(1, closed);
		}

		[Test]
		public void SettingTheStateItAlreadyHasRaisesNothing()
		{
			var drawer = DrawerWithPane(DrawerPlacement.Right);
			var raised = 0;

			drawer.Opened += (s, a) => raised++;
			drawer.Closed += (s, a) => raised++;

			drawer.IsOpen = true;

			Assert.AreEqual(0, raised);
		}

		/// <summary>
		/// A skin that defines no drawer style must not break construction. Worth its own case: every other
		/// test here runs against a stylesheet that happens to have one, so the gap only showed when the
		/// whole suite ran.
		/// </summary>
		[Test]
		public void DrawerWithoutASkinStyleStillConstructs()
		{
			Assert.DoesNotThrow(() => new Drawer(new Stylesheet()));
		}

		[Test]
		public void NullSizeFallsBackToAuto()
		{
			var drawer = DrawerWithPane(DrawerPlacement.Right);

			drawer.Size = null;

			Assert.AreEqual(DrawerSizingType.Auto, drawer.Size.Type);
			Assert.AreEqual(PaneWidth, Measure(drawer).X);
		}
	}

	/// <summary>
	/// The handle's two behaviours: it toggles its drawer, and the chevron points where a click will send
	/// the pane. Handles are placed on a desktop because the drawer subscription is taken up on placement.
	/// </summary>
	[TestFixture]
	public class DrawerHandleTests
	{
		private static DrawerHandle PlacedHandle(Drawer? drawer, out Desktop desktop)
		{
			var handle = drawer == null ? new DrawerHandle() : new DrawerHandle(drawer);

			desktop = new Desktop();
			desktop.Widgets.Add(handle);

			return handle;
		}

		[Test]
		public void ClickTogglesTheDrawer()
		{
			var drawer = new Drawer();
			var handle = PlacedHandle(drawer, out _);

			handle.DoClick();
			Assert.IsFalse(drawer.IsOpen);

			handle.DoClick();
			Assert.IsTrue(drawer.IsOpen);
		}

		[Test]
		public void ClickWithoutADrawerDoesNothing()
		{
			var handle = PlacedHandle(null, out _);

			handle.DoClick();

			Assert.IsNull(handle.Drawer);
		}

		[TestCase(DrawerPlacement.Left, true, ChevronDirection.Left)]
		[TestCase(DrawerPlacement.Left, false, ChevronDirection.Right)]
		[TestCase(DrawerPlacement.Right, true, ChevronDirection.Right)]
		[TestCase(DrawerPlacement.Right, false, ChevronDirection.Left)]
		[TestCase(DrawerPlacement.Top, true, ChevronDirection.Up)]
		[TestCase(DrawerPlacement.Top, false, ChevronDirection.Down)]
		[TestCase(DrawerPlacement.Bottom, true, ChevronDirection.Down)]
		[TestCase(DrawerPlacement.Bottom, false, ChevronDirection.Up)]
		public void ChevronPointsTheWayAClickMovesThePane(
			DrawerPlacement placement,
			bool isOpen,
			ChevronDirection expected)
		{
			var drawer = new Drawer { Placement = placement, IsOpen = isOpen };
			var handle = PlacedHandle(drawer, out _);

			Assert.AreEqual(expected, handle.Chevron.Direction);
		}

		/// <summary>The handle follows a drawer toggled from anywhere, not only from itself.</summary>
		[Test]
		public void ChevronFollowsTheDrawerToggledElsewhere()
		{
			var drawer = new Drawer { Placement = DrawerPlacement.Right };
			var handle = PlacedHandle(drawer, out _);

			drawer.IsOpen = false;

			Assert.AreEqual(ChevronDirection.Left, handle.Chevron.Direction);
		}

		/// <summary>
		/// An unplaced handle holds no subscription, so the drawer holds no reference back to it. Each
		/// direction is checked from the state whose stale chevron differs from the correct one - opening a
		/// right-hand drawer that was already open leaves the chevron where a leak would have put it.
		/// </summary>
		[Test]
		public void RemovedHandleStopsFollowingAnOpeningDrawer()
		{
			var drawer = new Drawer { Placement = DrawerPlacement.Right, IsOpen = false };
			var handle = PlacedHandle(drawer, out var desktop);

			Assert.AreEqual(ChevronDirection.Left, handle.Chevron.Direction);

			desktop.Widgets.Remove(handle);
			drawer.IsOpen = true;

			Assert.AreEqual(ChevronDirection.Left, handle.Chevron.Direction);
		}

		/// <inheritdoc cref="RemovedHandleStopsFollowingAnOpeningDrawer" />
		[Test]
		public void RemovedHandleStopsFollowingAClosingDrawer()
		{
			var drawer = new Drawer { Placement = DrawerPlacement.Right };
			var handle = PlacedHandle(drawer, out var desktop);

			Assert.AreEqual(ChevronDirection.Right, handle.Chevron.Direction);

			desktop.Widgets.Remove(handle);
			drawer.IsOpen = false;

			Assert.AreEqual(ChevronDirection.Right, handle.Chevron.Direction);
		}

		/// <summary>Replacing it back on a desktop picks the subscription up again.</summary>
		[Test]
		public void ReplacedHandleFollowsItsDrawerAgain()
		{
			var drawer = new Drawer { Placement = DrawerPlacement.Right };
			var handle = PlacedHandle(drawer, out var desktop);

			desktop.Widgets.Remove(handle);
			drawer.IsOpen = false;
			desktop.Widgets.Add(handle);

			Assert.AreEqual(ChevronDirection.Left, handle.Chevron.Direction);

			drawer.IsOpen = true;
			Assert.AreEqual(ChevronDirection.Right, handle.Chevron.Direction);
		}

		/// <summary>Repointing a handle leaves the drawer it came off no longer driving it.</summary>
		[Test]
		public void RepointedHandleFollowsOnlyItsNewDrawer()
		{
			var first = new Drawer { Placement = DrawerPlacement.Right };
			var second = new Drawer { Placement = DrawerPlacement.Left };
			var handle = PlacedHandle(first, out _);

			handle.Drawer = second;

			second.IsOpen = false;
			Assert.AreEqual(ChevronDirection.Right, handle.Chevron.Direction);
		}
	}
}
