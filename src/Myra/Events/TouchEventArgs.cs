using Myra.Graphics2D.UI;

#if MONOGAME || FNA
using Microsoft.Xna.Framework;
#elif STRIDE
using Stride.Core.Mathematics;
#else
using System.Drawing;
#endif

namespace Myra.Events
{
	/// <summary>Which button (physical or touch-equivalent) produced a touch event.</summary>
	public enum TouchButton
	{
		/// <summary>No button; the event did not come from one.</summary>
		None,

		/// <summary>The left button, and every genuine touch.</summary>
		Left,

		/// <summary>The middle button, or wheel click.</summary>
		Middle,

		/// <summary>The right button.</summary>
		Right
	}

	/// <summary>Carries the position and originating button of a touch down/up event.</summary>
	public sealed class TouchEventArgs : MyraEventArgs
	{
		/// <summary>Where the touch landed, in the receiving widget's local coordinates.</summary>
		public Point Position { get; }

		/// <summary>The button behind the touch, or <see cref="TouchButton.None"/> where none is known.</summary>
		public TouchButton Button { get; }

		/// <summary>
		/// Initializes a new instance of the <see cref="TouchEventArgs"/> class.
		/// </summary>
		/// <param name="position">Where the touch landed, in local coordinates.</param>
		/// <param name="button">The button behind the touch.</param>
		/// <param name="eventType">The event being dispatched; governs <see cref="MyraEventArgs.StopPropagation"/>.</param>
		public TouchEventArgs(Point position, TouchButton button, InputEventType eventType = InputEventType.TouchDown)
			: base(eventType)
		{
			Position = position;
			Button = button;
		}
	}
}
