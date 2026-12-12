#if UNITY_STANDALONE_LINUX || UNITY_EDITOR_LINUX
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using UnityEngine;

namespace Nox.CCK.Utils {
	internal sealed class LinuxTaskbarBackend : ITaskbarBackend {
		private const string TAG = nameof(LinuxTaskbarBackend);
		private const string X11 = "libX11";

		private const int ANY_PROPERTY_TYPE = 0;
		private const int PROP_MODE_REPLACE  = 0;

		private const string LAUNCHER_PATH  = "/com/canonical/Unity/LauncherEntry";
		private const string LAUNCHER_IFACE = "com.canonical.Unity.LauncherEntry";

		private IntPtr _display;

		private int _count;
		private bool _countVisible;
		private double _progress;
		private bool _progressVisible;
		private DateTime _lastProgressAt;
		private bool _launcherUnavailable;

		public bool IsSupported {
			get {
#if UNITY_EDITOR
				return _display != IntPtr.Zero;
#else
				return true;
#endif
			}
		}

		public void Initialize() {
			try {
				_display = XOpenDisplay(IntPtr.Zero);
			}
			catch (Exception e) {
				Logger.LogWarning($"Cannot open X11 display: {e.Message}", tag: TAG);
				_display = IntPtr.Zero;
			}
		}

		public void SetIcon(string filePath, Color32[] pixels, int width, int height) {
			if (_display == IntPtr.Zero || pixels == null || width <= 0 || height <= 0)
				return;

			var window = FindWindow();
			if (window == IntPtr.Zero)
				return;

			var size = Math.Min(Math.Min(width, height), 256);
			var data = size == width && size == height ? pixels : Resize(pixels, width, height, size, size);

			var payload = new long[2 + size * size];
			payload[0] = size;
			payload[1] = size;
			for (var i = 0; i < size * size; i++) {
				var color = data[i];
				payload[2 + i] = ((long)color.a << 24) | ((long)color.r << 16) | ((long)color.g << 8) | color.b;
			}

			var iconAtom = XInternAtom(_display, "_NET_WM_ICON", false);
			var cardinal = XInternAtom(_display, "CARDINAL", false);
			XChangeProperty(_display, window, iconAtom, cardinal, 32, PROP_MODE_REPLACE, payload, payload.Length);
			XFlush(_display);
		}

		public void ResetIcon() { }

		public void SetProgress(float value, TaskbarProgressState state) {
			var visible = state != TaskbarProgressState.None && state != TaskbarProgressState.Indeterminate;
			var clamped = value < 0f ? 0d : value > 1f ? 1d : value;
			var now     = DateTime.UtcNow;

			if (visible == _progressVisible
				&& Math.Abs(_progress - clamped) < 0.02d
				&& (now - _lastProgressAt).TotalMilliseconds < 200d)
				return;

			_progressVisible = visible;
			_progress        = clamped;
			_lastProgressAt  = now;
			Emit();
		}

		public void ClearProgress() {
			if (!_progressVisible && _progress <= 0d)
				return;

			_progressVisible = false;
			_progress        = 0d;
			Emit();
		}

		public void SetBadge(string text) {
			_count        = ParseCount(text);
			_countVisible = _count > 0;
			Emit();
		}

		// Pas d'équivalent natif d'un badge image sur cette plateforme.
		public void SetBadgeIcon(Color32[] pixels, int width, int height, string description) { }
		public void ClearBadgeIcon() { }

		public void ClearBadge() {
			if (!_countVisible)
				return;

			_count        = 0;
			_countVisible = false;
			Emit();
		}

		public void SetButtons(TaskbarButton[] buttons) { }
		public void ClearButtons() { }

		private IntPtr FindWindow() {
			try {
				var root = XDefaultRootWindow(_display);
				if (XQueryTree(_display, root, out _, out _, out var children, out var count) == 0)
					return IntPtr.Zero;

				IntPtr result = IntPtr.Zero;
				var processId = (uint)Process.GetCurrentProcess().Id;
				var pidAtom = XInternAtom(_display, "_NET_WM_PID", false);

				for (var i = 0; i < count; i++) {
					var window = Marshal.ReadIntPtr(children, i * IntPtr.Size);
					if (ReadCardinal(window, pidAtom) != processId)
						continue;
					result = window;
					break;
				}

				if (children != IntPtr.Zero)
					XFree(children);

				if (result != IntPtr.Zero)
					return result;

				var activeAtom = XInternAtom(_display, "_NET_ACTIVE_WINDOW", false);
				var active = ReadCardinalHandle(root, activeAtom);
				return active != IntPtr.Zero ? active : IntPtr.Zero;
			}
			catch (Exception e) {
				Logger.LogWarning($"Cannot find X11 window: {e.Message}", tag: TAG);
				return IntPtr.Zero;
			}
		}

		private uint ReadCardinal(IntPtr window, IntPtr property)
			=> (uint)ReadProperty(window, property);

		private IntPtr ReadCardinalHandle(IntPtr window, IntPtr property)
			=> new IntPtr(ReadProperty(window, property));

