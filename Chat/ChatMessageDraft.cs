using System;
using System.Collections.Generic;
using System.Linq;

namespace Nox.CCK.Chat {
	/// <summary>A block of rich text attached to a message, kind <see cref="ChatEmbedKinds.Text"/>.</summary>
	public sealed class ChatText : IChatText {
		public ChatText(IChatComponent content) {
			Content = content ?? ChatComponent.Empty;
		}

		public ChatText(string text) : this(text == null ? null : ChatComponent.Plain(text)) { }

		public string Kind
			=> ChatEmbedKinds.Text;

		public IChatComponent Content { get; }
	}

	/// <summary>
	/// What a client posts: the content of the message plus the blocks attached to it. A script builds
	/// one from a string (<see cref="Text"/>) or from an object carrying its embeds
	/// (<see cref="Of"/>), so a new <see cref="IChatEmbed.Kind"/> needs no new entry point.
	/// </summary>
	public interface IChatMessageDraft {
		/// <summary>Text of the message; empty when it only carries embeds.</summary>
		IChatComponent Content { get; }

		/// <summary>Blocks attached to the message, in display order.</summary>
		IReadOnlyList<IChatEmbed> Embeds { get; }
	}

	/// <summary>Default <see cref="IChatMessageDraft"/>.</summary>
	public sealed class ChatMessageDraft : IChatMessageDraft {
		private static readonly IChatEmbed[] NoEmbeds = Array.Empty<IChatEmbed>();

		public ChatMessageDraft(IChatComponent content, IEnumerable<IChatEmbed> embeds = null) {
			Content = content ?? ChatComponent.Empty;
			Embeds  = embeds?.Where(embed => embed != null).ToArray() ?? NoEmbeds;
		}

		public IChatComponent Content { get; }

		public IReadOnlyList<IChatEmbed> Embeds { get; }

		/// <summary>Draft carrying a plain text.</summary>
		public static ChatMessageDraft Text(string text)
			=> new(ChatComponent.Plain(text));

		/// <summary>Draft carrying only blocks.</summary>
		public static ChatMessageDraft Of(params IChatEmbed[] embeds)
			=> new(null, embeds);

		/// <summary>Draft carrying a text and blocks.</summary>
		public static ChatMessageDraft Of(string text, params IChatEmbed[] embeds)
			=> new(ChatComponent.Plain(text), embeds);
	}
}
