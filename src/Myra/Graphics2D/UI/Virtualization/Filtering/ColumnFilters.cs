#nullable enable

using System;
using System.Collections.Generic;

namespace Myra.Graphics2D.UI.Virtualization
{
	/// <summary>The tests a text column offers out of the box.</summary>
	public static class TextFilters
	{
		/// <summary>
		/// Contains, starts-with, ends-with, equals, not-equals, is-one-of, and the blank tests, opening on
		/// contains - which is what both of the grids this follows open a text filter on.
		/// </summary>
		/// <typeparam name="T">Row type the clauses test.</typeparam>
		/// <param name="column">Column the tests are built against.</param>
		/// <returns>The support, ready to narrow or relabel.</returns>
		/// <exception cref="ArgumentNullException"><paramref name="column"/> is null.</exception>
		public static FilterSupport<T> For<T>(TextColumn<T> column)
		{
			if (column == null)
			{
				throw new ArgumentNullException(nameof(column));
			}

			var one = new[] { FilterValueKind.Text };

			var contains = Op(FilterOperators.Contains, "Contains", one,
				values => column.Contains(Text(column, values[0])));

			var operators = new List<FilterOperator<T>>
			{
				contains,
				Op(FilterOperators.StartsWith, "Starts with", one,
					values => column.StartsWith(Text(column, values[0]))),
				Op(FilterOperators.EndsWith, "Ends with", one,
					values => column.EndsWith(Text(column, values[0]))),
				Op(FilterOperators.Equal, "Equals", one,
					values => column.Equal(Text(column, values[0]))),
				Op(FilterOperators.NotEqual, "Does not equal", one,
					values => column.NotEqual(Text(column, values[0]))),
				Op(FilterOperators.In, "Is one of", one,
					values => column.ContainsAny(Split(Text(column, values[0])))),

				// Blank rather than strictly null: a cell holding "" reads as empty to whoever is looking
				// at it, and a test that disagreed would find half of what was asked for.
				Op(FilterOperators.IsEmpty, "Is empty", null,
					_ => column.IsNull() | column.Equal(string.Empty)),
				Op(FilterOperators.IsNotEmpty, "Is not empty", null,
					_ => !(column.IsNull() | column.Equal(string.Empty)))
			};

			return new FilterSupport<T>(operators, contains);
		}

		/// <summary>Splits one input into the values an is-one-of test looks for.</summary>
		/// <param name="value">Input text.</param>
		/// <returns>The values, blank entries dropped.</returns>
		private static string[] Split(string value) =>
			value.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

		private static string Text<T>(TextColumn<T> column, object? raw) => column.ConvertValue(raw) ?? string.Empty;

		private static FilterOperator<T> Op<T>(
			string name,
			string label,
			IReadOnlyList<FilterValueKind>? values,
			Func<IReadOnlyList<object?>, FilterClause<T>> build) =>
			new FilterOperator<T>(name, build, values, label);
	}

	/// <summary>The tests an ordered column offers out of the box.</summary>
	public static class NumberFilters
	{
		/// <summary>
		/// Equality, the four orderings, between, is-one-of, and the null tests where the column can hold
		/// one - opening on equals.
		/// </summary>
		/// <typeparam name="T">Row type the clauses test.</typeparam>
		/// <typeparam name="TValue">Column's value type.</typeparam>
		/// <param name="column">Column the tests are built against.</param>
		/// <returns>The support, ready to narrow or relabel.</returns>
		/// <exception cref="ArgumentNullException"><paramref name="column"/> is null.</exception>
		public static FilterSupport<T> For<T, TValue>(TableColumn<T, TValue> column)
		{
			if (column == null)
			{
				throw new ArgumentNullException(nameof(column));
			}

			var kind = KindOf<TValue>();
			var one = new[] { kind };
			var two = new[] { kind, kind };

			var equals = Op(FilterOperators.Equal, "Equals", one,
				values => column.Equal(column.ConvertValue(values[0])));

			var operators = new List<FilterOperator<T>>
			{
				equals,
				Op(FilterOperators.NotEqual, "Does not equal", one,
					values => column.NotEqual(column.ConvertValue(values[0]))),
				Op(FilterOperators.Greater, "Greater than", one,
					values => column.Greater(column.ConvertValue(values[0]))),
				Op(FilterOperators.GreaterOrEqual, "At least", one,
					values => column.GreaterOrEqual(column.ConvertValue(values[0]))),
				Op(FilterOperators.Less, "Less than", one,
					values => column.Less(column.ConvertValue(values[0]))),
				Op(FilterOperators.LessOrEqual, "At most", one,
					values => column.LessOrEqual(column.ConvertValue(values[0]))),
				Op(FilterOperators.Between, "Between", two,
					values => column.Between(column.ConvertValue(values[0]), column.ConvertValue(values[1])))
			};

			operators.Add(Op(FilterOperators.In, "Is one of", one,
				values => column.In(SetOf(column, values[0]))));

			if (column.AllowsNull)
			{
				operators.Add(Op(FilterOperators.IsNull, "Is empty", null, _ => column.IsNull()));
				operators.Add(Op(FilterOperators.IsNotNull, "Is not empty", null, _ => column.IsNotNull()));
			}

			return new FilterSupport<T>(operators, equals);
		}

