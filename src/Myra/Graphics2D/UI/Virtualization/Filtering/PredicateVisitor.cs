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
			var comparer = OrderingFor(column);
			var equality = EqualityFor(column);

			switch (op)
			{
				case CompareOp.Equal:
				{
					_results.Push(item => equality.Equals(accessor(item), value));
					return;
				}

				case CompareOp.NotEqual:
				{
					_results.Push(item => !equality.Equals(accessor(item), value));
					return;
				}

				case CompareOp.Less:
				{
					_results.Push(item => comparer.Compare(accessor(item), value) < 0);
					return;
				}

				case CompareOp.LessOrEqual:
				{
					_results.Push(item => comparer.Compare(accessor(item), value) <= 0);
					return;
				}

				case CompareOp.Greater:
				{
					_results.Push(item => comparer.Compare(accessor(item), value) > 0);
					return;
				}

				case CompareOp.GreaterOrEqual:
				{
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
			var match = TextPredicateFor(op, comparison);

			// A null cell satisfies no text test, including an equality against a non-null value.
			_results.Push(item =>
			{
				var text = accessor(item);

				return text != null && match(text, value);
			});
		}

		/// <inheritdoc />
		/// <exception cref="ArgumentNullException"><paramref name="column"/> or <paramref name="values"/> is null.</exception>
		public void VisitIn<TValue>(TableColumn<T, TValue> column, CompareOp op, IReadOnlyList<TValue> values)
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

			// Equality is a lookup rather than a scan, which is the whole reason a set test exists; the
			// others have nothing to hash against and test each value in turn.
			if (op == CompareOp.Equal)
			{
				var set = new HashSet<TValue>(values.Count, EqualityFor(column));
				for (var i = 0; i < values.Count; i++)
				{
					set.Add(values[i]);
				}

				_results.Push(item => set.Contains(accessor(item)));

				return;
			}

			var copy = Snapshot(values);
			var match = PredicateFor(column, op);

			_results.Push(item =>
			{
				var cell = accessor(item);
				for (var i = 0; i < copy.Length; i++)
				{
					if (match(cell, copy[i]))
					{
						return true;
					}
				}

				return false;
			});
		}

		/// <inheritdoc />
		/// <exception cref="ArgumentNullException"><paramref name="column"/> or <paramref name="values"/> is null.</exception>
		public void VisitTextIn(
			TextColumn<T> column,
			TextOp op,
			IReadOnlyList<string> values,
			StringComparison comparison
		)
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
			var copy = Snapshot(values);
			var match = TextPredicateFor(op, comparison);

			_results.Push(item =>
			{
				var text = accessor(item);
				if (text == null)
				{
					return false;
				}

				for (var i = 0; i < copy.Length; i++)
				{
					if (match(text, copy[i]))
					{
						return true;
					}
				}

				return false;
			});
		}

		/// <inheritdoc />
		/// <exception cref="ArgumentNullException"><paramref name="clause"/> is null.</exception>
		/// <remarks>
		/// Every term has to be found, in any one column. Compiled into per-column accessor arrays once
		/// rather than walked per row, since this runs for every row the search is applied to.
		/// </remarks>
		public void VisitFreeText(FreeTextClause<T> clause)
		{
			if (clause == null)
			{
				throw new ArgumentNullException(nameof(clause));
			}

			var columns = clause.Columns;
			var accessors = new Func<T, string>[columns.Count];
			var matchers = new Func<string, string, bool>[columns.Count];

			for (var i = 0; i < accessors.Length; i++)
			{
				accessors[i] = columns[i].Accessor;

				// Each column compares its own way, as it does for every other test on it.
				matchers[i] = TextPredicateFor(clause.Op, columns[i].Comparison);
			}

			var terms = Snapshot(clause.Terms);

			_results.Push(item =>
			{
				for (var term = 0; term < terms.Length; term++)
				{
					var found = false;

					for (var column = 0; column < accessors.Length && !found; column++)
					{
						var text = accessors[column](item);

						found = text != null && matchers[column](text, terms[term]);
					}

					if (!found)
					{
						return false;
					}
				}

				return true;
			});
		}

		/// <inheritdoc />
		/// <exception cref="ArgumentNullException"><paramref name="clause"/> is null.</exception>
		public void VisitPredicate(PredicateClause<T> clause)
		{
			if (clause == null)
			{
				throw new ArgumentNullException(nameof(clause));
			}

			_results.Push(clause.Predicate);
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

		/// <summary>Copies a value list, so a caller mutating theirs afterwards cannot change the filter.</summary>
		/// <typeparam name="TValue">Element type.</typeparam>
		/// <param name="values">Values to copy.</param>
		/// <returns>The copy.</returns>
		private static TValue[] Snapshot<TValue>(IReadOnlyList<TValue> values)
		{
			var copy = new TValue[values.Count];
			for (var i = 0; i < copy.Length; i++)
			{
				copy[i] = values[i];
			}

			return copy;
		}

		/// <summary>Tests one cell against one value, the way <paramref name="op"/> says.</summary>
		/// <typeparam name="TValue">Column's value type.</typeparam>
		/// <param name="column">Column being compared, for the comparers it decides.</param>
		/// <param name="op">Test to apply.</param>
		/// <returns>The test.</returns>
		/// <exception cref="ArgumentOutOfRangeException"><paramref name="op"/> is not a known operator.</exception>
		private static Func<TValue, TValue, bool> PredicateFor<TValue>(
			TableColumn<T, TValue> column,
			CompareOp op)
		{
			var comparer = OrderingFor(column);
			var equality = EqualityFor(column);

			return op switch
			{
				CompareOp.Equal => (cell, value) => equality.Equals(cell, value),
				CompareOp.NotEqual => (cell, value) => !equality.Equals(cell, value),
				CompareOp.Less => (cell, value) => comparer.Compare(cell, value) < 0,
				CompareOp.LessOrEqual => (cell, value) => comparer.Compare(cell, value) <= 0,
				CompareOp.Greater => (cell, value) => comparer.Compare(cell, value) > 0,
				CompareOp.GreaterOrEqual => (cell, value) => comparer.Compare(cell, value) >= 0,
				_ => throw new ArgumentOutOfRangeException(nameof(op), op, "Unknown compare operator.")
			};
		}

		/// <summary>Tests one piece of text against one value, the way <paramref name="op"/> says.</summary>
		/// <param name="op">Test to apply.</param>
		/// <param name="comparison">How the text is compared.</param>
		/// <returns>The test, which is never handed a null cell.</returns>
		/// <exception cref="ArgumentOutOfRangeException"><paramref name="op"/> is not a known operator.</exception>
		private static Func<string, string, bool> TextPredicateFor(TextOp op, StringComparison comparison) =>
			op switch
			{
				TextOp.Contains => (text, value) => text.IndexOf(value, comparison) >= 0,
				TextOp.StartsWith => (text, value) => text.StartsWith(value, comparison),
				TextOp.EndsWith => (text, value) => text.EndsWith(value, comparison),
				TextOp.Equals => (text, value) => string.Equals(text, value, comparison),
				_ => throw new ArgumentOutOfRangeException(nameof(op), op, "Unknown text operator.")
			};

		/// <summary>
		/// How <paramref name="column"/> compares its text, or null when it holds something other than
		/// text.
		/// </summary>
		/// <typeparam name="TValue">Column's value type.</typeparam>
		/// <param name="column">Column being compared.</param>
		/// <returns>The comparison, or null.</returns>
		/// <remarks>
		/// <see cref="TextColumn{T}.Comparison"/> governs every other test on the column, so an ordering
		/// that ignored it would leave one column matching one way and ordering another. A string column
		/// that is not a <see cref="TextColumn{T}"/> has nowhere to state a comparison and falls to
		/// ordinal, which is what its equality would have done anyway.
		/// </remarks>
		private static StringComparison? TextComparisonOf<TValue>(TableColumn<T, TValue> column) =>
			typeof(TValue) != typeof(string)
				? null
				: column is TextColumn<T> text ? text.Comparison : StringComparison.Ordinal;

		/// <summary>Orders two of the column's values.</summary>
		/// <typeparam name="TValue">Column's value type.</typeparam>
		/// <param name="column">Column being compared.</param>
		/// <returns>The comparer.</returns>
		/// <remarks>
		/// <see cref="Comparer{TValue}.Default"/> orders strings by the machine's current culture, so the
		/// same filter kept the same rows only on the machine that built it.
		/// </remarks>
		private static IComparer<TValue> OrderingFor<TValue>(TableColumn<T, TValue> column) =>
			TextComparisonOf(column) is { } comparison
				? (IComparer<TValue>)StringComparer.FromComparison(comparison)
				: Comparer<TValue>.Default;

		/// <summary>Compares two of the column's values for equality.</summary>
		/// <typeparam name="TValue">Column's value type.</typeparam>
		/// <param name="column">Column being compared.</param>
		/// <returns>The comparer.</returns>
		private static IEqualityComparer<TValue> EqualityFor<TValue>(TableColumn<T, TValue> column) =>
			TextComparisonOf(column) is { } comparison
				? (IEqualityComparer<TValue>)StringComparer.FromComparison(comparison)
				: EqualityComparer<TValue>.Default;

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
