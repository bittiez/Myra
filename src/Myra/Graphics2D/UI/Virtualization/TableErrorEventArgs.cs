#nullable enable

using System;

namespace Myra.Graphics2D.UI.Virtualization
{
	/// <summary>Carries a failed fetch to <see cref="VirtualTable{T}.FetchFailed"/>.</summary>
	public sealed class TableErrorEventArgs : EventArgs
	{
		/// <summary>Why the fetch failed.</summary>
		public Exception Error { get; }

		/// <summary>Creates the arguments.</summary>
		/// <param name="error">Why the fetch failed.</param>
		/// <exception cref="ArgumentNullException"><paramref name="error"/> is null.</exception>
		public TableErrorEventArgs(Exception error)
		{
			Error = error ?? throw new ArgumentNullException(nameof(error));
		}
	}
}