		/// <summary>
		/// The set one input stands for: a collection as it is, a comma-separated list split, anything else
		/// as a set of one.
		/// </summary>
		/// <typeparam name="T">Row type.</typeparam>
		/// <typeparam name="TValue">Column's value type.</typeparam>
		/// <param name="column">Column whose type the values convert to.</param>
		/// <param name="raw">The input.</param>
		/// <returns>The values.</returns>
		/// <remarks>
		/// A set test takes one input rather than one per value, which is the only way a test of unbounded
		/// arity fits an operator whose <see cref="FilterOperator{T}.Values"/> says how many it wants. MUI's
		/// <c>isAnyOf</c> is shaped the same way: one operator, one value, and the value is a list.
		/// </remarks>
		private static TValue[] SetOf<T, TValue>(TableColumn<T, TValue> column, object? raw)
		{
			if (raw is string list)
			{
				var parts = list.Split(
					new[] { ',' },
					StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

				var parsed = new TValue[parts.Length];
				for (var i = 0; i < parts.Length; i++)
				{
					parsed[i] = column.ConvertValue(parts[i]);
				}

				return parsed;
			}

			if (raw is System.Collections.IEnumerable many)
			{
				var values = new List<TValue>();
				foreach (var value in many)
				{
					values.Add(column.ConvertValue(value));
				}

				return values.ToArray();
			}

			return new[] { column.ConvertValue(raw) };
		}

		/// <summary>What kind of editor a value of this type wants.</summary>
		/// <typeparam name="TValue">Value type to classify.</typeparam>
		/// <returns>The kind.</returns>
		/// <remarks>
		/// Dates are ordered like numbers and edited nothing like them, which is the one distinction worth
		/// drawing here. Anything else falls to <see cref="FilterValueKind.Number"/>, this catalogue being
		/// for ordered values.
		/// </remarks>
		private static FilterValueKind KindOf<TValue>()
		{
			var type = Nullable.GetUnderlyingType(typeof(TValue)) ?? typeof(TValue);

			return type == typeof(DateTime) || type == typeof(DateTimeOffset)
				? FilterValueKind.Date
				: FilterValueKind.Number;
		}

		private static FilterOperator<T> Op<T>(
			string name,
			string label,
			IReadOnlyList<FilterValueKind>? values,
			Func<IReadOnlyList<object?>, FilterClause<T>> build) =>
			new FilterOperator<T>(name, build, values, label);
	}

	/// <summary>The tests a boolean column offers out of the box.</summary>
	public static class BoolFilters
	{
		/// <summary>
		/// Is-true and is-false, neither taking an input - a boolean's editor is the choice between the two
		/// operators, so a value beside it would say the same thing twice.
		/// </summary>
		/// <typeparam name="T">Row type the clauses test.</typeparam>
		/// <param name="column">Column the tests are built against.</param>
		/// <returns>The support.</returns>
		/// <exception cref="ArgumentNullException"><paramref name="column"/> is null.</exception>
		public static FilterSupport<T> For<T>(BoolColumn<T> column)
		{
			if (column == null)
			{
				throw new ArgumentNullException(nameof(column));
			}

			var isTrue = new FilterOperator<T>(
				FilterOperators.IsTrue, _ => column.IsTrue(), label: "Is true");

			return new FilterSupport<T>(
				new[]
				{
					isTrue,
					new FilterOperator<T>(FilterOperators.IsFalse, _ => column.IsFalse(), label: "Is false")
				},
				isTrue);
		}
	}
}
