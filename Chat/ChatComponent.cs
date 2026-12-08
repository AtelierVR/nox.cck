using System;
using System.Collections.Generic;
using System.Text;
using Nox.CCK.Language;
using UnityEngine;

namespace Nox.CCK.Chat {
	/// <summary>Inline styles a <see cref="ChatComponent"/> can carry, as flags.</summary>
	[Flags]
	public enum ChatStyle {
		None          = 0,
		Bold          = 1 << 0,
		Italic        = 1 << 1,
		Underline     = 1 << 2,
		Strikethrough = 1 << 3,
		Obfuscated    = 1 << 4
	}

	/// <summary>What happens when a reader activates a <see cref="ChatComponent"/>.</summary>
	public enum ChatClickAction {
		None = 0,
		OpenUrl,
		RunCommand,
		SuggestCommand,
		CopyToClipboard
	}

	/// <summary>Action attached to a <see cref="ChatComponent"/>, run when the reader activates it.</summary>
	public readonly struct ChatClickEvent {
		public ChatClickAction Action { get; }

		public string Value { get; }

		public ChatClickEvent(ChatClickAction action, string value) {
			Action = action;
			Value  = value;
		}

		public static ChatClickEvent None
			=> default;

		public override string ToString()
			=> Action == ChatClickAction.None
				? string.Empty
				: Action + ":" + Value;
	}

	/// <summary>
	/// A piece of chat content: a literal <see cref="Text"/>, or a <see cref="Translate"/> key resolved
	/// with <see cref="Arguments"/>, plus its colour, style, click and hover actions, and the
	/// <see cref="Extra"/> components rendered right after it. The shape follows the chat component
	/// model used by Minecraft, so a message can mix formatting, links and translated fragments without
	/// ever being flattened into one string.
	/// </summary>
	public sealed class ChatComponent : IChatComponent {
		private static readonly IChatComponent[] NoChildren = Array.Empty<IChatComponent>();

		/// <summary>Literal text of the component, or <c>null</c> when it is a translation.</summary>
		public string Text { get; }

		/// <summary>Translation key, or <c>null</c> when the component carries a literal text.</summary>
		public string Translate { get; }

		/// <summary>Arguments substituted into the translated text.</summary>
		public object[] Arguments { get; }

		/// <summary>Colour of the component; <c>null</c> keeps the colour of the parent.</summary>
		public Color? Color { get; }

		/// <summary>Inline styles of the component.</summary>
		public ChatStyle Style { get; }

		/// <summary>Action run when the reader activates the component.</summary>
		public ChatClickEvent Click { get; }

		/// <summary>Content shown when the reader hovers the component.</summary>
		public IChatComponent Hover { get; }

		/// <summary>Components rendered right after this one.</summary>
		public IReadOnlyList<IChatComponent> Extra { get; }

		private ChatComponent(
			string text,
			string translate,
			object[] arguments,
			Color? color,
			ChatStyle style,
			ChatClickEvent click,
			IChatComponent hover,
			IReadOnlyList<IChatComponent> extra
		) {
			Text      = text;
			Translate = translate;
			Arguments = arguments ?? Array.Empty<object>();
			Color     = color;
			Style     = style;
			Click     = click;
			Hover     = hover;
			Extra     = extra ?? NoChildren;
		}

		/// <summary>An empty component.</summary>
		public static ChatComponent Empty
			=> Plain(string.Empty);

		/// <summary>A component carrying a literal text.</summary>
		public static ChatComponent Plain(string text)
			=> new(text ?? string.Empty, null, null, null, ChatStyle.None, ChatClickEvent.None, null, NoChildren);

		/// <summary>A component resolved from a localization key, <c>{0}</c> style arguments included.</summary>
		public static ChatComponent Translated(string key, params object[] arguments)
			=> new(null, key, arguments, null, ChatStyle.None, ChatClickEvent.None, null, NoChildren);

		public static implicit operator ChatComponent(string text)
			=> Plain(text);

		public ChatComponent WithColor(Color color)
			=> new(Text, Translate, Arguments, color, Style, Click, Hover, Extra);

		public ChatComponent WithStyle(ChatStyle style)
			=> new(Text, Translate, Arguments, Color, Style | style, Click, Hover, Extra);

		public ChatComponent WithClick(ChatClickEvent click)
			=> new(Text, Translate, Arguments, Color, Style, click, Hover, Extra);

		public ChatComponent WithHover(IChatComponent hover)
			=> new(Text, Translate, Arguments, Color, Style, Click, hover, Extra);

		/// <summary>Returns a copy whose <see cref="Extra"/> ends with <paramref name="child"/>.</summary>
		public ChatComponent Append(IChatComponent child) {
			if (child == null)
				return this;

			var extra = new IChatComponent[Extra.Count + 1];

			for (var i = 0; i < Extra.Count; i++)
				extra[i] = Extra[i];

			extra[Extra.Count] = child;

			return new ChatComponent(Text, Translate, Arguments, Color, Style, Click, Hover, extra);
		}

		public ChatComponent Append(string text)
			=> Append(Plain(text));

		/// <summary>Resolved text of the component, without any markup.</summary>
		public string ToPlainText() {
			var builder = new StringBuilder();

			WritePlain(builder);

			return builder.ToString();
		}

		/// <summary>
		/// TextMeshPro markup of the component: colour, bold/italic/underline/strike, a link for the
		/// click action, then the <see cref="Extra"/> components. Hover content and the obfuscated
		/// style have no markup equivalent, they stay available on the model for the renderer.
		/// </summary>
		public string ToRichText() {
			var builder = new StringBuilder();

			WriteRich(builder);

			return builder.ToString();
		}

		public override string ToString()
			=> ToPlainText();

		private void WritePlain(StringBuilder builder) {
			builder.Append(Resolve());

			foreach (var child in Extra)
				builder.Append(child?.ToPlainText());
		}

		private void WriteRich(StringBuilder builder) {
			var body = Escape(Resolve());

			if ((Style & ChatStyle.Underline) != 0)
				body = "<u>" + body + "</u>";

			if ((Style & ChatStyle.Strikethrough) != 0)
				body = "<s>" + body + "</s>";

			if ((Style & ChatStyle.Italic) != 0)
				body = "<i>" + body + "</i>";

			if ((Style & ChatStyle.Bold) != 0)
				body = "<b>" + body + "</b>";

			if (Color.HasValue)
				body = "<color=#" + ColorUtility.ToHtmlStringRGB(Color.Value) + ">" + body + "</color>";

			if (Click.Action != ChatClickAction.None && !string.IsNullOrEmpty(Click.Value))
				body = "<link=" + Click.Value + ">" + body + "</link>";

			builder.Append(body);

			foreach (var child in Extra)
				builder.Append(child?.ToRichText());
		}

		private string Resolve() {
			if (string.IsNullOrEmpty(Translate))
				return Text ?? string.Empty;

			var pattern = LanguageManager.Get(Translate);

			if (string.IsNullOrEmpty(pattern))
				return Translate;

			if (Arguments.Length == 0)
				return pattern;

			try {
				return string.Format(pattern, Arguments);
			} catch (FormatException) {
				return pattern;
			}
		}

		private static string Escape(string text) {
			if (string.IsNullOrEmpty(text))
				return string.Empty;

			var needsNoparse = text.IndexOf('<') >= 0 || text.IndexOf('>') >= 0;

			return needsNoparse
				? "<noparse>" + text + "</noparse>"
				: text;
		}
	}
}
