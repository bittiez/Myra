#nullable enable

using System;
using System.Collections.Generic;

namespace Myra.Graphics2D.UI.Virtualization
{
	/// <summary>
	/// Handler for every filter node type. The leaf methods are generic in the column's value type, so a
	/// value is never boxed into <see cref="object"/> on its way through a visitor.
	/// <para>
	/// The logical methods receive child clauses rather than results, so a visitor controls when and
	/// whether it descends - a SQL emitter writes its own parentheses around them.
	/// </para>
	/// </summary>
	/// <typeparam name="T">Row type the clauses test.</typeparam>
	public interface IFilterVisitor<T>
	{
		/// <summary>Visits a conjunction.</summary>
		/// <param name="children">Clauses that must all hold. May be empty, which is vacuously true.</param>
		void VisitAnd(IReadOnlyList<FilterClause<T>> children);

		/// <summary>Visits a disjunction.</summary>
		/// <param name="children">Clauses of which one must hold. May be empty, which is vacuously false.</param>
		void VisitOr(IReadOnlyList<FilterClause<T>> children);

		/// <summary>Visits a negation.</summary>
		/// <param name="inner">Clause whose result is inverted.</param>
		void VisitNot(FilterClause<T> inner);

		/// <summary>Visits a comparison against a constant.</summary>
		/// <typeparam name="TValue">Column's value type.</typeparam>
		/// <param name="column">Column supplying the left operand.</param>
		/// <param name="op">Test to apply.</param>
		/// <param name="value">Right operand.</param>
		void VisitCompare<TValue>(TableColumn<T, TValue> column, CompareOp op, TValue value);

		/// <summary>Visits a substring test.</summary>
		/// <param name="column">Column supplying the text.</param>
		/// <param name="op">Test to apply.</param>
		/// <param name="value">Text to look for.</param>
		/// <param name="comparison">Comparison to use.</param>
		void VisitText(TextColumn<T> column, TextOp op, string value, StringComparison comparison);

		/// <summary>Visits a set membership test.</summary>
		/// <typeparam name="TValue">Column's value type.</typeparam>
		/// <param name="column">Column supplying the value to look up.</param>
		/// <param name="values">Accepted values. May be empty, which matches nothing.</param>
		void VisitIn<TValue>(TableColumn<T, TValue> column, IReadOnlyList<TValue> values);

		/// <summary>Visits a null test.</summary>
		/// <typeparam name="TValue">Column's value type.</typeparam>
		/// <param name="column">Column supplying the value to test.</param>
		/// <param name="isNull">True tests for null, false tests for non-null.</param>
		void VisitNull<TValue>(TableColumn<T, TValue> column, bool isNull);
	}
}
