#nullable enable

using System;

namespace Myra.Graphics2D.UI.Virtualization
{
	/// <summary>
	/// One batch of rows coming back from a source, or the record of a fetch that failed.
	/// </summary>
	/// <typeparam name="T">Row type being returned.</typeparam>
	public readonly struct RowPage<T>
	{
		private readonly T[]? _rows;

		/// <summary>
		/// Index of <c>Rows[0]</c>, and authoritative: it may differ from the offset that was requested.
		/// Asking for row 500,000 of a thousand-row source correctly comes back as row 950 onwards.
		/// </summary>
		public int Start { get; }

		/// <summary>Rows starting at <see cref="Start"/>. Empty on failure.</summary>
		public T[] Rows => _rows ?? Array.Empty<T>();

		/// <summary>
		/// Total matching rows if the source knows it, null if it does not. A source may answer null now
		/// and supply the real figure on a later page.
		/// </summary>
		public int? TotalCount { get; }

		/// <summary>True when no rows exist past the end of this page.</summary>
		public bool IsExhausted { get; }

		/// <summary>Query generation this page answers. Pages stamped with a superseded one are dropped.</summary>
		public long Version { get; }

		/// <summary>The fetch's failure, or null if it succeeded.</summary>
		public Exception? Error { get; }

		/// <summary>Creates a successful page.</summary>
		/// <param name="start">Index of the first row.</param>
		/// <param name="rows">Rows starting at <paramref name="start"/>.</param>
		/// <param name="totalCount">Total matching rows, or null if unknown.</param>
		/// <param name="isExhausted">True when no rows exist past this page.</param>
		/// <param name="version">Query generation this page answers.</param>
		/// <exception cref="ArgumentOutOfRangeException"><paramref name="start"/> is negative or
		/// <paramref name="totalCount"/> is negative.</exception>
		/// <exception cref="ArgumentNullException"><paramref name="rows"/> is null.</exception>
		public RowPage(int start, T[] rows, int? totalCount, bool isExhausted, long version)
		{
			if (start < 0)
			{
				throw new ArgumentOutOfRangeException(nameof(start), start, "Start cannot be negative.");
			}

			if (totalCount < 0)
			{
				throw new ArgumentOutOfRangeException(nameof(totalCount), totalCount, "Total count cannot be negative.");
			}

			_rows = rows ?? throw new ArgumentNullException(nameof(rows));
			Start = start;
			TotalCount = totalCount;
			IsExhausted = isExhausted;
			Version = version;
			Error = null;
		}

		private RowPage(int start, Exception error, long version)
		{
			_rows = null;
			Start = start;
			TotalCount = null;
			IsExhausted = false;
			Version = version;
			Error = error;
		}

		/// <summary>
		/// Creates a failure page. <see cref="Start"/> carries the offset that was requested, which is how
		/// the table tells a failed visible block from a failed prefetch.
		/// </summary>
		/// <param name="start">Offset that was requested.</param>
		/// <param name="error">Why the fetch failed.</param>
		/// <param name="version">Query generation this page answers.</param>
		/// <returns>The failure page.</returns>
		/// <exception cref="ArgumentOutOfRangeException"><paramref name="start"/> is negative.</exception>
		/// <exception cref="ArgumentNullException"><paramref name="error"/> is null.</exception>
		public static RowPage<T> Failure(int start, Exception error, long version)
		{
			if (start < 0)
			{
				throw new ArgumentOutOfRangeException(nameof(start), start, "Start cannot be negative.");
			}

			if (error == null)
			{
				throw new ArgumentNullException(nameof(error));
			}

			return new RowPage<T>(start, error, version);
		}
	}
}
