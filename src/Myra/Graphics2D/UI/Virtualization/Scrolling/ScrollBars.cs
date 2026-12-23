#nullable enable

using System;
using Microsoft.Xna.Framework;
using Myra.Graphics2D.UI.Styles;

namespace Myra.Graphics2D.UI.Virtualization
{
	/// <summary>
	/// Scrollbar geometry and painting, driven by plain numbers rather than by a content widget.
	/// <para>
	/// Does not seam into <see cref="ScrollViewer"/> and does not refactor it: a scroll viewer scrolls by
	/// pushing its content's <c>Left</c>/<c>Top</c> negative and hands that content its own full measured
	/// size, which is exactly what a virtualized table cannot do. The geometry here is ported from it, the
	/// mechanism is not.
	/// </para>
	/// <para>
	/// Drag handling and wheel handling stay with the owner, which is the only thing that can clamp a
	/// position and trigger a relayout. This class answers questions; it changes nothing.
	/// </para>
	/// </summary>
	public sealed class ScrollBars
	{
		private Rectangle _verticalThumb;
		private Rectangle _horizontalThumb;
		private int _verticalThumbMaximum = 1;
		private int _horizontalThumbMaximum = 1;

		/// <summary>Vertical axis, which for a table is the row extent.</summary>
		public ScrollAxis Vertical { get; } = new ScrollAxis();

		/// <summary>Horizontal axis, which for a table is the total column width.</summary>
		public ScrollAxis Horizontal { get; } = new ScrollAxis();

		/// <summary>Image painted behind the horizontal thumb.</summary>
		public IImage? HorizontalBackground { get; set; }

		/// <summary>Image painted as the horizontal thumb. Its size sets the minimum thumb length.</summary>
		public IImage? HorizontalKnob { get; set; }

		/// <summary>Image painted behind the vertical thumb.</summary>
		public IImage? VerticalBackground { get; set; }

		/// <summary>Image painted as the vertical thumb. Its size sets the minimum thumb length.</summary>
		public IImage? VerticalKnob { get; set; }

		/// <summary>Width the vertical bar occupies, from the style images. Zero when unstyled.</summary>
		public int VerticalWidth => Math.Max(VerticalBackground?.Size.X ?? 0, VerticalKnob?.Size.X ?? 0);

		/// <summary>Height the horizontal bar occupies, from the style images. Zero when unstyled.</summary>
		public int HorizontalHeight => Math.Max(HorizontalBackground?.Size.Y ?? 0, HorizontalKnob?.Size.Y ?? 0);

		/// <summary>Whether the vertical bar is shown, which needs both overflow and a knob to draw.</summary>
		public bool IsVerticalVisible => Vertical.IsScrollable && VerticalWidth > 0;

		/// <summary>Whether the horizontal bar is shown, which needs both overflow and a knob to draw.</summary>
		public bool IsHorizontalVisible => Horizontal.IsScrollable && HorizontalHeight > 0;

		/// <summary>Track the vertical thumb slides along. Valid after <see cref="Layout"/>.</summary>
		public Rectangle VerticalFrame { get; private set; }

		/// <summary>Track the horizontal thumb slides along. Valid after <see cref="Layout"/>.</summary>
		public Rectangle HorizontalFrame { get; private set; }

		/// <summary>
		/// Vertical thumb, already offset for <see cref="ScrollAxis.Position"/>, so moving the view needs
		/// no fresh <see cref="Layout"/>.
		/// </summary>
		public Rectangle VerticalThumb
		{
			get
			{
				var thumb = _verticalThumb;
				thumb.Y += ThumbOffset(Vertical, _verticalThumbMaximum);

				return thumb;
			}
		}

		/// <summary>
		/// Horizontal thumb, already offset for <see cref="ScrollAxis.Position"/>, so moving the view needs
		/// no fresh <see cref="Layout"/>.
		/// </summary>
		public Rectangle HorizontalThumb
		{
			get
			{
				var thumb = _horizontalThumb;
				thumb.X += ThumbOffset(Horizontal, _horizontalThumbMaximum);

				return thumb;
			}
		}

		/// <summary>
		/// Recomputes both tracks and both thumbs. Call whenever the bounds or either axis's extent or
		/// viewport changes; a changed position alone does not need it.
		/// </summary>
		/// <param name="bounds">Widget rectangle the bars sit inside, in the owner's local coordinates.</param>
		public void Layout(Rectangle bounds)
		{
			var verticalWidth = IsVerticalVisible ? VerticalWidth : 0;
			var horizontalHeight = IsHorizontalVisible ? HorizontalHeight : 0;

			// Each track gives up the far end to the other bar's gutter, so they never overlap in the corner.
			var horizontalTrack = bounds.Width - verticalWidth;
			var verticalTrack = bounds.Height - horizontalHeight;

			HorizontalFrame = new Rectangle(bounds.Left, bounds.Bottom - horizontalHeight,
				horizontalTrack, horizontalHeight);

			_horizontalThumb = new Rectangle(bounds.Left, bounds.Bottom - horizontalHeight,
				ThumbLength(horizontalTrack, Horizontal, HorizontalKnob?.Size.X ?? 0),
				HorizontalKnob?.Size.Y ?? 0);

			VerticalFrame = new Rectangle(bounds.Right - verticalWidth, bounds.Top,
				verticalWidth, verticalTrack);

			_verticalThumb = new Rectangle(bounds.Right - verticalWidth, bounds.Top,
				VerticalKnob?.Size.X ?? 0,
				ThumbLength(verticalTrack, Vertical, VerticalKnob?.Size.Y ?? 0));

			_horizontalThumbMaximum = TrackTravel(horizontalTrack, _horizontalThumb.Width);
			_verticalThumbMaximum = TrackTravel(verticalTrack, _verticalThumb.Height);
		}

