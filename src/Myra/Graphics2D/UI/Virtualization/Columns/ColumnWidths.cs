#nullable enable

using System;
using System.Collections.Generic;

namespace Myra.Graphics2D.UI.Virtualization
{
	/// <summary>
	/// Resolves column widths for one layout pass.
	/// <para>
	/// The ordering is <c>GridLayout.Measure</c>'s, which is already correct: fixed columns first, then
	/// weighted shares of what is left, then fill takes the remainder. The two places it deviates are
	/// deliberate - a fill column contributes no weight to the share total, and every fill column is paid
	/// rather than only the first.
	/// </para>
	/// </summary>
	/// <summary>One column's optional width bounds, in pixels.</summary>
	internal readonly struct ColumnBounds
	{
		private readonly int? _min;
		private readonly int? _max;

		public ColumnBounds(int? min, int? max)
		{
			_min = min;
			_max = max;
		}

		/// <summary>Confines a resolved width to these bounds.</summary>
		/// <param name="width">Width to confine.</param>
		/// <returns>The confined width, never negative.</returns>
		public int Clamp(int width)
		{
			if (_max != null && width > _max.Value)
			{
				width = _max.Value;
			}

			if (_min != null && width < _min.Value)
			{
				width = _min.Value;
			}

			return width < 0 ? 0 : width;
		}
	}

	internal static class ColumnWidths
	{
		/// <summary>Resolves widths into a caller-owned array.</summary>
		/// <param name="sizings">Each column's width mode, in column order.</param>
		/// <param name="autoWidths">Sampled width per column, read only for
		/// <see cref="ColumnSizingType.Auto"/> columns.</param>
		/// <param name="availableWidth">Width the table has to give out.</param>
		/// <param name="widths">Receives the resolved widths. Must be at least as long as
		/// <paramref name="sizings"/>.</param>
		/// <returns>Total resolved width, which exceeds <paramref name="availableWidth"/> when the fixed
		/// columns alone overflow it.</returns>
		/// <exception cref="ArgumentNullException">Any argument is null.</exception>
		/// <exception cref="ArgumentException"><paramref name="widths"/> or <paramref name="autoWidths"/>
		/// is shorter than <paramref name="sizings"/>.</exception>
		public static int Resolve(IReadOnlyList<ColumnSizing> sizings, IReadOnlyList<int> autoWidths,
			int availableWidth, int[] widths, IReadOnlyList<ColumnBounds>? bounds = null)
		{
			if (sizings == null)
			{
				throw new ArgumentNullException(nameof(sizings));
			}

			if (autoWidths == null)
			{
				throw new ArgumentNullException(nameof(autoWidths));
			}

			if (widths == null)
			{
				throw new ArgumentNullException(nameof(widths));
			}

			if (widths.Length < sizings.Count)
			{
				throw new ArgumentException("Width array is shorter than the column list.", nameof(widths));
			}

			if (autoWidths.Count < sizings.Count)
			{
				throw new ArgumentException("Auto width array is shorter than the column list.", nameof(autoWidths));
			}

			var fixedWidth = ResolveFixed(sizings, autoWidths, widths);
			var remaining = availableWidth - fixedWidth;
			if (remaining < 0)
			{
				remaining = 0;
			}

			remaining -= ResolveParts(sizings, remaining, widths);
			ResolveFills(sizings, remaining, widths);

			var total = 0;
			for (var i = 0; i < sizings.Count; i++)
			{
				if (bounds != null && i < bounds.Count)
				{
					widths[i] = bounds[i].Clamp(widths[i]);
				}

				total += widths[i];
			}

			return total;
		}

		/// <summary>Pays the columns whose width does not depend on what is left over.</summary>
		/// <returns>Their total width.</returns>
		private static int ResolveFixed(IReadOnlyList<ColumnSizing> sizings, IReadOnlyList<int> autoWidths,
			int[] widths)
		{
			var total = 0;

			for (var i = 0; i < sizings.Count; i++)
			{
				var width = sizings[i].Type switch
				{
					ColumnSizingType.Pixels => (int)sizings[i].Value,
					ColumnSizingType.Auto => autoWidths[i],
					_ => 0
				};

				if (width < 0)
				{
					width = 0;
				}

				widths[i] = width;
				total += width;
			}

			return total;
		}

		/// <summary>Splits the leftover space between weighted columns.</summary>
		/// <returns>How much of it they took.</returns>
		private static int ResolveParts(IReadOnlyList<ColumnSizing> sizings, int remaining, int[] widths)
		{
			var totalPart = 0f;
			for (var i = 0; i < sizings.Count; i++)
			{
				if (sizings[i].Type == ColumnSizingType.Part)
				{
					totalPart += sizings[i].Value;
				}
			}

			if (!(totalPart > 0f) || remaining <= 0)
			{
				return 0;
			}

			var taken = 0;
			for (var i = 0; i < sizings.Count; i++)
			{
				if (sizings[i].Type != ColumnSizingType.Part)
				{
					continue;
				}

				var width = (int)(sizings[i].Value * remaining / totalPart);
				widths[i] = width;
				taken += width;
			}

			return taken;
		}

		/// <summary>
		/// Splits whatever is still unclaimed between the fill columns, evenly, with the rounding
		/// remainder going to the last of them so the widths add up exactly.
		/// </summary>
		private static void ResolveFills(IReadOnlyList<ColumnSizing> sizings, int remaining, int[] widths)
		{
			var lastFill = -1;
			var fillCount = 0;

			for (var i = 0; i < sizings.Count; i++)
			{
				if (sizings[i].Type == ColumnSizingType.Fill)
				{
					lastFill = i;
					fillCount++;
				}
			}

			if (fillCount == 0 || remaining <= 0)
			{
				return;
			}

			var share = remaining / fillCount;
			for (var i = 0; i < sizings.Count; i++)
			{
				if (sizings[i].Type == ColumnSizingType.Fill)
				{
					widths[i] = i == lastFill ? remaining - share * (fillCount - 1) : share;
				}
			}
		}
	}
}
