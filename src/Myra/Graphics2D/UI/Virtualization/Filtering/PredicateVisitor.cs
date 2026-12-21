#nullable enable

using System;
using System.Collections.Generic;

namespace Myra.Graphics2D.UI.Virtualization
{
	/// <summary>
	/// Compiles a filter clause into a delegate for in-memory filtering.
	/// <para>
	/// Equality uses <see cref="EqualityComparer{TValue}.Default"/> and ordering uses
	/// <see cref="Comparer{TValue}.Default"/>, so a value type with no ordering still supports
	/// <see cref="CompareOp.Equal"/> and throws only if actually ordered. A null cell value matches no
	/// text test.
	/// </para>
	/// </summary>
	/// <typeparam name="T">Row type the clauses test.</typeparam>
	/// <remarks>
	/// Visit methods return void, so results accumulate on an internal stack and an instance is good for
	/// exactly one tree. <see cref="Compile"/> is the only way out.
	/// </remarks>
	public sealed class PredicateVisitor<T> : IFilterVisitor<T>
	{
		private static readonly Func<T, bool> AlwaysTrue = static _ => true;
		private static readonly Func<T, bool> AlwaysFalse = static _ => false;

		private readonly Stack<Func<T, bool>> _results = new Stack<Func<T, bool>>();

		/// <summary>Compiles a clause tree into a row predicate.</summary>
		/// <param name="clause">Tree to compile.</param>
		/// <returns>A predicate over one row.</returns>
		/// <exception cref="ArgumentNullException"><paramref name="clause"/> is null.</exception>
		public static Func<T, bool> Compile(FilterClause<T> clause)
		{
			if (clause == null)
			{
				throw new ArgumentNullException(nameof(clause));
			}

			var visitor = new PredicateVisitor<T>();
			clause.Accept(visitor);

			return visitor.Pop();
		}

		/// <inheritdoc />
		public void VisitAnd(IReadOnlyList<FilterClause<T>> children)
		{
			var parts = CompileChildren(children);

			switch (parts.Length)
			{
				case 0:
					_results.Push(AlwaysTrue);
					return;
				case 1:
					_results.Push(parts[0]);
					return;
			}

			_results.Push(item =>
			{
				for (var i = 0; i < parts.Length; i++)
				{
					if (!parts[i](item))
					{
						return false;
					}
				}

				return true;
			});
		}

		/// <inheritdoc />
		public void VisitOr(IReadOnlyList<FilterClause<T>> children)
		{
			var parts = CompileChildren(children);

			switch (parts.Length)
			{
				case 0:
					_results.Push(AlwaysFalse);
					return;
				case 1:
					_results.Push(parts[0]);
					return;
			}

			_results.Push(item =>
			{
				for (var i = 0; i < parts.Length; i++)
				{
					if (parts[i](item))
					{
						return true;
					}
				}

				return false;
			});
		}

		/// <inheritdoc />
		public void VisitNot(FilterClause<T> inner)
		{
			if (inner == null)
			{
				throw new ArgumentNullException(nameof(inner));
			}

			inner.Accept(this);
			var predicate = Pop();

			_results.Push(item => !predicate(item));
		}

		/// <inheritdoc />
		/// <exception cref="ArgumentNullException"><paramref name="column"/> is null.</exception>
		/// <exception cref="ArgumentOutOfRangeException"><paramref name="op"/> is not a known operator.</exception>
		public void VisitCompare<TValue>(TableColumn<T, TValue> column, CompareOp op, TValue value)
		{
			if (column == null)
			{
				throw new ArgumentNullException(nameof(column));
			}

			var accessor = column.Accessor;

			switch (op)
			{
				case CompareOp.Equal:
				{
					var equality = EqualityComparer<TValue>.Default;
					_results.Push(item => equality.Equals(accessor(item), value));
					return;
				}

				case CompareOp.NotEqual:
				{
					var equality = EqualityComparer<TValue>.Default;
					_results.Push(item => !equality.Equals(accessor(item), value));
					return;
				}

				case CompareOp.Less:
				{
					var comparer = Comparer<TValue>.Default;
					_results.Push(item => comparer.Compare(accessor(item), value) < 0);
					return;
				}

				case CompareOp.LessOrEqual:
				{
					var comparer = Comparer<TValue>.Default;
					_results.Push(item => comparer.Compare(accessor(item), value) <= 0);
					return;
				}

				case CompareOp.Greater:
				{
					var comparer = Comparer<TValue>.Default;
					_results.Push(item => comparer.Compare(accessor(item), value) > 0);
					return;
				}

				case CompareOp.GreaterOrEqual:
				{
					var comparer = Comparer<TValue>.Default;
					_results.Push(item => comparer.Compare(accessor(item), value) >= 0);
					return;
				}

				default:
					throw new ArgumentOutOfRangeException(nameof(op), op, "Unknown compare operator.");
			}
		}

