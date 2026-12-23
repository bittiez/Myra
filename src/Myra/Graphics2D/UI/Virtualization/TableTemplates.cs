#nullable enable

using System;

namespace Myra.Graphics2D.UI.Virtualization
{
	/// <summary>
	/// Ready-made widgets for a table's whole-table states. The table centres whatever a template
	/// returns, so these set no alignment of their own.
	/// </summary>
	public static class TableTemplates
	{
		/// <summary>Builds a template showing one line of text.</summary>
		/// <param name="message">Text to show.</param>
		/// <returns>A factory the table calls on entering the state.</returns>
		/// <exception cref="ArgumentNullException"><paramref name="message"/> is null.</exception>
		public static Func<Widget> Text(string message)
		{
			if (message == null)
			{
				throw new ArgumentNullException(nameof(message));
			}

			return () => new Label { Text = message, Wrap = false };
		}
	}
}
