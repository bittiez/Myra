#nullable enable

using System;
using FontStashSharp.RichText;

namespace Myra.Graphics2D.UI.Virtualization
{
	/// <summary>
	/// Single-line text column. Cells neither wrap nor grow, so every row keeps the same height and
	/// over-long values ellipsize instead.
	/// </summary>
	/// <typeparam name="T">Row type the column reads.</typeparam>
	public sealed class TextColumn<T> : TableColumn<T, string>
	{
		/// <summary>
		/// Comparison this column's text tests use when a call site does not name one. Case sensitivity
		/// belongs to the data in a column - a display name and a hex identifier reasonably differ - and
		/// settling it here keeps every clause self-describing.
		/// </summary>
		public StringComparison Comparison { get; set; }

		/// <summary>Creates a text column.</summary>
		/// <param name="header">Text shown in the header row.</param>
		/// <param name="accessor">Reads the cell text out of a row.</param>
		/// <param name="sizing">Width mode, or null for <see cref="ColumnSizing.Auto()"/>.</param>
		/// <param name="remoteKey">Remote column name, or null for an in-memory-only column.</param>
		/// <param name="comparison">Default comparison for this column's text tests.</param>
		/// <exception cref="ArgumentNullException"><paramref name="header"/> or <paramref name="accessor"/> is null.</exception>
		public TextColumn(string header, Func<T, string> accessor,
			ColumnSizing? sizing = null, string? remoteKey = null,
			StringComparison comparison = StringComparison.OrdinalIgnoreCase)
			: base(header, accessor, sizing, remoteKey)
		{
			Comparison = comparison;
		}

		/// <summary>Clause matching rows whose text contains a value.</summary>
		/// <param name="value">Text to look for.</param>
		/// <param name="comparison">Comparison to use, or null for the column's own.</param>
		/// <returns>The clause.</returns>
		/// <exception cref="ArgumentNullException"><paramref name="value"/> is null.</exception>
		public FilterClause<T> Contains(string value, StringComparison? comparison = null) =>
			new TextClause<T>(this, TextOp.Contains, value, comparison ?? Comparison);

		/// <summary>Clause matching rows whose text begins with a value.</summary>
		/// <param name="value">Text to look for.</param>
		/// <param name="comparison">Comparison to use, or null for the column's own.</param>
		/// <returns>The clause.</returns>
		/// <exception cref="ArgumentNullException"><paramref name="value"/> is null.</exception>
		public FilterClause<T> StartsWith(string value, StringComparison? comparison = null) =>
			new TextClause<T>(this, TextOp.StartsWith, value, comparison ?? Comparison);

		/// <summary>Clause matching rows whose text ends with a value.</summary>
		/// <param name="value">Text to look for.</param>
		/// <param name="comparison">Comparison to use, or null for the column's own.</param>
		/// <returns>The clause.</returns>
		/// <exception cref="ArgumentNullException"><paramref name="value"/> is null.</exception>
		public FilterClause<T> EndsWith(string value, StringComparison? comparison = null) =>
			new TextClause<T>(this, TextOp.EndsWith, value, comparison ?? Comparison);

		/// <summary>
		/// Clause matching rows whose text is <paramref name="value"/> in full, under the column's
		/// <see cref="Comparison"/>. Overrides the base so that a text column has one equality, not an
		/// ordinal one inherited next to a comparison-aware one.
		/// </summary>
		/// <param name="value">Text to match.</param>
		/// <returns>The clause.</returns>
		/// <exception cref="ArgumentNullException"><paramref name="value"/> is null.</exception>
		public override FilterClause<T> Equal(string value) =>
			new TextClause<T>(this, TextOp.Equals, value, Comparison);

		/// <summary>Clause matching rows whose text is <paramref name="value"/> in full.</summary>
		/// <param name="value">Text to match.</param>
		/// <param name="comparison">Comparison to use.</param>
		/// <returns>The clause.</returns>
		/// <exception cref="ArgumentNullException"><paramref name="value"/> is null.</exception>
		public FilterClause<T> Equal(string value, StringComparison comparison) =>
			new TextClause<T>(this, TextOp.Equals, value, comparison);

		/// <summary>
		/// Clause matching rows whose text is anything but <paramref name="value"/>, under the column's
		/// <see cref="Comparison"/>.
		/// </summary>
		/// <param name="value">Text to exclude.</param>
		/// <returns>The clause.</returns>
		/// <exception cref="ArgumentNullException"><paramref name="value"/> is null.</exception>
		public override FilterClause<T> NotEqual(string value) => !Equal(value);

		/// <summary>Clause matching rows whose text is anything but <paramref name="value"/>.</summary>
		/// <param name="value">Text to exclude.</param>
		/// <param name="comparison">Comparison to use.</param>
		/// <returns>The clause.</returns>
		/// <exception cref="ArgumentNullException"><paramref name="value"/> is null.</exception>
		public FilterClause<T> NotEqual(string value, StringComparison comparison) =>
			!Equal(value, comparison);

		/// <inheritdoc />
		public override Widget CreateCell() =>
			new Label
			{
				Wrap = false,
				AutoEllipsisMethod = AutoEllipsisMethod.Character,
				ClipToBounds = true,
				VerticalAlignment = VerticalAlignment.Center
			};

		/// <inheritdoc />
		public override void Bind(Widget cell, T item) => ((Label)cell).Text = Accessor(item);

		/// <inheritdoc />
		public override void BindPlaceholder(Widget cell) => ((Label)cell).Text = PlaceholderText;
	}
}
