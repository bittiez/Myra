#nullable enable

using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Myra.Events;

namespace Myra.Graphics2D.UI.Virtualization
{
	// Selection: the rule, its mutators, and the click handling that drives them.
	partial class VirtualTable<T>
	{
		#region Public events

		/// <summary>Raised whenever the selection rule changes.</summary>
		public event EventHandler? SelectionChanged;

		#endregion

		#region Private members

		/// <summary>Where the selection column sits once shown - always leading, never reordered.</summary>
		private const int SelectionColumnSlot = 0;

		/// <summary>
		/// False when <see cref="_selectionKeys"/> lists what is selected, true when it lists exclusions
		/// from everything. Inverting is what makes "select all" O(1) over a source that has loaded
		/// almost none of its rows.
		/// </summary>
		private bool _inverted;

		private readonly HashSet<object> _selectionKeys = new HashSet<object>();
		private readonly List<PendingSelection> _pendingSelections = new List<PendingSelection>();
		private int _rangeAnchor = -1;

		/// <summary>
		/// The selection as it stood before the current shift-range was applied, so the next shift-click
		/// can replace that range rather than union with it.
		/// </summary>
		private HashSet<object>? _rangeBaseKeys;
		private bool _rangeBaseInverted;

		#endregion

		#region Public accessors

		/// <summary>
		/// The selection as a rule. A fresh immutable snapshot each time, which copies the key set -
		/// hold on to one rather than reading this in a loop.
		/// </summary>
		public TableSelection Selection
		{
			get
			{
				var keys = new object[_selectionKeys.Count];
				_selectionKeys.CopyTo(keys);

				return new TableSelection(_inverted, keys, SelectedCount(), Filter, SortSnapshot());
			}
		}

		/// <summary>
		/// How much of the table is selected. O(1), and honest about an inverted selection whose
		/// exclusions have not all resolved yet.
		/// </summary>
		public TableSelectionState SelectionState
		{
			get
			{
				if (RowSelection.Mode == TableSelectionMode.None)
				{
					return TableSelectionState.None;
				}

				var named = _selectionKeys.Count + _pendingSelections.Count;

				if (_inverted)
				{
					return named == 0 ? TableSelectionState.All : TableSelectionState.Some;
				}

				if (named == 0)
				{
					return TableSelectionState.None;
				}

				var total = _source?.TotalCount;

				return total.HasValue && _selectionKeys.Count >= total.Value && _pendingSelections.Count == 0
					? TableSelectionState.All
					: TableSelectionState.Some;
			}
		}

		/// <summary>
		/// The selected rows, as far as they can be named.
		/// <para>
		/// <b>Partial whenever <see cref="TableSelection.IsInverted"/>.</b> An inverted rule covers rows
		/// the table has never seen, so only resident ones can be tested against the exclusions - and
		/// doing so walks every loaded row. Use <see cref="Selection"/> when you want the whole answer.
		/// </para>
		/// </summary>
		public IReadOnlyList<SelectedRow<T>> SelectedRows
		{
			get
			{
				var result = new List<SelectedRow<T>>();
				var source = _source;
				if (source == null)
				{
					return result;
				}

				if (_inverted)
				{
					for (var index = 0; index < source.LoadedCount; index++)
					{
						if (IsSelected(index))
						{
							result.Add(Materialize(source, index, source.GetKey(index)));
						}
					}

					return result;
				}

				foreach (var key in _selectionKeys)
				{
					if (source.TryGetIndexOf(key, out var index))
					{
						result.Add(Materialize(source, index, key));
					}
					else
					{
						result.Add(new SelectedRow<T>(-1, key, false, default));
					}
				}

				return result;
			}
		}

		/// <summary>Selected rows whose data is loaded. Skips anything that cannot be materialized.</summary>
		public IEnumerable<T> SelectedItems
		{
			get
			{
				foreach (var row in SelectedRows)
				{
					if (row.IsLoaded)
					{
						yield return row.Item!;
					}
				}
			}
		}

		#endregion

		#region Public methods

		/// <summary>
		/// Selects every row, including those never loaded, by inverting the rule rather than listing
		/// anything. O(1) and fetches nothing. Only meaningful under <see cref="TableSelectionMode.Multi"/>.
		/// </summary>
		public void SelectAll()
		{
			if (RowSelection.Mode != TableSelectionMode.Multi || (_inverted && _selectionKeys.Count == 0))
			{
				return;
			}

			_inverted = true;
			_selectionKeys.Clear();
			_pendingSelections.Clear();

			RaiseSelectionChanged();
		}

