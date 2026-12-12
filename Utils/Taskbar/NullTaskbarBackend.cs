using UnityEngine;

namespace Nox.CCK.Utils {
	internal sealed class NullTaskbarBackend : ITaskbarBackend {
		public bool IsSupported
			=> false;

		public void Initialize() { }
		public void SetIcon(string filePath, Color32[] pixels, int width, int height) { }
		public void ResetIcon() { }
		public void SetProgress(float value, TaskbarProgressState state) { }
		public void ClearProgress() { }
		public void SetBadge(string text) { }
		public void ClearBadge() { }
		public void SetBadgeIcon(Color32[] pixels, int width, int height, string description) { }
		public void ClearBadgeIcon() { }
		public void SetButtons(TaskbarButton[] buttons) { }
		public void ClearButtons() { }
	}
}
