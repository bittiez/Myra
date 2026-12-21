using Myra.Graphics2D.UI.Styles;
using NUnit.Framework;

namespace Myra.Tests.Virtualization
{
	/// <summary>
	/// Confirms the default skins actually carry a virtual-table style. Without one,
	/// <c>Widget.GetStyle</c> throws out of the table's constructor rather than at first paint.
	/// </summary>
	[TestFixture]
	public class VirtualTableStyleTests
	{
		[Test]
		public void TheDefaultSkinCarriesAVirtualTableStyle()
		{
			var style = Stylesheet.Current.VirtualTableStyle;

			Assert.IsNotNull(style, "no VirtualTableStyles entry in the default skin");
			Assert.Greater(style.DefaultRowHeight, 0, "a zero seed row height divides by zero in pool sizing");
			Assert.IsNotNull(style.ScrollStyle);
			Assert.IsNotNull(style.ScrollStyle.VerticalScrollKnob);
			Assert.IsNotNull(style.TextCellStyle);
			Assert.IsNotNull(style.HeaderStyle);
			Assert.IsNotNull(style.SelectionBackground);
		}

		[Test]
		public void CloningAStylesheetCarriesTheVirtualTableStyles()
		{
			var clone = Stylesheet.Current.Clone();

			Assert.IsNotNull(clone.VirtualTableStyle);
			Assert.AreEqual(Stylesheet.Current.VirtualTableStyle.DefaultRowHeight,
				clone.VirtualTableStyle.DefaultRowHeight);
		}
	}
}
