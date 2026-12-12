using System;
using System.Collections.Generic;
using System.Threading;
using Nox.CCK.Utils;

namespace Nox.CCK.Utils.Threading {
	public static class ThreadExtensions {
		public static ThreadStart Guarded(this ThreadStart action, string name)
			=> () => {
				try {
					action();
				} catch (Exception exception) {
					Logger.LogError($"Thread '{name}' failed: {exception}");
				}
			};

		public static ParameterizedThreadStart Guarded(this ParameterizedThreadStart action, string name)
			=> state => {
				try {
					action(state);
				} catch (Exception exception) {
					Logger.LogError($"Thread '{name}' failed: {exception}");
				}
			};

		public static Thread ToThread(
			this ThreadStart action,
			string name,
			ThreadPriority priority = ThreadPriority.Normal,
			bool background = true
		) => new(action.Guarded(name)) {
				IsBackground = background,
				Name         = name,
				Priority     = priority
			};

		public static Thread StartGuarded(
			this ThreadStart action,
			string name,
			ThreadPriority priority = ThreadPriority.Normal,
			bool background = true
		) {
			var thread = action.ToThread(name, priority, background);

			thread.Start();
			return thread;
		}

		public static bool IsRunning(this Thread thread)
			=> thread != null && thread.IsAlive;

		public static void JoinSafe(this Thread thread, int timeout = 500) {
			if (thread == null)
				return;

			try {
				if (thread.IsAlive)
					thread.Join(timeout);
			} catch (Exception exception) {
				Logger.LogWarning($"Thread '{thread.Name}' could not be joined: {exception.Message}");
			}
		}

		public static void JoinAllSafe(this IEnumerable<Thread> threads, int timeout = 500) {
			if (threads == null)
				return;

			foreach (var thread in threads)
				thread.JoinSafe(timeout);
		}
	}
}
