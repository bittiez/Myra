#nullable enable

using System;
using System.Collections.Generic;

namespace Myra.Graphics2D.UI.Virtualization
{
	/// <summary>What kind of editor one of an operator's inputs wants.</summary>
	public enum FilterValueKind
	{
		/// <summary>Free text.</summary>
		Text,

		/// <summary>A number.</summary>
		Number,

		/// <summary>A date, a time, or both.</summary>
		Date,

		/// <summary>True or false.</summary>
		Bool
	}

	/// <summary>
	/// One test a column offers, as a name to store it by, a label to show, the inputs it wants, and how
	/// to turn those inputs into a clause.
	/// <para>
	/// <see cref="Build"/> closes over the column, so whoever collected the values hands them over and
	/// gets a clause back without naming a clause type. That delegate is the whole of what a consumer
	/// needs to drive filtering from a UI of their own.
	/// </para>
	/// </summary>
	/// <typeparam name="T">Row type the clause tests.</typeparam>
	public sealed class FilterOperator<T>
	{
		/// <summary>
		/// Stable identity, stored and sent as-is. <see cref="FilterOperators"/> names the built-in ones.
		/// </summary>
		public string Name { get; }

		/// <summary>Text to show. Defaults to <see cref="Name"/>, there being no localisation here.</summary>
		public string Label { get; }

		/// <summary>
		/// One entry per input, saying what kind of editor it wants. The count <b>is</b> the arity: none
		/// for a null test, one for a substring, two for a range - which also lets a range type each end
		/// separately.
		/// </summary>
		public IReadOnlyList<FilterValueKind> Values { get; }

		/// <summary>
		/// Turns input values into a clause. Handed exactly as many values as <see cref="Values"/> lists.
		/// </summary>
		public Func<IReadOnlyList<object?>, FilterClause<T>> Build { get; }

		/// <summary>Creates an operator.</summary>
		/// <param name="name">Stable identity.</param>
		/// <param name="build">Turns input values into a clause.</param>
		/// <param name="values">What each input wants, or null for a test that takes none.</param>
		/// <param name="label">Text to show, or null for <paramref name="name"/>.</param>
		/// <exception cref="ArgumentNullException"><paramref name="name"/> or <paramref name="build"/> is null.</exception>
		/// <exception cref="ArgumentException"><paramref name="name"/> is blank.</exception>
		public FilterOperator(
			string name,
			Func<IReadOnlyList<object?>, FilterClause<T>> build,
			IReadOnlyList<FilterValueKind>? values = null,
			string? label = null
		)
		{
			if (name == null)
			{
				throw new ArgumentNullException(nameof(name));
			}

			if (name.Length == 0)
			{
				throw new ArgumentException("An operator needs a name to be stored by.", nameof(name));
			}

			Name = name;
			Build = build ?? throw new ArgumentNullException(nameof(build));
			Values = values ?? Array.Empty<FilterValueKind>();
			Label = label ?? name;
		}

		/// <summary>This operator under a different label.</summary>
		/// <param name="label">Text to show.</param>
		/// <returns>A copy, labelled.</returns>
		/// <exception cref="ArgumentNullException"><paramref name="label"/> is null.</exception>
		public FilterOperator<T> WithLabel(string label)
		{
			if (label == null)
			{
				throw new ArgumentNullException(nameof(label));
			}

			return new FilterOperator<T>(Name, Build, Values, label);
		}

		/// <summary>Makes the clause, checking the inputs first.</summary>
		/// <param name="values">Input values, one per entry in <see cref="Values"/>.</param>
		/// <returns>The clause.</returns>
		/// <exception cref="ArgumentNullException"><paramref name="values"/> is null.</exception>
		/// <exception cref="ArgumentException">The wrong number of values was given.</exception>
		/// <remarks>
		/// Preferred over calling <see cref="Build"/> directly: an operator handed a range's single value
		/// would otherwise fail somewhere inside whatever closure it was built with.
		/// </remarks>
		public FilterClause<T> CreateClause(IReadOnlyList<object?> values)
		{
			if (values == null)
			{
				throw new ArgumentNullException(nameof(values));
			}

			if (values.Count != Values.Count)
			{
				throw new ArgumentException(
					$"'{Name}' takes {Values.Count} value(s), not {values.Count}.",
					nameof(values));
			}

			return Build(values);
		}
	}
}
