using System.Collections.Generic;
using UnityEngine;

namespace Nox.CCK.Chat {
	/// <summary>
	/// One node of a chat content tree: a literal <see cref="Text"/>, or a <see cref="Translate"/> key
	/// resolved with <see cref="Arguments"/>, plus its appearance and actions, and the
	/// <see cref="Extra"/> nodes rendered right after it.
	/// </summary>
	public interface IChatComponent {
		/// <summary>Literal text of the component, or <c>null</c> when it is a translation.</summary>
		string Text { get; }

		/// <summary>Translation key, or <c>null</c> when the component carries a literal text.</summary>
		string Translate { get; }

		/// <summary>Arguments substituted into the translated text.</summary>
		object[] Arguments { get; }

		/// <summary>Colour of the component; <c>null</c> keeps the colour of the parent.</summary>
		Color? Color { get; }

		/// <summary>Inline styles of the component.</summary>
		ChatStyle Style { get; }

		/// <summary>Action run when the reader activates the component.</summary>
		ChatClickEvent Click { get; }

		/// <summary>Content shown when the reader hovers the component.</summary>
		IChatComponent Hover { get; }

		/// <summary>Components rendered right after this one.</summary>
		IReadOnlyList<IChatComponent> Extra { get; }

		/// <summary>Resolved text of the component and of its children, without any markup.</summary>
		string ToPlainText();

		/// <summary>TextMeshPro markup of the component and of its children.</summary>
		string ToRichText();
	}
}
