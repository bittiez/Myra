#nullable enable

using System;
using System.Collections.Generic;
using System.ComponentModel;

namespace Myra.Graphics2D.UI
{
	/// <summary>
	/// The chosen values of a multi-value field, each a <see cref="Chip"/>, flowing onto as many lines as
	/// the width needs. What offers the values - a combo box, a text box, a menu - is the caller's to place;
	/// this holds only what was chosen.
	/// <para>
	/// The set is the widget's own: <see cref="Add"/> and <see cref="Remove"/> are the way in and out, and
	/// a chip's close button goes through <see cref="Remove"/> like anything else.
	/// </para>
	/// </summary>
	/// <typeparam name="T">The chosen value - an enum member, an id, a name.</typeparam>
	public class ChipSet<T> : WrapPanel where T : notnull
	{
		private const int DEFAULT_SPACING = 4;

		private readonly Dictionary<T, Chip> _chips;

		/// <summary>
		/// Pick order. <see cref="_chips"/> cannot give it: dictionary enumeration order holds only until a
		/// removal frees a slot for a later add.
		/// </summary>
		private readonly List<T> _order = new List<T>();

		private Func<T, string> _textSelector = DefaultTextSelector;

		/// <summary>Gets every value currently chosen, in the order it was chosen.</summary>
		[Browsable(false)]
		public IReadOnlyList<T> Values => _order;

		/// <summary>Gets how many values are chosen.</summary>
		[Browsable(false)]
		public int Count => _order.Count;

		/// <summary>
		/// Gets or sets how a value reads on its chip. Defaults to <see cref="object.ToString"/>. Assigning
		/// re-captions the chips already shown.
		/// </summary>
		[Browsable(false)]
		public Func<T, string> TextSelector
		{
			get => _textSelector;

			set
			{
				_textSelector = value ?? throw new ArgumentNullException(nameof(value));

				foreach (KeyValuePair<T, Chip> pair in _chips)
				{
					pair.Value.Text = _textSelector(pair.Key);
				}
			}
		}

		/// <summary>Occurs after any change to the chosen set.</summary>
		public event EventHandler? ValuesChanged;

		/// <summary>Initializes a new instance of the <see cref="ChipSet{T}"/> class.</summary>
		/// <param name="comparer">How values are told apart, or null for the type's own equality.</param>
		public ChipSet(IEqualityComparer<T>? comparer = null)
		{
			_chips = new Dictionary<T, Chip>(comparer);

			Orientation = Orientation.Horizontal;
			HorizontalSpacing = DEFAULT_SPACING;
			VerticalSpacing = DEFAULT_SPACING;
		}

		/// <summary>Whether <paramref name="value"/> is already chosen.</summary>
		/// <param name="value">The value to look for.</param>
		/// <returns>True if it is.</returns>
		public bool Contains(T value) => _chips.ContainsKey(value);

		/// <summary>Chooses <paramref name="value"/>, unless it is chosen already.</summary>
		/// <param name="value">The value to choose.</param>
		/// <returns>Whether the set changed.</returns>
		public bool Add(T value)
		{
			if (!AddChip(value))
			{
				return false;
			}

			ValuesChanged?.Invoke(this, EventArgs.Empty);

			return true;
		}

		/// <summary>Un-chooses <paramref name="value"/>.</summary>
		/// <param name="value">The value to drop.</param>
		/// <returns>Whether the set changed.</returns>
		public bool Remove(T value)
		{
			if (!_chips.TryGetValue(value, out Chip? chip))
			{
				return false;
			}

			_chips.Remove(value);
			_order.Remove(value);
			Widgets.Remove(chip);

			ValuesChanged?.Invoke(this, EventArgs.Empty);

			return true;
		}

		/// <summary>Un-chooses everything, raising <see cref="ValuesChanged"/> once rather than per chip.</summary>
		/// <returns>Whether anything was chosen to begin with.</returns>
		public bool Clear()
		{
			if (_order.Count == 0)
			{
				return false;
			}

			_chips.Clear();
			_order.Clear();
			Widgets.Clear();

			ValuesChanged?.Invoke(this, EventArgs.Empty);

			return true;
		}

		/// <summary>
		/// Fills the set in without raising <see cref="ValuesChanged"/>, for values that came from storage
		/// rather than from the user.
		/// </summary>
		/// <param name="values">Values to choose. Null is treated as none.</param>
		public void Seed(IEnumerable<T>? values)
		{
			foreach (T value in values ?? Array.Empty<T>())
			{
				AddChip(value);
			}
		}

		private static string DefaultTextSelector(T value) => value?.ToString() ?? string.Empty;

		/// <summary>Builds and seats one chip.</summary>
		/// <param name="value">The value it stands for.</param>
		/// <returns>Whether a chip was added.</returns>
		private bool AddChip(T value)
		{
			if (_chips.ContainsKey(value))
			{
				return false;
			}

			var chip = new Chip { Text = _textSelector(value) };

			chip.Closed += (sender, args) => Remove(value);

			_chips.Add(value, chip);
			_order.Add(value);
			Widgets.Add(chip);

			return true;
		}
	}
}
