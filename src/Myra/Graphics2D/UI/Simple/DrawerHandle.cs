#nullable enable

using System.ComponentModel;
using Myra.Events;
using Myra.Graphics2D.UI.Styles;

namespace Myra.Graphics2D.UI
{
	/// <summary>
	/// A button that opens and closes a <see cref="Drawer"/>, showing a chevron that points the way a click
	/// will move the pane.
	/// <para>
	/// Separate from the drawer, as in every framework that ships one: the drawer holds state, and what
	/// toggles it is the consumer's to place. Replace <see cref="Button.Content"/> to show something other
	/// than the chevron.
	/// </para>
	/// </summary>
	public class DrawerHandle : Button
	{
		private Drawer? _drawer;
		private bool _listening;

		/// <summary>
		/// Gets or sets the drawer this handle toggles, or null to toggle nothing. The chevron follows the
		/// drawer's <see cref="Drawer.Placement"/> and open state on its own.
		/// </summary>
		[Browsable(false)]
		public Drawer? Drawer
		{
			get => _drawer;

			set
			{
				if (ReferenceEquals(value, _drawer))
				{
					return;
				}

				StopListening();
				_drawer = value;
				SyncListening();
				RefreshChevron();
			}
		}

		/// <summary>Gets the chevron, or null once <see cref="Button.Content"/> has been replaced.</summary>
		[Browsable(false)]
		public DrawerChevron? Chevron => Content as DrawerChevron;

		/// <summary>
		/// Initializes a new instance of the <see cref="DrawerHandle"/> class with the specified stylesheet
		/// and style.
		/// </summary>
		/// <param name="stylesheet">The stylesheet to use for applying the style.</param>
		/// <param name="styleName">The name of the style to apply to the handle.</param>
		public DrawerHandle(Stylesheet stylesheet, string styleName = Stylesheet.DefaultStyleName)
			: base(stylesheet, styleName)
		{
			Content = new DrawerChevron
			{
				HorizontalAlignment = HorizontalAlignment.Center,
				VerticalAlignment = VerticalAlignment.Center
			};

			Click += OnClicked;
		}

		/// <summary>Initializes a new instance of the <see cref="DrawerHandle"/> class.</summary>
		/// <param name="styleName">The name of the style to apply to the handle.</param>
		public DrawerHandle(string styleName = Stylesheet.DefaultStyleName)
			: this(Stylesheet.Current, styleName)
		{
		}

		/// <summary>Initializes a new instance of the <see cref="DrawerHandle"/> class for a drawer.</summary>
		/// <param name="drawer">The drawer to toggle.</param>
		public DrawerHandle(Drawer drawer) : this()
		{
			Drawer = drawer;
		}

		/// <inheritdoc />
		/// <remarks>
		/// Where the drawer subscription is taken up and dropped. Subscribing hands the drawer a reference
		/// back to this handle, so a handle that outlived the screen it was on would be held alive by a
		/// drawer that did too.
		/// </remarks>
		protected override void OnPlacedChanged()
		{
			base.OnPlacedChanged();

			SyncListening();
			RefreshChevron();
		}

		private void OnClicked(object sender, MyraEventArgs args) => _drawer?.Toggle();

		private void OnDrawerToggled(object sender, MyraEventArgs args) => RefreshChevron();

		/// <summary>Listens only while placed and pointed at a drawer.</summary>
		private void SyncListening()
		{
			if (_drawer == null || !IsPlaced)
			{
				StopListening();
				return;
			}

			if (_listening)
			{
				return;
			}

			_drawer.Opened += OnDrawerToggled;
			_drawer.Closed += OnDrawerToggled;
			_listening = true;
		}

		private void StopListening()
		{
			if (!_listening || _drawer == null)
			{
				_listening = false;

				return;
			}

			_drawer.Opened -= OnDrawerToggled;
			_drawer.Closed -= OnDrawerToggled;
			_listening = false;
		}

		/// <summary>
		/// Points the chevron where a click would send the pane: towards the edge it opens from while it is
		/// open, away from that edge while it is closed.
		/// </summary>
		private void RefreshChevron()
		{
			var chevron = Chevron;

			if (chevron == null || _drawer == null)
			{
				return;
			}

			chevron.Direction = _drawer.Placement switch
			{
				DrawerPlacement.Left => _drawer.IsOpen ? ChevronDirection.Left : ChevronDirection.Right,
				DrawerPlacement.Right => _drawer.IsOpen ? ChevronDirection.Right : ChevronDirection.Left,
				DrawerPlacement.Top => _drawer.IsOpen ? ChevronDirection.Up : ChevronDirection.Down,
				_ => _drawer.IsOpen ? ChevronDirection.Down : ChevronDirection.Up
			};
		}
	}
}
