#nullable enable

using System;
using System.Collections.Generic;

namespace Myra.Graphics2D.UI.Virtualization
{
	/// <summary>
	/// Conjunction of any number of clauses. An empty one is vacuously true.
	/// </summary>
	/// <typeparam name="T">Row type the clause tests.</typeparam>
	public sealed class AndClause<T> : FilterClause<T>
	{
		/// <summary>Clauses that must all hold.</summary>
		public IReadOnlyList<FilterClause<T>> Children { get; }

		/// <inheritdoc />
		public override IReadOnlyList<FilterClause<T>> Parts => Children;

		/// <summary>Creates a conjunction over a copy of the given clauses.</summary>
		/// <param name="children">Clauses to conjoin.</param>
		/// <exception cref="ArgumentNullException"><paramref name="children"/> is null.</exception>
		/// <exception cref="ArgumentException">Any element is null.</exception>
		public AndClause(IReadOnlyList<FilterClause<T>> children)
		{
			Children = NaryClause.CopyChildren(children, nameof(children));
		}

		/// <inheritdoc />
		public override void Accept(IFilterVisitor<T> visitor)
		{
			if (visitor == null)
			{
				throw new ArgumentNullException(nameof(visitor));
			}

			visitor.VisitAnd(Children);
		}
	}

	/// <summary>
	/// Disjunction of any number of clauses. An empty one is vacuously false.
	/// </summary>
	/// <typeparam name="T">Row type the clause tests.</typeparam>
	public sealed class OrClause<T> : FilterClause<T>
	{
		/// <summary>Clauses of which at least one must hold.</summary>
		public IReadOnlyList<FilterClause<T>> Children { get; }

		/// <inheritdoc />
		public override IReadOnlyList<FilterClause<T>> Parts => Children;

		/// <summary>Creates a disjunction over a copy of the given clauses.</summary>
		/// <param name="children">Clauses to disjoin.</param>
		/// <exception cref="ArgumentNullException"><paramref name="children"/> is null.</exception>
		/// <exception cref="ArgumentException">Any element is null.</exception>
		public OrClause(IReadOnlyList<FilterClause<T>> children)
		{
			Children = NaryClause.CopyChildren(children, nameof(children));
		}

		/// <inheritdoc />
		public override void Accept(IFilterVisitor<T> visitor)
		{
			if (visitor == null)
			{
				throw new ArgumentNullException(nameof(visitor));
			}

			visitor.VisitOr(Children);
		}
	}

	/// <summary>Negation of one clause.</summary>
	/// <typeparam name="T">Row type the clause tests.</typeparam>
	public sealed class NotClause<T> : FilterClause<T>
	{
		/// <summary>Clause whose result is inverted.</summary>
		public FilterClause<T> Inner { get; }

		/// <inheritdoc />
		public override IReadOnlyList<FilterClause<T>> Parts { get; }

		/// <summary>Creates a negation.</summary>
		/// <param name="inner">Clause to negate.</param>
		/// <exception cref="ArgumentNullException"><paramref name="inner"/> is null.</exception>
		public NotClause(FilterClause<T> inner)
		{
			Inner = inner ?? throw new ArgumentNullException(nameof(inner));
			Parts = new[] { Inner };
		}

		/// <inheritdoc />
		public override void Accept(IFilterVisitor<T> visitor)
		{
			if (visitor == null)
			{
				throw new ArgumentNullException(nameof(visitor));
			}

			visitor.VisitNot(Inner);
		}
	}

	/// <summary>Child-list validation shared by the n-ary clauses.</summary>
	internal static class NaryClause
	{
		/// <summary>
		/// Copies a child list so the node stays immutable even if the caller keeps mutating its own list.
		/// </summary>
		/// <param name="children">Clauses to copy.</param>
		/// <param name="parameterName">Name to report in exceptions.</param>
		/// <returns>The copy.</returns>
		/// <exception cref="ArgumentNullException"><paramref name="children"/> is null.</exception>
		/// <exception cref="ArgumentException">Any element is null.</exception>
		public static FilterClause<T>[] CopyChildren<T>(IReadOnlyList<FilterClause<T>> children, string parameterName)
		{
			if (children == null)
			{
				throw new ArgumentNullException(parameterName);
			}

			var copy = new FilterClause<T>[children.Count];
			for (var i = 0; i < copy.Length; i++)
			{
				copy[i] = children[i] ?? throw new ArgumentException("A child clause is null.", parameterName);
			}

			return copy;
		}
	}
}
