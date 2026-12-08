using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Nox.CCK.Utils {
	/// <summary>
	/// Runs a transition step by step until it settles: the replacement for a <c>Update</c> that only exists to
	/// animate, since the loop stops as soon as <c>step</c> returns <c>false</c> (or the owner is destroyed).
	/// Nothing runs while nothing moves.
	/// </summary>
	public static class UiAnim {
		/// <summary>
		/// Steps <paramref name="step"/> once per frame until it returns <c>false</c>. Cancelled when
		/// <paramref name="owner"/> goes away, and superseded by the next call on the same
		/// <paramref name="token"/> box.
		/// </summary>
		public static void Run(
			MonoBehaviour owner,
			ref CancellationTokenSource token,
			Func<bool> step
		) {
			if (!owner || step == null)
				return;

			Stop(ref token);

			var source = new CancellationTokenSource();
			token = source;
			Loop(owner, source, step).Forget();
		}

		/// <summary>Stops the loop started by <see cref="Run"/>.</summary>
		public static void Stop(ref CancellationTokenSource token) {
			if (token == null)
				return;

			try {
				token.Cancel();
				token.Dispose();
			} catch (ObjectDisposedException) {
				// Already disposed by the loop that ran to its end.
			}

			token = null;
		}

		private static async UniTaskVoid Loop(
			MonoBehaviour owner,
			CancellationTokenSource source,
			Func<bool> step
		) {
			var token = source.Token;

			try {
				while (owner && !token.IsCancellationRequested) {
					var again = step();

					if (!again)
						break;

					await UniTask.Yield(PlayerLoopTiming.Update, token);
				}
			} catch (OperationCanceledException) {
				// The transition was replaced or the owner went away.
			}
		}
	}
}
