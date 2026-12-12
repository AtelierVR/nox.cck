using UnityEngine;

namespace Nox.CCK.Utils {
	/// <summary>Central frame rate: the settings write here, the renderers read here.</summary>
	public static class Framerate {
		/// <summary>Sentinel asking for vertical synchronisation instead of a frame count.</summary>
		public const int VSYNC = 10;

		/// <summary>Sentinel asking for the highest frame rate the machine allows.</summary>
		public const int UNCAPPED = MAX;

		/// <summary>Highest frame count the slider offers.</summary>
		public const int MAX = 240;

		/// <summary>Frame rate used when nothing else can be resolved.</summary>
		public const int DEFAULT = 60;

		static int _target = VSYNC;

		/// <summary>The requested frame rate, or <see cref="VSYNC"/> / <see cref="UNCAPPED"/>.</summary>
		public static int Target {
			get => _target;
			set {
				_target = value;
				switch (value) {
					case VSYNC:
						QualitySettings.vSyncCount = 1;
						Application.targetFrameRate = -1;
						break;
					case UNCAPPED:
						QualitySettings.vSyncCount = 0;
						Application.targetFrameRate = -1;
						break;
					default:
						QualitySettings.vSyncCount = 0;
						Application.targetFrameRate = Mathf.Max(1, value);
						break;
				}
			}
		}

		/// <summary>Whether the frame rate follows the display instead of a fixed count.</summary>
		public static bool IsSynchronized
			=> Application.targetFrameRate <= 0;

		/// <summary>The refresh rate of the main display, or 0 when it cannot be read.</summary>
		public static int RefreshRate {
			get {
				var ratio = Screen.currentResolution.refreshRateRatio;
				if (ratio.denominator <= 0d)
					return 0;
				var rate = ratio.numerator / ratio.denominator;
				return rate > 0d
					? Mathf.RoundToInt((float)rate)
					: 0;
			}
		}

		/// <summary>The frame rate actually in effect, in frames per second.</summary>
		public static int Effective {
			get {
				if (Application.targetFrameRate > 0)
					return Application.targetFrameRate;
				var refresh = RefreshRate;
				return refresh > 0
					? refresh
					: DEFAULT;
			}
		}

		/// <summary>Seconds between two frames at the effective frame rate.</summary>
		public static float Interval
			=> 1f / Effective;
	}
}
