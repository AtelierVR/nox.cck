using System;
#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

namespace Nox.CCK.Security {
	/// <summary>The JavaScript side of the ceremonies, or the refusal of a platform that has no WebAuthn.</summary>
	internal static class PasskeyPlugin {
#if UNITY_WEBGL && !UNITY_EDITOR
		private const string Library = "__Internal";

		[DllImport(Library, EntryPoint = "NoxPasskeyCreate")]
		internal static extern void Create(string options, int id);

		[DllImport(Library, EntryPoint = "NoxPasskeyGet")]
		internal static extern void Authenticate(string options, int id);
#else
		internal static void Create(string options, int id)
			=> throw new PlatformNotSupportedException("Passkeys are only available in the WebGL player.");

		internal static void Authenticate(string options, int id)
			=> throw new PlatformNotSupportedException("Passkeys are only available in the WebGL player.");
#endif
	}
}
