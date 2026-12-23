#nullable enable

using System;
using System.Collections.Generic;

namespace Myra.Graphics2D.UI.Virtualization
{
	/// <summary>
	/// One column of a virtualized table: how to build a cell widget once, and how to refill it from a
	/// row as the pool recycles.
	/// <para>
	/// <see cref="CreateCell"/> runs once per pool slot and <see cref="Bind"/> runs per scroll tick, so a
	/// binding implementation must allocate nothing it can avoid. <see cref="Bind"/> receives the whole
	/// row rather than one property's value, which is what lets a cell combine fields.
	/// </para>
	/// </summary>
	/// <typeparam name="T">Row type the column reads.</typeparam>
	public abstract class TableColumn<T>
	{
		/// <summary>
		/// Stand-in text for a row whose data has not arrived. Visibly provisional on purpose - an empty
		/// cell is indistinguishable from a row that genuinely holds nothing.
		/// </summary>
		public const string PlaceholderText = "\u2013";

		private string _header;
		private ColumnSizing _sizing;
		private int? _minWidth;
		private int? _maxWidth;
		private HorizontalAlignment _headerAlignment = HorizontalAlignment.Left;

		/// <summary>
		/// Raised when anything the table lays out from changes. The table re-reads these every layout
		/// pass, so this only has to schedule one - without it, assigning a width mode does nothing until
		/// something else happens to trigger a pass.
		/// </summary>
		internal event Action? Changed;

		/// <summary>Text shown in the header row.</summary>
		/// <exception cref="ArgumentNullException">The value is null.</exception>
		public string Header
		{
			get => _header;

			set
			{
				_header = value ?? throw new ArgumentNullException(nameof(value));
				Changed?.Invoke();
			}
		}

		/// <summary>
		/// Column name a remote source should use for sorting and filtering. Null marks the column as
		/// in-memory only, which a remote source skips rather than guessing a name for.
		/// </summary>
		public string? RemoteKey { get; set; }

		/// <summary>
		/// How this column's header caption sits within its width. The sort marker travels with the
		/// caption rather than pinning to an edge, so the pair moves together.
		/// </summary>
		public HorizontalAlignment HeaderAlignment
		{
			get => _headerAlignment;

			set
			{
				_headerAlignment = value;
				Changed?.Invoke();
			}
		}

		/// <summary>
		/// Smallest width this column may resolve to, or null for the table's own minimum. Pixels only:
		/// a relative bound on a share that is itself derived from the leftover space has no fixed point
		/// to be relative to.
		/// </summary>
		public int? MinWidth
		{
			get => _minWidth;

			set
			{
				_minWidth = value;
				Changed?.Invoke();
			}
		}

		/// <summary>Largest width this column may resolve to, or null for unbounded.</summary>
		public int? MaxWidth
		{
			get => _maxWidth;

			set
			{
				_maxWidth = value;
				Changed?.Invoke();
			}
		}

		/// <summary>Width mode. Assigning null restores <see cref="ColumnSizing.Auto()"/>.</summary>
		public ColumnSizing Sizing
		{
			get => _sizing;

			set
			{
				_sizing = value ?? ColumnSizing.Auto();
				Changed?.Invoke();
			}
		}

		/// <summary>Creates a column.</summary>
		/// <param name="header">Text shown in the header row.</param>
		/// <param name="sizing">Width mode, or null for <see cref="ColumnSizing.Auto()"/>.</param>
		/// <param name="remoteKey">Remote column name, or null for an in-memory-only column.</param>
		/// <exception cref="ArgumentNullException"><paramref name="header"/> is null.</exception>
		protected TableColumn(string header, ColumnSizing? sizing, string? remoteKey)
		{
			_header = header ?? throw new ArgumentNullException(nameof(header));
			_sizing = sizing ?? ColumnSizing.Auto();
			RemoteKey = remoteKey;
		}

		/// <summary>Builds one cell widget. Called once per pool slot, never per scroll tick.</summary>
		/// <returns>The new cell.</returns>
		public abstract Widget CreateCell();

		/// <summary>Refills a cell from a row.</summary>
		/// <param name="cell">Cell previously returned by <see cref="CreateCell"/>.</param>
		/// <param name="item">Row to read.</param>
		/// <exception cref="InvalidCastException">The cell did not come from this column.</exception>
		public abstract void Bind(Widget cell, T item);

		/// <summary>Empties a cell whose row is not resident.</summary>
		/// <param name="cell">Cell previously returned by <see cref="CreateCell"/>.</param>
		/// <exception cref="InvalidCastException">The cell did not come from this column.</exception>
		public abstract void BindPlaceholder(Widget cell);

		/// <summary>Builds a row comparer for this column.</summary>
		/// <param name="descending">True to order high to low.</param>
		/// <returns>The comparer, or null when the column cannot be ordered.</returns>
		public abstract IComparer<T>? CreateComparer(bool descending);
	}