		/// <summary>Selects nothing.</summary>
		public void ClearSelection()
		{
			if (!_inverted && _selectionKeys.Count == 0 && _pendingSelections.Count == 0)
			{
				return;
			}

			_inverted = false;
			_selectionKeys.Clear();
			_pendingSelections.Clear();

			RaiseSelectionChanged();
		}

		/// <summary>Adds one row to the selection.</summary>
		/// <param name="index">Row to select.</param>
		public void Select(int index)
		{
			if (RowSelection.Mode == TableSelectionMode.Single)
			{
				SelectOnly(index);

				return;
			}

			SetSelectedRange(index, index, true);
		}

		/// <summary>Removes one row from the selection.</summary>
		/// <param name="index">Row to deselect.</param>
		public void Deselect(int index) => SetSelectedRange(index, index, false);

		/// <summary>
		/// Selects an inclusive range of rows. Rows with no key yet are recorded as pending and join the
		/// selection as their pages arrive.
		/// </summary>
		/// <param name="fromIndex">One end of the range.</param>
		/// <param name="toIndex">The other end.</param>
		/// <remarks>
		/// Costs one key lookup per row and one set entry per selected row, so a range over a very large
		/// table is genuinely expensive. <see cref="SelectAll"/> plus exclusions is the O(1) alternative.
		/// </remarks>
		public void SelectRange(int fromIndex, int toIndex)
		{
			if (RowSelection.Mode != TableSelectionMode.Multi)
			{
				Select(toIndex);

				return;
			}

			SetSelectedRange(Math.Min(fromIndex, toIndex), Math.Max(fromIndex, toIndex), true);
		}

		/// <summary>
		/// Brings the selection column in line with the policy, and repaints: the marks and the select-all
		/// are shown per mode, and nothing else would tell them the mode had moved.
		/// </summary>
		private void OnRowSelectionChanged()
		{
			var wanted = RowSelection.ShowColumn;

			if (wanted != (_selectionColumn != null))
			{
				_selectionColumn = wanted
					? new SelectionColumn<T>(_selectionColumnWidth, () => CreateCheck(TableCheckKind.Row))
					: null;
				OnColumnSetChanged();

				return;
			}

			// Every other change here can be one the boxes were built by, so they are built again rather
			// than the handler guessing which property moved.
			_cellsDirty = true;
			InvalidateArrange();
		}

		/// <summary>Says how much of a scope is selected in a check box's own terms.</summary>
		/// <param name="state">How much of the scope is selected.</param>
		/// <returns>The state a box showing that scope draws.</returns>
		private static CheckState CheckStateOf(TableSelectionState state) =>
			state switch
			{
				TableSelectionState.All => CheckState.Checked,
				TableSelectionState.Some => CheckState.Indeterminate,
				_ => CheckState.Unchecked
			};

		/// <summary>
		/// Builds one selection box, the consumer's or the built-in one, and gives it the skin's check
		/// style.
		/// </summary>
		/// <param name="kind">Which box is being built.</param>
		/// <returns>The box.</returns>
		/// <exception cref="InvalidOperationException">
		/// <see cref="TableRowSelection{T}.CheckFactory"/> returned null.
		/// </exception>
		private TableCheckBox<T> CreateCheck(TableCheckKind kind)
		{
			var factory = RowSelection.CheckFactory;
			var check = factory == null
				? new TableCheckBox<T>()
				: factory(kind) ?? throw new InvalidOperationException("CheckFactory returned null.");

			// The column is the hit target, not the box - see TableRowSelection.ShowColumn - so a box that
			// toggled itself would act on the same click the table is already handling.
			check.ToggleOnClick = false;
			check.TakeArtFrom(_selectionCheckStyle);

			return check;
		}

