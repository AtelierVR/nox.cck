using System;
using UnityEngine;

namespace Nox.CCK.Utils {
	/// <summary>
	/// Dispatcher of <see cref="Application.onBeforeRender"/>: one native callback for everything that has to run
	/// when the transforms of the frame are final and the cameras have not drawn it yet - a preview camera, a
	/// hand, a report.
	/// <para>
	/// Not to be confused with <see cref="RenderOrder"/>: drawing from inside the render loop is what breaks
	/// URP (a nested render request), so what has to <b>draw</b> runs here, before the loop starts.
	/// </para>
	/// </summary>
	public static class BeforeRender {
		public delegate void FrameCallback();

		private static FrameCallback _callbacks;
		private static bool _installed;

		public static void Subscribe(FrameCallback callback) {
			if (callback == null)
				return;

			_callbacks -= callback;
			_callbacks += callback;

			Install();
		}

		public static void Unsubscribe(FrameCallback callback) {
			if (callback == null)
				return;

			_callbacks -= callback;

			if (_callbacks == null)
				Uninstall();
		}

		private static void Install() {
			if (_installed)
				return;

			_installed = true;
			Application.onBeforeRender += OnBeforeRender;
		}

		private static void Uninstall() {
			if (!_installed)
				return;

			_installed = false;
			Application.onBeforeRender -= OnBeforeRender;
		}

		private static void OnBeforeRender()
			=> _callbacks?.Invoke();
	}
}
