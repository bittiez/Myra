#nullable enable

using System;

namespace Myra.Graphics2D.UI.Virtualization
{
	/// <summary>How a table decides one column's width.</summary>
	public enum ColumnSizingType
	{
		/// <summary>Measure a sample of real cells once and freeze the result.</summary>
		Auto,

		/// <summary>A fixed width given in pixels.</summary>
		Pixels,

		/// <summary>A weighted share of whatever the fixed columns leave.</summary>
		Part,

		/// <summary>All of whatever is left after every other column is paid.</summary>
		Fill
	}

	/// <summary>
	/// Column-width mode plus its one parameter.
	/// <para>
	/// Deliberately not a wrapper over Myra's <c>Proportion</c>: <see cref="ColumnSizingType.Part"/> and
	/// <see cref="ColumnSizingType.Fill"/> are re-declared so width resolution is this widget's own and
	/// carries no dependency on <c>GridLayout</c>'s model. A concrete class rather than a discriminated
	/// hierarchy because markup can instantiate neither an interface nor an abstract base.
	/// </para>
	/// </summary>
	public sealed class ColumnSizing
	{
		/// <summary>Mode to apply.</summary>
		public ColumnSizingType Type { get; set; }

		/// <summary>
		/// Column width for <see cref="ColumnSizingType.Pixels"/>, share weight for
		/// <see cref="ColumnSizingType.Part"/>, sample count for <see cref="ColumnSizingType.Auto"/>
		/// (0 meaning one page), and 0 for <see cref="ColumnSizingType.Fill"/>.
		/// </summary>
		public float Value { get; set; }

		/// <summary>Creates a default sizing: <see cref="ColumnSizingType.Auto"/> over one page.</summary>
		public ColumnSizing()
		{
		}

		/// <summary>Measures real cells to find a width, then freezes it.</summary>
		/// <param name="sampleCount">Rows to measure, or 0 for one page.</param>
		/// <returns>The sizing.</returns>
		/// <exception cref="ArgumentOutOfRangeException"><paramref name="sampleCount"/> is negative.</exception>
		public static ColumnSizing Auto(int sampleCount = 0)
		{
			if (sampleCount < 0)
			{
				throw new ArgumentOutOfRangeException(nameof(sampleCount), sampleCount, "Sample count cannot be negative.");
			}

			return new ColumnSizing { Type = ColumnSizingType.Auto, Value = sampleCount };
		}

		/// <summary>Fixes the column to one width.</summary>
		/// <param name="width">Column width in pixels.</param>
		/// <returns>The sizing.</returns>
		/// <exception cref="ArgumentOutOfRangeException"><paramref name="width"/> is negative.</exception>
		public static ColumnSizing Pixels(int width)
		{
			if (width < 0)
			{
				throw new ArgumentOutOfRangeException(nameof(width), width, "Column width cannot be negative.");
			}

			return new ColumnSizing { Type = ColumnSizingType.Pixels, Value = width };
		}

		/// <summary>Gives the column a weighted share of the space the fixed columns leave.</summary>
		/// <param name="share">Relative weight against the other parts.</param>
		/// <returns>The sizing.</returns>
		/// <exception cref="ArgumentOutOfRangeException"><paramref name="share"/> is not positive.</exception>
		public static ColumnSizing Part(float share)
		{
			if (!(share > 0f))
			{
				throw new ArgumentOutOfRangeException(nameof(share), share, "Part share must be positive.");
			}

			return new ColumnSizing { Type = ColumnSizingType.Part, Value = share };
		}

		/// <summary>
		/// Gives the column everything left once every other column is paid. <see cref="Value"/> stays 0:
		/// a fill column carries no weight, so it never dilutes the <see cref="ColumnSizingType.Part"/>
		/// shares the way <c>GridLayout</c>'s fill proportion does.
		/// </summary>
		/// <returns>The sizing.</returns>
		public static ColumnSizing Fill() => new ColumnSizing { Type = ColumnSizingType.Fill };
	}
}
