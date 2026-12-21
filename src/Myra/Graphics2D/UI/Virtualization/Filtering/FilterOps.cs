#nullable enable

namespace Myra.Graphics2D.UI.Virtualization
{
	/// <summary>Ordering or equality test a <see cref="CompareClause{T, TValue}"/> applies.</summary>
	public enum CompareOp
	{
		/// <summary>Equal, by the value type's default equality.</summary>
		Equal,

		/// <summary>Not equal, by the value type's default equality.</summary>
		NotEqual,

		/// <summary>Strictly below, by the value type's default ordering.</summary>
		Less,

		/// <summary>At or below, by the value type's default ordering.</summary>
		LessOrEqual,

		/// <summary>Strictly above, by the value type's default ordering.</summary>
		Greater,

		/// <summary>At or above, by the value type's default ordering.</summary>
		GreaterOrEqual
	}

	/// <summary>Substring test a <see cref="TextClause{T}"/> applies.</summary>
	public enum TextOp
	{
		/// <summary>The value occurs anywhere in the column's text.</summary>
		Contains,

		/// <summary>The column's text begins with the value.</summary>
		StartsWith,

		/// <summary>The column's text ends with the value.</summary>
		EndsWith,

		/// <summary>The column's text is the value in full.</summary>
		Equals
	}
}
