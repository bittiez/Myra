using System;
using System.Collections.Generic;
using Myra.Graphics2D.UI.Virtualization;

namespace Myra.Tests.Virtualization
{
	/// <summary>
	/// Hand-driven source, for the paths an in-memory source cannot reach: an unknown row count, rows
	/// that are not resident, a mailbox, and failures.
	/// </summary>
	/// <typeparam name="T">Row type.</typeparam>
	internal class FakeTableSource<T> : ITableSource<T>
	{
		private readonly Dictionary<int, T> _rows = new Dictionary<int, T>();
		private readonly Queue<RowPage<T>> _mailbox = new Queue<RowPage<T>>();

		private EventHandler _rowsAvailable;

		/// <summary>How many handlers are attached, for checking the table detaches cleanly.</summary>
		public int SubscriberCount { get; private set; }

		/// <summary>Every query the table has issued, in order.</summary>
		public List<TableQuery<T>> Queries { get; } = new List<TableQuery<T>>();

		/// <summary>How many times the table cancelled.</summary>
		public int CancelCount { get; private set; }

		/// <summary>How many times the table asked for a flush.</summary>
		public int RefreshCount { get; private set; }

		public int LoadedCount { get; set; }

		public int? TotalCount { get; set; }

		public bool IsExhausted { get; set; }

		public bool IsBusy { get; set; }

		public event EventHandler RowsAvailable
		{
			add
			{
				_rowsAvailable += value;
				SubscriberCount++;
			}

			remove
			{
				_rowsAvailable -= value;
				SubscriberCount--;
			}
		}

		/// <summary>Makes one row resident.</summary>
		public void SetRow(int index, T item) => _rows[index] = item;

		/// <summary>Queues a page and signals that a drain is due.</summary>
		public void Enqueue(RowPage<T> page)
		{
			_mailbox.Enqueue(page);
			_rowsAvailable?.Invoke(this, EventArgs.Empty);
		}

		public bool TryGetRow(int index, out T item) => _rows.TryGetValue(index, out item);

		public object GetKey(int index) => _rows.TryGetValue(index, out var item) ? (object)item : null;

		public bool TryGetIndexOf(object key, out int index)
		{
			foreach (var pair in _rows)
			{
				if (Equals(pair.Value, key))
				{
					index = pair.Key;

					return true;
				}
			}

			index = 0;

			return false;
		}

		public void EnsureRows(TableQuery<T> query) => Queries.Add(query);

		public virtual bool TryDequeuePage(out RowPage<T> page)
		{
			if (_mailbox.Count == 0)
			{
				page = default;

				return false;
			}

			page = _mailbox.Dequeue();

			return true;
		}

		public void Refresh() => RefreshCount++;

		public void CancelAll() => CancelCount++;
	}
}
