#nullable enable

using System;

namespace Myra.Graphics2D.UI.Virtualization
{
	/// <summary>A contiguous run of rows the table gained.</summary>
	public sealed class RowsChangedEventArgs : EventArgs
	{
		/// <summary>Index of the first row in the run.</summary>
		public int Start { get; }

		/// <summary>How many rows the run covers.</summary>
		public int Count { get; }

		/// <summary>Creates the arguments.</summary>
		/// <param name="start">Index of the first row.</param>
		/// <param name="count">How many rows.</param>
		/// <exception cref="ArgumentOutOfRangeException">Either value is negative.</exception>
		public RowsChangedEventArgs(int start, int count)
		{
			if (start < 0)
			{
				throw new ArgumentOutOfRangeException(nameof(start), start, "Start cannot be negative.");
			}

			if (count < 0)
			{
				throw new ArgumentOutOfRangeException(nameof(count), count, "Count cannot be negative.");
			}

			Start = start;
			Count = count;
		}
	}
}
