using UnityEngine;

namespace Nox.CCK.Utils {
	/// <summary>
	/// Whether a text field of the UI holds the keyboard focus. A key typed into a field must not reach the game
	/// bindings as well: <c>Tab</c> toggles the menu and <c>W</c> walks.
	/// <para/>
	/// The focused fields report themselves every frame, so nothing has to be cleared when a field is destroyed or
	/// when the focus moves: a frame without a report means nobody is typing.
	/// </summary>
	public static class UiKeyboardFocus {
		private static int _reported = -1;

		/// <summary>
		/// Whether a field is focused. The report of the previous frame still counts, because an input callback and
		/// a field update of the same frame are not ordered.
		/// </summary>
		public static bool Typing {
			get {
				var frame = Time.frameCount;

				if (_reported > frame)
					_reported = -1;

				return _reported >= frame - 1;
			}
		}

		/// <summary>Called by every focused field, every frame.</summary>
		public static void Report()
			=> _reported = Time.frameCount;
	}
}
