#nullable enable

using System;
using System.Collections.Generic;
using Myra.Graphics2D.UI.Styles;

namespace Myra.Graphics2D.UI.Virtualization
{
	/// <summary>
	/// How every column's data cells are painted. One object on the table; a single column overrides its
	/// text through <see cref="TableColumn{T}.TextStyle"/>.
	/// </summary>
	public sealed class TableColumnStyle
	{
		#region Public events

		/// <summary>Raised whenever any value here changes, so the table can repaint.</summary>
		public event Action? Changed;

		#endregion

		#region Private members

		private IBrush? _background;
		private LineStyle? _separator;
		private Thickness _padding = default;
		private LabelStyle? _textStyle;
		private HorizontalAlignment? _horizontalAlignment;
		private VerticalAlignment? _verticalAlignment;

		#endregion

		#region Public accessors

		/// <summary>Behind every column, under the rows' own backgrounds</summary>
		public IBrush? Background
		{
			get => _background;

			set => Set(ref _background, value);
		}

		/// <summary>Divider between columns, drawn down the rows only</summary>
		public LineStyle? Separator
		{
			get => _separator;

			set => Set(ref _separator, value);
		}

		/// <summary>Padding inside every data cell</summary>
		public Thickness Padding
		{
			get => _padding;

			set => Set(ref _padding, value);
		}

		/// <summary>
		/// Font and colour for data cells, or null for the stylesheet's own. A font carries its own size,
		/// so <see cref="LabelStyle.Font"/> settles both.
		/// </summary>
		/// <remarks>
		/// Reaches cells a column builds as a <see cref="Label"/>, which is what the built-in text and
		/// number columns build. A column building anything else styles it itself.
		/// </remarks>
		public LabelStyle? TextStyle
		{
			get => _textStyle;

			set => Set(ref _textStyle, value);
		}

		/// <summary>
		/// How data cells sit across their width when a column says nothing, or null to leave each column
		/// its own default.
		/// </summary>
		public HorizontalAlignment? HorizontalAlignment
		{
			get => _horizontalAlignment;

			set => Set(ref _horizontalAlignment, value);
		}

		/// <summary>How data cells sit down their height when a column says nothing.</summary>
		public VerticalAlignment? VerticalAlignment
		{
			get => _verticalAlignment;

			set => Set(ref _verticalAlignment, value);
		}

		#endregion

		#region Public methods

		/// <summary>Copies another style, raising <see cref="Changed"/> once.</summary>
		/// <param name="other">Style to copy, or null to clear every value.</param>
		public void CopyFrom(TableColumnStyle? other)
		{
			_suppress = true;

			try
			{
				Background = other?.Background;
				Separator = other?.Separator;
				Padding = other?.Padding ?? default;
				TextStyle = other?.TextStyle;
			HorizontalAlignment = other?.HorizontalAlignment;
			VerticalAlignment = other?.VerticalAlignment;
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
