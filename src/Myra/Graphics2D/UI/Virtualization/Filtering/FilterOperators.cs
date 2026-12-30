#nullable enable

namespace Myra.Graphics2D.UI.Virtualization
{
	/// <summary>
	/// Names of the operators the built-in catalogues vend. Stored and sent as-is, so these strings are
	/// part of any saved filter and do not change.
	/// </summary>
	/// <remarks>
	/// The members are named for <see cref="CompareOp"/> and the string values for what a stored filter
	/// carries, which is why the two differ by a letter in places. A member called <c>Equals</c> would
	/// also hide <see cref="object.Equals(object, object)"/> on a static class.
	/// </remarks>
	public static class FilterOperators
	{
		/// <summary>Equal to one value.</summary>
		public const string Equal = "equals";

		/// <summary>Anything but one value.</summary>
		public const string NotEqual = "notEquals";

		/// <summary>Strictly below one value.</summary>
		public const string Less = "lessThan";

		/// <summary>At or below one value.</summary>
		public const string LessOrEqual = "lessThanOrEqual";

		/// <summary>Strictly above one value.</summary>
		public const string Greater = "greaterThan";

		/// <summary>At or above one value.</summary>
		public const string GreaterOrEqual = "greaterThanOrEqual";

		/// <summary>Between two values, both ends included.</summary>
		public const string Between = "between";

		/// <summary>Contains one value anywhere.</summary>
		public const string Contains = "contains";

		/// <summary>Begins with one value.</summary>
		public const string StartsWith = "startsWith";

		/// <summary>Ends with one value.</summary>
		public const string EndsWith = "endsWith";

		/// <summary>One of a set of values.</summary>
		public const string In = "in";

		/// <summary>Holds nothing, or holds empty text.</summary>
		public const string IsEmpty = "isEmpty";

		/// <summary>Holds some text.</summary>
		public const string IsNotEmpty = "isNotEmpty";

		/// <summary>Holds nothing.</summary>
		public const string IsNull = "isNull";

		/// <summary>Holds something.</summary>
		public const string IsNotNull = "isNotNull";

		/// <summary>True.</summary>
		public const string IsTrue = "isTrue";

		/// <summary>False.</summary>
		public const string IsFalse = "isFalse";
	}
}
