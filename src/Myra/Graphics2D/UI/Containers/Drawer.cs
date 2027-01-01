#nullable enable

using System;
using System.Collections;
using System.ComponentModel;
using Myra.Attributes;
using Myra.Events;
using Myra.Graphics2D.UI.Styles;
using Myra.Utility;

#if MONOGAME || FNA
using Microsoft.Xna.Framework;
#elif STRIDE
using Stride.Core.Mathematics;
#else
using System.Drawing;
#endif

namespace Myra.Graphics2D.UI
{
	/// <summary>Which edge a <see cref="Drawer"/> opens from.</summary>
	public enum DrawerPlacement
	{
		/// <summary>Opens rightwards from the left edge.</summary>
		Left,

		/// <summary>Opens leftwards from the right edge.</summary>
		Right,

		/// <summary>Opens downwards from the top edge.</summary>
		Top,

		/// <summary>Opens upwards from the bottom edge.</summary>
		Bottom
	}

	/// <summary>
	/// A panel that collapses to nothing and reopens, sized independently of its content.
	/// <para>
	/// Holds state and size only; it renders no toggle of its own - see <see cref="DrawerHandle"/> for one,
	/// or drive <see cref="IsOpen"/> from anything else. Closed, the drawer measures zero along the axis
	/// <see cref="Placement"/> opens on, so whatever shares that space takes the room back.
	/// </para>
	/// </summary>
	public class Drawer : ContentControl
	{
		private readonly SingleItemLayout<Widget> _layout;
		private DrawerSizing _size = DrawerSizing.Auto();
		private DrawerPlacement _placement = DrawerPlacement.Left;
		private DrawerSizing? _maxSize;
		private DrawerSizing? _minSize;
		private bool _isOpen = true;

		/// <summary>Gets or sets the widget the drawer shows when open.</summary>
		[Browsable(false)]
		[Content]
		public override Widget Content
		{
			get => _layout.Child;
			set => _layout.Child = value;
		}

		/// <summary>Gets or sets the edge the drawer opens from. Default is <see cref="DrawerPlacement.Left"/>.</summary>
		[Category("Behavior")]
		[DefaultValue(DrawerPlacement.Left)]
		public DrawerPlacement Placement
		{
			get => _placement;

			set
			{
				if (value == _placement)
				{
					return;
				}

				_placement = value;
				InvalidateMeasure();
			}
		}

		/// <summary>
		/// Gets or sets how the open pane is sized along the axis <see cref="Placement"/> opens on. Never
		/// null; assigning null restores <see cref="DrawerSizing.Auto"/>.
		/// </summary>
		[Browsable(false)]
		public DrawerSizing Size
		{
			get => _size;

			set
			{
				_size = value ?? DrawerSizing.Auto();
				InvalidateMeasure();
			}
		}

		/// <summary>
		/// Gets or sets the cap on <see cref="Size"/>, or null for none. Capped, the content is arranged
		/// into what is left and reflows; content that cannot reflow - one with a fixed
		/// <see cref="Widget.Width"/> - is clipped instead.
		/// </summary>
		/// <remarks>
		/// The cap lives here rather than on the content's own <see cref="Widget.MaxWidth"/>, which bounds
		/// measurement but not the arranged size, so a pane over its cap would still be laid out full width.
		/// </remarks>
		[Browsable(false)]
		public DrawerSizing? MaxSize
		{
			get => _maxSize;

			set
			{
				_maxSize = value;
				InvalidateMeasure();
			}
		}

		/// <summary>
		/// Gets or sets the floor under <see cref="Size"/>, or null for none. Applied after
		/// <see cref="MaxSize"/>, so a floor above the cap wins and the pane keeps a usable width in a
		/// window too narrow to grant one - which is the point of having it.
		/// </summary>
		[Browsable(false)]
		public DrawerSizing? MinSize
		{
			get => _minSize;

			set
			{
				_minSize = value;
				InvalidateMeasure();
			}
		}

