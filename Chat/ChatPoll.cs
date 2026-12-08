using System;
using System.Collections.Generic;
using System.Linq;

namespace Nox.CCK.Chat {
	/// <summary>
	/// Immutable snapshot of an <see cref="IChatPoll"/>: the session rebuilds one every time the tally
	/// or the local selection changes, so a renderer never reads a half-updated poll.
	/// </summary>
	public sealed class ChatPoll : IChatPoll {
		private static readonly int[] NoVotes = Array.Empty<int>();
		private static readonly int[] NoSelection = Array.Empty<int>();

		public ChatPoll(
			IChatComponent question,
			IEnumerable<IChatComponent> options,
			IEnumerable<int> votes = null,
			IEnumerable<int> selection = null,
			bool allowsMultiple = false,
			bool isClosed = false
		) {
			Question       = question ?? ChatComponent.Empty;
			Options        = (options ?? Enumerable.Empty<IChatComponent>()).ToArray();
			Votes          = votes?.ToArray() ?? NoVotes;
			Selection      = selection?.ToArray() ?? NoSelection;
			AllowsMultiple = allowsMultiple;
			IsClosed       = isClosed;
		}

		public ChatPoll(
			string question,
			IEnumerable<string> options,
			IEnumerable<int> votes = null,
			IEnumerable<int> selection = null,
			bool allowsMultiple = false,
			bool isClosed = false
		) : this(
			question == null ? null : ChatComponent.Plain(question),
			options?.Select(option => (IChatComponent)ChatComponent.Plain(option)),
			votes,
			selection,
			allowsMultiple,
			isClosed
		) { }

		public string Kind
			=> ChatEmbedKinds.Poll;

		public IChatComponent Question { get; }

		public IReadOnlyList<IChatComponent> Options { get; }

		public IReadOnlyList<int> Votes { get; }

		public IReadOnlyList<int> Selection { get; }

		public bool AllowsMultiple { get; }

		public bool IsClosed { get; }

		public int TotalVotes
			=> Votes.Sum();
	}
}
