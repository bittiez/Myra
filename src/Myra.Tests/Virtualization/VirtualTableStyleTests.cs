using Myra.Graphics2D;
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
			Assert.IsNotNull(style.RowStyle);
			Assert.Greater(style.RowStyle.DefaultHeight, 0, "a zero seed row height divides by zero in pool sizing");
			Assert.IsNotNull(style.RowStyle.SelectedBackground);
			Assert.IsNotNull(style.ScrollStyle);
			Assert.IsNotNull(style.ScrollStyle.VerticalScrollKnob);
			Assert.IsNotNull(style.ColumnStyle);
			Assert.IsNotNull(style.ColumnStyle.TextStyle, "data cells have no font without one");
			Assert.IsNotNull(style.HeaderStyle);
			Assert.IsNotNull(style.HeaderStyle.TextStyle);
			Assert.AreNotEqual(default(Thickness), style.HeaderStyle.Padding,
				"header cells need room or their captions sit against the dividers");

			// A caption inset differently from the values beneath it leaves nothing lined up down the
			// column - left-aligned text starts at two different x, right-aligned numbers end at two.
			Assert.AreEqual(style.HeaderStyle.Padding.Left, style.ColumnStyle.Padding.Left,
				"header and cell padding must agree horizontally or the column does not line up");
			Assert.AreEqual(style.HeaderStyle.Padding.Right, style.ColumnStyle.Padding.Right);
		}

		/// <summary>
		/// The pixel values the skin carries, each of which has to differ between the 1x and 2x skins and
		/// so cannot be a constant in the code.
		/// </summary>
		[Test]
		public void TheDefaultSkinCarriesTheTablesPixelMetrics()
		{
			var style = Stylesheet.Current.VirtualTableStyle;

			Assert.IsNotNull(style.SelectionColumnWidth);
			Assert.IsNotNull(style.ResizeHandleWidth);
			Assert.IsNotNull(style.MinColumnWidth);

			// A grouped value is built by the loader through its parameterless constructor, so a parameter
			// default never applies: a skin that states the brush and not the thickness draws nothing.
			Assert.IsNotNull(style.DropIndicator);
			Assert.Greater(style.DropIndicator!.Value.Thickness, 0);
			Assert.IsNotNull(style.DropIndicator!.Value.Brush);
			Assert.Greater(style.HeaderStyle.SortMarkerSpacing, 0,
					"a marker against the caption reads as part of it");
			Assert.IsNotEmpty(style.HeaderStyle.SortMarkerAscending);
			Assert.IsNotEmpty(style.HeaderStyle.SortMarkerDescending);
		}

		/// <summary>
		/// The table's check override speaks the widget's own style, so a skin that differentiates table
		/// boxes says it in the same words the widget reads everywhere else.
		/// </summary>
		[Test]
		public void TheTablesCheckOverrideIsTheBoxesOwnStyle()
		{
			var table = Stylesheet.Current.VirtualTableStyle;

			Assert.IsNotNull(Stylesheet.Current.TriStateCheckBoxStyle, "the skin carries no style for the box");
			Assert.IsNull(table.SelectionCheckStyle, "nothing overrides it by default");
		}

		[Test]
		public void CloningAStylesheetCarriesTheTablesPixelMetrics()
		{
			var clone = Stylesheet.Current.Clone().VirtualTableStyle;

			Assert.AreEqual(Stylesheet.Current.VirtualTableStyle.SelectionColumnWidth, clone.SelectionColumnWidth);
			Assert.AreEqual(Stylesheet.Current.VirtualTableStyle.MinColumnWidth, clone.MinColumnWidth);
			Assert.AreEqual(Stylesheet.Current.VirtualTableStyle.HeaderStyle.SortMarkerSpacing,
				clone.HeaderStyle.SortMarkerSpacing);
		}

		[Test]
		public void CloningAStylesheetCarriesTheVirtualTableStyles()
		{
			var clone = Stylesheet.Current.Clone();

			Assert.IsNotNull(clone.VirtualTableStyle);
			Assert.AreEqual(Stylesheet.Current.VirtualTableStyle.RowStyle.DefaultHeight,
				clone.VirtualTableStyle.RowStyle.DefaultHeight);
			Assert.AreNotSame(Stylesheet.Current.VirtualTableStyle.RowStyle, clone.VirtualTableStyle.RowStyle,
				"a shared style object would let one stylesheet repaint another's tables");
		}
	}
}
