#nullable enable

using System;
using System.Collections.Generic;

namespace Myra.Graphics2D.UI.Virtualization
{
	/// <summary>What a free-text search was asked to look for, handed to a clause builder.</summary>
	/// <param name="Columns">Columns taking part, already filtered to those that can.</param>
	/// <param name="Terms">What the text parsed into. Never empty.</param>
	/// <param name="Op">Test each term is applied with.</param>
	/// <typeparam name="T">Row type.</typeparam>
	public readonly record struct FreeTextContext<T>(
		IReadOnlyList<TextColumn<T>> Columns,
		IReadOnlyList<string> Terms,
		TextOp Op
	);

	/// <summary>
	/// A search box over several columns at once, as opposed to the per-column tests in
	/// <see cref="FilterSupport{T}"/>.
	/// <para>
	/// <see cref="Value"/> is the only member that moves as a user types; everything else is configured
	/// once. Assigning the whole object per keystroke would churn the configuration along with the text.
	/// </para>
	/// </summary>
	/// <typeparam name="T">Row type searched.</typeparam>
	public sealed class FreeTextFilter<T>
	{
		private string _value = string.Empty;

		/// <summary>Raised when <see cref="Value"/> changes.</summary>
		internal event Action? Changed;

		/// <summary>
		/// Columns to search, or null for every text column the table shows. Null rather than a list by
		/// default because a list silently misses columns added later.
		/// </summary>
		public IReadOnlyList<TextColumn<T>>? Columns { get; set; }

		/// <summary>How each term is tested. Contains is what both grids this follows use.</summary>
		public TextOp Op { get; set; } = TextOp.Contains;

		/// <summary>
		/// Splits the text into terms, or null to split on whitespace. Returning nothing searches nothing.
		/// </summary>
		public Func<string, IReadOnlyList<string>>? Parser { get; set; }

		/// <summary>
		/// Turns the parsed terms into a clause, or null for one <see cref="FreeTextClause{T}"/> covering
		/// them all.
		/// </summary>
		/// <remarks>
		/// Builds a clause rather than testing a row: a search has to reach whatever source holds the rows,
		/// and only a clause travels. Nothing here is ever handed a row.
		/// </remarks>
		public Func<FreeTextContext<T>, FilterClause<T>?>? ClauseBuilder { get; set; }

		/// <summary>What to search for. Empty searches nothing.</summary>
		/// <exception cref="ArgumentNullException">The value is null.</exception>
		public string Value
		{
			get => _value;

			set
			{
				if (value == null)
				{
					throw new ArgumentNullException(nameof(value));
				}

				if (string.Equals(_value, value, StringComparison.Ordinal))
				{
					return;
				}

				_value = value;
				Changed?.Invoke();
			}
		}

		/// <summary>Splits text on whitespace, which is what both grids this follows do.</summary>
		/// <param name="value">Text to split.</param>
		/// <returns>The terms, blank entries dropped.</returns>
		public static IReadOnlyList<string> SplitOnWhitespace(string value) =>
			value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

		/// <summary>
		/// The clause this search currently stands for, or null when it is searching nothing.
		/// </summary>
		/// <param name="candidates">Columns to search when <see cref="Columns"/> says nothing.</param>
		/// <returns>The clause, or null.</returns>
		/// <exception cref="ArgumentNullException"><paramref name="candidates"/> is null.</exception>
		internal FilterClause<T>? Build(IReadOnlyList<TextColumn<T>> candidates)
		{
			if (candidates == null)
			{
				throw new ArgumentNullException(nameof(candidates));
			}

			if (_value.Length == 0)
			{
				return null;
			}

			var terms = (Parser ?? SplitOnWhitespace)(_value);
			if (terms == null || terms.Count == 0)
			{
				return null;
			}

			var columns = Columns ?? candidates;
			if (columns.Count == 0)
			{
				return null;
			}

			var context = new FreeTextContext<T>(columns, terms, Op);

			return ClauseBuilder != null
				? ClauseBuilder(context)
				: new FreeTextClause<T>(columns, terms, Op);
		}
	}
}
