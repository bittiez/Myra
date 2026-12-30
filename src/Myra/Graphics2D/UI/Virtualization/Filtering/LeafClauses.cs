#nullable enable

using System;
using System.Collections.Generic;

namespace Myra.Graphics2D.UI.Virtualization
{
	/// <summary>
	/// Compares one column's value against a constant.
	/// </summary>
	/// <typeparam name="T">Row type the clause tests.</typeparam>
	/// <typeparam name="TValue">Column's value type.</typeparam>
	public sealed class CompareClause<T, TValue> : FilterClause<T>
	{
		/// <summary>Column supplying the left operand.</summary>
		public TableColumn<T, TValue> Column { get; }

		/// <inheritdoc />
		public override TableColumn<T>? TargetColumn => Column;

		/// <summary>Test to apply.</summary>
		public CompareOp Op { get; }

		/// <summary>Right operand.</summary>
		public TValue Value { get; }

		/// <summary>Creates a comparison.</summary>
		/// <param name="column">Column supplying the left operand.</param>
		/// <param name="op">Test to apply.</param>
		/// <param name="value">Right operand.</param>
		/// <exception cref="ArgumentNullException"><paramref name="column"/> is null.</exception>
		public CompareClause(TableColumn<T, TValue> column, CompareOp op, TValue value)
		{
			Column = column ?? throw new ArgumentNullException(nameof(column));
			Op = op;
			Value = value;
		}

		/// <inheritdoc />
		public override void Accept(IFilterVisitor<T> visitor)
		{
			if (visitor == null)
			{
				throw new ArgumentNullException(nameof(visitor));
			}

			visitor.VisitCompare(Column, Op, Value);
		}
	}

	/// <summary>
	/// Substring test over one text column.
	/// </summary>
	/// <typeparam name="T">Row type the clause tests.</typeparam>
	public sealed class TextClause<T> : FilterClause<T>
	{
		/// <summary>Column supplying the text.</summary>
		public TextColumn<T> Column { get; }

		/// <inheritdoc />
		public override TableColumn<T>? TargetColumn => Column;

		/// <summary>Test to apply.</summary>
		public TextOp Op { get; }

		/// <summary>Text to look for.</summary>
		public string Value { get; }

		/// <summary>Comparison this test uses.</summary>
		public StringComparison Comparison { get; }

		/// <summary>Creates a text test.</summary>
		/// <param name="column">Column supplying the text.</param>
		/// <param name="op">Test to apply.</param>
		/// <param name="value">Text to look for.</param>
		/// <param name="comparison">Comparison to use.</param>
		/// <exception cref="ArgumentNullException"><paramref name="column"/> or <paramref name="value"/> is null.</exception>
		public TextClause(TextColumn<T> column, TextOp op, string value, StringComparison comparison)
		{
			Column = column ?? throw new ArgumentNullException(nameof(column));
			Value = value ?? throw new ArgumentNullException(nameof(value));
			Op = op;
			Comparison = comparison;
		}

		/// <inheritdoc />
		public override void Accept(IFilterVisitor<T> visitor)
		{
			if (visitor == null)
			{
				throw new ArgumentNullException(nameof(visitor));
			}

			visitor.VisitText(Column, Op, Value, Comparison);
		}
	}

	/// <summary>
	/// An arbitrary test, as the escape hatch for something the other clauses cannot say.
	/// </summary>
	/// <remarks>
	/// In-memory only, and deliberately so: a delegate cannot be sent to a source or written to a stored
	/// filter. A source that cannot run it says so rather than quietly keeping every row, and a consumer
	/// reaching for this over a remote source has chosen a filter that will not travel.
	/// </remarks>
	/// <typeparam name="T">Row type the clause tests.</typeparam>
	public sealed class PredicateClause<T> : FilterClause<T>
	{
		/// <summary>Column the test reads, or null for one that reads the whole row.</summary>
		public TableColumn<T>? Column { get; }

		/// <summary>The test.</summary>
		public Func<T, bool> Predicate { get; }

		/// <summary>Human-readable name, for a UI with a filter to describe and nothing to describe it by.</summary>
		public string Description { get; }

		/// <inheritdoc />
		public override TableColumn<T>? TargetColumn => Column;

		/// <summary>Creates an arbitrary test.</summary>
		/// <param name="predicate">The test.</param>
		/// <param name="column">Column it reads, or null for the whole row.</param>
		/// <param name="description">Human-readable name, or null for a generic one.</param>
		/// <exception cref="ArgumentNullException"><paramref name="predicate"/> is null.</exception>
		public PredicateClause(Func<T, bool> predicate, TableColumn<T>? column = null, string? description = null)
		{
			Predicate = predicate ?? throw new ArgumentNullException(nameof(predicate));
			Column = column;
			Description = description ?? "custom test";
		}

		/// <inheritdoc />
		public override void Accept(IFilterVisitor<T> visitor)
		{
			if (visitor == null)
			{
				throw new ArgumentNullException(nameof(visitor));
			}

			visitor.VisitPredicate(this);
		}
	}

	/// <summary>
	/// A text column against a set of values, matching when <b>any</b> of them satisfies <see cref="Op"/>.
	/// An empty value set matches nothing.
	/// </summary>
	/// <remarks>
	/// Separate from <see cref="InClause{T, TValue}"/> for the same reason <see cref="TextClause{T}"/> is
	/// separate from <see cref="CompareClause{T, TValue}"/>: a substring test takes a
	/// <see cref="StringComparison"/> and an ordering test has nothing to do with one.
	/// </remarks>
	/// <typeparam name="T">Row type the clause tests.</typeparam>
	public sealed class TextInClause<T> : FilterClause<T>
	{
		/// <summary>Column supplying the text.</summary>
		public TextColumn<T> Column { get; }

