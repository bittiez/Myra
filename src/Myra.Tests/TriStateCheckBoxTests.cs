using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Myra.Events;
using Myra.Graphics2D;
using Myra.Graphics2D.TextureAtlases;
using Myra.Graphics2D.UI;
using Myra.Graphics2D.UI.Styles;
using NUnit.Framework;

namespace Myra.Tests
{
	/// <summary>
	/// The three-state check box on its own, with no table in sight. The drawing assertions are pixel
	/// readbacks, since a state that is configured but never drawn is the failure worth catching.
	/// </summary>
	[TestFixture]
	public class TriStateCheckBoxTests
	{
		private const int Size = 20;

		private static IImage Art(Color color)
		{
			var texture = new Texture2D(MyraEnvironment.GraphicsDevice, Size, Size);
			var pixels = new Color[Size * Size];

			for (var i = 0; i < pixels.Length; i++)
			{
				pixels[i] = color;
			}

			texture.SetData(pixels);

			return new TextureRegion(texture);
		}

		/// <summary>A box carrying art of its own, so nothing here depends on the shipped skin.</summary>
		private static TriStateCheckBox MakeBox(Color unchecked_, Color checked_) =>
			new TriStateCheckBox
			{
				UncheckedImage = Art(unchecked_),
				CheckedImage = Art(checked_)
			};

		private static Color Render(TriStateCheckBox box)
		{
			var desktop = new Desktop
			{
				BoundsFetcher = () => new Rectangle(0, 0, Size, Size),
				Root = box
			};

			var device = MyraEnvironment.GraphicsDevice;
			var pixels = new Color[Size * Size];

			using (var target = new RenderTarget2D(device, Size, Size))
			{
				device.SetRenderTarget(target);
				device.Clear(Color.Black);
				desktop.Render();
				device.SetRenderTarget(null);
				target.GetData(pixels);
			}

			return pixels[Size / 2 * Size + Size / 2];
		}

		[Test]
		public void TheThreeStatesDrawDifferently()
		{
			var box = MakeBox(Color.Blue, Color.Red);

			box.State = CheckState.Unchecked;
			var off = Render(box);

			box.State = CheckState.Checked;
			var on = Render(box);

			box.State = CheckState.Indeterminate;
			var between = Render(box);

			Assert.AreNotEqual(off, on);
			Assert.AreNotEqual(off, between, "the third state drew as nothing");
			Assert.AreNotEqual(on, between, "the third state is not told from a whole one");
		}

		/// <summary>
		/// Absent art of its own, the third state is the checked art drawn faintly - a two-state skin has
		/// no third image to offer, which is every skin Myra ships.
		/// </summary>
		[Test]
		public void TheThirdStateFallsBackToTheCheckedArt()
		{
			var box = MakeBox(Color.Black, Color.White);
			box.IndeterminateOpacity = 0.5f;
			box.State = CheckState.Indeterminate;

			var between = Render(box);

			Assert.Greater(between.R, 60, "the checked art was not drawn at all");
			Assert.Less(between.R, 200, "it was drawn at full strength, so the states read alike");
		}

		[Test]
		public void TheThirdStateUsesItsOwnArtWhenThereIsSome()
		{
			var box = MakeBox(Color.Black, Color.White);
			box.IndeterminateImage = Art(Color.Lime);
			box.IndeterminateOpacity = 1f;
			box.State = CheckState.Indeterminate;

			var between = Render(box);

			Assert.Greater(between.G, 180);
			Assert.Less(between.R, 70, "the checked art was drawn instead of its own");
		}

		[Test]
		public void ItSizesItselfToTheLargestArtItHas()
		{
			var box = MakeBox(Color.Blue, Color.Red);

			Assert.AreEqual(new Point(Size, Size), box.Measure(new Point(1000, 1000)));
		}

		/// <summary>A box built with nothing looks like the stylesheet's own check box.</summary>
		[Test]
		public void ItTakesTheStylesheetsCheckArtOnItsOwn()
		{
			var box = new TriStateCheckBox();
			var skin = Stylesheet.Current.CheckBoxStyle.ImageStyle;

			Assert.AreSame(skin.Image, box.UncheckedImage);
			Assert.AreSame(skin.PressedImage, box.CheckedImage);
			Assert.AreSame(skin.OverBackground, box.OverBackground, "nothing would react to the pointer");
		}

