#nullable enable

using System;

namespace Myra.Graphics2D.UI.Virtualization
{
	/// <summary>
	/// One column's contribution to a sort order. Holds the non-generic column base because neither
	/// consumer needs the value type: an in-memory source composes
	/// <see cref="TableColumn{T}.CreateComparer"/> and a remote one reads
	/// <see cref="TableColumn{T}.RemoteKey"/>.
	/// </summary>
	/// <typeparam name="T">Row type being sorted.</typeparam>
	public readonly struct SortSpec<T>
	{
		/// <summary>Column to sort by.</summary>
		public TableColumn<T> Column { get; }

		/// <summary>True to sort high to low.</summary>
		public bool Descending { get; }

		/// <summary>Creates a sort term.</summary>
		/// <param name="column">Column to sort by.</param>
		/// <param name="descending">True to sort high to low.</param>
		/// <exception cref="ArgumentNullException"><paramref name="column"/> is null.</exception>
		public SortSpec(TableColumn<T> column, bool descending)
		{
			Column = column ?? throw new ArgumentNullException(nameof(column));
			Descending = descending;
		}
	}
}
