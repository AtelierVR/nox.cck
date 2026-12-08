using System;

namespace Nox.CCK.Security {
	/// <summary>Carries the message the page reported when a ceremony could not be completed.</summary>
	public class PasskeyException : Exception {
		public PasskeyException(string message) : base(message) { }
	}
}
