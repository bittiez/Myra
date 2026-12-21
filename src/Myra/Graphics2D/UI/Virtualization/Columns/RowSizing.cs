#nullable enable

using System;

namespace Myra.Graphics2D.UI.Virtualization
{
	/// <summary>How a table decides row height.</summary>
	public enum RowSizingType
	{
		/// <summary>Measure a sample of real rows once and share the result.</summary>
		Auto,

		/// <summary>A fixed height given in pixels.</summary>
		Pixels,

		/// <summary>Ask the table's row-height provider per row.</summary>
		PerItem
	}

	/// <summary>
	/// Row-height mode plus its one parameter.
	/// <para>
	/// A concrete class rather than a discriminated hierarchy because markup can instantiate neither an
	/// interface nor an abstract base. The factories are the intended construction path; the
	/// parameterless constructor and settable properties exist for markup.
	/// </para>
	/// </summary>
	public sealed class RowSizing
	{
		/// <summary>Mode to apply.</summary>
		public RowSizingType Type { get; set; }

		/// <summary>
		/// Row height for <see cref="RowSizingType.Pixels"/>, sample count for
		/// <see cref="RowSizingType.Auto"/> (0 meaning one page), smallest row height for
		/// <see cref="RowSizingType.PerItem"/>.
		/// </summary>
		public int Value { get; set; }

		/// <summary>Creates a default sizing: <see cref="RowSizingType.Auto"/> over one page.</summary>
		public RowSizing()
		{
		}

		/// <summary>Measures real rows to find one shared height.</summary>
		/// <param name="sampleCount">Rows to measure, or 0 for one page.</param>
		/// <returns>The sizing.</returns>
		/// <exception cref="ArgumentOutOfRangeException"><paramref name="sampleCount"/> is negative.</exception>
		public static RowSizing Auto(int sampleCount = 0)
		{
			if (sampleCount < 0)
			{
				throw new ArgumentOutOfRangeException(nameof(sampleCount), sampleCount, "Sample count cannot be negative.");
			}

			return new RowSizing { Type = RowSizingType.Auto, Value = sampleCount };
		}

		/// <summary>Fixes every row to one height.</summary>
		/// <param name="height">Row height in pixels.</param>
		/// <returns>The sizing.</returns>
		/// <exception cref="ArgumentOutOfRangeException"><paramref name="height"/> is not positive.</exception>
		public static RowSizing Pixels(int height)
		{
			if (height <= 0)
			{
				throw new ArgumentOutOfRangeException(nameof(height), height, "Row height must be positive.");
			}

			return new RowSizing { Type = RowSizingType.Pixels, Value = height };
		}

		/// <summary>
		/// Takes each row's height from the table's row-height provider, which becomes mandatory.
		/// </summary>
		/// <param name="minRowHeight">Smallest height the provider can return. Worth stating: it is what
		/// bounds the row pool, and a provider that undercuts it has its answer raised to it rather than
		/// leaving the pool too small to fill the viewport. The default of 1 is always safe and sizes the
		/// pool for one row per pixel.</param>
		/// <returns>The sizing.</returns>
		/// <exception cref="ArgumentOutOfRangeException"><paramref name="minRowHeight"/> is not positive.</exception>
		public static RowSizing PerItem(int minRowHeight = 1)
		{
			if (minRowHeight <= 0)
			{
				throw new ArgumentOutOfRangeException(nameof(minRowHeight), minRowHeight,
					"Minimum row height must be positive.");
			}

			return new RowSizing { Type = RowSizingType.PerItem, Value = minRowHeight };
		}
	}
}
