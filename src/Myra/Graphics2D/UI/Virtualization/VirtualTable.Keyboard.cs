#nullable enable

using System;
using Microsoft.Xna.Framework.Input;
using Myra.Graphics2D;

namespace Myra.Graphics2D.UI.Virtualization
{
	// Keyboard navigation: a row cursor the arrows move, and type-ahead to jump by name.
	partial class VirtualTable<T>
	{
		#region Private members

		/// <summary>How long a gap between keystrokes starts a new type-ahead search.</summary>
		private static readonly TimeSpan TypeAheadWindow = TimeSpan.FromSeconds(1);

		private bool _keyboardNavigation = true;
		private int _focusedRow = -1;
		private string _typeAhead = string.Empty;
		private DateTime _lastTypeAhead = DateTime.MinValue;

		#endregion

		#region Public accessors

		/// <summary>
		/// Whether the table answers the keyboard: arrows, Home, End, Page Up and Page Down move the row
		/// cursor, space toggles it, and typing jumps to a row by name.
		/// </summary>
		/// <remarks>
		/// Also what makes the table take keyboard focus at all. Left off, an in-cell editor keeps focus
		/// when its row is clicked; turned on, the table takes focus and the cursor becomes the thing the
		/// keyboard drives.
		/// </remarks>
		public bool KeyboardNavigation
		{
			get => _keyboardNavigation;

			set
			{
				if (value == _keyboardNavigation)
				{
					return;
				}

				_keyboardNavigation = value;
				AcceptsKeyboardFocus = value;

				if (!value)
				{
					ResetCursor();
				}

				InvalidateArrange();
			}
		}

		/// <summary>
		/// Row the keyboard cursor sits on, or -1 when it sits nowhere. Not the selection: ctrl with an
		/// arrow moves the cursor and leaves the selection where it is.
		/// </summary>
		public int FocusedRowIndex
		{
			get => _focusedRow;

			set
			{
				var clamped = ClampRow(value);
				if (clamped == _focusedRow)
				{
					return;
				}

				_focusedRow = clamped;
				InvalidateArrange();
			}
		}

		/// <summary>
		/// The text a row is matched against when the user types at the table - typing "pot" moves the
		/// cursor to the first row whose text starts with it. Null, the default, means no type-ahead.
		/// </summary>
		/// <remarks>
		/// Setting it is what turns the feature on, and the text need not be anything a column displays:
		/// <code>
		/// table.TypeAheadAccessor = row =&gt; row.Name;           // find a row by what it is called
		/// table.TypeAheadAccessor = row =&gt; row.SerialNumber;   // or by something not on screen
		/// </code>
		/// Off by default because a table that answers typing swallows every letter while it holds focus,
		/// which is a thing to ask for rather than to inherit - a host with its own keyboard shortcuts
		/// loses them for as long as the table is focused.
		/// </remarks>
		public Func<T, string>? TypeAheadAccessor { get; set; }

		/// <summary>
		/// Outline drawn around the cursor's row, or null to draw none.
		/// </summary>
		/// <remarks>
		/// An outline rather than a background, because the cursor and the selection are different things
		/// that can sit on the same row - ctrl with an arrow moves one and not the other, and a row needs to
		/// be able to show both at once.
		/// </remarks>
		public IBrush? FocusedRowBorder { get; set; }

		/// <summary>Thickness of that outline, in pixels.</summary>
		public int FocusedRowBorderWidthPx { get; set; } = 1;

		#endregion

		#region Myra overrides

		/// <inheritdoc />
		public override void OnKeyDown(Keys k)
		{
			base.OnKeyDown(k);

			if (!_keyboardNavigation || RowCount == 0)
			{
				return;
			}

			switch (k)
			{
				case Keys.Up:
					MoveCursor(_focusedRow < 0 ? 0 : _focusedRow - 1);
					break;

				case Keys.Down:
					MoveCursor(_focusedRow < 0 ? 0 : _focusedRow + 1);
					break;

				case Keys.Home:
					MoveCursor(0);
					break;

				case Keys.End:
					MoveCursor(RowCount - 1);
					break;

				case Keys.PageUp:
					MoveCursor((_focusedRow < 0 ? 0 : _focusedRow) - PageRowCount());
					break;

				case Keys.PageDown:
					MoveCursor((_focusedRow < 0 ? 0 : _focusedRow) + PageRowCount());
					break;

				case Keys.Space:
					ToggleFocusedRow();
					break;
			}
		}

		/// <inheritdoc />
		public override void OnChar(char c)
		{
			base.OnChar(c);

			if (!_keyboardNavigation || char.IsControl(c))
			{
				return;
			}

			var now = DateTime.UtcNow;
			var lapsed = now - _lastTypeAhead > TypeAheadWindow;

			// Space is the one key both paths claim: Myra maps it to ' ', so it arrives at OnKeyDown as a
			// row toggle and here as a character. A prefix cannot usefully begin with a space, so a space
			// that would start a search is left to the toggle - one inside a search still belongs to it.
			if (c == ' ' && (lapsed || _typeAhead.Length == 0))
			{
				return;
			}

			_lastTypeAhead = now;
			_typeAhead = lapsed || IsRepeatOf(c) ? c.ToString() : _typeAhead + c;

			if (TryFindByPrefix(_typeAhead, out var index))
			{
				MoveCursorTo(index, extend: false, selectionOnly: false);
			}
		}

