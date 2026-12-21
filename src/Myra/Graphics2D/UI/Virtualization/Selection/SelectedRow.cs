#nullable enable

namespace Myra.Graphics2D.UI.Virtualization
{
	/// <summary>
	/// One selected row, materialized as far as it can be. A selection is a rule over keys, so a member
	/// may name a row that is not currently loaded and may not even be at a known index.
	/// </summary>
	/// <typeparam name="T">Row type.</typeparam>
	public readonly struct SelectedRow<T>
	{
		/// <summary>Where the row currently sits, or -1 when its key maps to no known index.</summary>
		public int Index { get; }

		/// <summary>The row's identity, or null for a row that has never been loaded.</summary>
		public object? Key { get; }

		/// <summary>Whether <see cref="Item"/> holds anything.</summary>
		public bool IsLoaded { get; }

		/// <summary>The row, or default when it is not resident.</summary>
		public T? Item { get; }

		/// <summary>Creates a materialized row.</summary>
		/// <param name="index">Where the row sits, or -1 when unknown.</param>
		/// <param name="key">The row's identity, or null.</param>
		/// <param name="isLoaded">Whether <paramref name="item"/> holds anything.</param>
		/// <param name="item">The row, or default.</param>
		public SelectedRow(int index, object? key, bool isLoaded, T? item)
		{
			Index = index;
			Key = key;
			IsLoaded = isLoaded;
			Item = item;
		}
	}
}