	/// <summary>
	/// A column with a typed accessor, which is what gives it sort terms and filter clauses.
	/// </summary>
	/// <typeparam name="T">Row type the column reads.</typeparam>
	/// <typeparam name="TValue">Value the accessor returns.</typeparam>
	/// <remarks>
	/// <typeparamref name="TValue"/> is deliberately unconstrained. An <c>IComparable&lt;TValue&gt;</c>
	/// constraint would make nullable value types impossible - CS0313 - and nullable numeric and date
	/// columns are the norm for a SQL-backed table. Ordering therefore goes through
	/// <see cref="Comparer{TValue}.Default"/>, the same choice <c>List&lt;T&gt;.Sort</c> makes, which
	/// handles <see cref="Nullable{TValue}"/> correctly and throws only for genuinely unordered types.
	/// </remarks>
	public abstract class TableColumn<T, TValue> : TableColumn<T>
	{
		/// <summary>Reads this column's value out of a row.</summary>
		public Func<T, TValue> Accessor { get; }

		/// <summary>Creates a typed column.</summary>
		/// <param name="header">Text shown in the header row.</param>
		/// <param name="accessor">Reads this column's value out of a row.</param>
		/// <param name="sizing">Width mode, or null for <see cref="ColumnSizing.Auto()"/>.</param>
		/// <param name="remoteKey">Remote column name, or null for an in-memory-only column.</param>
		/// <exception cref="ArgumentNullException"><paramref name="header"/> or <paramref name="accessor"/> is null.</exception>
		protected TableColumn(string header, Func<T, TValue> accessor, ColumnSizing? sizing, string? remoteKey)
			: base(header, sizing, remoteKey)
		{
			Accessor = accessor ?? throw new ArgumentNullException(nameof(accessor));
		}

		/// <inheritdoc />
		public override IComparer<T>? CreateComparer(bool descending) => new AccessorComparer(Accessor, descending);

		/// <summary>Sort term ordering this column low to high.</summary>
		/// <returns>The term.</returns>
		public SortSpec<T> Ascending() => new SortSpec<T>(this, false);

		/// <summary>Sort term ordering this column high to low.</summary>
		/// <returns>The term.</returns>
		public SortSpec<T> Descending() => new SortSpec<T>(this, true);

		/// <summary>
		/// Clause matching rows whose value equals <paramref name="value"/>, by
		/// <see cref="EqualityComparer{TValue}.Default"/>. Overridable because text equality has to answer
		/// to a <see cref="StringComparison"/>, which the default comparer cannot express.
		/// </summary>
		/// <param name="value">Value to match.</param>
		/// <returns>The clause.</returns>
		public virtual FilterClause<T> Equal(TValue value) =>
			new CompareClause<T, TValue>(this, CompareOp.Equal, value);

		/// <summary>Clause matching rows whose value differs from <paramref name="value"/>.</summary>
		/// <param name="value">Value to exclude.</param>
		/// <returns>The clause.</returns>
		public virtual FilterClause<T> NotEqual(TValue value) =>
			new CompareClause<T, TValue>(this, CompareOp.NotEqual, value);

		/// <summary>Clause matching rows whose value is below <paramref name="value"/>.</summary>
		/// <param name="value">Exclusive upper bound.</param>
		/// <returns>The clause.</returns>
		public FilterClause<T> Less(TValue value) => new CompareClause<T, TValue>(this, CompareOp.Less, value);

		/// <summary>Clause matching rows whose value is at or below <paramref name="value"/>.</summary>
		/// <param name="value">Inclusive upper bound.</param>
		/// <returns>The clause.</returns>
		public FilterClause<T> LessOrEqual(TValue value) =>
			new CompareClause<T, TValue>(this, CompareOp.LessOrEqual, value);

		/// <summary>Clause matching rows whose value is above <paramref name="value"/>.</summary>
		/// <param name="value">Exclusive lower bound.</param>
		/// <returns>The clause.</returns>
		public FilterClause<T> Greater(TValue value) => new CompareClause<T, TValue>(this, CompareOp.Greater, value);

		/// <summary>Clause matching rows whose value is at or above <paramref name="value"/>.</summary>
		/// <param name="value">Inclusive lower bound.</param>
		/// <returns>The clause.</returns>
		public FilterClause<T> GreaterOrEqual(TValue value) =>
			new CompareClause<T, TValue>(this, CompareOp.GreaterOrEqual, value);

		/// <summary>Clause matching rows whose value falls within an inclusive range.</summary>
		/// <param name="low">Inclusive lower bound.</param>
		/// <param name="high">Inclusive upper bound.</param>
		/// <returns>The clause.</returns>
		public FilterClause<T> Between(TValue low, TValue high) => GreaterOrEqual(low) & LessOrEqual(high);

