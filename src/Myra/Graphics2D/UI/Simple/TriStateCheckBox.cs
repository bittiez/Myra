#nullable enable

using System.Collections;
using Microsoft.Xna.Framework;
using Myra.Events;
using Myra.Graphics2D.UI.Styles;

namespace Myra.Graphics2D.UI
{
	/// <summary>What a <see cref="TriStateCheckBox" /> is reporting.</summary>
	public enum CheckState
	{
		/// <summary>Nothing in scope is checked.</summary>
		Unchecked,

		/// <summary>Some of what is in scope is checked, and some is not.</summary>
		Indeterminate,

		/// <summary>Everything in scope is checked.</summary>
		Checked
	}

	/// <summary>
	///     A check box with three states.
	///     <para>
	///         Not a <see cref="CheckButton" />: that widget swaps between exactly two images, and it owns its own
	///         clicks. This one only draws - whoever hosts it decides what a click means, which is what lets a
	///         table make a whole column the hit target for the box inside it.
	///     </para>
	///     <para>
	///         The art is the four image properties here, taken from the stylesheet's check box on construction
	///         and overridable one at a time. No two-state style carries a third image, so
	///         <see cref="IndeterminateImage" /> is usually left unset and that state falls back to
	///         <see cref="CheckedImage" />; either way it is drawn at <see cref="IndeterminateOpacity" />.
	///     </para>
	/// </summary>
	public class TriStateCheckBox : Widget
	{
		#region Public events

		/// <summary>Occurs when <see cref="State" /> changes, carrying the state it left and the one it took.</summary>
		public event MyraEventHandler<ValueChangedEventArgs<CheckState>>? StateChanged;

		#endregion

		#region Private members

		/// <summary>Stands in when the box has no art at all, so it still hit-tests.</summary>
		private const int FallbackSizePx = 12;

		private CheckState _state;
		private IImage? _uncheckedImage;
		private IImage? _overImage;
		private IImage? _checkedImage;
		private IImage? _indeterminateImage;

		#endregion

		#region Public accessors

		/// <summary>What the box reports.</summary>
		public CheckState State
		{
			get => _state;

			set
			{
				if (_state == value)
				{
					return;
				}

				var previous = _state;
				_state = value;
				StateChanged?.Invoke(this, new ValueChangedEventArgs<CheckState>(previous, value));
			}
		}

		/// <summary>The frame, drawn under every state.</summary>
		public IImage? UncheckedImage
		{
			get => _uncheckedImage;
			set => SetArt(ref _uncheckedImage, value);
		}

		/// <summary>The frame while the pointer is inside. Null keeps <see cref="UncheckedImage" />.</summary>
		public IImage? OverImage
		{
			get => _overImage;
			set => SetArt(ref _overImage, value);
		}

		/// <summary>The mark, for <see cref="CheckState.Checked" />.</summary>
		public IImage? CheckedImage
		{
			get => _checkedImage;
			set => SetArt(ref _checkedImage, value);
		}

		/// <summary>
		///     The mark for <see cref="CheckState.Indeterminate" />. Null falls back to
		///     <see cref="CheckedImage" />, which is what a two-state skin leaves one with.
		/// </summary>
		public IImage? IndeterminateImage
		{
			get => _indeterminateImage;
			set => SetArt(ref _indeterminateImage, value);
		}

		/// <summary>
		///     How strongly the <see cref="CheckState.Indeterminate" /> mark is drawn, whichever image that
		///     is. Faint by default, which is what tells the state from a whole one when it is the checked
		///     mark being reused; art of its own usually wants this at 1.
		/// </summary>
		public float IndeterminateOpacity { get; set; } = 0.45f;

		/// <summary>
		///     <see cref="State" /> as a nullable bool, where null is
		///     <see cref="CheckState.Indeterminate" /> - the shape a data binding usually wants.
		/// </summary>
		public bool? IsChecked
		{
			get => _state switch
			{
				CheckState.Checked => true,
				CheckState.Unchecked => false,
				_ => null
			};

			set => State = value switch
			{
				true => CheckState.Checked,
				false => CheckState.Unchecked,
				_ => CheckState.Indeterminate
			};
		}

		/// <summary>Whether clicking the box moves it to the next state.</summary>
		/// <remarks>
		///     Off for a box whose host owns the clicks - a table makes a whole column the hit target, and a
		///     box that also toggled would act on the same click twice.
		/// </remarks>
		public bool ToggleOnClick { get; set; } = true;

		/// <summary>
		///     Whether <see cref="CheckState.Indeterminate" /> is part of what a click cycles through. Off
		///     leaves it a state only the host can set, which is the usual arrangement: it says something
		///     about a scope rather than something a user asked for.
		/// </summary>
		public bool CyclesIndeterminate { get; set; }

		#endregion

		#region Ctor

		/// <summary>Creates a box styled from a stylesheet.</summary>
		/// <param name="stylesheet">Stylesheet to take the check art from.</param>
		/// <param name="styleName">Style to apply.</param>
		public TriStateCheckBox(Stylesheet stylesheet, string styleName = Stylesheet.DefaultStyleName)
		{
			SetStyle(stylesheet, styleName);

			// Only where the skin has nothing for this widget: one written before it existed still
			// produces a box that looks like every other check box in it, under the same style name.
			if (stylesheet != null && !stylesheet.TriStateCheckBoxStyles.ContainsKey(styleName))
			{
				stylesheet.CheckBoxStyles.TryGetValue(styleName, out var checkBox);
				TakeArtFrom(checkBox ?? stylesheet.CheckBoxStyle);
			}
		}

