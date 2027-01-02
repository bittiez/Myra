#nullable enable

using System;
using System.Collections.Generic;
using FontStashSharp.RichText;

namespace Myra.Graphics2D.UI.Virtualization
{
	/// <summary>
	/// Single-line text column. Cells neither wrap nor grow, so every row keeps the same height and
	/// over-long values ellipsize instead.
	/// </summary>
	/// <typeparam name="T">Row type the column reads.</typeparam>
	/// <remarks>
	/// Open so a column that draws its text differently - coloured per row, say - can be one of these
	/// rather than merely resembling one: text filtering, free-text search and
	/// <see cref="Comparison"/> all key off this type.
	/// </remarks>
	public class TextColumn<T> : TableColumn<T, string>
	{
		/// <summary>
		/// Comparison this column's text tests use when a call site does not name one. Case sensitivity
		/// belongs to the data in a column - a display name and a hex identifier reasonably differ - and
		/// settling it here keeps every clause self-describing.
		/// </summary>
		public StringComparison Comparison { get; set; }

		/// <summary>
		/// Whether cells wrap onto further lines instead of ellipsizing. Off by default, because a wrapped
		/// cell makes its row as tall as its text and the table then has no uniform height to work from -
		/// turning this on wants <see cref="RowSizing.Measured"/>, which learns each row's height.
		/// </summary>
		/// <remarks>Read when a cell is created, so assign it before the table builds its rows.</remarks>
		public bool Wrap { get; set; }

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

			// Vended here rather than in the factory, so a column built directly offers the same tests.
			// Assigning null is how a column opts out; ResetFilterSupport puts it back.
			ResetFilterSupport();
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

		/// <summary>
		/// Clause matching rows where <b>any</b> of a set satisfies <paramref name="op"/>. An empty set
		/// matches nothing.
		/// </summary>
		/// <param name="op">How each value is tested.</param>
		/// <param name="values">Values to test against.</param>
		/// <param name="comparison">Comparison to use, or null for the column's own.</param>
		/// <returns>The clause.</returns>
		/// <exception cref="ArgumentNullException"><paramref name="values"/> is null, or a value is.</exception>
		public FilterClause<T> AnyOf(
			TextOp op,
			IReadOnlyList<string> values,
			StringComparison? comparison = null
		) =>
			new TextInClause<T>(this, op, values, comparison ?? Comparison);

		/// <summary>Clause matching rows whose text contains any of a set.</summary>
		/// <param name="values">Values to look for.</param>
		/// <returns>The clause.</returns>
		/// <exception cref="ArgumentNullException"><paramref name="values"/> is null, or a value is.</exception>
		public FilterClause<T> ContainsAny(params string[] values) => AnyOf(TextOp.Contains, values);

		/// <inheritdoc />
		public override void ResetFilterSupport() => FilterSupport = TextFilters.For(this);

		/// <inheritdoc />
		public override Widget CreateCell() =>
			new Label
			{
				Wrap = Wrap,

				// Ellipsis only where there is one line to put it on; a wrapping cell runs on instead.
				AutoEllipsisMethod = Wrap ? AutoEllipsisMethod.None : AutoEllipsisMethod.Character,
				ClipToBounds = true
			};

		/// <inheritdoc />
		public override void Bind(Widget cell, T item) => ((Label)cell).Text = Accessor(item);

		/// <inheritdoc />
		public override void BindPlaceholder(Widget cell) => ((Label)cell).Text = PlaceholderText;
	}
}
