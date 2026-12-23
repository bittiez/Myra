using System;
using Microsoft.Xna.Framework;
using Myra.Graphics2D.UI;
using Myra.Graphics2D.UI.Styles;
using Myra.Graphics2D.UI.Virtualization;
using NUnit.Framework;

namespace Myra.Tests.Virtualization
{
	/// <summary>
	/// Covers the extracted scrollbar geometry, including parity with the <see cref="ScrollViewer"/> it was
	/// ported from - that parity is the whole argument for extracting rather than reusing.
	/// </summary>
	[TestFixture]
	public class ScrollBarsTests
	{
		private const int ViewerSize = 200;
		private const int ContentHeight = 1000;

		private static ScrollBars Styled()
		{
			var bars = new ScrollBars();
			bars.ApplyStyle(Stylesheet.Current.ScrollViewerStyle);

			return bars;
		}

		#region Parity with ScrollViewer

		private static ScrollViewer BuildViewer(out Panel content)
		{
			content = new Panel { Width = ViewerSize, Height = ContentHeight };

			var viewer = new ScrollViewer
			{
				Width = ViewerSize,
				Height = ViewerSize,
				HorizontalAlignment = HorizontalAlignment.Left,
				VerticalAlignment = VerticalAlignment.Top,
				Content = content
			};

			var root = new Panel { Width = 400, Height = 400 };
			root.Widgets.Add(viewer);

			var desktop = new Desktop
			{
				BoundsFetcher = () => new Rectangle(0, 0, 400, 400),
				Root = root
			};
			desktop.Render();

			return viewer;
		}

		[TestCase(0)]
		[TestCase(123)]
		[TestCase(800)]
		public void VerticalGeometryMatchesScrollViewer(int position)
		{
			var mouse = new MouseInfo { Position = new Point(-100, -100) };
			var originalGetter = MyraEnvironment.MouseInfoGetter;
			MyraEnvironment.MouseInfoGetter = () => mouse;

			try
			{
				var viewer = BuildViewer(out var content);
				viewer.ScrollPosition = new Point(0, position);
				viewer.Desktop.Render();

				Assert.IsTrue(viewer._verticalScrollingOn, "scene is not wired - the viewer is not scrolling");

				var expectedThumb = viewer._verticalScrollbarThumb;
				expectedThumb.Y += viewer.ThumbPosition.Y;

				var bars = Styled();
				bars.Vertical.Extent = content.Bounds.Height;
				bars.Vertical.Viewport = ViewerSize;
				bars.Vertical.Position = viewer.ScrollPosition.Y;
				bars.Layout(new Rectangle(0, 0, ViewerSize, ViewerSize));

				Assert.AreEqual(viewer._verticalScrollbarFrame, bars.VerticalFrame, "frame geometry diverged");
				Assert.AreEqual(expectedThumb, bars.VerticalThumb, "thumb geometry diverged");
				Assert.AreEqual(viewer.ScrollMaximum.Y, bars.Vertical.Maximum, "scroll maximum diverged");
			}
			finally
			{
				MyraEnvironment.MouseInfoGetter = originalGetter;
			}
		}

		#endregion

		#region Styling

		[Test]
		public void AnUnstyledBarOccupiesNothingAndShowsNothing()
		{
			var bars = new ScrollBars();
			bars.Vertical.Extent = 1000;
			bars.Vertical.Viewport = 200;
			bars.Layout(new Rectangle(0, 0, 200, 200));

			Assert.AreEqual(0, bars.VerticalWidth);
			Assert.AreEqual(0, bars.HorizontalHeight);
			Assert.IsFalse(bars.IsVerticalVisible, "overflow alone is not enough - there is no knob to draw");
			Assert.IsFalse(bars.IsHorizontalVisible);
		}

		[Test]
		public void StylingTakesAllFourImages()
		{
			var bars = Styled();

			Assert.IsNotNull(bars.VerticalKnob);
			Assert.IsNotNull(bars.HorizontalKnob);
			Assert.Greater(bars.VerticalWidth, 0);
			Assert.Greater(bars.HorizontalHeight, 0);
		}

		[Test]
		public void StylingRejectsNull()
		{
			Assert.Throws<ArgumentNullException>(() => new ScrollBars().ApplyStyle(null));
		}

		[Test]
		public void RenderRejectsANullContext()
		{
			Assert.Throws<ArgumentNullException>(() => Styled().Render(null));
		}

		#endregion

		#region Axis state

