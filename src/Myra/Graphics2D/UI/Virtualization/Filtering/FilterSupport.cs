#nullable enable

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Myra.Graphics2D.UI.Virtualization
{
	/// <summary>
	/// What a column offers a filtering UI: the tests it accepts, which one to open on, and where a list
	/// of its values comes from.
	/// <para>
	/// Immutable. The shaping methods return copies, so a catalogue's defaults can be narrowed per column
	/// without the catalogue noticing.
	/// </para>
	/// </summary>
	/// <typeparam name="T">Row type the clauses test.</typeparam>
	public sealed class FilterSupport<T>
	{
		/// <summary>Tests this column accepts, in the order a UI should show them.</summary>
		public IReadOnlyList<FilterOperator<T>> Operators { get; }

		/// <summary>Test to open on, or null for the first of <see cref="Operators"/>.</summary>
		public FilterOperator<T>? Default { get; }

		/// <summary>
		/// Supplies the values this column can hold, for a UI offering a list to pick from. Null leaves
		/// that to the source, and failing that to the operators' own input kinds.
		/// </summary>
		/// <remarks>
		/// Nothing is cached here. A source decides what it caches, if anything, and a list that can
		/// change is re-asked when it is next shown.
		/// </remarks>
		public Func<CancellationToken, ValueTask<IReadOnlyList<object?>>>? Terms { get; }

		/// <summary>Creates a column's filtering support.</summary>
		/// <param name="operators">Tests this column accepts.</param>
		/// <param name="default">Test to open on, or null for the first one.</param>
		/// <param name="terms">Supplies the column's values, or null.</param>
		/// <exception cref="ArgumentNullException"><paramref name="operators"/> is null, or one is.</exception>
		/// <exception cref="ArgumentException">
		/// <paramref name="operators"/> is empty, two share a name, or <paramref name="default"/> is not
		/// among them.
		/// </exception>
		public FilterSupport(
			IReadOnlyList<FilterOperator<T>> operators,
			FilterOperator<T>? @default = null,
			Func<CancellationToken, ValueTask<IReadOnlyList<object?>>>? terms = null
		)
		{
			if (operators == null)
			{
				throw new ArgumentNullException(nameof(operators));
			}

			if (operators.Count == 0)
			{
				throw new ArgumentException("A filterable column offers at least one test.", nameof(operators));
			}

			var copy = new FilterOperator<T>[operators.Count];
			var names = new HashSet<string>(StringComparer.Ordinal);

			for (var i = 0; i < copy.Length; i++)
			{
				copy[i] = operators[i]
					?? throw new ArgumentNullException(nameof(operators), "An operator is null.");

				if (!names.Add(copy[i].Name))
				{
					throw new ArgumentException(
						$"Two operators are named '{copy[i].Name}', so a stored filter could not say which.",
						nameof(operators));
				}
			}

			if (@default != null && Array.IndexOf(copy, @default) < 0)
			{
				throw new ArgumentException(
					"The default is not one of the operators offered.",
					nameof(@default));
			}

			Operators = copy;
			Default = @default;
			Terms = terms;
		}

		/// <summary>The operator stored under a name.</summary>
		/// <param name="name">Name to look up.</param>
		/// <returns>The operator, or null when this column does not offer it.</returns>
		public FilterOperator<T>? Find(string name)
		{
			for (var i = 0; i < Operators.Count; i++)
			{
				if (string.Equals(Operators[i].Name, name, StringComparison.Ordinal))
				{
					return Operators[i];
				}
			}

			return null;
		}

		/// <summary>The same support offering only the named tests, in the order named.</summary>
		/// <param name="names">Names to keep.</param>
		/// <returns>The narrowed copy.</returns>
		/// <exception cref="ArgumentNullException"><paramref name="names"/> is null.</exception>
		/// <exception cref="ArgumentException">A name is not offered by this column.</exception>
		/// <remarks>The default is kept when it survives the narrowing, and dropped when it does not.</remarks>
		public FilterSupport<T> Only(params string[] names)
		{
			if (names == null)
			{
				throw new ArgumentNullException(nameof(names));
			}

			var kept = new FilterOperator<T>[names.Length];
			for (var i = 0; i < names.Length; i++)
			{
				kept[i] = Find(names[i])
					?? throw new ArgumentException(
						$"This column does not offer '{names[i]}'.",
						nameof(names));
			}

			var carried = Default != null && Array.IndexOf(kept, Default) >= 0 ? Default : null;

			return new FilterSupport<T>(kept, carried, Terms);
		}

		/// <summary>The same support with one test relabelled.</summary>
		/// <param name="name">Name of the test to relabel.</param>
		/// <param name="label">Text to show.</param>
		/// <returns>The relabelled copy.</returns>
		/// <exception cref="ArgumentException">The name is not offered by this column.</exception>
		public FilterSupport<T> WithLabel(string name, string label)
		{
			var target = Find(name)
				?? throw new ArgumentException($"This column does not offer '{name}'.", nameof(name));

			var relabelled = target.WithLabel(label);
			var copy = new FilterOperator<T>[Operators.Count];

			for (var i = 0; i < copy.Length; i++)
			{
				copy[i] = ReferenceEquals(Operators[i], target) ? relabelled : Operators[i];
			}

			return new FilterSupport<T>(
				copy,
				ReferenceEquals(Default, target) ? relabelled : Default,
				Terms);
		}

		/// <summary>The same support opening on a different test.</summary>
		/// <param name="name">Name of the test to open on.</param>
		/// <returns>The copy.</returns>
		/// <exception cref="ArgumentException">The name is not offered by this column.</exception>
		public FilterSupport<T> OpeningOn(string name)
		{
			var target = Find(name)
				?? throw new ArgumentException($"This column does not offer '{name}'.", nameof(name));

			return new FilterSupport<T>(Operators, target, Terms);
		}

		/// <summary>The same support drawing its value list from somewhere.</summary>
		/// <param name="terms">Supplies the column's values.</param>
		/// <returns>The copy.</returns>
		public FilterSupport<T> WithTerms(Func<CancellationToken, ValueTask<IReadOnlyList<object?>>>? terms) =>
			new FilterSupport<T>(Operators, Default, terms);

		/// <summary>The same support with extra tests appended.</summary>
		/// <param name="operators">Tests to add.</param>
		/// <returns>The copy.</returns>
		/// <exception cref="ArgumentNullException"><paramref name="operators"/> is null.</exception>
		/// <exception cref="ArgumentException">One of them shares a name with a test already offered.</exception>
		public FilterSupport<T> And(params FilterOperator<T>[] operators)
		{
			if (operators == null)
			{
				throw new ArgumentNullException(nameof(operators));
			}

			var copy = new FilterOperator<T>[Operators.Count + operators.Length];
			for (var i = 0; i < Operators.Count; i++)
			{
				copy[i] = Operators[i];
			}

			for (var i = 0; i < operators.Length; i++)
			{
				copy[Operators.Count + i] = operators[i];
			}

			return new FilterSupport<T>(copy, Default, Terms);
		}
	}
}
