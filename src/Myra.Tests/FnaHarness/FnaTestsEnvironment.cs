using Microsoft.Xna.Framework;
using NUnit.Framework;

namespace Myra.Tests
{
	/// <summary>
	/// Stands up a graphics device for the NUnit suite. <see cref="Myra.Graphics2D.RenderContext"/>
	/// builds its SpriteBatch eagerly, so constructing any Desktop needs
	/// <see cref="MyraEnvironment.Game"/> already set - and a Desktop that throws in its field
	/// initialisers still gets finalized, where the null render context crashes the test host.
	/// </summary>
	[SetUpFixture]
	public class FnaTestsEnvironment
	{
		private FnaTestGame _game;

		[OneTimeSetUp]
		public void SetUp()
		{
			_game = new FnaTestGame();
			MyraEnvironment.Game = _game;
		}

		[OneTimeTearDown]
		public void TearDown()
		{
			MyraEnvironment.Game = null;
			_game?.Dispose();
		}
	}

	internal class FnaTestGame : Game
	{
		public FnaTestGame()
		{
			_ = new GraphicsDeviceManager(this)
			{
				PreferredBackBufferWidth = 1200,
				PreferredBackBufferHeight = 800
			};

			((IGraphicsDeviceManager)Services.GetService(typeof(IGraphicsDeviceManager))).CreateDevice();
		}
	}
}
