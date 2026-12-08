using System;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace Nox.CCK.Utils {
	/// <summary>
	/// An include/exclude list of target names (a platform, an architecture, ...) describing what an
	/// artefact supports. The mod loader and the builders use it to skip what the target cannot run
	/// instead of shipping binaries the runtime will never resolve.
	/// <para>
	/// JSON accepts a bare array (<c>["windows", "linux"]</c>, read as the include list) or an object
	/// (<c>{ "include": [...], "exclude": [...] }</c>). An exclusion always wins, an empty list allows
	/// everything, and <c>any</c> / <c>*</c> match every name.
	/// </para>
	/// </summary>
	public sealed class Compatibility {
		/// <summary>Constraints allowing everything; also the value of an absent section.</summary>
		public static Compatibility Empty { get; } = new();

		public string[] Include { get; }
		public string[] Exclude { get; }

		public Compatibility(string[] include = null, string[] exclude = null) {
			Include = Normalize(include);
			Exclude = Normalize(exclude);
		}

		public bool IsEmpty
			=> Include.Length == 0 && Exclude.Length == 0;

		private static string[] Normalize(string[] names)
			=> names == null
				? Array.Empty<string>()
				: names
					.Where(name => !string.IsNullOrWhiteSpace(name))
					.Select(name => name.Trim().ToLowerInvariant())
					.Distinct()
					.ToArray();

		private static bool Matches(string pattern, string name)
			=> pattern == "*" || pattern == "any" || pattern == name;

		/// <summary>
		/// Whether <paramref name="name"/> is allowed. An unknown name (empty) is only rejected by an
		/// exclusion: it must not make a mod incompatible just because the target is not known.
		/// </summary>
		public bool Allows(string name) {
			if (IsEmpty)
				return true;

			var key = name?.Trim().ToLowerInvariant();

			if (!string.IsNullOrEmpty(key) && Exclude.Any(pattern => Matches(pattern, key)))
				return false;

			if (Include.Length == 0)
				return true;

			if (string.IsNullOrEmpty(key))
				return true;

			return Include.Any(pattern => Matches(pattern, key));
		}

		public bool Allows(Platform platform)
			=> Allows(platform.GetPlatformName());

		public bool Allows(Architecture architecture)
			=> Allows(architecture.GetArchitectureName());

		/// <summary>Human readable reason for a refusal, or <c>null</c> when the name is allowed.</summary>
		public string Reason(string name) {
			if (Allows(name))
				return null;

			var key = name?.Trim().ToLowerInvariant() ?? "";
			return Include.Length == 0
				? $"'{key}' is excluded"
				: $"'{key}' is not in [{string.Join(", ", Include)}]";
		}

		/// <summary>Reads the section, tolerating an absent or null token.</summary>
		public static Compatibility LoadFromJson(JToken token) {
			if (token == null || token.Type is JTokenType.Null or JTokenType.Undefined)
				return Empty;

			try {
				if (token is JArray array)
					return new Compatibility(array.ToObject<string[]>());

				if (token is JObject obj)
					return new Compatibility(
						(obj["include"] ?? obj["includes"] ?? obj["allow"])?.ToObject<string[]>(),
						(obj["exclude"] ?? obj["excludes"] ?? obj["deny"])?.ToObject<string[]>()
					);
			} catch (Exception e) {
				Logger.LogWarning($"Invalid compatibility section '{token}': {e.Message}");
			}

			return Empty;
		}

		/// <summary>Serialized form, or <c>null</c> when nothing is constrained.</summary>
		public JToken ToJson()
			=> IsEmpty
				? null
				: new JObject {
					["include"] = new JArray(Include),
					["exclude"] = new JArray(Exclude),
				};

		public override string ToString()
			=> IsEmpty
				? "any"
				: $"include=[{string.Join(", ", Include)}] exclude=[{string.Join(", ", Exclude)}]";
	}
}
