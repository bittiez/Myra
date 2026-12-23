#nullable enable

using System;

namespace Myra.Graphics2D.UI.Virtualization
{
	/// <summary>
	/// Rows for a virtualized table, and the policy for getting hold of them.
	/// <para>
	/// Fetching policy lives here rather than on the table because the transport layer is the only thing
	/// that knows latency and round-trip cost: the table states what it wants on screen through
	/// <see cref="EnsureRows"/> and the source decides page size, block alignment, request dedup,
	/// prefetch widening and cancellation.
	/// </para>
	/// <para>
	/// The read members are called from the layout pass, many times per frame, and must be cheap.
	/// Results arrive through the mailbox instead: a source signals <see cref="RowsAvailable"/> from any
	/// thread and the table drains <see cref="TryDequeuePage"/> on the UI thread.
	/// </para>
	/// </summary>
	/// <typeparam name="T">Row type the source supplies.</typeparam>
	public interface ITableSource<T>
	{
		/// <summary>
		/// Rows known to exist. For a source that caches blocks this is the highest index any page has
		/// reached, not how many rows are cached right now - the table derives its extent from this, and a
		/// figure that shrank when a payload was evicted would make the scrollbar jump mid-scroll.
		/// </summary>
		int LoadedCount { get; }

		/// <summary>
		/// Total rows matching the active filter, or null when the source cannot say cheaply. A source
		/// that answers null trades the honest scrollbar and jump-anywhere for a cheaper query.
		/// </summary>
		int? TotalCount { get; }

		/// <summary>True when the source knows no further rows exist.</summary>
		bool IsExhausted { get; }

		/// <summary>
		/// True while a <b>query-level</b> operation is in flight: a filter, sort or source change, a
		/// <see cref="Refresh"/>, or an in-memory rebuild.
		/// </summary>
		/// <remarks>
		/// Deliberately not "any fetch". Block prefetch is in flight throughout normal scrolling, so
		/// reporting it here would flicker a busy overlay the whole time the user drags. AG Grid draws the
		/// same line: an overlay on datasource change and first load, nothing on block fetch.
		/// </remarks>
		bool IsBusy { get; }

		/// <summary>Reads a resident row.</summary>
		/// <param name="index">Row index.</param>
		/// <param name="item">The row, or default when not resident.</param>
		/// <returns>False when the row is not resident, which is a normal answer rather than an error.</returns>
		bool TryGetRow(int index, out T item);

		/// <summary>Identity of a row, for selection that survives a re-sort.</summary>
		/// <param name="index">Row index.</param>
		/// <returns>The key, or null for a row that has never been loaded.</returns>
		object? GetKey(int index);

		/// <summary>Finds where a key currently sits.</summary>
		/// <param name="key">Key to look up.</param>
		/// <param name="index">The row index, or 0 when not found.</param>
		/// <returns>False when the key is unknown, which is always a valid answer.</returns>
		bool TryGetIndexOf(object key, out int index);

		/// <summary>
		/// States what the table wants on screen. Fire-and-forget: results arrive through the mailbox,
		/// never by return. A query whose <see cref="TableQuery{T}.Version"/> differs from the last one
		/// seen cancels in-flight work and flushes the cache before fetching.
		/// </summary>
		/// <param name="query">What the table wants.</param>
		void EnsureRows(TableQuery<T> query);

		/// <summary>Takes one page off the source's mailbox.</summary>
		/// <param name="page">The page, or default when the mailbox is empty.</param>
		/// <returns>False when the mailbox is empty. The table drains in a loop until it is.</returns>
		bool TryDequeuePage(out RowPage<T> page);

		/// <summary>
		/// Signals that the mailbox has something in it. Carries no payload and may fire on any thread, so
		/// a handler must do nothing but note that a drain is due.
		/// </summary>
		event EventHandler? RowsAvailable;

		/// <summary>Flushes the cache, cancels in-flight work and re-fetches from scratch.</summary>
		void Refresh();

		/// <summary>Cancels in-flight work without re-fetching. Called when the table is torn down.</summary>
		void CancelAll();
	}
}
