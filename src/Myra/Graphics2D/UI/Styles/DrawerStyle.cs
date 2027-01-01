namespace Myra.Graphics2D.UI.Styles
{
	/// <summary>
	/// Stylesheet style for <see cref="Drawer"/>. Carries no properties of its own - the drawer paints
	/// nothing but its own frame - and exists so a skin can give drawers a background without giving one
	/// to every content control.
	/// </summary>
	public class DrawerStyle : WidgetStyle
	{
		/// <summary>Initializes a new instance of the <see cref="DrawerStyle"/> class.</summary>
		public DrawerStyle()
		{
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="DrawerStyle"/> class by copying properties from
		/// another style.
		/// </summary>
		/// <param name="style">The source drawer style to copy from.</param>
		public DrawerStyle(DrawerStyle style) : base(style)
		{
		}

		/// <summary>Creates a deep copy of this drawer style.</summary>
		/// <returns>A new DrawerStyle instance with the same properties.</returns>
		public override WidgetStyle Clone() => new DrawerStyle(this);
	}
}
