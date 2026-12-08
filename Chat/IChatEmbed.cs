using System.Collections.Generic;

namespace Nox.CCK.Chat {
	/// <summary>
	/// Kinds of <see cref="IChatEmbed"/> the built-in renderer knows. A kind is a plain string so a
	/// mod can introduce its own block without touching this list: an unknown kind is simply not
	/// rendered by the default layout.
	/// </summary>
	public static class ChatEmbedKinds {
		/// <summary>A block of rich text, see <see cref="IChatText"/>.</summary>
		public const string Text = "text";

		/// <summary>A poll, see <see cref="IChatPoll"/>.</summary>
		public const string Poll = "poll";
	}

	/// <summary>
	/// A block attached to a chat message, rendered under its text: a structured payload the text
	/// itself cannot carry (a poll, a text block, or anything a mod adds later).
	/// </summary>
	public interface IChatEmbed {
		/// <summary>Kind of the block, used by renderers to pick the right layout.</summary>
		string Kind { get; }
	}

	/// <summary>Block of rich text, the simplest embed: it carries a content tree like a message does.</summary>
	public interface IChatText : IChatEmbed {
		/// <summary>Text carried by the block.</summary>
		IChatComponent Content { get; }
	}

	/// <summary>
	/// Poll attached to a chat message: the question, the options, and the current tally as seen by
	/// the local client. Voting is done through the session, which owns the authority.
	/// </summary>
	public interface IChatPoll : IChatEmbed {
		/// <summary>Question asked by the poll, as rich text.</summary>
		IChatComponent Question { get; }

		/// <summary>Options, in display order, as rich text.</summary>
		IReadOnlyList<IChatComponent> Options { get; }

		/// <summary>Number of votes per option, same order as <see cref="Options"/>.</summary>
		IReadOnlyList<int> Votes { get; }

		/// <summary>Options already chosen by the local player.</summary>
		IReadOnlyList<int> Selection { get; }

		/// <summary>Whether a reader may pick several options.</summary>
		bool AllowsMultiple { get; }

		/// <summary>Whether the poll is closed: the tally stays readable, votes are refused.</summary>
		bool IsClosed { get; }

		/// <summary>Total number of votes cast.</summary>
		int TotalVotes {
			get {
				var total = 0;

				for (var i = 0; i < Votes.Count; i++)
					total += Votes[i];

				return total;
			}
		}
	}
}
