using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Myra.Graphics2D.UI.Virtualization;

namespace Myra.Tests.Virtualization
{
	/// <summary>
	/// Concrete <see cref="AsyncRowSource{T}"/> standing in for a remote one. Completes synchronously by
	/// default so a test can drain straight after a dispatch; set <see cref="Manual"/> to hold fetches open
	/// and settle them by hand.
	/// </summary>
	internal sealed class TestAsyncSource : AsyncRowSource<Entry>
	{
		private readonly Dictionary<int, TaskCompletionSource<RowPage<Entry>>> _held =
			new Dictionary<int, TaskCompletionSource<RowPage<Entry>>>();

		/// <summary>Offsets fetched, in order, including repeats.</summary>
		public List<int> Fetched { get; } = new List<int>();

		/// <summary>Rows the pretend server holds.</summary>
		public int ServerRowCount { get; set; } = 1000;

		/// <summary>Whether the server reports its total, or leaves the count unknown.</summary>
		public bool ReportsTotal { get; set; } = true;

		/// <summary>True to hold fetches open until <see cref="Complete"/> or <see cref="Fail"/>.</summary>
		public bool Manual { get; set; }

		/// <summary>Offsets with a fetch still open.</summary>
		public IReadOnlyCollection<int> Held => _held.Keys;

		/// <summary>Called with the offset whenever a fetch's token is signalled.</summary>
		public Action<int> OnCancelled { get; set; }

		protected override Task<RowPage<Entry>> FetchAsync(TableQuery<Entry> query, CancellationToken ct)
		{
			Fetched.Add(query.Offset);

			if (!Manual)
			{
				return Task.FromResult(BuildPage(query.Offset, query.Limit, query.Version));
			}

			var completion = new TaskCompletionSource<RowPage<Entry>>();
			var offset = query.Offset;
			_held[offset] = completion;

			// Cancellation has to retire the entry here too, or Held keeps reporting a fetch the source
			// has already abandoned.
			ct.Register(() =>
			{
				_held.Remove(offset);
				OnCancelled?.Invoke(offset);
				completion.TrySetCanceled();
			});

			return completion.Task;
		}

		protected override object GetKeyForItem(Entry item) => item.Name;

		/// <summary>Settles a held fetch with the rows the server would have returned.</summary>
		public void Complete(int offset, long version) =>
			Settle(offset, completion => completion.TrySetResult(BuildPage(offset, PageSize, version)));

		/// <summary>Settles a held fetch with a page the caller composed.</summary>
		public void Complete(int offset, RowPage<Entry> page) =>
			Settle(offset, completion => completion.TrySetResult(page));

		/// <summary>Settles a held fetch by throwing.</summary>
		public void Fail(int offset, Exception error) =>
			Settle(offset, completion => completion.TrySetException(error));

		private void Settle(int offset, Action<TaskCompletionSource<RowPage<Entry>>> settle)
		{
			if (!_held.TryGetValue(offset, out var completion))
			{
				throw new InvalidOperationException($"no fetch is open at offset {offset}");
			}

			_held.Remove(offset);
			settle(completion);
		}

		/// <summary>Rows the server would return for a range, clipped to what it holds.</summary>
		public RowPage<Entry> BuildPage(int offset, int limit, long version)
		{
			var available = Math.Max(0, Math.Min(limit, ServerRowCount - offset));
			var rows = new Entry[available];
			for (var i = 0; i < available; i++)
			{
				rows[i] = Columns.Row("row " + (offset + i), offset + i);
			}

			var exhausted = offset + available >= ServerRowCount;

			return new RowPage<Entry>(offset, rows, ReportsTotal ? ServerRowCount : (int?)null, exhausted, version);
		}
	}
}
