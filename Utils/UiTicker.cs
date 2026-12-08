using System;
using System.Collections.Generic;
using UnityEngine;
using Logger = Nox.CCK.Utils.Logger;

namespace Nox.UI {
	/// <summary>
	/// Single per-frame pass of the interface: the elements that really need to look at the frame (a fade in
	/// progress, a caret blinking, a provider polled for a live value) hand a callback over instead of
	/// carrying an <c>Update</c>/<c>LateUpdate</c> of their own. One dispatcher instead of one native callback
	/// per element, and an element that has nothing to do registers nothing.
	/// <para/>
	/// It lives in the shared assembly (the UI SDK and its runtime both need it) but belongs to the UI
	/// namespace. Two passes: <see cref="AddEarly"/> runs before the layout of the frame, <see cref="Add"/> after
	/// it, so an element may read the size the layout gave it in the same frame. A component registers from
	/// <c>OnEnable</c> and removes from <c>OnDisable</c>.
	/// </summary>
	public static class UiTicker {
		private static readonly List<Action> Early = new();
		private static readonly List<Action> Late = new();
		private static readonly List<Action> Started = new();
		private static readonly List<Action> Stopped = new();
		private static readonly List<Action> Buffer = new();
		private static UiTickHost _host;
		private static bool _ticking;

		/// <summary>Starts calling <paramref name="callback"/> once per frame, after the layout.</summary>
		public static void Add(Action callback)
			=> Register(Late, callback);

		/// <summary>Starts calling <paramref name="callback"/> once per frame, before the layout.</summary>
		public static void AddEarly(Action callback)
			=> Register(Early, callback);

		/// <summary>Stops calling <paramref name="callback"/>, whether it ran this frame or not.</summary>
		public static void Remove(Action callback) {
			if (callback == null)
				return;

			Started.Remove(callback);
			Stopped.Add(callback);
		}

		/// <summary>Whether nothing is left to tick.</summary>
		public static bool Idle
			=> Early.Count == 0
				&& Late.Count == 0
				&& Started.Count == 0;

		internal static void TickEarly()
			=> Tick(Early);

		internal static void TickLate()
			=> Tick(Late);

		private static void Register(List<Action> phase, Action callback) {
			if (callback == null || phase.Contains(callback) || Started.Contains(callback))
				return;

			if (_ticking) {
				Started.Add(callback);
				return;
			}

			phase.Add(callback);
			EnsureHost();
		}

		private static void Tick(List<Action> phase) {
			if (phase.Count == 0 && Started.Count == 0)
				return;

			_ticking = true;

			try {
				Buffer.Clear();
				Buffer.AddRange(phase);

				for (var i = 0; i < Buffer.Count; i++) {
					var callback = Buffer[i];

					if (callback == null || Stopped.Contains(callback))
						continue;

					try {
						callback();
					} catch (Exception exception) {
						Logger.LogException(exception, nameof(UiTicker));
					}
				}
			} finally {
				_ticking = false;
				Buffer.Clear();
			}

			if (Stopped.Count > 0) {
				foreach (var callback in Stopped) {
					Early.Remove(callback);
					Late.Remove(callback);
				}

				Stopped.Clear();
			}

			if (Started.Count > 0) {
				foreach (var callback in Started)
					if (!Early.Contains(callback) && !Late.Contains(callback))
						Late.Add(callback);

				Started.Clear();
			}
		}

		/// <summary>Drops every callback, and the dispatcher with them (a play mode stopped).</summary>
		public static void Clear() {
			Early.Clear();
			Late.Clear();
			Started.Clear();
			Stopped.Clear();
			Buffer.Clear();
			_ticking = false;

			if (!_host)
				return;

			var host = _host.gameObject;

			_host = null;

			if (Application.isPlaying)
				UnityEngine.Object.Destroy(host);
			else
				UnityEngine.Object.DestroyImmediate(host);
		}

		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetOnPlay()
			=> Clear();

		private static void EnsureHost() {
			if (_host)
				return;

			var gameObject = new GameObject("[frame-ticker]") { hideFlags = HideFlags.HideAndDontSave };

			if (Application.isPlaying)
				UnityEngine.Object.DontDestroyOnLoad(gameObject);

			_host = gameObject.AddComponent<UiTickHost>();
		}
	}

	internal sealed class UiTickHost : MonoBehaviour {
		private void Awake()
			=> hideFlags = HideFlags.HideAndDontSave;

		private void Update()
			=> UiTicker.TickEarly();

		private void LateUpdate()
			=> UiTicker.TickLate();
	}
}
