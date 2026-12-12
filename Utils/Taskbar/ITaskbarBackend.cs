using UnityEngine;

namespace Nox.CCK.Utils {
	internal interface ITaskbarBackend {
		bool IsSupported { get; }

		void Initialize();

		void SetIcon(string filePath, Color32[] pixels, int width, int height);
		void ResetIcon();

		void SetProgress(float value, TaskbarProgressState state);
		void ClearProgress();

		void SetBadge(string text);
		void ClearBadge();

		void SetBadgeIcon(Color32[] pixels, int width, int height, string description);
		void ClearBadgeIcon();

		void SetButtons(TaskbarButton[] buttons);
		void ClearButtons();
	}
}
