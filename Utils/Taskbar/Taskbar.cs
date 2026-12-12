using System;
using System.IO;
using UnityEngine;
using UnityEngine.Events;

namespace Nox.CCK.Utils {
	public static class Taskbar {
		private const string TAG = nameof(Taskbar);

		private static ITaskbarBackend _backend;
		private static bool _initialized;

		public static readonly UnityEvent<string> ButtonInvoked = new();

		public static string ApplicationId { get; set; }

		public static bool IsSupported {
			get {
				EnsureInitialized();
				return _backend != null && _backend.IsSupported;
			}
		}

		public static void SetIcon(string filePath) {
			EnsureInitialized();
			if (string.IsNullOrEmpty(filePath)) {
				ResetIcon();
				return;
			}

			Color32[] pixels = null;
			var width        = 0;
			var height       = 0;
			var texture      = LoadTexture(filePath);
			if (texture != null) {
				try {
					pixels = texture.GetPixels32();
					width  = texture.width;
					height = texture.height;
				}
				catch (Exception e) {
					Logger.LogWarning($"Cannot read icon '{filePath}': {e.Message}", tag: TAG);
				}
				finally {
					texture.Destroy();
				}
			}

			var backend = _backend;
			Invoke(() => backend?.SetIcon(filePath, pixels, width, height));
		}

		public static void SetIcon(Texture2D texture) {
			EnsureInitialized();
			if (texture == null) {
				ResetIcon();
				return;
			}

			Color32[] pixels;
			try {
				pixels = texture.GetPixels32();
			}
			catch (Exception e) {
				Logger.LogWarning($"Cannot read icon '{texture.name}': {e.Message}", tag: TAG);
				return;
			}

			SetIcon(pixels, texture.width, texture.height);
		}

		public static void SetIcon(Color32[] pixels, int width, int height) {
			EnsureInitialized();
			if (pixels == null || width <= 0 || height <= 0)
				return;

			var backend = _backend;
			Invoke(() => backend?.SetIcon(null, pixels, width, height));
		}

		public static void ResetIcon() {
			EnsureInitialized();
			var backend = _backend;
			Invoke(() => backend?.ResetIcon());
		}

		public static void SetProgress(float value, TaskbarProgressState state = TaskbarProgressState.Normal) {
			EnsureInitialized();
			var backend = _backend;
			Invoke(() => backend?.SetProgress(value, state));
		}

		public static void ClearProgress() {
			EnsureInitialized();
			var backend = _backend;
			Invoke(() => backend?.ClearProgress());
		}

		public static void SetBadge(int count) {
			if (count <= 0) {
				ClearBadge();
				return;
			}
			SetBadge(count > 99 ? "99+" : count.ToString());
		}

		public static void SetBadge(string text) {
			EnsureInitialized();
			if (string.IsNullOrEmpty(text)) {
				ClearBadge();
				return;
			}

			var backend = _backend;
			Invoke(() => backend?.SetBadge(text));
		}

		public static void ClearBadge() {
			EnsureInitialized();
			var backend = _backend;
			Invoke(() => backend?.ClearBadge());
		}

		/// <summary>
		/// Badge image permanent (overlay de la taskbar Windows, comme les profils Firefox).
		/// Un badge texte (<see cref="SetBadge(string)"/>) le masque temporairement ;
		/// <see cref="ClearBadge"/> le fait réapparaître.
		/// </summary>
		public static void SetBadgeIcon(Color32[] pixels, int width, int height, string description = null) {
			EnsureInitialized();
			if (pixels == null || width <= 0 || height <= 0 || pixels.Length < width * height) {
				ClearBadgeIcon();
				return;
			}

			var backend = _backend;
			Invoke(() => backend?.SetBadgeIcon(pixels, width, height, description));
		}

		public static void ClearBadgeIcon() {
			EnsureInitialized();
			var backend = _backend;
			Invoke(() => backend?.ClearBadgeIcon());
		}

		public static void SetButtons(params TaskbarButton[] buttons) {
			EnsureInitialized();
			var backend = _backend;
			Invoke(() => backend?.SetButtons(buttons ?? Array.Empty<TaskbarButton>()));
		}

		public static void ClearButtons() {
			EnsureInitialized();
			var backend = _backend;
			Invoke(() => backend?.ClearButtons());
		}

		internal static void RaiseButtonInvoked(string id)
			=> ButtonInvoked.Invoke(id);

		private static void EnsureInitialized() {
			if (_initialized)
				return;
			_initialized = true;

			try {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
				_backend = new WindowsTaskbarBackend();
#elif UNITY_STANDALONE_OSX || UNITY_EDITOR_OSX
				_backend = new MacTaskbarBackend();
#elif UNITY_STANDALONE_LINUX || UNITY_EDITOR_LINUX
				_backend = new LinuxTaskbarBackend();
#else
				_backend = new NullTaskbarBackend();
#endif
			}
			catch (Exception e) {
				Logger.LogWarning($"Cannot create taskbar backend: {e.Message}", tag: TAG);
				_backend = new NullTaskbarBackend();
			}

			if (_backend == null)
				_backend = new NullTaskbarBackend();

			Invoke(() => _backend.Initialize());
		}

		private static Texture2D LoadTexture(string filePath) {
			try {
				if (!File.Exists(filePath)) {
					Logger.LogWarning($"Icon file not found: {filePath}", tag: TAG);
					return null;
				}

				var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
				if (!texture.LoadImage(File.ReadAllBytes(filePath))) {
					texture.Destroy();
					return null;
				}
				return texture;
			}
			catch (Exception e) {
				Logger.LogWarning($"Cannot load icon '{filePath}': {e.Message}", tag: TAG);
				return null;
			}
		}

		private static void Invoke(Action action) {
			try {
				action();
			}
			catch (Exception e) {
				Logger.LogWarning($"Taskbar error: {e.Message}", tag: TAG);
			}
		}
	}
}
