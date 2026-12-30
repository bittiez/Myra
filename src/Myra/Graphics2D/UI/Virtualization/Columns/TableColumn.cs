#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;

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
		private Styles.LabelStyle? _textStyle;
		private HorizontalAlignment? _horizontalAlignment;
		private VerticalAlignment? _verticalAlignment;
		private int? _minWidth;
		private int? _maxWidth;
		private HorizontalAlignment? _headerAlignment = Myra.Graphics2D.UI.HorizontalAlignment.Left;

		/// <summary>
		/// Raised when anything the table lays out from changes. The table re-reads these every layout
		/// pass, so this only has to schedule one - without it, assigning a width mode does nothing until
		/// something else happens to trigger a pass.
		/// </summary>
		internal event Action? Changed;

		/// <summary>
		/// Raised when how the cells look changes, as opposed to how wide they are. Separate from
		/// <see cref="Changed"/> because it needs the cells rebuilt, and <see cref="Changed"/> fires on
		/// every frame of a resize drag.
		/// </summary>
		internal event Action? AppearanceChanged;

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
		/// Where the caption sits across the header cell. Null follows the cells, which is what a column
		/// whose values are not left-aligned usually wants.
		/// </summary>
		public HorizontalAlignment? HeaderAlignment
		{
			get => _headerAlignment;

			set
			{
				if (value == _headerAlignment)
				{
					return;
				}

				_headerAlignment = value;
				AppearanceChanged?.Invoke();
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

		/// <summary>
		/// Font and colour for this column's cells, or null to use the table's
		/// <see cref="VirtualTable{T}.ColumnStyle"/>. A font carries its own size, so
		/// <see cref="Styles.LabelStyle.Font"/> settles both.
		/// </summary>
		/// <remarks>
		/// The table applies it to cells built as a <see cref="Label"/>, which is what the built-in text
		/// and number columns build. A column building anything else may read this in its own
		/// <see cref="CreateCell"/> and apply it where it belongs.
		/// </remarks>
		public Styles.LabelStyle? TextStyle
		{
			get => _textStyle;

			set
			{
				if (value == _textStyle)
				{
					return;
				}

				_textStyle = value;
				AppearanceChanged?.Invoke();
			}
		}

		/// <summary>
		/// How this column's cells sit across their width, or null for the table's
		/// <see cref="VirtualTable{T}.ColumnStyle"/> and then the column's own default.
		/// </summary>
		public HorizontalAlignment? HorizontalAlignment
		{
			get => _horizontalAlignment;

			set
			{
				if (value == _horizontalAlignment)
				{
					return;
				}

				_horizontalAlignment = value;
				AppearanceChanged?.Invoke();
			}
		}

		/// <summary>
		/// How this column's cells sit down their height, or null for the table's
		/// <see cref="VirtualTable{T}.ColumnStyle"/> and then the column's own default.
		/// </summary>
		public VerticalAlignment? VerticalAlignment
		{
			get => _verticalAlignment;

			set
			{
				if (value == _verticalAlignment)
				{
					return;
				}

				_verticalAlignment = value;
				AppearanceChanged?.Invoke();
			}
		}

		/// <summary>
		/// Where this column's cells sit when nothing overrides it. A column whose values read better
		/// elsewhere - a number, a check - says so here rather than in <see cref="CreateCell"/>, so the
		/// header can follow the cells without building one.
		/// </summary>
		protected internal virtual HorizontalAlignment DefaultHorizontalAlignment =>
			Myra.Graphics2D.UI.HorizontalAlignment.Left;

		/// <summary>Where this column's cells sit vertically when nothing overrides it.</summary>
		protected internal virtual VerticalAlignment DefaultVerticalAlignment =>
			Myra.Graphics2D.UI.VerticalAlignment.Center;

		/// <summary>Builds one cell widget. Called once per pool slot, never per scroll tick.</summary>
		/// <returns>The new cell.</returns>
		public abstract Widget CreateCell();

		/// <summary>This column's value from a row, boxed.</summary>
		/// <param name="item">Row to read.</param>
		/// <returns>The value.</returns>
		/// <remarks>
		/// For a caller that has no use for the value's type - collecting the distinct values a column
		/// holds, say, which are a list of <see cref="object"/> whatever the column is. Binding a cell
		/// goes through <see cref="Bind"/>, which stays typed.
		/// <para>
		/// Null for a column carrying no value of its own, which is also what it filters by.
		/// </para>
		/// </remarks>
		public virtual object? GetValue(T item) => null;

		/// <summary>
		/// Whether this column can hold null, and so whether a null test says anything about it. False for
		/// a column over a non-nullable value type, where a pane offering "is null" would offer nothing,
		/// and for one that carries no value at all.
		/// </summary>
		public virtual bool AllowsNull => false;

		/// <summary>
		/// What this column offers a filtering UI, or null to offer nothing. A column type that has tests
		/// to offer fills this in when it is built, so assigning null is how a column opts out.
		/// </summary>
		public FilterSupport<T>? FilterSupport { get; set; }

		/// <summary>
		/// Whether this column can be filtered at all: it offers tests, and it has a name a source and a
		/// stored filter can refer to it by.
		/// </summary>
		public bool IsFilterable => FilterSupport != null && RemoteKey != null;

		/// <summary>
		/// Puts <see cref="FilterSupport"/> back to what this column type vends, undoing both a narrowing
		/// and an opt-out. Clears it for a column type that vends nothing.
		/// </summary>
		public virtual void ResetFilterSupport() => FilterSupport = null;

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

		/// <summary>
		/// Clause matching rows where <b>any</b> of a set satisfies <paramref name="op"/>. An empty set
		/// matches nothing.
		/// </summary>
		/// <param name="op">How each value is tested.</param>
		/// <param name="values">Values to test against.</param>
		/// <returns>The clause.</returns>
		/// <exception cref="ArgumentNullException"><paramref name="values"/> is null.</exception>
		public FilterClause<T> AnyOf(CompareOp op, params TValue[] values) =>
			new InClause<T, TValue>(this, values, op);

		/// <summary>
		/// Clause matching rows whose value satisfies an arbitrary test, for something the other clauses
		/// cannot say.
		/// </summary>
		/// <param name="predicate">Test over the cell value.</param>
		/// <param name="description">Human-readable name, or null for a generic one.</param>
		/// <returns>The clause.</returns>
		/// <exception cref="ArgumentNullException"><paramref name="predicate"/> is null.</exception>
		/// <remarks>In-memory only - see <see cref="PredicateClause{T}"/> for what that costs.</remarks>
		public FilterClause<T> Matches(Func<TValue, bool> predicate, string? description = null)
		{
			if (predicate == null)
			{
				throw new ArgumentNullException(nameof(predicate));
			}

			var accessor = Accessor;

			return new PredicateClause<T>(item => predicate(accessor(item)), this, description);
		}

		/// <summary>Clause matching rows whose value is null.</summary>
		/// <returns>The clause.</returns>
		public FilterClause<T> IsNull() => new NullClause<T, TValue>(this, true);

		/// <summary>Clause matching rows whose value is not null.</summary>
		/// <returns>The clause.</returns>
		public FilterClause<T> IsNotNull() => new NullClause<T, TValue>(this, false);

		/// <inheritdoc />
		public override object? GetValue(T item) => Accessor(item);

		/// <inheritdoc />
		/// <remarks>
		/// True for a reference type and for <see cref="Nullable{T}"/>, which is what
		/// <c>default(TValue) is null</c> asks - answered here because this is where
		/// <typeparamref name="TValue"/> is known at all.
		/// </remarks>
		public override bool AllowsNull => default(TValue) is null;

		/// <summary>
		/// Turns a value collected by a UI into this column's own type.
		/// </summary>
		/// <param name="raw">Value as the UI had it - typically text, or already the right type.</param>
		/// <returns>The converted value.</returns>
		/// <exception cref="ArgumentException">Nothing was given for a column that cannot hold null.</exception>
		/// <exception cref="FormatException"><paramref name="raw"/> does not read as this column's type.</exception>
		/// <exception cref="InvalidCastException">There is no conversion to this column's type.</exception>
		/// <remarks>
		/// The one place that knows <typeparamref name="TValue"/>, which is why the conversion lives here
		/// rather than wherever the values were collected.
		/// <para>
		/// Parses under <see cref="CultureInfo.InvariantCulture"/>, so a filter means the same thing on
		/// every machine that opens it. A column whose users type dates or decimals their own way
		/// overrides this; nothing else here reads a culture.
		/// </para>
		/// </remarks>
		public virtual TValue ConvertValue(object? raw)
		{
			if (raw is TValue typed)
			{
				return typed;
			}

			// Blank text is how a UI says "nothing", which is a value only for a column that holds null.
			if (raw == null || (raw is string text && text.Length == 0))
			{
				if (AllowsNull)
				{
					return default!;
				}

				throw new ArgumentException($"'{Header}' holds no empty value.", nameof(raw));
			}

			var target = Nullable.GetUnderlyingType(typeof(TValue)) ?? typeof(TValue);

			if (target.IsEnum)
			{
				return (TValue)(raw is string name
					? Enum.Parse(target, name, ignoreCase: true)
					: Enum.ToObject(target, raw));
			}

			return (TValue)Convert.ChangeType(raw, target, CultureInfo.InvariantCulture);
		}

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
