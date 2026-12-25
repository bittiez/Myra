#nullable enable

using System;
using System.Collections.Generic;
using Myra.Graphics2D.UI.Styles;

namespace Myra.Graphics2D.UI.Virtualization
{
	/// <summary>
	/// How the header row is painted.
	/// </summary>
	public sealed class TableHeaderStyle
	{
		/// <summary>
		/// Marker beside the header of a column sorted low to high.
		/// </summary>
		/// <remarks>
		/// An arrow rather than a triangle. Myra's default font has no glyph for the small triangles
		/// U+25B4/U+25BE - they measure as five pixels wide and draw nothing - and the display-sized
		/// U+25B2/U+25BC pair is twice the ink of a capital letter. Verified by rendering each candidate
		/// and counting pixels, since a measured width is no evidence that a glyph exists.
		/// </remarks>
		public const string DefaultSortMarkerAscending = "\u2191";

		/// <summary>Marker beside the header of a column sorted high to low.</summary>
		public const string DefaultSortMarkerDescending = "\u2193";

		/// <summary>Gap between a header caption and its sort marker.</summary>
		public const int DefaultSortMarkerSpacing = 5;

		#region Public events

		/// <summary>Raised whenever any value here changes, so the table can repaint.</summary>
		public event Action? Changed;

		#endregion

		#region Private members

		private IBrush? _background;
		private LabelStyle? _textStyle;
		private Thickness _padding = default;
		private Thickness _margin = default;
		private LineStyle? _columnSeparator;
		private LineStyle? _separator;
		private string _sortMarkerAscending = DefaultSortMarkerAscending;
		private string _sortMarkerDescending = DefaultSortMarkerDescending;
		private int _sortMarkerSpacing = DefaultSortMarkerSpacing;

		#endregion

		#region Public accessors

		/// <summary>Behind the header row</summary>
		public IBrush? Background
		{
			get => _background;

			set => Set(ref _background, value);
		}

		/// <summary>
		/// Font and colour for header captions and the sort marker. A font carries its own size, so
		/// <see cref="LabelStyle.Font"/> settles both.
		/// </summary>
		public LabelStyle? TextStyle
		{
			get => _textStyle;

			set => Set(ref _textStyle, value);
		}

		/// <summary>Padding inside every header cell</summary>
		public Thickness Padding
		{
			get => _padding;

			set => Set(ref _padding, value);
		}

		/// <summary>
		/// Space outside the header, between its edge and whatever abuts it.
		/// </summary>
		/// <remarks>
		/// Distinct from <see cref="Padding"/>, which sits inside the border and under the background:
		/// only a margin opens a gap between the header's lower edge and the first row.
		/// </remarks>
		public Thickness Margin
		{
			get => _margin;

			set => Set(ref _margin, value);
		}

		/// <summary>Divider between header cells</summary>
		public LineStyle? ColumnSeparator
		{
			get => _columnSeparator;

			set => Set(ref _columnSeparator, value);
		}

		/// <summary>Divider under the header, between it and the rows</summary>
		public LineStyle? Separator
		{
			get => _separator;

			set => Set(ref _separator, value);
		}

		/// <summary>
		/// Text of the marker on a column sorted low to high. Ignored when
		/// <see cref="VirtualTable{T}.SortMarkerFactory"/> is set.
		/// </summary>
		/// <remarks>
		/// Styled rather than fixed because whether a glyph has any ink is a property of
		/// <see cref="TextStyle"/>'s font - see <see cref="DefaultSortMarkerAscending"/>. A host whose font
		/// carries neither arrow wants <see cref="VirtualTable{T}.SortMarkerFactory"/> with a
		/// <see cref="SortMarkerWidget"/>, which draws rather than types.
		/// </remarks>
		public string SortMarkerAscending
		{
			get => _sortMarkerAscending;

			set => Set(ref _sortMarkerAscending, value ?? DefaultSortMarkerAscending);
		}

		/// <summary>
		/// Text of the marker on a column sorted high to low. Ignored when
		/// <see cref="VirtualTable{T}.SortMarkerFactory"/> is set.
		/// </summary>
		public string SortMarkerDescending
		{
			get => _sortMarkerDescending;

			set => Set(ref _sortMarkerDescending, value ?? DefaultSortMarkerDescending);
		}

		/// <summary>Gap between a header caption and its sort marker</summary>
		public int SortMarkerSpacing
		{
			get => _sortMarkerSpacing;

			set => Set(ref _sortMarkerSpacing, value);
		}

		#endregion

		#region Public methods

		/// <summary>Copies another style, raising <see cref="Changed"/> once.</summary>
		/// <param name="other">Style to copy, or null to clear every value.</param>
		public void CopyFrom(TableHeaderStyle? other)
		{
			_suppress = true;

			try
			{
				Background = other?.Background;
				TextStyle = other?.TextStyle;
				Padding = other?.Padding ?? default;
				Margin = other?.Margin ?? default;
				ColumnSeparator = other?.ColumnSeparator;
				Separator = other?.Separator;
				SortMarkerAscending = other?.SortMarkerAscending ?? DefaultSortMarkerAscending;
				SortMarkerDescending = other?.SortMarkerDescending ?? DefaultSortMarkerDescending;
				SortMarkerSpacing = other?.SortMarkerSpacing ?? DefaultSortMarkerSpacing;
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
