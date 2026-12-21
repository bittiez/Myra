using Microsoft.Xna.Framework;
using Myra.Graphics2D.Brushes;
using Myra.Graphics2D.UI;
using Myra.Graphics2D.UI.Virtualization;
using NUnit.Framework;
using System;
using System.Collections.Generic;

namespace Myra.Tests.Virtualization
{
	/// <summary>
	/// Myra behaviours the virtualized table is built on, which nothing else in the suite covers. They
	/// hold today; these fail loudly if an upstream merge changes one, instead of the table quietly
	/// mis-clipping or thrashing layout.
	/// </summary>
	[TestFixture]
	public class MyraAssumptionsTests
	{
		private Func<MouseInfo> _originalGetter;

		[SetUp]
		public void SetUp()
		{
			_originalGetter = MyraEnvironment.MouseInfoGetter;
		}

		[TearDown]
		public void TearDown()
		{
			MyraEnvironment.MouseInfoGetter = _originalGetter;
		}

		private static Desktop CreateDesktop(Widget root, int width, int height) =>
			new Desktop
			{
				BoundsFetcher = () => new Rectangle(0, 0, width, height),
				Root = root
			};

		private static void ParkMouse()
		{
			var mouse = new MouseInfo { Position = new Point(-100, -100) };
			MyraEnvironment.MouseInfoGetter = () => mouse;
		}

		/// <summary>
		/// A 100x100 clipping panel at (50,50) holding a 100x60 child translated 30px above its top edge,
		/// so screen rows y=20..49 of the child fall outside the clip. This is how a partial first or last
		/// row is drawn: arranged at full height, positioned so part falls out of the scissor rect.
		/// </summary>
		private static Panel BuildClipScene(out Panel clipper, out Panel overflow)
		{
			overflow = new Panel
			{
				Left = 0,
				Top = -30,
				Width = 100,
				Height = 60,
				Background = new SolidBrush(Color.Red)
			};

			clipper = new Panel
			{
				Left = 50,
				Top = 50,
				Width = 100,
				Height = 100,
				ClipToBounds = true,
				Background = new SolidBrush(Color.Blue)
			};
			clipper.Widgets.Add(overflow);

			var root = new Panel
			{
				Width = 200,
				Height = 200,
				Background = new SolidBrush(Color.Lime)
			};
			root.Widgets.Add(clipper);

			return root;
		}

		private static Color[] RenderToPixels(Desktop desktop)
		{
			var device = MyraEnvironment.GraphicsDevice;
			var pixels = new Color[200 * 200];

			using (var target = new Microsoft.Xna.Framework.Graphics.RenderTarget2D(device, 200, 200))
			{
				device.SetRenderTarget(target);
				device.Clear(Color.Black);
				desktop.Render();
				device.SetRenderTarget(null);
				target.GetData(pixels);
			}

			return pixels;
		}

		[Test]
		public void TheScissorClipsAChildArrangedOutsideItsParent()
		{
			ParkMouse();

			var root = BuildClipScene(out _, out _);
			var pixels = RenderToPixels(CreateDesktop(root, 200, 200));

			Assert.Greater(pixels[60 * 200 + 60].R, 200, "the child's visible half did not render");
			Assert.Less(pixels[30 * 200 + 60].R, 60, "the child rendered outside the clipper");
			Assert.Greater(pixels[30 * 200 + 60].G, 100, "the area above the clipper is not the backdrop");
		}

		[Test]
		public void WithoutClippingTheSamePixelIsTheChild()
		{
			// Negative control: the child really does reach that pixel, so the assertion above is not
			// passing for want of anything to clip.
			ParkMouse();

			var wasDisabled = MyraEnvironment.DisableClipping;
			MyraEnvironment.DisableClipping = true;

			try
			{
				var root = BuildClipScene(out _, out _);
				var pixels = RenderToPixels(CreateDesktop(root, 200, 200));

				Assert.Greater(pixels[30 * 200 + 60].R, 200);
			}
			finally
			{
				MyraEnvironment.DisableClipping = wasDisabled;
			}
		}

		[Test]
		public void TheClippedAwayHalfOfAChildDoesNotHitTest()
		{
			// ContainsGlobalPoint tests bounds rather than the scissor rect, so the only thing stopping a
			// clipped row from being clickable is the ancestor clearing ParentContainsMouse. Pool rows are
			// parented to the clipping viewport for exactly this reason.
			var root = BuildClipScene(out var clipper, out var overflow);

			var mouse = new MouseInfo { Position = new Point(60, 30) };
			MyraEnvironment.MouseInfoGetter = () => mouse;

			CreateDesktop(root, 200, 200).Render();

			Assert.IsTrue(overflow.ContainsGlobalPoint(new Point(60, 30)),
				"test is vacuous - the child's bounds do not reach the clipped-away point");
			Assert.IsFalse(clipper.IsMouseInside);
			Assert.IsFalse(overflow.IsMouseInside, "clipped overflow still hit-tests; pixel scrolling is unsafe");
		}

		[Test]
		public void TheVisibleHalfOfAChildStillHitTests()
		{
			var root = BuildClipScene(out _, out var overflow);

			var mouse = new MouseInfo { Position = new Point(60, 60) };
			MyraEnvironment.MouseInfoGetter = () => mouse;

			CreateDesktop(root, 200, 200).Render();

			Assert.IsTrue(overflow.IsMouseInside, "scene is not wired - nothing hit-tests at all");
		}

		[Test]
		public void SuppressInvalidateMeasureTruncatesTheCascade()
		{
			// Label.Text invalidates measure, which walks to the root. The bind loop sets this flag over
			// every rebind; without truncation each cell would dirty the whole desktop layout per tick.
			ParkMouse();

			var cell = new Label { Text = "seed" };
			var row = new CountingPanel();
			row.Widgets.Add(cell);
			var viewport = new CountingPanel();
			viewport.Widgets.Add(row);
			var subject = new CountingPanel();
			subject.Widgets.Add(viewport);
			var above = new CountingPanel();
			above.Widgets.Add(subject);

			CreateDesktop(above, 400, 400).Render();

			above.Count = 0;
			cell.Text = "unsuppressed";
			var reachedAbove = above.Count;

			above.Count = 0;
			viewport.Count = 0;
			row.Count = 0;
			subject.SuppressMeasure = true;
			cell.Text = "suppressed";
			subject.SuppressMeasure = false;

			Assert.AreEqual(1, reachedAbove, "baseline wrong: the cascade never reached above the subject");
			Assert.AreEqual(0, above.Count, "the flag did not truncate the cascade");
			Assert.AreEqual(2, viewport.Count + row.Count,
				"the hops below the subject still run - that residual is the per-rebind cost");
		}

		/// <summary>Container that counts its own measure invalidations and can suppress them.</summary>
		private class CountingPanel : Panel
		{
			public int Count;

			public bool SuppressMeasure
			{
				get => SuppressInvalidateMeasure;
				set => SuppressInvalidateMeasure = value;
			}

			public override void InvalidateMeasure()
			{
				Count++;
				base.InvalidateMeasure();
			}
		}
	}
}
