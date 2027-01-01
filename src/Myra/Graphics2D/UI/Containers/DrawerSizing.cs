#nullable enable

using System;

namespace Myra.Graphics2D.UI
{
	/// <summary>How a <see cref="Drawer"/> decides the size of its open pane.</summary>
	public enum DrawerSizingType
	{
		/// <summary>Whatever the content measures.</summary>
		Auto,

		/// <summary>A fixed size given in pixels.</summary>
		Pixels,

		/// <summary>A share of the space the parent offers.</summary>
		Fraction
	}

	/// <summary>
	/// Drawer pane-size mode plus its one parameter.
	/// <para>
	/// A concrete class rather than a discriminated hierarchy because markup can instantiate neither an
	/// interface nor an abstract base. The factories are the intended construction path; the parameterless
	/// constructor and settable properties exist for markup.
	/// </para>
	/// </summary>
	public sealed class DrawerSizing
	{
		/// <summary>Mode to apply.</summary>
		public DrawerSizingType Type { get; set; }

		/// <summary>
		/// Pane size for <see cref="DrawerSizingType.Pixels"/>, share of the offered space for
		/// <see cref="DrawerSizingType.Fraction"/>, and 0 for <see cref="DrawerSizingType.Auto"/>.
		/// </summary>
		public float Value { get; set; }

		/// <summary>Creates a default sizing: <see cref="DrawerSizingType.Auto"/>.</summary>
		public DrawerSizing()
		{
		}

		/// <summary>Sizes the pane to its content.</summary>
		/// <returns>The sizing.</returns>
		public static DrawerSizing Auto() => new DrawerSizing { Type = DrawerSizingType.Auto };

		/// <summary>Fixes the pane to one size.</summary>
		/// <param name="size">Pane size in pixels, along the axis <see cref="Drawer.Placement"/> opens on.</param>
		/// <returns>The sizing.</returns>
		/// <exception cref="ArgumentOutOfRangeException"><paramref name="size"/> is negative.</exception>
		public static DrawerSizing Pixels(int size)
		{
			if (size < 0)
			{
				throw new ArgumentOutOfRangeException(nameof(size), size, "Pane size cannot be negative.");
			}

			return new DrawerSizing { Type = DrawerSizingType.Pixels, Value = size };
		}

		/// <summary>
		/// Gives the pane a share of the space its parent offers - <c>0.3f</c> for a third of the window it
		/// sits in. The share is of what the parent passes down at measure, which for a stack panel holding
		/// the drawer at the default <see cref="ProportionType.Auto"/> is the panel's own size.
		/// <para>
		/// The share is resolved again at arrange, against the cell the measured share won - a smaller
		/// offer, and so a smaller share. Give a fractionally sized drawer a stretched alignment, which
		/// fills that cell rather than re-measuring into it.
		/// </para>
		/// </summary>
		/// <param name="fraction">Share of the offered space, between 0 and 1.</param>
		/// <returns>The sizing.</returns>
		/// <exception cref="ArgumentOutOfRangeException"><paramref name="fraction"/> is outside 0 to 1.</exception>
		public static DrawerSizing Fraction(float fraction)
		{
			if (!(fraction >= 0f) || fraction > 1f)
			{
				throw new ArgumentOutOfRangeException(nameof(fraction), fraction, "Fraction must be between 0 and 1.");
			}

			return new DrawerSizing { Type = DrawerSizingType.Fraction, Value = fraction };
		}
	}
}
