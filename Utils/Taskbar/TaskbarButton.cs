namespace Nox.CCK.Utils {
	public sealed class TaskbarButton {
		public string Id       { get; }
		public string Label    { get; }
		public string Tooltip  { get; }
		public string IconPath { get; }
		public bool   Enabled  { get; }

		public TaskbarButton(string id, string label, string tooltip = null, string iconPath = null, bool enabled = true) {
			Id       = id;
			Label    = label;
			Tooltip  = string.IsNullOrEmpty(tooltip) ? label : tooltip;
			IconPath = iconPath;
			Enabled  = enabled;
		}
	}
}
