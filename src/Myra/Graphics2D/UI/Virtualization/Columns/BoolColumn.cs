#nullable enable

using System;

namespace Myra.Graphics2D.UI.Virtualization
{
	/// <summary>
	/// Boolean column rendered as a read-only check box.
	/// </summary>
	/// <typeparam name="T">Row type the column reads.</typeparam>
	/// <remarks>
	/// The cell swallows its own toggle rather than being disabled: <c>Widget.Enabled</c> cascades to
	/// children, which would take the check glyph's image with it, and it does not stop touch dispatch
	/// anyway. An editable check box needs a per-row handler, which the recycling model rules out - the
	/// table surfaces clicks as table-level events carrying a row index instead.
	/// </remarks>
	public sealed class BoolColumn<T> : TableColumn<T, bool>
	{
		/// <summary>Creates a boolean column.</summary>
		/// <param name="header">Text shown in the header row.</param>
		/// <param name="accessor">Reads the cell state out of a row.</param>
		/// <param name="sizing">Width mode, or null for <see cref="ColumnSizing.Auto()"/>.</param>
		/// <param name="remoteKey">Remote column name, or null for an in-memory-only column.</param>
		/// <exception cref="ArgumentNullException"><paramref name="header"/> or <paramref name="accessor"/> is null.</exception>
		public BoolColumn(string header, Func<T, bool> accessor,
			ColumnSizing? sizing = null, string? remoteKey = null)
			: base(header, accessor, sizing, remoteKey)
		{
			// Vended here rather than in the factory, so a column built directly offers the same tests.
			// Assigning null is how a column opts out; ResetFilterSupport puts it back.
			ResetFilterSupport();
		}

		/// <summary>Clause matching rows whose value is true.</summary>
		/// <returns>The clause.</returns>
		public FilterClause<T> IsTrue() => Equal(true);

		/// <summary>Clause matching rows whose value is false.</summary>
		/// <returns>The clause.</returns>
		public FilterClause<T> IsFalse() => Equal(false);

		/// <inheritdoc />
		protected internal override HorizontalAlignment DefaultHorizontalAlignment =>
			Myra.Graphics2D.UI.HorizontalAlignment.Center;

		/// <inheritdoc />
		public override void ResetFilterSupport() => FilterSupport = BoolFilters.For(this);

		/// <inheritdoc />
		public override Widget CreateCell() =>
			new ReadOnlyCheckCell
			{
				ClipToBounds = true
			};

		/// <inheritdoc />
		public override void Bind(Widget cell, T item) => ((CheckButton)cell).IsChecked = Accessor(item);

		/// <inheritdoc />
		public override void BindPlaceholder(Widget cell) => ((CheckButton)cell).IsChecked = false;

		/// <summary>Check box that ignores clicks, so a cell can never disagree with its row.</summary>
		private sealed class ReadOnlyCheckCell : CheckButton
		{
			protected override void InternalOnTouchDown()
			{
			}
		}
	}
}
