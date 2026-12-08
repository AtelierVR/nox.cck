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
	/// One handle on the native plugin written in Rust: it runs the WebAuthn ceremonies through Windows Hello or a
	/// FIDO2 security key. The binary ships with this package (Plugins/&lt;platform&gt;/&lt;arch&gt;) and is opened
	/// through the library API of the mod that owns this instance, which resolves it in the folders of that mod and
	/// keeps the module loaded for the rest of the process.
	/// </summary>
	internal sealed class NativePasskey {
		internal const string LIBRARY = "nox_passkey";

		private const string TAG = nameof(NativePasskey);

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

		private readonly ILibAPI _libs;

		private IntPtr _window;
		private bool _resolved;
		private bool _loaded;

		private Available _available;
		private Ceremony _register;
		private Ceremony _authenticate;
		private LastError _lastError;
		private Free _free;

		internal NativePasskey(ILibAPI libs)
			=> _libs = libs;

		internal bool IsAvailable
			=> Resolve() && _available() != 0;

		internal UniTask<string> Run(bool create, string options, CancellationToken token, string pin = null)
			=> UniTask.RunOnThreadPool(() => Call(create, options, pin), cancellationToken: token);

		private string Call(bool create, string options, string pin) {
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

		private string Error() {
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
		private IntPtr Window() {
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

		private bool Resolve() {
			if (_resolved)
				return _loaded;

			_resolved = true;

			if (_libs == null) {
				Logger.LogDebug(
					"The passkey plugin has no library API: create the instance with Passkey.Create.",
					tag: TAG
				);

				return false;
			}

			try {
				_libs.Load(LIBRARY);
			} catch (Exception exception) {
				Logger.LogDebug($"The passkey plugin is not available: {exception.Message}", tag: TAG);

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
				Logger.LogWarning("The passkey plugin does not export the functions it should.", tag: TAG);

			return _loaded;
		}

		private T Bind<T>(string name) where T : Delegate {
			var pointer = _libs.GetSymbol(LIBRARY, name);

			return pointer == IntPtr.Zero
				? null
				: (T)(object)Marshal.GetDelegateForFunctionPointer(pointer, typeof(T));
		}
	}
}
#endif