		/// <inheritdoc />
		/// <exception cref="ArgumentNullException"><paramref name="column"/> or <paramref name="value"/> is null.</exception>
		/// <exception cref="ArgumentOutOfRangeException"><paramref name="op"/> is not a known operator.</exception>
		public void VisitText(TextColumn<T> column, TextOp op, string value, StringComparison comparison)
		{
			if (column == null)
			{
				throw new ArgumentNullException(nameof(column));
			}

			if (value == null)
			{
				throw new ArgumentNullException(nameof(value));
			}

			var accessor = column.Accessor;

			switch (op)
			{
				case TextOp.Contains:
					_results.Push(item =>
					{
						var text = accessor(item);

						return text != null && text.IndexOf(value, comparison) >= 0;
					});
					return;

				case TextOp.StartsWith:
					_results.Push(item =>
					{
						var text = accessor(item);

						return text != null && text.StartsWith(value, comparison);
					});
					return;

				case TextOp.EndsWith:
					_results.Push(item =>
					{
						var text = accessor(item);

						return text != null && text.EndsWith(value, comparison);
					});
					return;

				case TextOp.Equals:
					_results.Push(item => string.Equals(accessor(item), value, comparison));
					return;

				default:
					throw new ArgumentOutOfRangeException(nameof(op), op, "Unknown text operator.");
			}
		}

		/// <inheritdoc />
		/// <exception cref="ArgumentNullException"><paramref name="column"/> or <paramref name="values"/> is null.</exception>
		public void VisitIn<TValue>(TableColumn<T, TValue> column, IReadOnlyList<TValue> values)
		{
			if (column == null)
			{
				throw new ArgumentNullException(nameof(column));
			}

			if (values == null)
			{
				throw new ArgumentNullException(nameof(values));
			}

			if (values.Count == 0)
			{
				_results.Push(AlwaysFalse);
				return;
			}

			var accessor = column.Accessor;
			var set = new HashSet<TValue>(values.Count);
			for (var i = 0; i < values.Count; i++)
			{
				set.Add(values[i]);
			}

			_results.Push(item => set.Contains(accessor(item)));
		}

		/// <inheritdoc />
		/// <exception cref="ArgumentNullException"><paramref name="column"/> is null.</exception>
		public void VisitNull<TValue>(TableColumn<T, TValue> column, bool isNull)
		{
			if (column == null)
			{
				throw new ArgumentNullException(nameof(column));
			}

			var accessor = column.Accessor;

			if (isNull)
			{
				_results.Push(item => accessor(item) is null);
				return;
			}

			_results.Push(item => accessor(item) is not null);
		}

		/// <exception cref="InvalidOperationException">A clause produced no predicate.</exception>
		private Func<T, bool> Pop()
		{
			if (_results.Count == 0)
			{
				throw new InvalidOperationException("A filter clause produced no predicate.");
			}

			return _results.Pop();
		}

		/// <exception cref="ArgumentNullException"><paramref name="children"/> or any element is null.</exception>
		private Func<T, bool>[] CompileChildren(IReadOnlyList<FilterClause<T>> children)
		{
			if (children == null)
			{
				throw new ArgumentNullException(nameof(children));
			}

			var parts = new Func<T, bool>[children.Count];
			for (var i = 0; i < parts.Length; i++)
			{
				var child = children[i];
				if (child == null)
				{
					throw new ArgumentNullException(nameof(children), "A child clause is null.");
				}

				child.Accept(this);
				parts[i] = Pop();
			}

			return parts;
		}
	}
}