		/// <summary>Creates a box styled from the current stylesheet.</summary>
		/// <param name="styleName">Style to apply.</param>
		public TriStateCheckBox(string styleName = Stylesheet.DefaultStyleName)
			: this(Stylesheet.Current, styleName)
		{
		}

		#endregion

		#region Public methods

		/// <summary>Moves to the state a click would move to, whether or not one was clicked.</summary>
		public void Toggle() => State = Next(_state);

		/// <inheritdoc />
		public override void OnTouchUp()
		{
			base.OnTouchUp();

			if (ToggleOnClick)
			{
				Toggle();
			}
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

			if (_state == CheckState.Unchecked)
			{
				return;
			}

			var indeterminate = _state == CheckState.Indeterminate;
			var mark = indeterminate ? _indeterminateImage ?? _checkedImage : _checkedImage;
			var opacity = indeterminate ? IndeterminateOpacity : 1f;

			mark?.Draw(context, bounds, Color.White * (context.Opacity * opacity));
		}

		#endregion

		#region Protected methods

		/// <inheritdoc />
		protected override void ApplyStyle(WidgetStyle style)
		{
			base.ApplyStyle(style);
			TakeArtFrom(style as TriStateCheckBoxStyle);
		}

		/// <inheritdoc />
		/// <remarks>
		///     The largest art it has. A subclass drawing something of its own has to say how big that is,
		///     since nothing here will know.
		/// </remarks>
		protected override Point InternalMeasure(Point availableSize)
		{
			var size = Point.Zero;

			size = GrownToFit(size, _uncheckedImage);
			size = GrownToFit(size, _overImage);
			size = GrownToFit(size, _checkedImage);
			size = GrownToFit(size, _indeterminateImage);

			return new Point(
				size.X > 0 ? size.X : FallbackSizePx,
				size.Y > 0 ? size.Y : FallbackSizePx);
		}

		#endregion

		#region Internal methods

		/// <inheritdoc />
		internal override IDictionary GetStylesDictionary(Stylesheet stylesheet) =>
			stylesheet.TriStateCheckBoxStyles;

		/// <inheritdoc />
		/// <remarks>A skin saying nothing about this widget is answered by its check box style.</remarks>
		internal override bool CanStyleBeNull => true;

		/// <summary>
		/// Takes the art a two-state check box wears, for a skin carrying no style of this widget's own.
		/// </summary>
		/// <param name="style">Style to read, or null for the stylesheet's own check box.</param>
		/// <remarks>
		/// The frame is a background in Myra's check box style and an image in others, so both are taken.
		/// The hover state comes with it: <see cref="Widget"/> swaps to
		/// <see cref="Widget.OverBackground"/> on its own while the mouse is inside. A check box has no
		/// third state, so that one is left to <see cref="IndeterminateOpacity"/>.
		/// </remarks>
		/// <summary>Takes the art this widget's own style carries.</summary>
		/// <param name="style">Style to read. Null leaves the box as it is.</param>
		internal void TakeArtFrom(TriStateCheckBoxStyle? style)
		{
			if (style == null)
			{
				return;
			}

			UncheckedImage = style.UncheckedImage;
			OverImage = style.OverImage;
			CheckedImage = style.CheckedImage;
			IndeterminateImage = style.IndeterminateImage;

			if (style.IndeterminateOpacity is { } opacity)
			{
				IndeterminateOpacity = opacity;
			}
		}

		internal void TakeArtFrom(CheckButtonStyle? style)
		{
			var imageStyle = (style ?? Stylesheet.Current?.CheckBoxStyle)?.ImageStyle;
			if (imageStyle == null)
			{
				return;
			}

			UncheckedImage = imageStyle.Image;
			OverImage = imageStyle.OverImage;
			CheckedImage = imageStyle.PressedImage;
			Background = imageStyle.Background;
			OverBackground = imageStyle.OverBackground;
		}

		#endregion

		#region Private methods

		/// <summary>Stores a piece of art and re-measures, since the box is sized by what it draws.</summary>
		/// <param name="field">Backing field.</param>
		/// <param name="value">Art to store.</param>
		private void SetArt(ref IImage? field, IImage? value)
		{
			if (ReferenceEquals(field, value))
			{
				return;
			}

			field = value;
			InvalidateMeasure();
		}

		/// <summary>The state after one.</summary>
		/// <param name="state">State to move on from.</param>
		/// <returns>The next state.</returns>
		private CheckState Next(CheckState state)
		{
			if (!CyclesIndeterminate)
			{
				return state == CheckState.Checked ? CheckState.Unchecked : CheckState.Checked;
			}

			return state switch
			{
				CheckState.Unchecked => CheckState.Checked,
				CheckState.Checked => CheckState.Indeterminate,
				_ => CheckState.Unchecked
			};
		}

		/// <summary>Grows a size until a piece of art fits inside it.</summary>
		/// <param name="size">Size so far.</param>
		/// <param name="image">Art to fit, or null.</param>
		/// <returns>The grown size.</returns>
		private static Point GrownToFit(Point size, IImage? image)
		{
			if (image == null)
			{
				return size;
			}

			var art = image.Size;

			return new Point(
				art.X > size.X ? art.X : size.X,
				art.Y > size.Y ? art.Y : size.Y);
		}

		#endregion
	}
}
