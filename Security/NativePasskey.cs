#if UNITY_STANDALONE || UNITY_EDITOR
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using Cysharp.Threading.Tasks;
using Nox.CCK.Mods.Libs;
using Nox.CCK.Utils;

namespace Nox.CCK.Security {
	/// <summary>
	/// Drives the native plugin written in Rust: it runs the WebAuthn ceremonies through Windows Hello or a
	/// FIDO2 security key. The binary ships with this package (Plugins/&lt;platform&gt;/&lt;arch&gt;) and is opened
	/// through the loader's library API, which resolves it in the folders of the mod that configured the passkeys
	/// and keeps the module loaded for the rest of the process, like every other native library.
	/// </summary>
	internal static class NativePasskey {
		private const string Library = "nox_passkey";
		private const string Tag = nameof(NativePasskey);

		[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
		private delegate int Available();

		[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
		private delegate IntPtr Ceremony(
			[MarshalAs(UnmanagedType.LPUTF8Str)] string options,
			IntPtr window,
			[MarshalAs(UnmanagedType.LPUTF8Str)] string pin
		);

		[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
		private delegate IntPtr LastError();

		[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
		private delegate void Free(IntPtr value);

		private static ILibAPI _libs;
		private static IntPtr _window;
		private static bool _resolved;
		private static bool _loaded;

		private static Available _available;
		private static Ceremony _register;
		private static Ceremony _authenticate;
		private static LastError _lastError;
		private static Free _free;

		/// <summary>
		/// Library API of the mod that runs the ceremonies, which is the one that owns the folders the plugin is
		/// loaded from. Without it the native plugin is never opened.
		/// </summary>
		internal static void Configure(ILibAPI libs) {
			_libs = libs;
			_resolved = false;
			_loaded = false;

			_available = null;
			_register = null;
			_authenticate = null;
			_lastError = null;
			_free = null;
		}

		internal static bool IsAvailable
			=> Resolve() && _available() != 0;

		internal static UniTask<string> Run(bool create, string options, CancellationToken token, string pin = null)
			=> UniTask.RunOnThreadPool(() => Call(create, options, pin), cancellationToken: token);

		private static string Call(bool create, string options, string pin) {
			if (!Resolve())
				throw new DllNotFoundException("The passkey plugin is not available.");

			var answer = (create ? _register : _authenticate)(options, Window(), pin);

			if (answer == IntPtr.Zero)
				throw new PasskeyException(Error());

			try {
				return Marshal.PtrToStringUTF8(answer);
			} finally {
				_free(answer);
			}
		}

		private static string Error() {
			var message = _lastError();

			if (message == IntPtr.Zero)
				return "The passkey ceremony failed.";

			try {
				return Marshal.PtrToStringUTF8(message);
			} finally {
				_free(message);
			}
		}

		/// <summary>The window Windows anchors its authenticator dialog on: the other systems have none.</summary>
		private static IntPtr Window() {
			if (_window != IntPtr.Zero || !RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
				return _window;

			try {
				using var process = Process.GetCurrentProcess();
				_window = process.MainWindowHandle;
			} catch (Exception) {
				_window = IntPtr.Zero;
			}

			return _window;
		}

		private static bool Resolve() {
			if (_resolved)
				return _loaded;

			_resolved = true;

			if (_libs == null) {
				Logger.LogDebug(
					"The passkey plugin was not configured: call Passkey.Configure with the library API of the mod.",
					tag: Tag
				);

				return false;
			}

			try {
				_libs.Load(Library);
			} catch (Exception exception) {
				Logger.LogDebug($"The passkey plugin is not available: {exception.Message}", tag: Tag);

				return false;
			}

			_available = Bind<Available>("nox_passkey_available");
			_register = Bind<Ceremony>("nox_passkey_register");
			_authenticate = Bind<Ceremony>("nox_passkey_authenticate");
			_lastError = Bind<LastError>("nox_passkey_last_error");
			_free = Bind<Free>("nox_passkey_free");

			_loaded = _available != null
				&& _register != null
				&& _authenticate != null
				&& _lastError != null
				&& _free != null;

			if (!_loaded)
				Logger.LogWarning("The passkey plugin does not export the functions it should.", tag: Tag);

			return _loaded;
		}

		private static T Bind<T>(string name) where T : Delegate {
			var pointer = _libs.GetSymbol(Library, name);

			return pointer == IntPtr.Zero
				? null
				: (T)(object)Marshal.GetDelegateForFunctionPointer(pointer, typeof(T));
		}
	}
}
#endif
