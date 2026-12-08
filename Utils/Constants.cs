using System;
using System.IO;
using UnityEngine;

namespace Nox.CCK.Utils {
	public class Constants {
		public static Version ProtocolVersion
			=> new("0.0.9");

		public static string ProtocolIdentifier
			=> "Nox";

		private static string _appPath;
		private static string _cachePath;
		private static string _configPath;

		public static string AppPath {
			get {
				if (_appPath != null) return _appPath;
				var dir = RootDirectory;
				EnsureDirectory(dir);
				return _appPath = dir;
			}
		}

		public static string CachePath {
			get {
				if (_cachePath != null) return _cachePath;
				var dir = Path.Combine(AppPath, "cache");
				EnsureDirectory(dir);
				return _cachePath = dir;
			}
		}

		public static string ConfigPath {
			get {
				if (_configPath != null) return _configPath;
				var dir = Path.Combine(AppPath, "config");
				EnsureDirectory(dir);
				return _configPath = dir;
			}
		}

		/// <summary>
		/// Root of the writable data. WebGL has neither an application data folder nor a synchronous file
		/// system: the path is mapped onto <see cref="Application.persistentDataPath"/> (IndexedDB), which
		/// only the browser-backed loaders can actually read.
		/// </summary>
		private static string RootDirectory {
			get {
#if UNITY_WEBGL && !UNITY_EDITOR
				return Path.Combine(Application.persistentDataPath, "nox");
#else
				return Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)
					+ (PlatformExtensions.CurrentPlatform == Platform.Windows ? "/.nox/" : "/nox/");
#endif
			}
		}

		private static void EnsureDirectory(string dir) {
			try {
				if (!Directory.Exists(dir))
					Directory.CreateDirectory(dir);
			} catch (Exception) {
				// WebGL builds have no writable file system: callers have to tolerate an unusable path.
			}
		}

		public static float  IntervalLantencyRequest = 2.5f;
		public static float  DefaultGravity          = -9.81f;
		public static float  DefaultJumpForce        = 2.65f;
		public static double DefaultWalkSpeed        = 2.5f;
		public static double DefaultCrouchMultiplier = 0.5f;
		public static double DefaultSprintMultiplier = 2f;
		public static float  DefaultFlySpeed         = .1f;

		/// <summary>
		/// Shortest height of the body of a player, in meters: lower bound of the capsule of a controller and of
		/// the one a viewer fits on a remote player, so a broken or missing height never shrinks the body to a dot.
		/// </summary>
		public const float MINIMUM_BODY_HEIGHT = 0.5f;

		/// <summary>
		/// Tallest height of the body of a player, in meters: upper bound of the same capsules, so a broken height
		/// never stretches the body to a tower.
		/// </summary>
		public const float MAXIMUM_BODY_HEIGHT = 2.5f;
	}
}
