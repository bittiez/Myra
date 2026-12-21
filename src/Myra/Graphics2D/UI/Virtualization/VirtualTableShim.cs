#nullable enable

using Myra.Graphics2D.UI.Styles;

namespace Myra.Graphics2D.UI.Virtualization
{
	/// <summary>
	/// Markup-loadable form of <see cref="VirtualTable{T}"/>.
	/// <para>
	/// Markup resolves an element name to a type by simple name, and a generic type's CLR name carries a
	/// backtick, which is not a valid XML name character - so no spelling reaches the open generic. A
	/// non-generic class deriving from a constructed generic is reachable, and needs no base class of its
	/// own to make it legal.
	/// </para>
	/// <para>
	/// Rows are <see cref="object"/> here, which boxes value-type rows. Columns, templates and the key
	/// selector are delegates and cannot be set from markup at all, so a table declared this way still
	/// needs code to finish it.
	/// </para>
	/// </summary>
	public class VirtualTable : VirtualTable<object>
	{
		/// <summary>Creates a table.</summary>
		/// <param name="stylesheet">Stylesheet to take the style from.</param>
		/// <param name="styleName">Name of the style to apply.</param>
		public VirtualTable(Stylesheet stylesheet, string styleName = Stylesheet.DefaultStyleName)
			: base(stylesheet, styleName)
		{
		}

		/// <summary>Creates a table styled from the current stylesheet.</summary>
		/// <param name="styleName">Name of the style to apply.</param>
		public VirtualTable(string styleName = Stylesheet.DefaultStyleName) : base(styleName)
		{
		}
	}
}