		/// <summary>
		/// Pushes a row's membership into its check cell.
		/// </summary>
		/// <param name="row">The row being bound.</param>
		/// <param name="index">Row index.</param>
		/// <remarks>
		/// Done here rather than in <see cref="SelectionColumn{T}.Bind"/>, which is handed the row's item:
		/// membership is a question about the row's index, and an item cannot answer it.
		/// </remarks>
		private void RefreshRowCheck(VirtualTableRow row, int index, T? item, bool hasItem)
		{
			if (_selectionColumn == null)
			{
				return;
			}

			if (row.GetCell(SelectionColumnSlot) is TableCheckBox<T> check)
			{
				check.Bind(new TableCheckContext<T>(
					TableCheckKind.Row,
					IsSelected(index) ? CheckState.Checked : CheckState.Unchecked,
					index,
					item,
					hasItem));
				check.Visible = RowSelection.Mode != TableSelectionMode.None;
			}
		}

		/// <summary>
		/// Handles a click inside a <see cref="SelectionColumn{T}"/>, in the header or in a row.
		/// </summary>
		/// <param name="localPoint">Touch position in the table's coordinates.</param>
		/// <returns>True when the selection column consumed the touch.</returns>
		/// <remarks>
		/// Consuming matters: a row's check toggles that row alone, the way ctrl-click does, where the
		/// ordinary row click would have cleared everything else.
		/// </remarks>
		private bool HandleSelectionColumnTouch(Point localPoint)
		{
			if (_selectionColumn == null
				|| RowSelection.Mode == TableSelectionMode.None
				|| !IsWithinColumn(localPoint.X, SelectionColumnSlot))
			{
				return false;
			}

			if (_headerHost.Visible && localPoint.Y < _headerHeight)
			{
				if (RowSelection.Mode == TableSelectionMode.Multi)
				{
					if (SelectionState == TableSelectionState.All)
					{
						ClearSelection();
					}
					else
					{
						SelectAll();
					}
				}

				return true;
			}

			if (!TryRowAt(localPoint, out var index))
			{
				return false;
			}

			_focusedRow = index;

			var multi = RowSelection.Mode == TableSelectionMode.Multi;

			// Shift extends from the anchor here as it does on a row: a box is another way of saying
			// "select", not a selection rule of its own.
			if (multi && Desktop?.IsShiftDown == true && _rangeAnchor >= 0)
			{
				RestoreRangeBase();
				SelectRange(_rangeAnchor, index);

				return true;
			}

			var select = !IsSelected(index);

			if (multi)
			{
				SetSelectedRange(index, index, select);
			}
			else
			{
				// Under Single the box moves the selection rather than adding to it, so checking a second
				// row unchecks the first - a box that could check two rows would be saying the mode is
				// something it is not.
				if (select)
				{
					SelectOnly(index);
				}
				else
				{
					ClearSelection();
				}
			}

			_rangeAnchor = index;
			CaptureRangeBase();

			return true;
		}

		/// <summary>
		/// Whether an x position falls inside a column's slice, accounting for the horizontal scroll.
		/// </summary>
		/// <param name="x">Position in the table's coordinates.</param>
		/// <param name="column">Column position.</param>
		/// <returns>True when the position is inside that column.</returns>
		private bool IsWithinColumn(int x, int column) => Axis.Contains(x, column);

		private void HandleSelectionTouch(TouchEventArgs args, Point localPoint)
		{
			if (args.Button != TouchButton.Left || RowSelection.Mode == TableSelectionMode.None || Desktop == null)
			{
				return;
			}

			if (!TryRowAt(localPoint, out var index))
			{
				return;
			}

			var multi = RowSelection.Mode == TableSelectionMode.Multi;

			// The keyboard carries on from where the mouse left off.
			_focusedRow = index;

			// Shift extends from the anchor and deliberately leaves it where it is, so a run of
			// shift-clicks keeps growing the same range rather than walking it.
			if (multi && Desktop.IsShiftDown && _rangeAnchor >= 0)
			{
				RestoreRangeBase();
				SelectRange(_rangeAnchor, index);

				return;
			}

			// Not multi-only: deselecting the one selected row is meaningful under Single too, and is
			// otherwise impossible there without the check box column.
			if (Desktop.IsControlDown)
			{
				SetSelectedRange(index, index, !IsSelected(index));
				_rangeAnchor = index;
				CaptureRangeBase();

				return;
			}

			// A plain click on the only selected row empties the selection when asked to - the one route
			// to deselecting under Single that needs neither a modifier nor the check box column.
			if (RowSelection.ClickDeselects && IsSelected(index) && SelectedCount() == 1)
			{
				ClearSelection();
				_rangeAnchor = index;
				CaptureRangeBase();

				return;
			}

			SelectOnly(index);
			_rangeAnchor = index;
			CaptureRangeBase();
		}

