#nullable enable

using System;
using System.Collections.Generic;

namespace Myra.Graphics2D.UI.Virtualization
{
	/// <summary>
	/// One node of a filter expression: a closed set of seven types, so adding an eighth breaks every
	/// <see cref="IFilterVisitor{T}"/> at compile time rather than silently dropping a clause.
	/// <para>
	/// Nodes are immutable and hold no UI state, which is what lets a clause be captured in a selection
	/// snapshot or handed to a background fetch.
	/// </para>
	/// </summary>
	/// <typeparam name="T">Row type the clause tests.</typeparam>
	public abstract class FilterClause<T>
	{
		/// <summary>
		/// Restricted to this assembly, which is what actually closes the node set: a consumer cannot add
		/// an eighth node that every <see cref="IFilterVisitor{T}"/> would then have to guess at.
		/// </summary>
		private protected FilterClause()
		{
		}

		/// <summary>Dispatches this node to a visitor.</summary>
		/// <param name="visitor">Visitor to dispatch to.</param>
		/// <exception cref="ArgumentNullException"><paramref name="visitor"/> is null.</exception>
		public abstract void Accept(IFilterVisitor<T> visitor);

		/// <summary>
		/// Conjunction. Flattens when either side is already an <see cref="AndClause{T}"/>, so
		/// <c>a &amp; b &amp; c</c> is one node of three children rather than a right-leaning chain.
		/// </summary>
		/// <param name="left">Left operand.</param>
		/// <param name="right">Right operand.</param>
		/// <returns>The combined clause.</returns>
		/// <exception cref="ArgumentNullException">Either operand is null.</exception>
		/// <summary>
		/// Column this clause tests, or null for one that composes others. Lets a reader walk a tree
		/// without knowing what kinds of clause are in it.
		/// </summary>
		public virtual TableColumn<T>? TargetColumn => null;

		/// <summary>Clauses this one composes, empty for a leaf.</summary>
		public virtual IReadOnlyList<FilterClause<T>> Parts => Array.Empty<FilterClause<T>>();

		public static FilterClause<T> operator &(FilterClause<T> left, FilterClause<T> right)
		{
			RequireOperands(left, right);

			var leftChildren = (left as AndClause<T>)?.Children;
			var rightChildren = (right as AndClause<T>)?.Children;

			return new AndClause<T>(Splice(left, leftChildren, right, rightChildren));
		}

		/// <summary>
		/// Disjunction. Flattens when either side is already an <see cref="OrClause{T}"/>.
		/// </summary>
		/// <param name="left">Left operand.</param>
		/// <param name="right">Right operand.</param>
		/// <returns>The combined clause.</returns>
		/// <exception cref="ArgumentNullException">Either operand is null.</exception>
		public static FilterClause<T> operator |(FilterClause<T> left, FilterClause<T> right)
		{
			RequireOperands(left, right);

			var leftChildren = (left as OrClause<T>)?.Children;
			var rightChildren = (right as OrClause<T>)?.Children;

			return new OrClause<T>(Splice(left, leftChildren, right, rightChildren));
		}

		/// <summary>Negation.</summary>
		/// <param name="clause">Clause to negate.</param>
		/// <returns>The negated clause.</returns>
		/// <exception cref="ArgumentNullException"><paramref name="clause"/> is null.</exception>
		public static FilterClause<T> operator !(FilterClause<T> clause) => new NotClause<T>(clause);

		private static void RequireOperands(FilterClause<T> left, FilterClause<T> right)
		{
			if (left == null)
			{
				throw new ArgumentNullException(nameof(left));
			}

			if (right == null)
			{
				throw new ArgumentNullException(nameof(right));
			}
		}

		/// <summary>
		/// Builds the child list for an n-ary node, expanding either operand that already is one.
		/// </summary>
		/// <param name="left">Left operand.</param>
		/// <param name="leftChildren">The left operand's children, or null if it is not the same n-ary node.</param>
		/// <param name="right">Right operand.</param>
		/// <param name="rightChildren">The right operand's children, or null if it is not the same n-ary node.</param>
		/// <returns>The spliced children.</returns>
		private static FilterClause<T>[] Splice(FilterClause<T> left, IReadOnlyList<FilterClause<T>>? leftChildren,
			FilterClause<T> right, IReadOnlyList<FilterClause<T>>? rightChildren)
		{
			var result = new FilterClause<T>[(leftChildren?.Count ?? 1) + (rightChildren?.Count ?? 1)];
			var next = 0;

			Append(result, ref next, left, leftChildren);
			Append(result, ref next, right, rightChildren);

			return result;
		}

		private static void Append(FilterClause<T>[] target, ref int next, FilterClause<T> clause,
			IReadOnlyList<FilterClause<T>>? children)
		{
			if (children == null)
			{
				target[next++] = clause;
				return;
			}

			for (var i = 0; i < children.Count; i++)
			{
				target[next++] = children[i];
			}
		}
	}
}