		#endregion

		#region Private methods

		/// <summary>
		/// Moves the cursor, taking the modifiers into account, and brings it into view.
		/// </summary>
		/// <param name="index">Row to move to; clamped.</param>
		private void MoveCursor(int index) =>
			MoveCursorTo(index, Desktop?.IsShiftDown == true, Desktop?.IsControlDown == true);

		/// <summary>
		/// Moves the cursor and decides what it does to the selection on the way.
		/// </summary>
		/// <param name="index">Row to move to; clamped.</param>
		/// <param name="extend">Shift: grow the range from the anchor instead of replacing it.</param>
		/// <param name="selectionOnly">Ctrl: move the cursor and leave the selection alone.</param>
		/// <remarks>
		/// The scroll happens before the selection so the row is realized by the time anything reads it -
		/// a row outside the window has no widget and, over an on-demand source, may have no data either.
		/// </remarks>
		private void MoveCursorTo(int index, bool extend, bool selectionOnly)
		{
			var target = ClampRow(index);
			if (target < 0)
			{
				return;
			}

			_focusedRow = target;
			ScrollIntoView(target);

			if (selectionOnly || TableSelectionMode == TableSelectionMode.None)
			{
				InvalidateArrange();

				return;
			}

			if (extend && TableSelectionMode == TableSelectionMode.Multi && _rangeAnchor >= 0)
			{
				RestoreRangeBase();
				SelectRange(_rangeAnchor, target);

				return;
			}

			// SelectOnly, not Select: a plain arrow replaces the selection the way a plain click does,
			// where Select would add the row to whatever was already there.
			SelectOnly(target);
			_rangeAnchor = target;
			CaptureRangeBase();
		}

		/// <summary>Space: toggles the cursor's row where more than one row may be selected.</summary>
		private void ToggleFocusedRow()
		{
			if (_focusedRow < 0 || TableSelectionMode != TableSelectionMode.Multi)
			{
				return;
			}

			SetSelectedRange(_focusedRow, _focusedRow, !IsSelected(_focusedRow));
			_rangeAnchor = _focusedRow;
			CaptureRangeBase();
		}

		/// <summary>
		/// Whether a character is the one already being searched for, repeated.
		/// </summary>
		/// <param name="c">The character typed.</param>
		/// <returns>True when the buffer is nothing but that character.</returns>
		/// <remarks>
		/// Typing the same letter again walks the rows beginning with it rather than searching for the
		/// letter doubled, which is what every file manager does and what nobody means by "rr".
		/// </remarks>
		private bool IsRepeatOf(char c)
		{
			if (_typeAhead.Length == 0)
			{
				return false;
			}

			foreach (var existing in _typeAhead)
			{
				if (char.ToUpperInvariant(existing) != char.ToUpperInvariant(c))
				{
					return false;
				}
			}

			return true;
		}

		/// <summary>
		/// Finds the next row whose type-ahead text starts with <paramref name="prefix"/>, wrapping.
		/// </summary>
		/// <param name="prefix">Characters typed so far.</param>
		/// <param name="index">The row found.</param>
		/// <returns>False when nothing resident matches.</returns>
		/// <remarks>
		/// Resident rows only. A row the source has not delivered has no text to compare, and fetching the
		/// whole table to answer a keystroke is the one thing a virtualized table must not do.
		/// </remarks>
		private bool TryFindByPrefix(string prefix, out int index)
		{
			index = -1;

			var source = _source;
			var accessor = TypeAheadAccessor;
			if (source == null || accessor == null || prefix.Length == 0)
			{
				return false;
			}

			// From the row after the cursor, so repeating a letter walks the matches.
			var count = source.LoadedCount;
			var start = _focusedRow < 0 ? 0 : _focusedRow + (prefix.Length == 1 ? 1 : 0);

			for (var step = 0; step < count; step++)
			{
				var candidate = (start + step) % count;

				if (!source.TryGetRow(candidate, out var item) || item == null)
				{
					continue;
				}

				var text = accessor(item);
				if (text != null && text.StartsWith(prefix, StringComparison.CurrentCultureIgnoreCase))
				{
					index = candidate;

					return true;
				}
			}

			return false;
		}

		/// <summary>
		/// Outlines the row the cursor sits on.
		/// </summary>
		/// <param name="row">The row being bound.</param>
		/// <param name="index">Row index.</param>
		private void RefreshRowCursor(VirtualTableRow row, int index)
		{
			var focused = _keyboardNavigation && index == _focusedRow && FocusedRowBorder != null;

			row.Border = focused ? FocusedRowBorder : null;
			row.BorderThickness = focused ? new Thickness(Math.Max(1, FocusedRowBorderWidthPx)) : default(Thickness);
		}

		/// <summary>Puts the cursor nowhere and abandons any search in progress.</summary>
		private void ResetCursor()
		{
			_focusedRow = -1;
			_typeAhead = string.Empty;
		}

		/// <summary>Keeps a row index inside the table, or -1 when there are no rows.</summary>
		/// <param name="index">Index to clamp.</param>
		/// <returns>The clamped index.</returns>
		private int ClampRow(int index)
		{
			var count = RowCount;

			return count == 0 ? -1 : Math.Clamp(index, 0, count - 1);
		}

		#endregion
	}
}
