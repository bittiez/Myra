#nullable enable

using System;
using System.Collections.Generic;
using Myra.Graphics2D.UI.Styles;

namespace Myra.Graphics2D.UI.Virtualization
{
	/// <summary>
	/// How every row is painted. One object on the table, not one per row.
	/// </summary>
	/// <remarks>
	/// Dividers are painted by the table over its own content rather than as borders on the rows: a row
	/// is a recycled widget whose neighbours change on every scroll tick, so a separator drawn as a
	/// border would travel with the pool slot instead of staying between two rows.
	/// </remarks>
	public sealed class TableRowStyle
	{
		#region Public events

		/// <summary>Raised whenever any value here changes, so the table can repaint.</summary>
		public event Action? Changed;

		#endregion

		#region Private members

		private IBrush? _background;
		private IBrush? _alternateBackground;
		private IBrush? _hoverBackground;
		private IBrush? _selectedBackground;
		private IBrush? _selectedHoverBackground;
		private LineStyle? _separator;
		private BorderStyle? _border;
		private Thickness _margin = default;
		private BorderStyle? _focusOutline;
		private int _defaultHeight = 20;

		#endregion

		#region Public accessors

		/// <summary>Behind every row</summary>
		public IBrush? Background
		{
			get => _background;

			set => Set(ref _background, value);
		}

		/// <summary>
		/// Behind alternate rows, over <see cref="Background"/>. Set alone for stripes against whatever
		/// the table's own background is.
		/// </summary>
		public IBrush? AlternateBackground
		{
			get => _alternateBackground;

			set => Set(ref _alternateBackground, value);
		}

		/// <summary>Behind the row under the pointer</summary>
		public IBrush? HoverBackground
		{
			get => _hoverBackground;

			set => Set(ref _hoverBackground, value);
		}

		/// <summary>Behind a selected row</summary>
		public IBrush? SelectedBackground
		{
			get => _selectedBackground;

			set => Set(ref _selectedBackground, value);
		}

		/// <summary>
		/// Behind a selected row under the pointer. Null falls back to <see cref="SelectedBackground"/>, so
		/// hovering a selected row never makes it look unselected.
		/// </summary>
		public IBrush? SelectedHoverBackground
		{
			get => _selectedHoverBackground;

			set => Set(ref _selectedHoverBackground, value);
		}

		/// <summary>Divider between one row and the next</summary>
		public LineStyle? Separator
		{
			get => _separator;

			set => Set(ref _separator, value);
		}

		/// <summary>
		/// Space outside each row, inside the band the table gave it.
		/// </summary>
		/// <remarks>
		/// Insets the row's own background and border, so rows read as separate cards rather than as one
		/// continuous surface. The band itself does not move, so scrolling is unaffected.
		/// </remarks>
		public Thickness Margin
		{
			get => _margin;

			set => Set(ref _margin, value);
		}

		/// <summary>Outline around each row</summary>
		public BorderStyle? Border
		{
			get => _border;

			set => Set(ref _border, value);
		}

		/// <summary>
		/// Outline around the row the keyboard cursor sits on.
		/// </summary>
		/// <remarks>
		/// An outline rather than a background: the cursor and the selection are different things that can
		/// sit on the same row, and one background cannot show both.
		/// </remarks>
		public BorderStyle? FocusOutline
		{
			get => _focusOutline;

			set => Set(ref _focusOutline, value);
		}

		/// <summary>Height a row takes when nothing else decides it, in pixels</summary>
		public int DefaultHeight
		{
			get => _defaultHeight;

			set => Set(ref _defaultHeight, value);
		}

		#endregion

		#region Public methods

		/// <summary>Copies another style, raising <see cref="Changed"/> once.</summary>
		/// <param name="other">Style to copy, or null to clear every value.</param>
		public void CopyFrom(TableRowStyle? other)
		{
			_suppress = true;

			try
			{
				Background = other?.Background;
				AlternateBackground = other?.AlternateBackground;
				HoverBackground = other?.HoverBackground;
				SelectedBackground = other?.SelectedBackground;
				SelectedHoverBackground = other?.SelectedHoverBackground;
				Separator = other?.Separator;
				Border = other?.Border;
			Margin = other?.Margin ?? default;
				FocusOutline = other?.FocusOutline;
				DefaultHeight = other?.DefaultHeight ?? 20;
			}
			finally
			{
				_suppress = false;
			}

			Changed?.Invoke();
		}

		#endregion

		#region Private methods

		private bool _suppress;

		/// <summary>Stores a value and reports the change, unless a copy is in progress.</summary>
		/// <param name="field">Backing field.</param>
		/// <param name="value">New value.</param>
		/// <typeparam name="TValue">Value type.</typeparam>
		private void Set<TValue>(ref TValue field, TValue value)
		{
			if (EqualityComparer<TValue>.Default.Equals(field, value))
			{
				return;
			}

			field = value;

			if (!_suppress)
			{
				Changed?.Invoke();
			}
		}

		#endregion
	}
}