		#endregion

		#region Internal methods

		/// <summary>
		/// Whether a row is selected under the current rule. Consults pending entries too: a row the user
		/// has chosen is selected from that moment, even though no key exists yet to record it under.
		/// </summary>
		/// <param name="index">Row to test.</param>
		/// <returns>True when selected.</returns>
		internal bool IsSelected(int index)
		{
			if (RowSelection.Mode == TableSelectionMode.None)
			{
				return false;
			}

			var selected = _inverted;

			var key = _source?.GetKey(index);
			if (key != null)
			{
				selected = _selectionKeys.Contains(key) != _inverted;
			}

			for (var i = 0; i < _pendingSelections.Count; i++)
			{
				var pending = _pendingSelections[i];
				if (index >= pending.From && index <= pending.To)
				{
					selected = pending.Add != _inverted;
				}
			}

			return selected;
		}

		#endregion

		#region Private methods

		/// <summary>
		/// Remembers the selection a shift-range will extend from. Taken on a plain or ctrl click, which
		/// are the gestures that move the anchor.
		/// </summary>
		private void CaptureRangeBase()
		{
			_rangeBaseKeys = new HashSet<object>(_selectionKeys);
			_rangeBaseInverted = _inverted;
		}

		/// <summary>
		/// Puts the selection back to what it was before the last shift-range, so a run of shift-clicks
		/// reshapes one range instead of accumulating every range it passed through.
		/// </summary>
		private void RestoreRangeBase()
		{
			if (_rangeBaseKeys == null)
			{
				return;
			}

			_selectionKeys.Clear();
			foreach (var key in _rangeBaseKeys)
			{
				_selectionKeys.Add(key);
			}

			_inverted = _rangeBaseInverted;
			_pendingSelections.Clear();
		}

		private void SelectOnly(int index)
		{
			_inverted = false;
			_selectionKeys.Clear();
			_pendingSelections.Clear();

			SetSelectedRange(index, index, true);
			RaiseSelectionChanged();
		}

		/// <summary>
		/// The one selection primitive. Under an inverted rule the key set holds exclusions, so selecting
		/// removes from it and deselecting adds - which is why intent is tracked as "add the key" rather
		/// than as "select".
		/// </summary>
		/// <param name="from">First row, inclusive.</param>
		/// <param name="to">Last row, inclusive.</param>
		/// <param name="selected">Whether the rows end up selected.</param>
		private void SetSelectedRange(int from, int to, bool selected)
		{
			if (RowSelection.Mode == TableSelectionMode.None)
			{
				return;
			}

			var rowCount = CurrentRowCount();
			if (from < 0)
			{
				from = 0;
			}

			if (to > rowCount - 1)
			{
				to = rowCount - 1;
			}

			if (from > to)
			{
				return;
			}

			var add = selected != _inverted;
			var source = _source;
			var changed = false;
			var unresolved = 0;

			for (var index = from; index <= to; index++)
			{
				var key = source?.GetKey(index);
				if (key == null)
				{
					unresolved++;

					continue;
				}

				changed |= add ? _selectionKeys.Add(key) : _selectionKeys.Remove(key);
			}

			if (unresolved > 0)
			{
				_pendingSelections.Add(new PendingSelection(from, to, add, unresolved));
				changed = true;
			}

			if (changed)
			{
				RaiseSelectionChanged();
			}
		}

		/// <summary>
		/// Records keys for rows a freshly arrived page made resident, completing selections the user made
		/// before the data existed.
		/// </summary>
		/// <param name="start">First row the page supplied.</param>
		/// <param name="count">How many rows it supplied.</param>
		private void ResolvePendingSelections(int start, int count)
		{
			if (_pendingSelections.Count == 0 || count <= 0)
			{
				return;
			}

			var source = _source;
			if (source == null)
			{
				return;
			}

			var changed = false;

			for (var i = _pendingSelections.Count - 1; i >= 0; i--)
			{
				var pending = _pendingSelections[i];
				var from = Math.Max(pending.From, start);
				var to = Math.Min(pending.To, start + count - 1);
				var resolved = 0;

				for (var index = from; index <= to; index++)
				{
					var key = source.GetKey(index);
					if (key == null)
					{
						continue;
					}

					resolved++;
					changed |= pending.Add ? _selectionKeys.Add(key) : _selectionKeys.Remove(key);
				}

				if (resolved == 0)
				{
					continue;
				}

				// Approximate: a page redelivering rows already counted would retire the entry early, and
				// the only visible effect is TableSelectionState settling one step sooner than it should.
				var remaining = pending.Unresolved - resolved;
				if (remaining <= 0)
				{
					_pendingSelections.RemoveAt(i);
				}
				else
				{
					_pendingSelections[i] = new PendingSelection(pending.From, pending.To, pending.Add, remaining);
				}
			}

			if (changed)
			{
				RaiseSelectionChanged();
			}
		}

