#if UNITY_STANDALONE || UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Nox.CCK.Security {
	/// <summary>
	/// Drives the native plugin written in Rust: it runs the WebAuthn ceremonies through Windows Hello or a FIDO2
	/// security key, on every desktop platform. The plugin is loaded from the paths the client and the editor keep
	/// it in, so no meta file has to be imported with it.
	/// </summary>
	internal static class NativePasskey {
		private const string Library = "nox_passkey";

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

#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
		[DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
		private static extern IntPtr LoadLibrary(string path);

		[DllImport("kernel32", SetLastError = true)]
		private static extern IntPtr GetProcAddress(IntPtr module, string name);

		private static IntPtr Open(string path)
			=> LoadLibrary(path);

		private static IntPtr Symbol(IntPtr module, string name)
			=> GetProcAddress(module, name);
#elif UNITY_STANDALONE_OSX || UNITY_EDITOR_OSX
		private const int RTLD_NOW = 2;

		[DllImport("libSystem.dylib")]
		private static extern IntPtr dlopen(string path, int flags);

		[DllImport("libSystem.dylib")]
		private static extern IntPtr dlsym(IntPtr handle, string name);

		private static IntPtr Open(string path)
			=> dlopen(path, RTLD_NOW);

		private static IntPtr Symbol(IntPtr handle, string name)
			=> dlsym(handle, name);
#else
		private const int RTLD_NOW = 2;

		[DllImport("libdl.so.2")]
		private static extern IntPtr dlopen(string path, int flags);

		[DllImport("libdl.so.2")]
		private static extern IntPtr dlsym(IntPtr handle, string name);

		private static IntPtr Open(string path)
			=> dlopen(path, RTLD_NOW);

		private static IntPtr Symbol(IntPtr handle, string name)
			=> dlsym(handle, name);
#endif

		private static IntPtr _library;
		private static IntPtr _window;
		private static bool _resolved;

		private static Available _available;
		private static Ceremony _register;
		private static Ceremony _authenticate;
		private static LastError _lastError;
		private static Free _free;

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
				return _library != IntPtr.Zero;

			_resolved = true;

			foreach (var path in Candidates()) {
				if (!File.Exists(path))
					continue;

				_library = Open(path);

				if (_library != IntPtr.Zero)
					break;
			}

			if (_library == IntPtr.Zero)
				_library = Open(FileName);

			if (_library == IntPtr.Zero)
				return false;

			_available = Bind<Available>("nox_passkey_available");
			_register = Bind<Ceremony>("nox_passkey_register");
			_authenticate = Bind<Ceremony>("nox_passkey_authenticate");
			_lastError = Bind<LastError>("nox_passkey_last_error");
			_free = Bind<Free>("nox_passkey_free");

			if (_available == null || _register == null || _authenticate == null || _lastError == null || _free == null) {
				_library = IntPtr.Zero;
				return false;
			}

			return true;
		}

		private static T Bind<T>(string name) where T : Delegate {
			var pointer = Symbol(_library, name);

			return pointer == IntPtr.Zero
				? null
				: (T)(object)Marshal.GetDelegateForFunctionPointer(pointer, typeof(T));
		}

		private static string FileName
			=> RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
				? "nox_passkey.dll"
				: RuntimeInformation.IsOSPlatform(OSPlatform.OSX)
					? "libnox_passkey.dylib"
					: "libnox_passkey.so";

		private static IEnumerable<string> Candidates() {
			var name = FileName;

			yield return Path.Combine(Application.streamingAssetsPath, name);
			yield return Path.Combine(AppContext.BaseDirectory, name);
			yield return Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? string.Empty, name);

#if UNITY_EDITOR
			var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));

			yield return Path.Combine(root, "Packages", "nox.cck", "Security", "Native~", "build", name);
#endif
		}
	}
}
#endif
