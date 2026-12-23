#nullable enable

using Microsoft.Xna.Framework;
using Myra.Graphics2D.UI.Styles;

namespace Myra.Graphics2D.UI.Virtualization
{
	/// <summary>
	/// A check box with three states, for the header's select-all and for a row's own mark.
	/// <para>
	/// Not a <see cref="CheckButton"/>: that widget swaps between exactly two images and has no third
	/// state to render. This draws the same two skin images directly, so it inherits whatever check art
	/// the stylesheet already carries and needs none of its own.
	/// </para>
	/// </summary>
	internal sealed class SelectionCheckBox : Widget
	{
		#region Private members

		/// <summary>Stands in when no style has reached the widget, so an unstyled table still hit-tests.</summary>
		private const int FallbackSizePx = 12;

		private IImage? _uncheckedImage;
		private IImage? _checkedImage;

		#endregion

		#region Public accessors

		/// <summary>How much of the scope this box reports.</summary>
		public TableSelectionState State { get; set; }

		/// <summary>
		/// Opacity of the tick under <see cref="TableSelectionState.Some"/>, which is how a partial
		/// selection is told apart from a whole one without a third image.
		/// </summary>
		public float PartialOpacity { get; set; } = 0.45f;

		#endregion

		#region Public methods

		/// <summary>
		/// Takes the check art from a style.
		/// </summary>
		/// <param name="style">Style to read, or null to fall back to the stylesheet's check box.</param>
		public void ApplyCheckStyle(CheckButtonStyle? style)
		{
			var imageStyle = (style ?? Stylesheet.Current?.CheckBoxStyle)?.ImageStyle;

			_uncheckedImage = imageStyle?.Image;
			_checkedImage = imageStyle?.PressedImage;

			InvalidateMeasure();
		}

		/// <inheritdoc />
		public override void InternalRender(RenderContext context)
		{
			var bounds = ActualBounds;
			if (bounds.Width <= 0 || bounds.Height <= 0)
			{
				return;
			}

			_uncheckedImage?.Draw(context, bounds, Color.White * context.Opacity);

			if (State == TableSelectionState.None)
			{
				return;
			}

			var opacity = State == TableSelectionState.All ? 1f : PartialOpacity;
			_checkedImage?.Draw(context, bounds, Color.White * (context.Opacity * opacity));
		}

		#endregion

		#region Protected methods

		/// <inheritdoc />
		protected override Point InternalMeasure(Point availableSize)
		{
			var unchecked_ = _uncheckedImage?.Size ?? Point.Zero;
			var checked_ = _checkedImage?.Size ?? Point.Zero;
			var width = System.Math.Max(unchecked_.X, checked_.X);
			var height = System.Math.Max(unchecked_.Y, checked_.Y);

			return new Point(
				width > 0 ? width : FallbackSizePx,
				height > 0 ? height : FallbackSizePx);
		}

		#endregion
	}
}
