using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Myra.Graphics2D;
using Myra.Graphics2D.Brushes;
using Myra.Graphics2D.UI;
using Myra.Graphics2D.UI.Styles;
using NUnit.Framework;

namespace Myra.Tests
{
	/// <summary>The chip set's membership and the events it raises, measured without a desktop.</summary>
	[TestFixture]
	public class ChipSetTests
	{
		private static ChipSet<string> SetWith(params string[] values)
		{
			var set = new ChipSet<string>();
			foreach (var value in values)
				set.Add(value);

			return set;
		}

		/// <summary>
		/// A chip under a skin that defines one. The style reaches the chip's own widgets, and the base
		/// constructor applies it before any constructor body here runs - so this is where a chip built
		/// from its parts rather than from field initializers comes apart.
		/// </summary>
		[Test]
		public void AChipBuildsUnderAStyleThatReachesItsParts()
		{
			Stylesheet sheet = Stylesheet.Current;
			ChipStyle? previous = sheet.ChipStyles.TryGetValue(Stylesheet.DefaultStyleName, out ChipStyle? found) ? found : null;

			sheet.ChipStyle = new ChipStyle
			{
				Background = new SolidBrush(Color.Orange),
				Padding = new Thickness(6, 2),
				CloseColor = Color.White * 0.65f,
				LabelStyle = new LabelStyle { Font = sheet.LabelStyle.Font, TextColor = Color.White },
				CloseButtonStyle = new ButtonStyle { Padding = new Thickness(2) }
			};

			try
			{
				var set = new ChipSet<string>();
				set.Add("System");

				var chip = (Chip)set.Widgets[0];
				set.Arrange(new Rectangle(0, 0, 200, 60));

				Assert.That(chip.Label.Text, Is.EqualTo("System"));
				Assert.That(chip.ActualBounds.Width, Is.GreaterThan(0));
				Assert.That(chip.ActualBounds.Height, Is.GreaterThan(0));
			}
			finally
			{
				if (previous == null)
				{
					sheet.ChipStyles.Remove(Stylesheet.DefaultStyleName);
				}
				else
				{
					sheet.ChipStyle = previous;
				}
			}
		}

		[Test]
		public void AddingPutsOneChipPerValue()
		{
			var set = SetWith("alpha", "beta");

			Assert.That(set.Count, Is.EqualTo(2));
			Assert.That(set.Widgets.Count, Is.EqualTo(2));
			Assert.That(set.Values, Is.EqualTo(new List<string> { "alpha", "beta" }));
		}

		[Test]
		public void AddingTheSameValueTwiceChangesNothing()
		{
			var set = SetWith("alpha");

			Assert.That(set.Add("alpha"), Is.False);
			Assert.That(set.Widgets.Count, Is.EqualTo(1));
		}

		[Test]
		public void TheChipCaptionComesFromTheTextSelector()
		{
			var set = new ChipSet<int> { TextSelector = value => $"#{value}" };
			set.Add(7);

			Assert.That(((Chip)set.Widgets[0]).Text, Is.EqualTo("#7"));
		}

		[Test]
		public void AssigningTheTextSelectorRecaptionsWhatIsAlreadyThere()
		{
			var set = new ChipSet<int>();
			set.Add(7);
			set.TextSelector = value => $"#{value}";

			Assert.That(((Chip)set.Widgets[0]).Text, Is.EqualTo("#7"));
		}

		[Test]
		public void AChipsCloseButtonTakesItsValueOff()
		{
			var set = SetWith("alpha", "beta");
			var chip = (Chip)set.Widgets[0];

			chip.CloseButton!.DoClick();

			Assert.That(set.Values, Is.EqualTo(new List<string> { "beta" }));
			Assert.That(set.Widgets.Count, Is.EqualTo(1));
		}

		[Test]
		public void RemovingRaisesTheChangeOnce()
		{
			var set = SetWith("alpha", "beta");
			var raised = 0;
			set.ValuesChanged += (sender, args) => raised++;

			set.Remove("alpha");

			Assert.That(raised, Is.EqualTo(1));
		}

		[Test]
		public void ClearingRaisesTheChangeOnceForTheWholeSet()
		{
			var set = SetWith("alpha", "beta", "gamma");
			var raised = 0;
			set.ValuesChanged += (sender, args) => raised++;

			Assert.That(set.Clear(), Is.True);
			Assert.That(raised, Is.EqualTo(1));
			Assert.That(set.Count, Is.EqualTo(0));
		}

		[Test]
		public void ClearingAnEmptySetRaisesNothing()
		{
			var set = new ChipSet<string>();
			var raised = 0;
			set.ValuesChanged += (sender, args) => raised++;

			Assert.That(set.Clear(), Is.False);
			Assert.That(raised, Is.EqualTo(0));
		}

		[Test]
		public void SeedingFillsTheSetWithoutRaisingTheChange()
		{
			var set = new ChipSet<string>();
			var raised = 0;
			set.ValuesChanged += (sender, args) => raised++;

			set.Seed(new[] { "alpha", "beta" });

			Assert.That(set.Count, Is.EqualTo(2));
			Assert.That(raised, Is.EqualTo(0));
		}

		[Test]
		public void AChipThatCannotBeClosedShowsNoButton()
		{
			var chip = new Chip { Text = "alpha", Closable = false };

			Assert.That(chip.CloseButton, Is.Null);
			Assert.That(chip.Widgets.Count, Is.EqualTo(1));
		}
	}
}
