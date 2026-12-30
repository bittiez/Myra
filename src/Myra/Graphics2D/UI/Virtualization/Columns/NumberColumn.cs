#nullable enable

using System;
using System.Globalization;
using FontStashSharp.RichText;

namespace Myra.Graphics2D.UI.Virtualization
{
	/// <summary>
	/// Numeric column rendered as right-aligned text.
	/// </summary>
	/// <typeparam name="T">Row type the column reads.</typeparam>
	/// <typeparam name="TValue">Numeric type the accessor returns, nullable or not.</typeparam>
	public sealed class NumberColumn<T, TValue> : TableColumn<T, TValue>
	{
		/// <summary>
		/// Composite format string such as <c>"{0:N0}"</c>, or null for plain
		/// <see cref="object.ToString"/>. Applied against the current culture.
		/// </summary>
		public string? Format { get; set; }

		/// <summary>Creates a numeric column.</summary>
		/// <param name="header">Text shown in the header row.</param>
		/// <param name="accessor">Reads the cell value out of a row.</param>
		/// <param name="sizing">Width mode, or null for <see cref="ColumnSizing.Auto()"/>.</param>
		/// <param name="remoteKey">Remote column name, or null for an in-memory-only column.</param>
		/// <param name="format">Composite format string, or null for plain <see cref="object.ToString"/>.</param>
		/// <exception cref="ArgumentNullException"><paramref name="header"/> or <paramref name="accessor"/> is null.</exception>
		public NumberColumn(string header, Func<T, TValue> accessor,
			ColumnSizing? sizing = null, string? remoteKey = null, string? format = null)
			: base(header, accessor, sizing, remoteKey)
		{
			Format = format;

			// Vended here rather than in the factory, so a column built directly offers the same tests.
			// Assigning null is how a column opts out; ResetFilterSupport puts it back.
			ResetFilterSupport();
		}

		/// <inheritdoc />
		protected internal override HorizontalAlignment DefaultHorizontalAlignment =>
			Myra.Graphics2D.UI.HorizontalAlignment.Right;

		/// <inheritdoc />
		public override void ResetFilterSupport() => FilterSupport = NumberFilters.For(this);

		/// <inheritdoc />
		public override Widget CreateCell() =>
			new Label
			{
				Wrap = false,
				AutoEllipsisMethod = AutoEllipsisMethod.Character,
				ClipToBounds = true
			};

		/// <inheritdoc />
		public override void Bind(Widget cell, T item)
		{
			var value = Accessor(item);

			((Label)cell).Text = Format == null
				? value?.ToString() ?? string.Empty
				: string.Format(CultureInfo.CurrentCulture, Format, value);
		}

		/// <inheritdoc />
		public override void BindPlaceholder(Widget cell) => ((Label)cell).Text = PlaceholderText;
	}
}
