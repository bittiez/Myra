#nullable enable

using System;
using System.Collections.Generic;

namespace Myra.Graphics2D.UI.Virtualization
{
	/// <summary>
	/// A search for several terms across several columns: every term has to be found, in any of them.
	/// </summary>
	/// <remarks>
	/// One clause rather than a disjunction of per-column tests, so the intent survives to whoever runs it.
	/// A plain visitor lowers it to the same AND-of-ORs it would have been written as; one with full text
	/// behind it (SQLite FTS5, a document store) emits a single predicate instead of recognising a
	/// fan-out - which is also the shape that multiplies query nodes.
	/// <para>
	/// Matching is per column, not against the row's values joined together. AG Grid joins them, which
	/// lets a term match across the boundary between two columns; MUI does not, and neither does this.
	/// </para>
	/// </remarks>
	/// <typeparam name="T">Row type searched.</typeparam>
	public sealed class FreeTextClause<T> : FilterClause<T>
	{
		/// <summary>Columns searched.</summary>
		public IReadOnlyList<TextColumn<T>> Columns { get; }

		/// <summary>Terms looked for, all of which must be found.</summary>
		public IReadOnlyList<string> Terms { get; }

		/// <summary>How each term is tested.</summary>
		public TextOp Op { get; }

		/// <summary>Creates a search over copies of the given columns and terms.</summary>
		/// <param name="columns">Columns to search.</param>
		/// <param name="terms">Terms to look for.</param>
		/// <param name="op">How each term is tested.</param>
		/// <exception cref="ArgumentNullException">An argument is null, or an element is.</exception>
		/// <exception cref="ArgumentException">Either list is empty.</exception>
		public FreeTextClause(IReadOnlyList<TextColumn<T>> columns, IReadOnlyList<string> terms, TextOp op)
		{
			if (columns == null)
			{
				throw new ArgumentNullException(nameof(columns));
			}

			if (terms == null)
			{
				throw new ArgumentNullException(nameof(terms));
			}

			if (columns.Count == 0)
			{
				throw new ArgumentException("A search with no columns matches nothing.", nameof(columns));
			}

			if (terms.Count == 0)
			{
				throw new ArgumentException("A search with no terms matches everything.", nameof(terms));
			}

			var columnCopy = new TextColumn<T>[columns.Count];
			for (var i = 0; i < columnCopy.Length; i++)
			{
				columnCopy[i] = columns[i]
					?? throw new ArgumentNullException(nameof(columns), "A column is null.");
			}

			var termCopy = new string[terms.Count];
			for (var i = 0; i < termCopy.Length; i++)
			{
				termCopy[i] = terms[i] ?? throw new ArgumentNullException(nameof(terms), "A term is null.");
			}

			Columns = columnCopy;
			Terms = termCopy;
			Op = op;
		}

		/// <inheritdoc />
		public override void Accept(IFilterVisitor<T> visitor)
		{
			if (visitor == null)
			{
				throw new ArgumentNullException(nameof(visitor));
			}

			visitor.VisitFreeText(this);
		}
	}
}
