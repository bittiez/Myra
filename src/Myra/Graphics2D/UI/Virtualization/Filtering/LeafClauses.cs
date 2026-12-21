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
	/// Set membership for one column. An empty value set matches nothing.
	/// </summary>
	/// <typeparam name="T">Row type the clause tests.</typeparam>
	/// <typeparam name="TValue">Column's value type.</typeparam>
	public sealed class InClause<T, TValue> : FilterClause<T>
	{
		/// <summary>Column supplying the value to look up.</summary>
		public TableColumn<T, TValue> Column { get; }

		/// <summary>Accepted values.</summary>
		public IReadOnlyList<TValue> Values { get; }

		/// <summary>Creates a membership test over a copy of the given values.</summary>
		/// <param name="column">Column supplying the value to look up.</param>
		/// <param name="values">Accepted values.</param>
		/// <exception cref="ArgumentNullException"><paramref name="column"/> or <paramref name="values"/> is null.</exception>
		public InClause(TableColumn<T, TValue> column, IReadOnlyList<TValue> values)
		{
			Column = column ?? throw new ArgumentNullException(nameof(column));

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

			visitor.VisitIn(Column, Values);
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