		[Test]
		public void AnAxisThatFitsIsNotScrollable()
		{
			var axis = new ScrollAxis { Extent = 150, Viewport = 200 };

			Assert.IsFalse(axis.IsScrollable);
			Assert.AreEqual(0, axis.Maximum, "a negative maximum would let the view scroll backwards");
		}

		[Test]
		public void AnExactFitIsNotScrollable()
		{
			var axis = new ScrollAxis { Extent = 200, Viewport = 200 };

			Assert.IsFalse(axis.IsScrollable);
			Assert.AreEqual(0, axis.Maximum);
		}

		[Test]
		public void ContentThatFitsShowsNoBar()
		{
			var bars = Styled();
			bars.Vertical.Extent = 100;
			bars.Vertical.Viewport = 200;
			bars.Layout(new Rectangle(0, 0, 200, 200));

			Assert.IsFalse(bars.IsVerticalVisible);
		}

		#endregion

		#region Thumb geometry

		[Test]
		public void ThumbLengthIsProportionalToTheVisibleShare()
		{
			var bars = Styled();
			bars.Vertical.Extent = 800;
			bars.Vertical.Viewport = 200;
			bars.Layout(new Rectangle(0, 0, 200, 200));

			Assert.AreEqual(50, bars.VerticalThumb.Height, "a quarter of the extent is on screen");
		}

		[Test]
		public void ThumbLengthFloorsAtTheKnobImage()
		{
			var bars = Styled();
			bars.Vertical.Extent = 8_000_000;
			bars.Vertical.Viewport = 200;
			bars.Layout(new Rectangle(0, 0, 200, 200));

			Assert.AreEqual(bars.VerticalKnob.Size.Y, bars.VerticalThumb.Height,
				"a 400k-row extent must still leave something to grab");
		}

		[Test]
		public void TheThumbTravelsTheWholeTrack()
		{
			var bars = Styled();
			bars.Vertical.Extent = 1000;
			bars.Vertical.Viewport = 200;
			bars.Layout(new Rectangle(0, 0, 200, 200));

			bars.Vertical.Position = 0;
			Assert.AreEqual(bars.VerticalFrame.Top, bars.VerticalThumb.Top);

			bars.Vertical.Position = bars.Vertical.Maximum;
			Assert.AreEqual(bars.VerticalFrame.Bottom, bars.VerticalThumb.Bottom,
				"the thumb must reach the end of the track at the last offset");
		}

		[Test]
		public void MovingThePositionNeedsNoFreshLayout()
		{
			var bars = Styled();
			bars.Vertical.Extent = 1000;
			bars.Vertical.Viewport = 200;
			bars.Layout(new Rectangle(0, 0, 200, 200));
			var atStart = bars.VerticalThumb.Top;

			bars.Vertical.Position = 400;

			Assert.Greater(bars.VerticalThumb.Top, atStart);
		}

		[Test]
		public void AnOutOfRangePositionCannotPaintTheThumbOffTheTrack()
		{
			var bars = Styled();
			bars.Vertical.Extent = 1000;
			bars.Vertical.Viewport = 200;
			bars.Layout(new Rectangle(0, 0, 200, 200));

			bars.Vertical.Position = int.MaxValue;
			Assert.AreEqual(bars.VerticalFrame.Bottom, bars.VerticalThumb.Bottom);

			bars.Vertical.Position = -5000;
			Assert.AreEqual(bars.VerticalFrame.Top, bars.VerticalThumb.Top);
		}

		[Test]
		public void EachTrackGivesUpTheCornerToTheOther()
		{
			var bars = Styled();
			bars.Vertical.Extent = 1000;
			bars.Vertical.Viewport = 200;
			bars.Horizontal.Extent = 900;
			bars.Horizontal.Viewport = 200;
			bars.Layout(new Rectangle(0, 0, 200, 200));

			Assert.IsTrue(bars.IsVerticalVisible);
			Assert.IsTrue(bars.IsHorizontalVisible);
			Assert.AreEqual(200 - bars.VerticalWidth, bars.HorizontalFrame.Width);
			Assert.AreEqual(200 - bars.HorizontalHeight, bars.VerticalFrame.Height);
			Assert.IsFalse(bars.VerticalFrame.Intersects(bars.HorizontalFrame), "the bars must not overlap");
		}

		[Test]
		public void ASingleBarTakesTheFullTrack()
		{
			var bars = Styled();
			bars.Vertical.Extent = 1000;
			bars.Vertical.Viewport = 200;
			bars.Layout(new Rectangle(0, 0, 200, 200));

			Assert.AreEqual(200, bars.VerticalFrame.Height);
		}

