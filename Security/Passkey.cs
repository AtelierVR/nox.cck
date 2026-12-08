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
	/// <para>
	/// An instance belongs to the mod that created it: it opens the native plugin through the library API of that
	/// mod, so two mods never share a load, and nothing reaches the libraries of another one.
	/// </para>
	/// </summary>
	public sealed class Passkey {
#if UNITY_STANDALONE || UNITY_EDITOR
		private readonly NativePasskey _native;

		private Passkey(NativePasskey native)
			=> _native = native;

		/// <summary>Opens the ceremonies for the mod whose library API is given: it owns the plugin folders.</summary>
		public static Passkey Create(ILibAPI libs)
			=> new(new NativePasskey(libs));
#else
		private Passkey() { }

		/// <summary>The browser drives the ceremonies itself, so the library API is not used.</summary>
		public static Passkey Create(ILibAPI libs)
			=> new();
#endif

		/// <summary>
		/// The player can run the ceremonies: the browser drives them in WebGL, the native plugin drives Windows
		/// Hello and the system authenticators elsewhere.
		/// </summary>
		public bool IsSupported
#if UNITY_WEBGL && !UNITY_EDITOR
			=> true;
#elif UNITY_STANDALONE || UNITY_EDITOR
			=> _native.IsAvailable;
#else
			=> false;
#endif

		/// <summary>Registers a credential and answers the <c>RegistrationResponseJSON</c> of the ceremony.</summary>
		public UniTask<string> Register(string options, CancellationToken token = default)
			=> Run(true, options, token);

		/// <summary>Asserts a credential and answers the <c>AuthenticationResponseJSON</c> of the ceremony.</summary>
		public UniTask<string> Authenticate(string options, CancellationToken token = default)
			=> Run(false, options, token);

		private UniTask<string> Run(bool create, string options, CancellationToken token) {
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
			return _native.Run(create, options, token);
#else
			return UniTask.FromException<string>(new PlatformNotSupportedException("This platform cannot run a passkey ceremony."));
#endif
		}
	}
}