		/// <inheritdoc />
		public override TableColumn<T>? TargetColumn => Column;

		/// <summary>How each value is tested.</summary>
		public TextOp Op { get; }

		/// <summary>Accepted values.</summary>
		public IReadOnlyList<string> Values { get; }

		/// <summary>How the text is compared.</summary>
		public StringComparison Comparison { get; }

		/// <summary>Creates a text set test over a copy of the given values.</summary>
		/// <param name="column">Column supplying the text.</param>
		/// <param name="op">How each value is tested.</param>
		/// <param name="values">Accepted values.</param>
		/// <param name="comparison">How the text is compared.</param>
		/// <exception cref="ArgumentNullException">
		/// <paramref name="column"/> or <paramref name="values"/> is null, or a value is.
		/// </exception>
		public TextInClause(
			TextColumn<T> column,
			TextOp op,
			IReadOnlyList<string> values,
			StringComparison comparison
		)
		{
			Column = column ?? throw new ArgumentNullException(nameof(column));
			Op = op;
			Comparison = comparison;

			if (values == null)
			{
				throw new ArgumentNullException(nameof(values));
			}

			var copy = new string[values.Count];
			for (var i = 0; i < copy.Length; i++)
			{
				copy[i] = values[i] ?? throw new ArgumentNullException(nameof(values), "A value is null.");
			}

			Values = copy;
		}

		/// <inheritdoc />
		public override void Accept(IFilterVisitor<T> visitor)
		{
			if (visitor == null)
			{
				throw new ArgumentNullException(nameof(visitor));
			}

			visitor.VisitTextIn(Column, Op, Values, Comparison);
		}
	}

	/// <summary>
	/// One column against a set of values, matching when <b>any</b> of them satisfies <see cref="Op"/>.
	/// An empty value set matches nothing.
	/// <para>
	/// Carries the operator rather than meaning equality alone, so a visitor lowers the intent it was
	/// given: <c>IN</c> for <see cref="CompareOp.Equal"/>, and whatever its dialect offers for the rest.
	/// Flattened into an <see cref="OrClause{T}"/> instead, the intent would have to be recovered by
	/// inspecting the tree.
	/// </para>
	/// </summary>
	/// <typeparam name="T">Row type the clause tests.</typeparam>
	/// <typeparam name="TValue">Column's value type.</typeparam>
	public sealed class InClause<T, TValue> : FilterClause<T>
	{
		/// <summary>Column supplying the value to look up.</summary>
		public TableColumn<T, TValue> Column { get; }

		/// <inheritdoc />
		public override TableColumn<T>? TargetColumn => Column;

		/// <summary>How each value is tested. Equality is the classic set membership.</summary>
		public CompareOp Op { get; }

		/// <summary>Accepted values.</summary>
		public IReadOnlyList<TValue> Values { get; }

		/// <summary>Creates a membership test over a copy of the given values.</summary>
		/// <param name="column">Column supplying the value to look up.</param>
		/// <param name="values">Accepted values.</param>
		/// <param name="op">How each value is tested.</param>
		/// <exception cref="ArgumentNullException"><paramref name="column"/> or <paramref name="values"/> is null.</exception>
		public InClause(
			TableColumn<T, TValue> column,
			IReadOnlyList<TValue> values,
			CompareOp op = CompareOp.Equal)
		{
			Column = column ?? throw new ArgumentNullException(nameof(column));
			Op = op;

			if (values == null)
			{
				throw new ArgumentNullException(nameof(values));
			}

			var copy = new TValue[values.Count];
			for (var i = 0; i < copy.Length; i++)
			{
				copy[i] = values[i];
			}

			Values = copy;
		}

		/// <inheritdoc />
		public override void Accept(IFilterVisitor<T> visitor)
		{
			if (visitor == null)
			{
				throw new ArgumentNullException(nameof(visitor));
			}

			visitor.VisitIn(Column, Op, Values);
		}
	}

	/// <summary>
	/// Null test for one column. Always false for a non-nullable value type, which is the honest answer
	/// rather than an error - a nullable column and a non-nullable one are both legitimate here.
	/// </summary>
	/// <typeparam name="T">Row type the clause tests.</typeparam>
	/// <typeparam name="TValue">Column's value type.</typeparam>
	public sealed class NullClause<T, TValue> : FilterClause<T>
	{
		/// <summary>Column supplying the value to test.</summary>
		public TableColumn<T, TValue> Column { get; }

		/// <inheritdoc />
		public override TableColumn<T>? TargetColumn => Column;

		/// <summary>True tests for null, false tests for non-null.</summary>
		public bool IsNull { get; }

		/// <summary>Creates a null test.</summary>
		/// <param name="column">Column supplying the value to test.</param>
		/// <param name="isNull">True to test for null, false to test for non-null.</param>
		/// <exception cref="ArgumentNullException"><paramref name="column"/> is null.</exception>
		public NullClause(TableColumn<T, TValue> column, bool isNull)
		{
			Column = column ?? throw new ArgumentNullException(nameof(column));
			IsNull = isNull;
		}

		/// <inheritdoc />
		public override void Accept(IFilterVisitor<T> visitor)
		{
			if (visitor == null)
			{
				throw new ArgumentNullException(nameof(visitor));
			}

			visitor.VisitNull(Column, IsNull);
		}
	}
}