		[Test]
		public void LayoutSurvivesADegenerateRectangle()
		{
			var bars = Styled();
			bars.Vertical.Extent = 1000;
			bars.Vertical.Viewport = 0;

			Assert.DoesNotThrow(() => bars.Layout(new Rectangle(0, 0, 0, 0)));
			Assert.DoesNotThrow(() => _ = bars.VerticalThumb);
		}

		#endregion

		#region Hit testing and drag

		[Test]
		public void HitTestFindsTheThumbItIsOver()
		{
			var bars = Styled();
			bars.Vertical.Extent = 1000;
			bars.Vertical.Viewport = 200;
			bars.Layout(new Rectangle(0, 0, 200, 200));

			Assert.IsTrue(bars.HitTestThumb(bars.VerticalThumb.Center, out var orientation));
			Assert.AreEqual(Orientation.Vertical, orientation);
		}

		[Test]
		public void HitTestMissesTheTrackBelowTheThumb()
		{
			var bars = Styled();
			bars.Vertical.Extent = 1000;
			bars.Vertical.Viewport = 200;
			bars.Layout(new Rectangle(0, 0, 200, 200));

			var belowThumb = new Point(bars.VerticalFrame.Center.X, bars.VerticalThumb.Bottom + 5);

			Assert.IsFalse(bars.HitTestThumb(belowThumb, out _));
		}

		[Test]
		public void HitTestFindsTheHorizontalThumb()
		{
			var bars = Styled();
			bars.Horizontal.Extent = 900;
			bars.Horizontal.Viewport = 200;
			bars.Layout(new Rectangle(0, 0, 200, 200));

			Assert.IsTrue(bars.HitTestThumb(bars.HorizontalThumb.Center, out var orientation));
			Assert.AreEqual(Orientation.Horizontal, orientation);
		}

		[Test]
		public void AnInvisibleBarIsNeverHit()
		{
			var bars = Styled();
			bars.Vertical.Extent = 100;
			bars.Vertical.Viewport = 200;
			bars.Layout(new Rectangle(0, 0, 200, 200));

			Assert.IsFalse(bars.HitTestThumb(bars.VerticalFrame.Center, out _));
		}

		[Test]
		public void DraggingTheThumbTheWholeTrackScrollsTheWholeExtent()
		{
			var bars = Styled();
			bars.Vertical.Extent = 1000;
			bars.Vertical.Viewport = 200;
			bars.Layout(new Rectangle(0, 0, 200, 200));

			var travel = 200 - bars.VerticalThumb.Height;

			Assert.AreEqual(bars.Vertical.Maximum, bars.ThumbDeltaToScrollDelta(travel, Orientation.Vertical));
			Assert.AreEqual(0, bars.ThumbDeltaToScrollDelta(0, Orientation.Vertical));
		}

		[Test]
		public void DraggingBackwardsScrollsBackwards()
		{
			var bars = Styled();
			bars.Vertical.Extent = 1000;
			bars.Vertical.Viewport = 200;
			bars.Layout(new Rectangle(0, 0, 200, 200));

			Assert.Less(bars.ThumbDeltaToScrollDelta(-10, Orientation.Vertical), 0);
		}

		[Test]
		public void DragConversionSurvivesAVeryLargeExtent()
		{
			// thumbDelta * Maximum overflows int somewhere around a few hundred thousand rows, and the
			// wrap flips the sign - which reads as the thumb snapping to the opposite end mid-drag.
			var bars = Styled();
			bars.Vertical.Extent = 400_000 * 18;
			bars.Vertical.Viewport = 200;
			bars.Layout(new Rectangle(0, 0, 200, 200));

			var down = bars.ThumbDeltaToScrollDelta(300, Orientation.Vertical);
			var up = bars.ThumbDeltaToScrollDelta(-300, Orientation.Vertical);

			Assert.Greater(down, 0, "dragging down must scroll down");
			Assert.Less(up, 0, "dragging up must scroll up");
			Assert.AreEqual(down, -up);
		}

		[Test]
		public void DragConversionNeverDividesByZero()
		{
			var bars = Styled();
			bars.Vertical.Extent = 200;
			bars.Vertical.Viewport = 200;
			bars.Layout(new Rectangle(0, 0, 200, 200));

			Assert.AreEqual(0, bars.ThumbDeltaToScrollDelta(50, Orientation.Vertical),
				"nothing to scroll means no movement, not a crash");
		}

		#endregion
	}
}
