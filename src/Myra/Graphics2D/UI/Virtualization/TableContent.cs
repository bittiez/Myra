#nullable enable

using System;

namespace Myra.Graphics2D.UI.Virtualization
{
	/// <summary>
	/// What a table shows in place of its rows: either a line of text or a widget of the consumer's own.
	/// <para>
	/// One member per state rather than a parallel text-and-template pair, so there is never a question of
	/// which wins. Both forms assign through implicit conversion:
	/// </para>
	/// <code>
	/// table.EmptyContent   = TazLang.Get("table_empty");
	/// table.LoadingContent = new TableContent(() => new MySpinner());
	/// </code>
	/// <para>
	/// Text converts implicitly; a widget needs the constructor, because C# will not convert a lambda
	/// through a user-defined conversion.
	/// </para>
	/// </summary>
	public readonly struct TableContent
	{
		private readonly string? _text;
		private readonly Func<Widget>? _factory;

		/// <summary>Whether this names nothing, in which case the table draws nothing.</summary>
		public bool IsEmpty => _text == null && _factory == null;

		private TableContent(string? text, Func<Widget>? factory)
		{
			_text = text;
			_factory = factory;
		}

		/// <summary>Content built by the consumer.</summary>
		/// <param name="factory">Builds the widget. Called once on entering a state, not per frame.</param>
		/// <exception cref="ArgumentNullException"><paramref name="factory"/> is null.</exception>
		public TableContent(Func<Widget> factory)
			: this(null, factory ?? throw new ArgumentNullException(nameof(factory)))
		{
		}

		/// <summary>Content showing one line of text.</summary>
		/// <param name="text">Text to show. Null produces empty content.</param>
		public static implicit operator TableContent(string? text) =>
			text == null ? default : new TableContent(text, null);

		/// <summary>Content built by the consumer.</summary>
		/// <param name="factory">Builds the widget. Null produces empty content.</param>
		public static implicit operator TableContent(Func<Widget>? factory) =>
			factory == null ? default : new TableContent(null, factory);

		/// <summary>
		/// Builds the widget. Called once on entering a state, not per frame, and the table centres
		/// whatever comes back.
		/// </summary>
		/// <returns>The widget, or null when this names nothing.</returns>
		public Widget? Build()
		{
			if (_factory != null)
			{
				return _factory();
			}

			return _text == null ? null : new Label { Text = _text, Wrap = false };
		}
	}
}