		/// <summary>Gets or sets whether the pane is showing. Default is true.</summary>
		[Category("Behavior")]
		[DefaultValue(true)]
		public bool IsOpen
		{
			get => _isOpen;

			set
			{
				if (value == _isOpen)
				{
					return;
				}

				_isOpen = value;
				InvalidateMeasure();

				var ev = value ? Opened : Closed;
				ev?.Invoke(this, MyraEventArgs.Empty);
			}
		}

		/// <summary>Occurs once the pane has opened.</summary>
		public event MyraEventHandler? Opened;

		/// <summary>Occurs once the pane has closed.</summary>
		public event MyraEventHandler? Closed;

		/// <summary>Whether <see cref="Placement"/> opens along the horizontal axis.</summary>
		private bool IsHorizontal =>
			_placement == DrawerPlacement.Left || _placement == DrawerPlacement.Right;

		/// <summary>
		/// Initializes a new instance of the <see cref="Drawer"/> class, open, with the specified stylesheet
		/// and style.
		/// </summary>
		/// <param name="stylesheet">The stylesheet to use for applying the style.</param>
		/// <param name="styleName">The name of the style to apply to the drawer.</param>
		public Drawer(Stylesheet stylesheet, string styleName = Stylesheet.DefaultStyleName)
		{
			_layout = new SingleItemLayout<Widget>(this);
			ChildrenLayout = _layout;

			// Content that cannot reflow into a capped pane has to be cut off rather than spill over it.
			ClipToBounds = true;

			SetStyle(stylesheet, styleName);
		}

		/// <summary>Initializes a new instance of the <see cref="Drawer"/> class, open.</summary>
		/// <param name="styleName">The name of the style to apply to the drawer.</param>
		public Drawer(string styleName = Stylesheet.DefaultStyleName)
			: this(Stylesheet.Current, styleName)
		{
		}

		/// <summary>Opens the pane if it is closed, closes it if it is open.</summary>
		public void Toggle() => IsOpen = !IsOpen;

		/// <inheritdoc />
		public override void InternalRender(RenderContext context)
		{
			if (!_isOpen)
			{
				return;
			}

			base.InternalRender(context);
		}

		/// <inheritdoc />
		/// <remarks>
		/// The frame is the drawer's own, from the style rather than from the content, so a closed drawer
		/// would hold a strip of padding and border open where the pane had been.
		/// </remarks>
		protected override bool IsCollapsed => !_isOpen || Content == null;

		/// <inheritdoc />
		protected override Point InternalMeasure(Point availableSize)
		{
			if (!_isOpen || Content == null)
			{
				return Mathematics.PointZero;
			}

			var contentSize = Content.Measure(availableSize);
			var offered = IsHorizontal ? availableSize.X : availableSize.Y;
			var along = Resolve(_size, offered, contentSize);

			if (_maxSize != null)
			{
				along = Math.Min(along, Resolve(_maxSize, offered, contentSize));
			}

			if (_minSize != null)
			{
				along = Math.Max(along, Resolve(_minSize, offered, contentSize));
			}

			return IsHorizontal
				? new Point(along, contentSize.Y)
				: new Point(contentSize.X, along);
		}

		/// <param name="sizing">Mode to resolve.</param>
		/// <param name="offered">Space the parent offered along the opening axis.</param>
		/// <param name="contentSize">What the content measured.</param>
		/// <returns>The size in pixels, never negative.</returns>
		private int Resolve(DrawerSizing sizing, int offered, Point contentSize)
		{
			switch (sizing.Type)
			{
				case DrawerSizingType.Pixels:
					return Math.Max(0, (int)sizing.Value);

				case DrawerSizingType.Fraction:
					return Math.Max(0, (int)(Math.Max(0, offered) * sizing.Value));

				default:
					return Math.Max(0, IsHorizontal ? contentSize.X : contentSize.Y);
			}
		}

		internal override IDictionary GetStylesDictionary(Stylesheet stylesheet) => stylesheet.DrawerStyles;

		/// <summary>
		/// A skin need not define a drawer style; the drawer paints nothing of its own without one, which is
		/// the same bargain the layout containers make.
		/// </summary>
		internal override bool CanStyleBeNull => true;
	}
}
