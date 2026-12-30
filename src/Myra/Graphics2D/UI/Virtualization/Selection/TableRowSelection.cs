#nullable enable

using System;

namespace Myra.Graphics2D.UI.Virtualization
{
	/// <summary>
	/// How the table lets a user select rows. The selection itself is read off
	/// <see cref="VirtualTable{T}.Selection"/>; this is only the policy.
	/// </summary>
	/// <typeparam name="T">Row type, which <see cref="CheckFactory"/>'s boxes are bound against.</typeparam>
	public sealed class TableRowSelection<T>
	{
		#region Public events

		/// <summary>Raised whenever any value here changes.</summary>
		public event Action? Changed;

		#endregion

		#region Private members

		private TableSelectionMode _mode = TableSelectionMode.Single;
		private bool _showColumn;
		private bool _clickDeselects;
		private bool _clearOnEscape = true;
		private bool _clearOnFilter;
		private Func<TableCheckKind, TableCheckBox<T>>? _checkFactory;

		#endregion

		#region Public accessors

		/// <summary>How many rows the user may select.</summary>
		public TableSelectionMode Mode
		{
			get => _mode;

			set => Set(ref _mode, value);
		}

		/// <summary>
		/// Whether the leading check box column is shown: one per row, and a tri-state select-all in its
		/// header.
		/// </summary>
		/// <remarks>
		/// The column is the table's, not <see cref="VirtualTable{T}.Columns"/>', so showing it shifts no
		/// index a consumer holds. It is pinned leading and cannot be reordered.
		/// <para>
		/// The whole column is the hit target, not just the box: a click anywhere in it ticks the row, and
		/// shift and ctrl mean there what they mean on a row. The column is deliberately wider than the
		/// box so there is room to aim at.
		/// </para>
		/// </remarks>
		public bool ShowColumn
		{
			get => _showColumn;

			set => Set(ref _showColumn, value);
		}

		/// <summary>
		/// Whether clicking the only selected row clears the selection.
		/// </summary>
		/// <remarks>
		/// Off by default, which is the conventional behaviour: a plain click replaces the selection and
		/// never empties it. On, it is the only way to deselect under
		/// <see cref="TableSelectionMode.Single"/> without the check box column.
		/// </remarks>
		public bool ClickDeselects
		{
			get => _clickDeselects;

			set => Set(ref _clickDeselects, value);
		}

		/// <summary>Whether applying a different filter empties the selection.</summary>
		/// <remarks>
		/// Off by default, which is what AG Grid does: a selection is keyed, so it survives rows coming and
		/// going on its own, and a user who picked three rows and then narrowed the view to find a fourth
		/// has not asked to lose the three.
		/// <para>
		/// On is the simpler contract when a selection drives an action over "everything selected": with it
		/// off, what the user can see and what they have selected can disagree.
		/// </para>
		/// </remarks>
		public bool ClearOnFilter
		{
			get => _clearOnFilter;

			set => Set(ref _clearOnFilter, value);
		}

		/// <summary>
		/// Whether Escape clears the selection. Needs <see cref="VirtualTable{T}.KeyboardNavigation"/>,
		/// which is what delivers the key.
		/// </summary>
		public bool ClearOnEscape
		{
			get => _clearOnEscape;

			set => Set(ref _clearOnEscape, value);
		}

		/// <summary>
		/// Builds the boxes in <see cref="ShowColumn"/>'s column, for a consumer that wants their own.
		/// Null uses the built-in one.
		/// </summary>
		/// <remarks>
		/// Called once per pooled cell and once for the header, not per row: a row's box is recycled like
		/// any other cell, and what changes as it scrolls is pushed through
		/// <see cref="TableCheckBox{T}.Bind"/>. A factory that built per row would allocate a widget
		/// for every row brought into view.
		/// </remarks>
		public Func<TableCheckKind, TableCheckBox<T>>? CheckFactory
		{
			get => _checkFactory;

			set => Set(ref _checkFactory, value);
		}

		#endregion

		#region Private methods

		private void Set<TValue>(ref TValue field, TValue value)
		{
			if (Equals(field, value))
			{
				return;
			}

			field = value;
			Changed?.Invoke();
		}

		#endregion
	}
}
