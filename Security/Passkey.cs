using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using Nox.CCK.Mods.Libs;

namespace Nox.CCK.Security {
	/// <summary>
	/// WebAuthn ceremonies carried out by the platform: <see cref="Register"/> creates a credential on the
	/// authenticator, <see cref="Authenticate"/> asserts one. Both take the JSON options a node server hands out
	/// (creation or request options) and answer the matching response document, so the caller only deals with the
	/// ceremony itself.
	/// </summary>
	public static class Passkey {
		/// <summary>
		/// Hands the library API of the mod to the native plugin, which loads it through the loader like any other
		/// native library. Without it no ceremony can run outside a page, where the browser drives them.
		/// </summary>
		public static void Configure(ILibAPI libs) {
#if UNITY_STANDALONE || UNITY_EDITOR
			NativePasskey.Configure(libs);
#endif
		}

		/// <summary>
		/// The player can run the ceremonies: the browser drives them in WebGL, the native plugin drives Windows
		/// Hello and the system authenticators elsewhere.
		/// </summary>
		public static bool IsSupported
#if UNITY_WEBGL && !UNITY_EDITOR
			=> true;
#elif UNITY_STANDALONE || UNITY_EDITOR
			=> NativePasskey.IsAvailable;
#else
			=> false;
#endif

		/// <summary>Registers a credential and answers the <c>RegistrationResponseJSON</c> of the ceremony.</summary>
		public static UniTask<string> Register(string options, CancellationToken token = default)
			=> Run(true, options, token);

		/// <summary>Asserts a credential and answers the <c>AuthenticationResponseJSON</c> of the ceremony.</summary>
		public static UniTask<string> Authenticate(string options, CancellationToken token = default)
			=> Run(false, options, token);

		private static UniTask<string> Run(bool create, string options, CancellationToken token) {
			if (!IsSupported)
				throw new PlatformNotSupportedException("This platform cannot run a passkey ceremony.");

			if (string.IsNullOrEmpty(options))
				throw new ArgumentException("The ceremony options are required.", nameof(options));

#if UNITY_WEBGL && !UNITY_EDITOR
			var bridge = PasskeyBridge.Instance();
			var id = bridge.Track();

			if (create)
				PasskeyPlugin.Create(options, id);
			else
				PasskeyPlugin.Authenticate(options, id);

			return bridge.Wait(id).AttachExternalCancellation(token);
#elif UNITY_STANDALONE || UNITY_EDITOR
			return NativePasskey.Run(create, options, token);
#else
			return UniTask.FromException<string>(new PlatformNotSupportedException("This platform cannot run a passkey ceremony."));
#endif
		}
	}
}