		/// <summary>
		/// The fallback keeps the style name it was asked for, rather than dropping to the default one.
		/// </summary>
		[Test]
		public void TheFallbackStaysOnTheNameItWasAskedFor()
		{
			var skin = Stylesheet.Current.Clone();
			var named = Art(Color.Lime);

			skin.TriStateCheckBoxStyles.Clear();
			skin.CheckBoxStyles["small"] = new CheckButtonStyle
			{
				ImageStyle = new ImageStyle { PressedImage = named }
			};

			var box = new TriStateCheckBox(skin, "small");

			Assert.AreSame(named, box.CheckedImage, "the box fell back to the default style instead");
		}

		/// <summary>Its own style is taken whole, states named for themselves.</summary>
		[Test]
		public void ItsOwnStyleIsTakenWhole()
		{
			var box = new TriStateCheckBox();
			var dash = Art(Color.Lime);

			box.TakeArtFrom(new TriStateCheckBoxStyle
			{
				UncheckedImage = Art(Color.Blue),
				CheckedImage = Art(Color.Red),
				IndeterminateImage = dash,
				IndeterminateOpacity = 1f
			});

			Assert.AreSame(dash, box.IndeterminateImage);
			Assert.AreEqual(1f, box.IndeterminateOpacity);
		}

		/// <summary>
		/// A skin with nothing to say about this widget hands over its check box art instead - one style
		/// or the other, never a mixture.
		/// </summary>
		[Test]
		public void ASkinWithoutOneLeavesTheBoxOnItsCheckBoxStyle()
		{
			var skin = Stylesheet.Current.Clone();
			skin.TriStateCheckBoxStyles.Clear();

			var box = new TriStateCheckBox(skin);
			var checkBox = skin.CheckBoxStyle.ImageStyle;

			Assert.AreSame(checkBox.PressedImage, box.CheckedImage);
			Assert.AreSame(checkBox.Background, box.Background);
		}

		[Test]
		public void AChangedStateIsReportedOnceWithBothStates()
		{
			var box = new TriStateCheckBox();
			var changes = 0;
			ValueChangedEventArgs<CheckState> last = null;

			box.StateChanged += (_, args) =>
			{
				changes++;
				last = args;
			};

			box.State = CheckState.Checked;
			box.State = CheckState.Checked;
			box.IsChecked = null;

			Assert.AreEqual(2, changes, "a state that did not move was reported anyway");
			Assert.AreEqual(CheckState.Checked, last.OldValue, "the state it left");
			Assert.AreEqual(CheckState.Indeterminate, last.NewValue, "the state it took");
			Assert.AreEqual(CheckState.Indeterminate, box.State);
		}


		[Test]
		public void IsCheckedSaysTheSameThingAsState()
		{
			var box = new TriStateCheckBox();

			Assert.IsFalse(box.IsChecked);

			box.State = CheckState.Checked;
			Assert.IsTrue(box.IsChecked);

			box.State = CheckState.Indeterminate;
			Assert.IsNull(box.IsChecked, "the third state is the one with no answer");
		}

		[Test]
		public void AClickMovesToTheNextState()
		{
			var box = new TriStateCheckBox();

			box.OnTouchUp();
			Assert.AreEqual(CheckState.Checked, box.State);

			box.OnTouchUp();
			Assert.AreEqual(CheckState.Unchecked, box.State, "the third state is not a user's to ask for");

			box.CyclesIndeterminate = true;
			box.OnTouchUp();
			box.OnTouchUp();
			Assert.AreEqual(CheckState.Indeterminate, box.State, "and is, when the box says so");
		}

		[Test]
		public void AHostCanKeepTheClicksForItself()
		{
			var box = new TriStateCheckBox { ToggleOnClick = false };

			box.OnTouchUp();

			Assert.AreEqual(CheckState.Unchecked, box.State);
		}
	}
}
