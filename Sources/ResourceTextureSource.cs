using System;
using Nox.CCK.Utils;
using UnityEngine;

namespace Nox.CCK.Sources {
	/// <summary>
	/// Texture a CCK editor uses as its icon, given already loaded (<see cref="Texture2D"/>), as the
	/// resource it lives in (<c>"ui:icons/custom_menu.png"</c>) or as the remote <see cref="Uri"/> it is
	/// downloaded from.
	/// <para>
	/// This only describes the source: resolving the resource through the assets of the loaded mods is up to
	/// the consumer (<c>Nox.CCK.Editor.InspectorIcon</c> for the inspectors).
	/// </para>
	/// </summary>
	public class ResourceTextureSource : Sources {
		/// <summary>The texture itself, or <c>null</c> when the source names a resource or an uri.</summary>
		public Texture2D Texture
			=> TryGet<Texture2D>(out var texture)
				? texture
				: null;

		/// <summary>The resource to resolve, or <see cref="ResourceIdentifier.Invalid"/> for a direct texture.</summary>
		public ResourceIdentifier Resource
			=> TryGet<ResourceIdentifier>(out var resource)
				? resource
				: ResourceIdentifier.Invalid;

		/// <summary>The remote texture to download, or <c>null</c> when the source is local.</summary>
		public Uri Uri
			=> TryGet<Uri>(out var uri)
				? uri
				: null;

		public ResourceTextureSource(Texture2D texture) : base(texture) { }

		public ResourceTextureSource(ResourceIdentifier resource) : base(resource) { }

		public ResourceTextureSource(Uri uri) : base(uri) { }

		/// <summary>Whether <see cref="Texture"/> is already available, i.e. nothing has to be resolved.</summary>
		public bool HasTexture
			=> Texture != null;

		/// <summary>Whether the source names a resource to resolve.</summary>
		public bool HasResource
			=> Resource.IsValid();

		/// <summary>Whether the source names a remote texture to download.</summary>
		public bool HasUri
			=> Uri != null;

		public static implicit operator ResourceTextureSource(Texture2D texture)
			=> new(texture);

		public static implicit operator ResourceTextureSource(ResourceIdentifier resource)
			=> new(resource);

		public static implicit operator ResourceTextureSource(Uri uri)
			=> new(uri);

		/// <summary>Reads the identifier the CCK uses everywhere (<c>"namespace:path/to/asset.ext"</c>).</summary>
		public static implicit operator ResourceTextureSource(string resource)
			=> new(ResourceIdentifier.Parse(resource));

		public override string ToString()
			=> HasUri
				? Uri.ToString()
				: HasResource
				? Resource.ToString()
				: Texture
				? Texture.name
				: "none";
	}
}
