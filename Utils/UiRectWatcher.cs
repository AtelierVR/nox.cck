using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using Nox.CCK.Utils;
using UnityEngine;
using UnityEngine.Events;

namespace Nox.UI {
	/// <summary>
	/// Tells when a rect changed: its size, or the children it holds. A message the layout already sends
	/// (<c>OnRectTransformDimensionsChange</c>, <c>OnTransformChildrenChanged</c>) is forwarded, so an element
	/// that depends on a rect it does not own follows it without looking at it every frame.
	/// <para/>
	/// The watcher is only added while somebody listens, and removed when the last one leaves.
	/// </summary>
	[DisallowMultipleComponent]
	public sealed class UiRectWatcher : MonoBehaviour {
		/// <summary>Raised when the rect of this object, or its children, changed.</summary>
		public readonly UnityEvent Changed = new();

		private int _listeners;
		private bool _queued;

		/// <summary>Subscribes to the changes of <paramref name="rect"/>, and its children with it.</summary>
		public static void Watch(RectTransform rect, UnityAction callback) {
			if (!rect || callback == null)
				return;

			var watcher = rect.GetOrAddComponent<UiRectWatcher>();

			watcher.Changed.AddListener(callback);
			watcher._listeners++;
		}

		/// <summary>Unsubscribes <paramref name="callback"/>; the watcher goes away with its last listener.</summary>
		public static void Unwatch(RectTransform rect, UnityAction callback) {
			if (!rect || callback == null || !rect.TryGetComponent(out UiRectWatcher watcher))
				return;

			watcher.Changed.RemoveListener(callback);

			if (--watcher._listeners > 0)
				return;

			watcher._listeners = 0;

			watcher.Destroy();
		}

		private void OnRectTransformDimensionsChange()
			=> Queue();

		private void OnTransformChildrenChanged()
			=> Queue();

		/// <summary>
		/// A layout pass changes the rects of a whole subtree: forwarding every message ran the listeners in the
		/// middle of that pass, and a listener that resizes something sent the layout back into it. A capture
		/// showed 437 ms in one frame here. The listeners are therefore called once the pass is over, whatever
		/// the number of messages it produced.
		/// </summary>
		private void Queue() {
			if (_queued || _listeners <= 0)
				return;

			_queued = true;
			Flush(destroyCancellationToken).Forget();
		}

		private async UniTaskVoid Flush(CancellationToken token) {
			try {
				await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate, token);
			} catch (OperationCanceledException) {
				return;
			}

			_queued = false;

			if (this)
				Changed.Invoke();
		}
	}
}
