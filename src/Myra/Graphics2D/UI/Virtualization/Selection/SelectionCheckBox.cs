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

		/// <summary>Opacity of the tick under <see cref="TableSelectionState.Some"/>, absent a styled one.</summary>
		private const float DefaultPartialOpacity = 0.45f;

		private IImage? _uncheckedImage;
		private IImage? _overImage;
		private IImage? _checkedImage;
		private float _partialOpacity = DefaultPartialOpacity;

		#endregion

		#region Public accessors

		/// <summary>How much of the scope this box reports.</summary>
		public TableSelectionState State { get; set; }

		#endregion

		#region Public methods

		/// <summary>
		/// Takes the check art from a style.
		/// </summary>
		/// <param name="style">Style to read, or null to fall back to the stylesheet's check box.</param>
		/// <param name="partialOpacity">
		/// Opacity of the tick under <see cref="TableSelectionState.Some"/>, which is how a partial
		/// selection is told apart from a whole one without a third image. Null keeps the built-in value.
		/// </param>
		public void ApplyCheckStyle(CheckButtonStyle? style, float? partialOpacity)
		{
			var imageStyle = (style ?? Stylesheet.Current?.CheckBoxStyle)?.ImageStyle;

			_uncheckedImage = imageStyle?.Image;
			_overImage = imageStyle?.OverImage;
			_checkedImage = imageStyle?.PressedImage;
			_partialOpacity = partialOpacity ?? DefaultPartialOpacity;

			// A check box frame is a background in Myra's own style and an image in others, so both are
			// taken. The hover state comes with it: Widget swaps to OverBackground on its own while the
			// mouse is inside, and the over image is drawn here for the same reason.
			Background = imageStyle?.Background;
			OverBackground = imageStyle?.OverBackground;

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

			var frame = IsMouseInside ? _overImage ?? _uncheckedImage : _uncheckedImage;
			frame?.Draw(context, bounds, Color.White * context.Opacity);

			if (State == TableSelectionState.None)
			{
				return;
			}

			var opacity = State == TableSelectionState.All ? 1f : _partialOpacity;
			_checkedImage?.Draw(context, bounds, Color.White * (context.Opacity * opacity));
		}

		#endregion

		#region Protected methods

		/// <inheritdoc />
		protected override Point InternalMeasure(Point availableSize)
		{
			var unchecked_ = _uncheckedImage?.Size ?? Point.Zero;
			var over = _overImage?.Size ?? Point.Zero;
			var checked_ = _checkedImage?.Size ?? Point.Zero;
			var width = System.Math.Max(System.Math.Max(unchecked_.X, over.X), checked_.X);
			var height = System.Math.Max(System.Math.Max(unchecked_.Y, over.Y), checked_.Y);

			return new Point(
				width > 0 ? width : FallbackSizePx,
				height > 0 ? height : FallbackSizePx);
		}

		#endregion
	}
}