		/// <summary>Clause matching rows whose value is one of a set. An empty set matches nothing.</summary>
		/// <param name="values">Accepted values.</param>
		/// <returns>The clause.</returns>
		/// <exception cref="ArgumentNullException"><paramref name="values"/> is null.</exception>
		public FilterClause<T> In(params TValue[] values) => new InClause<T, TValue>(this, values);

		/// <summary>Clause matching rows whose value is null.</summary>
		/// <returns>The clause.</returns>
		public FilterClause<T> IsNull() => new NullClause<T, TValue>(this, true);

		/// <summary>Clause matching rows whose value is not null.</summary>
		/// <returns>The clause.</returns>
		public FilterClause<T> IsNotNull() => new NullClause<T, TValue>(this, false);

		/// <summary>Orders rows by one column's value, in either direction.</summary>
		private sealed class AccessorComparer : IComparer<T>
		{
			private readonly Func<T, TValue> _accessor;
			private readonly IComparer<TValue> _values;
			private readonly int _sign;

			public AccessorComparer(Func<T, TValue> accessor, bool descending)
			{
				_accessor = accessor;
				_values = Comparer<TValue>.Default;
				_sign = descending ? -1 : 1;
			}

			public int Compare(T? x, T? y) => _sign * _values.Compare(_accessor(x!), _accessor(y!));
		}
	}

	/// <summary>
	/// Column factories on a non-generic holder, so a call site infers <c>T</c> from the accessor instead
	/// of naming it.
	/// </summary>
	public static class TableColumn
	{
		/// <summary>Creates a text column.</summary>
		/// <typeparam name="T">Row type the column reads.</typeparam>
		/// <param name="header">Text shown in the header row.</param>
		/// <param name="accessor">Reads the cell text out of a row.</param>
		/// <param name="sizing">Width mode, or null for <see cref="ColumnSizing.Auto()"/>.</param>
		/// <param name="remoteKey">Remote column name, or null for an in-memory-only column.</param>
		/// <param name="comparison">Default comparison for this column's text tests.</param>
		/// <returns>The column.</returns>
		public static TextColumn<T> Text<T>(string header, Func<T, string> accessor,
			ColumnSizing? sizing = null, string? remoteKey = null,
			StringComparison comparison = StringComparison.OrdinalIgnoreCase) =>
			new TextColumn<T>(header, accessor, sizing, remoteKey, comparison);

		/// <summary>Creates a boolean column.</summary>
		/// <typeparam name="T">Row type the column reads.</typeparam>
		/// <param name="header">Text shown in the header row.</param>
		/// <param name="accessor">Reads the cell state out of a row.</param>
		/// <param name="sizing">Width mode, or null for <see cref="ColumnSizing.Auto()"/>.</param>
		/// <param name="remoteKey">Remote column name, or null for an in-memory-only column.</param>
		/// <returns>The column.</returns>
		public static BoolColumn<T> Bool<T>(string header, Func<T, bool> accessor,
			ColumnSizing? sizing = null, string? remoteKey = null) =>
			new BoolColumn<T>(header, accessor, sizing, remoteKey);

		/// <summary>Creates a numeric column.</summary>
		/// <typeparam name="T">Row type the column reads.</typeparam>
		/// <typeparam name="TValue">Numeric type the accessor returns.</typeparam>
		/// <param name="header">Text shown in the header row.</param>
		/// <param name="accessor">Reads the cell value out of a row.</param>
		/// <param name="sizing">Width mode, or null for <see cref="ColumnSizing.Auto()"/>.</param>
		/// <param name="remoteKey">Remote column name, or null for an in-memory-only column.</param>
		/// <param name="format">Composite format string such as <c>"{0:N0}"</c>, or null for plain
		/// <see cref="object.ToString"/>.</param>
		/// <returns>The column.</returns>
		public static NumberColumn<T, TValue> Number<T, TValue>(string header, Func<T, TValue> accessor,
			ColumnSizing? sizing = null, string? remoteKey = null, string? format = null) =>
			new NumberColumn<T, TValue>(header, accessor, sizing, remoteKey, format);

		/// <summary>Creates an image column, which cannot be ordered.</summary>
		/// <typeparam name="T">Row type the column reads.</typeparam>
		/// <param name="header">Text shown in the header row.</param>
		/// <param name="accessor">Reads the cell image out of a row.</param>
		/// <param name="sizing">Width mode, or null for <see cref="ColumnSizing.Auto()"/>.</param>
		/// <returns>The column.</returns>
		public static ImageColumn<T> Image<T>(string header, Func<T, IImage?> accessor,
			ColumnSizing? sizing = null) =>
			new ImageColumn<T>(header, accessor, sizing);
	}
}