		/// <summary>Whether the selection is "everything except these".</summary>
		internal bool IsSelectionInverted => _inverted;

		/// <summary>
		/// Drops what a reorder invalidates: everything recorded as a position rather than an identity -
		/// the range anchor, the rows a shift-click would extend from, and selections still waiting on
		/// rows to arrive, which are index ranges. The selection itself is keyed and survives.
		/// </summary>
		private void ResetSelectionAnchors()
		{
			var hadPending = _pendingSelections.Count > 0;

			_rangeAnchor = -1;
			_rangeBaseKeys = null;
			_pendingSelections.Clear();

			if (hadPending)
			{
				RaiseSelectionChanged();
			}
		}

		/// <summary>
		/// Announces a changed rule and schedules a rebind, so the rows repaint. Arrange-only on purpose:
		/// nothing about the selection changes any widget's size.
		/// </summary>
		private void RaiseSelectionChanged()
		{
			InvalidateArrange();
			SelectionChanged?.Invoke(this, EventArgs.Empty);
		}

		private int? SelectedCount()
		{
			if (!_inverted)
			{
				return _selectionKeys.Count;
			}

			var total = _source?.TotalCount;
			if (total == null)
			{
				return null;
			}

			var count = total.Value - _selectionKeys.Count;

			return count < 0 ? 0 : count;
		}

		private int CurrentRowCount()
		{
			var source = _source;

			return source == null ? 0 : source.TotalCount ?? source.LoadedCount;
		}

		private SortSpec<T>[] SortSnapshot()
		{
			if (Sort.Count == 0)
			{
				return Array.Empty<SortSpec<T>>();
			}

			var copy = new SortSpec<T>[Sort.Count];
			for (var i = 0; i < copy.Length; i++)
			{
				copy[i] = Sort[i];
			}

			return copy;
		}

		/// <summary>Snapshots one row by index, for a caller holding an index rather than a source.</summary>
		/// <param name="index">Row index.</param>
		/// <returns>The row, loaded or not.</returns>
		internal SelectedRow<T> MaterializeRow(int index) =>
			_source == null
				? new SelectedRow<T>(index, null, false, default)
				: Materialize(_source, index, _source.GetKey(index));

		private static SelectedRow<T> Materialize(ITableSource<T> source, int index, object? key)
		{
			var loaded = source.TryGetRow(index, out var item);

			return new SelectedRow<T>(index, key, loaded, loaded ? item : default);
		}

		/// <summary>Finds the row under a point in the table's own coordinates.</summary>
		/// <param name="localPoint">Point to test.</param>
		/// <param name="index">The row index, or -1.</param>
		/// <returns>False when the point is outside the rows.</returns>
		private bool TryRowAt(Point localPoint, out int index)
		{
			index = -1;

			var map = _virtualizer.ExtentMap;
			if (map == null || map.Count == 0 || !_viewportBounds.Contains(localPoint))
			{
				return false;
			}

			var offset = _scrollOffset + (localPoint.Y - _viewportBounds.Y);
			if (offset < 0 || offset >= map.Extent)
			{
				return false;
			}

			index = map.IndexAt(offset);

			return index < _bindableMax;
		}

		/// <summary>One recorded decision whose rows did not all have keys yet.</summary>
		private readonly struct PendingSelection
		{
			/// <summary>First row, inclusive.</summary>
			public int From { get; }

			/// <summary>Last row, inclusive.</summary>
			public int To { get; }

			/// <summary>True to add each resolved key to the key set, false to remove it.</summary>
			public bool Add { get; }

			/// <summary>Rows still waiting for a key, used to retire the entry once they all have one.</summary>
			public int Unresolved { get; }

			public PendingSelection(int from, int to, bool add, int unresolved)
			{
				From = from;
				To = to;
				Add = add;
				Unresolved = unresolved;
			}
		}

		#endregion
	}
}
