#nullable enable

using System.Collections;
using System.ComponentModel;
using Myra.Events;
using Myra.Graphics2D.UI.Styles;

namespace Myra.Graphics2D.UI
{
	/// <summary>
	/// One value, shown as a caption with a button that takes it off - the token a multi-value field is
	/// built from. Lay several out in a <see cref="WrapPanel"/>, or let <see cref="ChipSet{T}"/> do it.
	/// <para>
	/// Removal is a request, not an act: <see cref="Closed"/> fires and the chip stays where it is. What
	/// owns the value decides what happens to it, the chip being a view of a set it does not hold.
	/// </para>
	/// </summary>
	public class Chip : HorizontalStackPanel
	{
		private const int DEFAULT_SPACING = 4;

		/// <summary>
		/// Built here rather than in the constructor body: the base constructor applies the style, which
		/// reaches these, and it runs before any constructor body of this class does.
		/// </summary>
		private readonly Label _label = new Label
		{
			Wrap = false,
			VerticalAlignment = VerticalAlignment.Center
		};

		private readonly ChipCross _cross = new ChipCross
		{
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center
		};

		private readonly Button _closeButton = new Button
		{
			VerticalAlignment = VerticalAlignment.Center
		};

		private bool _closable = true;

		/// <summary>Gets or sets the caption.</summary>
		[Category("Appearance")]
		public string Text
		{
			get => _label.Text;
			set => _label.Text = value;
		}

		/// <summary>
		/// Gets or sets whether the chip shows its close button. Default is true; false leaves a chip that
		/// reads as a value without offering a way off.
		/// </summary>
		[Category("Behavior")]
		[DefaultValue(true)]
		public bool Closable
		{
			get => _closable;

			set
			{
				if (value == _closable)
				{
					return;
				}

				_closable = value;
				SyncCloseButton();
			}
		}

		/// <summary>Gets the caption widget, for a caller styling it beyond what the style carries.</summary>
		[Browsable(false)]
		public Label Label => _label;

		/// <summary>Gets the close button, or null while <see cref="Closable"/> is false.</summary>
		[Browsable(false)]
		public Button? CloseButton => _closable ? _closeButton : null;

		/// <summary>Occurs when the close button is pressed. The chip does not remove itself.</summary>
		public event MyraEventHandler? Closed;

		/// <summary>
		/// Initializes a new instance of the <see cref="Chip"/> class with the specified stylesheet and
		/// style.
		/// </summary>
		/// <param name="stylesheet">The stylesheet to use for applying the style.</param>
		/// <param name="styleName">The name of the style to apply to the chip.</param>
		public Chip(Stylesheet stylesheet, string styleName = Stylesheet.DefaultStyleName)
			: base(stylesheet, styleName)
		{
			Spacing = DEFAULT_SPACING;

			_closeButton.Content = _cross;
			_closeButton.Click += (sender, args) => Closed?.Invoke(this, args);

			Widgets.Add(_label);
			SyncCloseButton();

			// The caption takes whatever width the chip has beyond its content, which pins the close
			// button to the trailing edge rather than leaving it halfway along a chip given room to spare.
			SetProportionType(_label, ProportionType.Fill);
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="Chip"/> class. The one string argument is a style
		/// name, as it is on every other widget - set <see cref="Text"/> for the caption.
		/// </summary>
		/// <param name="styleName">The name of the style to apply to the chip.</param>
		public Chip(string styleName = Stylesheet.DefaultStyleName) : this(Stylesheet.Current, styleName)
		{
		}

		/// <summary>Applies a chip style to this chip.</summary>
		/// <param name="style">The style to apply. Null does nothing.</param>
		public void ApplyChipStyle(ChipStyle? style)
		{
			if (style == null)
			{
				return;
			}

			ApplyWidgetStyle(style);

			_cross.Color = style.CloseColor;

			if (style.LabelStyle != null)
			{
				_label.ApplyLabelStyle(style.LabelStyle);
			}

			if (style.CloseButtonStyle != null)
			{
				_closeButton.ApplyButtonStyle(style.CloseButtonStyle);
			}
		}

		/// <inheritdoc />
		protected override void ApplyStyle(WidgetStyle style) => ApplyChipStyle(style as ChipStyle);

		internal override IDictionary GetStylesDictionary(Stylesheet stylesheet) => stylesheet.ChipStyles;

		/// <summary>
		/// A skin need not define a chip style; the chip then draws as a bare caption and button, which is
		/// the same bargain the layout containers make.
		/// </summary>
		internal override bool CanStyleBeNull => true;

		/// <summary>Adds or removes the close button to match <see cref="Closable"/>.</summary>
		private void SyncCloseButton()
		{
			if (_closable)
			{
				if (!Widgets.Contains(_closeButton))
				{
					Widgets.Add(_closeButton);
				}

				return;
			}

			Widgets.Remove(_closeButton);
		}
	}
}
