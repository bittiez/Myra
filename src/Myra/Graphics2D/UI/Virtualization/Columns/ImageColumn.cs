#nullable enable

using System;
using System.Collections.Generic;

namespace Myra.Graphics2D.UI.Virtualization
{
	/// <summary>
	/// Image column. Derives from the untyped base rather than the typed one because images have no
	/// ordering and no comparable value, so sort terms and filter clauses would be dead weight.
	/// </summary>
	/// <typeparam name="T">Row type the column reads.</typeparam>
	public sealed class ImageColumn<T> : TableColumn<T>
	{
		/// <summary>Reads the cell image out of a row.</summary>
		public Func<T, IImage?> ImageAccessor { get; }

		/// <summary>Creates an image column.</summary>
		/// <param name="header">Text shown in the header row.</param>
		/// <param name="accessor">Reads the cell image out of a row.</param>
		/// <param name="sizing">Width mode, or null for <see cref="ColumnSizing.Auto()"/>.</param>
		/// <exception cref="ArgumentNullException"><paramref name="header"/> or <paramref name="accessor"/> is null.</exception>
		public ImageColumn(string header, Func<T, IImage?> accessor, ColumnSizing? sizing = null)
			: base(header, sizing, null)
		{
			ImageAccessor = accessor ?? throw new ArgumentNullException(nameof(accessor));
		}

		/// <inheritdoc />
		protected internal override HorizontalAlignment DefaultHorizontalAlignment =>
			Myra.Graphics2D.UI.HorizontalAlignment.Center;

		/// <inheritdoc />
		public override Widget CreateCell() =>
			new Image
			{
				ClipToBounds = true
			};

		/// <inheritdoc />
		public override void Bind(Widget cell, T item) => ((Image)cell).Renderable = ImageAccessor(item);

		/// <inheritdoc />
		public override void BindPlaceholder(Widget cell) => ((Image)cell).Renderable = null;

		/// <inheritdoc />
		/// <returns>Always null - images have no ordering.</returns>
		public override IComparer<T>? CreateComparer(bool descending) => null;
	}
}