		/// <summary>Finds which thumb, if either, a point falls on.</summary>
		/// <param name="localPoint">Point in the owner's local coordinates.</param>
		/// <param name="orientation">Axis the point hit, meaningful only when this returns true.</param>
		/// <returns>True when the point is on a visible thumb.</returns>
		public bool HitTestThumb(Point localPoint, out Orientation orientation)
		{
			if (IsVerticalVisible && VerticalThumb.Contains(localPoint))
			{
				orientation = Orientation.Vertical;

				return true;
			}

			if (IsHorizontalVisible && HorizontalThumb.Contains(localPoint))
			{
				orientation = Orientation.Horizontal;

				return true;
			}

			orientation = Orientation.Vertical;

			return false;
		}

		/// <summary>Converts a thumb drag in pixels into a change in <see cref="ScrollAxis.Position"/>.</summary>
		/// <param name="thumbDelta">How far the thumb was dragged, in pixels.</param>
		/// <param name="orientation">Axis being dragged.</param>
		/// <returns>The position delta. The caller still has to clamp the result.</returns>
		public int ThumbDeltaToScrollDelta(int thumbDelta, Orientation orientation)
		{
			var axis = orientation == Orientation.Vertical ? Vertical : Horizontal;
			var travel = orientation == Orientation.Vertical ? _verticalThumbMaximum : _horizontalThumbMaximum;

			// Widened: a 400k-row extent times a few hundred pixels of drag overflows int, and the wrap
			// flips the sign - which reads as the thumb snapping to the opposite end.
			return (int)((long)thumbDelta * axis.Maximum / travel);
		}

		/// <summary>Paints both bars. Draws nothing for an axis that is not overflowing.</summary>
		/// <param name="context">Context to draw into.</param>
		/// <exception cref="ArgumentNullException"><paramref name="context"/> is null.</exception>
		public void Render(RenderContext context)
		{
			if (context == null)
			{
				throw new ArgumentNullException(nameof(context));
			}

			if (IsHorizontalVisible)
			{
				HorizontalBackground?.Draw(context, HorizontalFrame);
				HorizontalKnob?.Draw(context, HorizontalThumb);
			}

			if (IsVerticalVisible)
			{
				VerticalBackground?.Draw(context, VerticalFrame);
				VerticalKnob?.Draw(context, VerticalThumb);
			}
		}

		/// <summary>Takes the four scrollbar images from a style.</summary>
		/// <param name="style">Style to read.</param>
		/// <exception cref="ArgumentNullException"><paramref name="style"/> is null.</exception>
		public void ApplyStyle(ScrollViewerStyle style)
		{
			if (style == null)
			{
				throw new ArgumentNullException(nameof(style));
			}

			HorizontalBackground = style.HorizontalScrollBackground;
			HorizontalKnob = style.HorizontalScrollKnob;
			VerticalBackground = style.VerticalScrollBackground;
			VerticalKnob = style.VerticalScrollKnob;
		}

		/// <summary>
		/// Thumb length proportional to how much of the extent is on screen, floored at the knob image so a
		/// very long extent still leaves something to grab.
		/// </summary>
		/// <param name="track">Length of the track.</param>
		/// <param name="axis">Axis being measured.</param>
		/// <param name="knobLength">Natural length of the knob image.</param>
		/// <returns>The thumb length.</returns>
		private static int ThumbLength(int track, ScrollAxis axis, int knobLength)
		{
			if (track <= 0)
			{
				return knobLength;
			}

			var extent = axis.Extent <= 0 ? 1 : axis.Extent;
			var proportional = (int)((long)track * axis.Viewport / extent);

			if (proportional > track)
			{
				proportional = track;
			}

			return Math.Max(knobLength, proportional);
		}

		/// <summary>How far a thumb can slide, never zero so the position mapping cannot divide by it.</summary>
		/// <param name="track">Length of the track.</param>
		/// <param name="thumbLength">Length of the thumb.</param>
		/// <returns>The travel distance, at least 1.</returns>
		private static int TrackTravel(int track, int thumbLength)
		{
			var travel = track - thumbLength;

			return travel <= 0 ? 1 : travel;
		}

		/// <summary>
		/// Where along its travel the thumb sits. Clamped rather than trusting
		/// <see cref="ScrollAxis.Position"/>, so an owner mid-drag cannot paint a thumb off the end of its
		/// own track.
		/// </summary>
		/// <param name="axis">Axis being positioned.</param>
		/// <param name="travel">How far the thumb can slide.</param>
		/// <returns>The offset from the start of the track.</returns>
		private static int ThumbOffset(ScrollAxis axis, int travel)
		{
			var maximum = axis.Maximum;
			if (maximum <= 0)
			{
				return 0;
			}

			var position = axis.Position;
			if (position <= 0)
			{
				return 0;
			}

			return position >= maximum ? travel : (int)((long)position * travel / maximum);
		}
	}
}