		private long ReadProperty(IntPtr window, IntPtr property) {
			var status = XGetWindowProperty(
				_display, window, property, IntPtr.Zero, new IntPtr(1), false,
				(IntPtr)ANY_PROPERTY_TYPE, out _, out _, out var items, out _, out var data);

			if (status != 0 || data == IntPtr.Zero)
				return 0;

			var value = items == IntPtr.Zero ? 0L : Marshal.ReadInt32(data);
			XFree(data);
			return value;
		}

		private void Emit() {
#if UNITY_EDITOR
			return;
#else
			if (_launcherUnavailable)
				return;

			try {
				var arguments = "emit --session --object-path " + LAUNCHER_PATH
					+ " --signal " + LAUNCHER_IFACE + ".Update "
					+ Quote("'" + ApplicationUri + "'") + " "
					+ Quote(BuildProperties());

				var start = new ProcessStartInfo {
					FileName        = "gdbus",
					Arguments       = arguments,
					UseShellExecute = false,
					CreateNoWindow  = true,
				};

				var process = Process.Start(start);
				if (process == null)
					return;

				process.EnableRaisingEvents = true;
				process.Exited += (sender, args) => process.Dispose();
			}
			catch (Exception e) {
				_launcherUnavailable = true;
				Logger.LogWarning($"Cannot emit launcher entry: {e.Message}", tag: TAG);
			}
#endif
		}

		private string BuildProperties() {
			var builder = new System.Text.StringBuilder();
			builder.Append('{');

			if (_countVisible) {
				builder.Append("'count': <int64 ").Append(_count).Append(">, ");
				builder.Append("'count-visible': <true>");
			}

			if (_progressVisible) {
				if (_countVisible)
					builder.Append(", ");
				builder.Append("'progress': <")
					.Append(_progress.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture))
					.Append(">, ");
				builder.Append("'progress-visible': <true>");
			}

			if (!_countVisible && !_progressVisible)
				builder.Append("'count-visible': <false>, 'progress-visible': <false>");

			builder.Append('}');
			return builder.ToString();
		}

		private static string ApplicationUri
			=> "application://" + ResolveAppId() + ".desktop";

		private static string ResolveAppId() {
			var configured = Taskbar.ApplicationId;
			if (!string.IsNullOrEmpty(configured))
				return NormalizeId(configured);

			var launched = Environment.GetEnvironmentVariable("GIO_LAUNCHED_DESKTOP_FILE");
			if (!string.IsNullOrEmpty(launched))
				return NormalizeId(Path.GetFileName(launched));

			var identifier = Application.identifier;
			if (!string.IsNullOrEmpty(identifier))
				return NormalizeId(identifier);

			var product = Application.productName;
			return string.IsNullOrEmpty(product) ? "nox" : NormalizeId(product);
		}

		private static string NormalizeId(string value) {
			var id = value.Trim();
			if (id.StartsWith("application://", StringComparison.Ordinal))
				id = id.Substring("application://".Length);
			if (id.EndsWith(".desktop", StringComparison.Ordinal))
				id = id.Substring(0, id.Length - ".desktop".Length);
			return id;
		}

		private static int ParseCount(string text) {
			if (string.IsNullOrEmpty(text))
				return 0;

			var value = 0;
			var any   = false;
			foreach (var character in text) {
				if (character < '0' || character > '9') {
					if (any)
						break;
					continue;
				}
				any   = true;
				value = value * 10 + (character - '0');
				if (value > 9999)
					return 9999;
			}
			return value;
		}

		private static string Quote(string value)
			=> "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";

		private static Color32[] Resize(Color32[] source, int sourceWidth, int sourceHeight, int width, int height) {
			var result = new Color32[width * height];
			for (var y = 0; y < height; y++) {
				var sourceY = y * sourceHeight / height;
				for (var x = 0; x < width; x++) {
					var sourceX = x * sourceWidth / width;
					result[y * width + x] = source[sourceY * sourceWidth + sourceX];
				}
			}
			return result;
		}

		[DllImport(X11)]
		private static extern IntPtr XOpenDisplay(IntPtr name);

		[DllImport(X11)]
		private static extern IntPtr XDefaultRootWindow(IntPtr display);

		[DllImport(X11)]
		private static extern IntPtr XInternAtom(IntPtr display, string name, [MarshalAs(UnmanagedType.Bool)] bool onlyIfExists);

		[DllImport(X11)]
		private static extern int XQueryTree(IntPtr display, IntPtr window, out IntPtr root, out IntPtr parent, out IntPtr children, out uint count);

		[DllImport(X11)]
		private static extern int XFree(IntPtr data);

		[DllImport(X11)]
		private static extern int XGetWindowProperty(IntPtr display, IntPtr window, IntPtr property, IntPtr offset, IntPtr length, [MarshalAs(UnmanagedType.Bool)] bool delete, IntPtr requiredType, out IntPtr actualType, out int actualFormat, out IntPtr items, out IntPtr bytesAfter, out IntPtr data);

		[DllImport(X11)]
		private static extern int XChangeProperty(IntPtr display, IntPtr window, IntPtr property, IntPtr type, int format, int mode, long[] data, int elements);

		[DllImport(X11)]
		private static extern int XFlush(IntPtr display);
	}
}
#endif
