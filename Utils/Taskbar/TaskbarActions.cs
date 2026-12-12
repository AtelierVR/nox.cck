using Nox.CCK.Mods.Cores;

namespace Nox.CCK.Utils {
	public static class TaskbarActions {
		public const string HomeEvent    = "home";
		public const string DesktopEvent = "desktop";
		public const string MuteEvent    = "mute";

		private static IClientModCoreAPI _api;
		private static bool _installed;

		public static void Install(IClientModCoreAPI api) {
			if (api == null)
				return;

			_api = api;
			if (!_installed) {
				Taskbar.ButtonInvoked.AddListener(OnButtonInvoked);
				_installed             = true;
			}

			Taskbar.SetButtons(
				new TaskbarButton("home", "Home", "Return to home"),
				new TaskbarButton("desktop", "Desktop", "Toggle XR / desktop"),
				new TaskbarButton("mute", "Mute", "Toggle microphone mute")
			);
		}

		public static void Uninstall() {
			if (_installed) {
				Taskbar.ButtonInvoked.RemoveListener(OnButtonInvoked);
				_installed             = false;
			}

			Taskbar.ClearButtons();
			_api = null;
		}

		private static void OnButtonInvoked(string id) {
			var api = _api;
			if (api == null)
				return;

			switch (id) {
				case "home": api.EventAPI.Emit(HomeEvent); break;
				case "desktop": api.EventAPI.Emit(DesktopEvent); break;
				case "mute": api.EventAPI.Emit(MuteEvent); break;
			}
		}
	}
}
