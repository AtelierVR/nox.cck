using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Nox.CCK.Security {
	/// <summary>
	/// Holds the ceremonies in flight: the page answers through <c>SendMessage</c>, which only reaches a component
	/// of a named object, so the source of each ceremony is kept until its answer arrives.
	/// </summary>
	[DisallowMultipleComponent]
	internal sealed class PasskeyBridge : MonoBehaviour {
		private const string ObjectName = "NoxPasskey";

		private static PasskeyBridge _instance;

		private readonly Dictionary<int, UniTaskCompletionSource<string>> _pending = new();

		private int _last;

		internal static PasskeyBridge Instance() {
			if (_instance)
				return _instance;

			var host = new GameObject(ObjectName);
			DontDestroyOnLoad(host);

			return _instance = host.AddComponent<PasskeyBridge>();
		}

		internal int Track() {
			var id = ++_last;

			_pending[id] = new UniTaskCompletionSource<string>();

			return id;
		}

		internal UniTask<string> Wait(int id)
			=> _pending.TryGetValue(id, out var source)
				? source.Task
				: UniTask.FromResult<string>(null);

		private void Resolve(string payload)
			=> Settle(payload, true);

		private void Reject(string payload)
			=> Settle(payload, false);

		private void Settle(string payload, bool success) {
			var split = payload?.IndexOf('|') ?? -1;

			if (split <= 0 || !int.TryParse(payload[..split], out var id))
				return;

			if (!_pending.TryGetValue(id, out var source))
				return;

			_pending.Remove(id);

			if (success)
				source.TrySetResult(payload[(split + 1)..]);
			else
				source.TrySetException(new PasskeyException(payload[(split + 1)..]));
		}

		private void OnDisable() {
			foreach (var source in _pending.Values)
				source.TrySetCanceled();

			_pending.Clear();
			_instance = null;
		}
	}
}
