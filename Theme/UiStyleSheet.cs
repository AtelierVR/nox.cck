using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace Nox.CCK.Theme {
	public enum UiStyleKind {
		Color,
		Number,
		Boolean,
		String,
		Localized,
		Sprite,
		Texture,
		Material,
		Font,
		Style
	}

	[Serializable]
	public class UiStyleProperty {
		public string key;
		public string value;

		public UiStyleProperty() {
		}

		public UiStyleProperty(string key, string value) {
			this.key   = key;
			this.value = value;
		}
	}

	[Serializable]
	public class UiStyleValue {
		public UiStyleKind kind;
		public Color color = Color.white;
		public float number;
		public bool boolean;
		public string text;
		public Sprite sprite;
		public Texture texture;
		public Material material;
		public TMP_FontAsset font;
		public List<UiStyleProperty> properties = new();

		public object Value
			=> kind switch {
				UiStyleKind.Color     => color,
				UiStyleKind.Number    => number,
				UiStyleKind.Boolean   => boolean,
				UiStyleKind.String    => text,
				UiStyleKind.Localized => text,
				UiStyleKind.Sprite    => sprite,
				UiStyleKind.Texture   => texture,
				UiStyleKind.Material  => material,
				UiStyleKind.Font      => font,
				UiStyleKind.Style     => properties,
				_                     => null
			};

		public static UiStyleValue OfColor(Color value)
			=> new() { kind = UiStyleKind.Color, color = value };

		public static UiStyleValue OfNumber(float value)
			=> new() { kind = UiStyleKind.Number, number = value };

		public static UiStyleValue OfBoolean(bool value)
			=> new() { kind = UiStyleKind.Boolean, boolean = value };

		public static UiStyleValue OfText(string value)
			=> new() { kind = UiStyleKind.String, text = value };

		public static UiStyleValue OfLocalized(string key)
			=> new() { kind = UiStyleKind.Localized, text = key };

		public static UiStyleValue OfSprite(Sprite value)
			=> new() { kind = UiStyleKind.Sprite, sprite = value };

		public static UiStyleValue OfTexture(Texture value)
			=> new() { kind = UiStyleKind.Texture, texture = value };

		public static UiStyleValue OfMaterial(Material value)
			=> new() { kind = UiStyleKind.Material, material = value };

		public static UiStyleValue OfFont(TMP_FontAsset value)
			=> new() { kind = UiStyleKind.Font, font = value };

		public static UiStyleValue OfStyle(params UiStyleProperty[] properties)
			=> new() { kind = UiStyleKind.Style, properties = new List<UiStyleProperty>(properties) };

		public static UiStyleValue OfStyle(IEnumerable<UiStyleProperty> properties)
			=> new() { kind = UiStyleKind.Style, properties = new List<UiStyleProperty>(properties) };
	}

	[Serializable]
	public class UiStyleVariable {
		public string key;
		public UiStyleValue value = new();

		public UiStyleVariable() {
		}

		public UiStyleVariable(string key, UiStyleValue value) {
			this.key   = key;
			this.value = value;
		}
	}

	[CreateAssetMenu(fileName = "Stylesheet", menuName = "Nox/UI Stylesheet", order = 3)]
	public class UiStyleSheet : ScriptableObject {
		public List<UiStyleVariable> variables = new();

		private Dictionary<string, UiStyleValue> _index;

		public bool TryGet(string key, out UiStyleValue value) {
			if (string.IsNullOrEmpty(key)) {
				value = null;
				return false;
			}

			var index = Index();
			return index.TryGetValue(key, out value);
		}

		public UiStyleValue Get(string key)
			=> TryGet(key, out var value) ? value : null;

		public void Set(string key, UiStyleValue value) {
			if (string.IsNullOrEmpty(key) || value == null)
				return;

			for (var i = 0; i < variables.Count; i++) {
				if (!string.Equals(variables[i].key, key, StringComparison.OrdinalIgnoreCase))
					continue;

				variables[i].value = value;
				_index = null;
				return;
			}

			variables.Add(new UiStyleVariable(key, value));
			_index = null;
		}

		public void Set(string key, Color value)
			=> Set(key, UiStyleValue.OfColor(value));

		public void Set(string key, float value)
			=> Set(key, UiStyleValue.OfNumber(value));

		public void Set(string key, string value)
			=> Set(key, UiStyleValue.OfText(value));

		public void SetStyle(string key, params (string key, string value)[] properties) {
			var list = new List<UiStyleProperty>(properties.Length);
			foreach (var (propertyKey, propertyValue) in properties)
				list.Add(new UiStyleProperty(propertyKey, propertyValue));

			Set(key, UiStyleValue.OfStyle(list));
		}

		public void Remove(string key) {
			for (var i = variables.Count - 1; i >= 0; i--) {
				if (!string.Equals(variables[i].key, key, StringComparison.OrdinalIgnoreCase))
					continue;

				variables.RemoveAt(i);
				_index = null;
			}
		}

		public void OnValidate()
			=> _index = null;

		private Dictionary<string, UiStyleValue> Index() {
			if (_index != null)
				return _index;

			_index = new Dictionary<string, UiStyleValue>(variables.Count, StringComparer.OrdinalIgnoreCase);
			foreach (var variable in variables) {
				if (variable == null || string.IsNullOrEmpty(variable.key) || variable.value == null)
					continue;

				_index[variable.key] = variable.value;
			}

			return _index;
		}

		public static UiStyleSheet Builtin() {
			var sheet = CreateInstance<UiStyleSheet>();
			sheet.name      = "[UI Stylesheet]";
			sheet.hideFlags = HideFlags.DontSave;

			sheet.Set("color/accent", ThemeAsset.Accent);
			sheet.Set("color/accent-soft", ThemeAsset.SoftAccent);
			sheet.Set("color/accent-bright", ThemeAsset.BrightAccent);
			sheet.Set("color/accent-deep", ThemeAsset.DeepAccent);
			sheet.Set("color/surface", ThemeAsset.Surface);
			sheet.Set("color/surface-deep", ThemeAsset.DeepSurface);
			sheet.Set("color/surface-hover", ThemeAsset.HoverSurface);
			sheet.Set("color/surface-pressed", ThemeAsset.PressedSurface);
			sheet.Set("color/overlay", ThemeAsset.OverlaySurface);
			sheet.Set("color/text", ThemeAsset.Ink);
			sheet.Set("color/text-muted", new Color(0.7f, 0.7f, 0.7f, 1f));
			sheet.Set("color/text-disabled", new Color(0.5f, 0.5f, 0.5f, 1f));
			sheet.Set("color/on-accent", Color.white);
			sheet.Set("color/danger", new Color(0.9f, 0.25f, 0.25f, 1f));
			sheet.Set("color/success", new Color(0.25f, 0.8f, 0.45f, 1f));
			sheet.Set("color/warning", new Color(0.98f, 0.7f, 0.24f, 1f));
			sheet.Set("color/outline", new Color(0.4f, 0.4f, 0.4f, 0.125f));
			sheet.Set("color/scrim", new Color(0f, 0f, 0f, 0.6f));
			sheet.Set("color/control", new Color(1f, 1f, 1f, 0.05f));
			sheet.Set("color/control-hover", new Color(1f, 1f, 1f, 0.12f));
			sheet.Set("color/control-active", new Color(1f, 1f, 1f, 0.102f));
			sheet.Set("color/control-pressed", new Color(1f, 1f, 1f, 0.149f));
			sheet.Set("color/control-inverse", new Color(0f, 0f, 0f, 0.05f));
			sheet.Set("color/hover", new Color(1f, 1f, 1f, 0.012f));
			sheet.Set("color/panel", Color.white);
			sheet.Set("color/row", new Color(1f, 1f, 1f, 0.75f));
			sheet.Set("color/divider", ThemeAsset.HeaderSurface);
			sheet.Set("color/divider-muted", new Color(1f, 1f, 1f, 0.2f));
			sheet.Set("color/selection", new Color(ThemeAsset.Accent.r, ThemeAsset.Accent.g, ThemeAsset.Accent.b, 0.35f));
			sheet.Set("color/caret", ThemeAsset.Ink);

			sheet.Set("dimen/padding", 12f);
			sheet.Set("dimen/padding-sm", 6f);
			sheet.Set("dimen/padding-md", 16f);
			sheet.Set("dimen/padding-lg", 20f);
			sheet.Set("dimen/gap", 8f);
			sheet.Set("dimen/gap-sm", 4f);
			sheet.Set("dimen/gap-md", 10f);
			sheet.Set("dimen/gap-lg", 16f);
			sheet.Set("dimen/gap-xl", 32f);
			sheet.Set("dimen/gap-xxl", 24f);
			sheet.Set("dimen/radius", 6f);
			sheet.Set("dimen/hairline", 1f);
			sheet.Set("dimen/line", 2f);

			// Compound edges (left, top, right, bottom) of the plates that are not uniformly inset.
			sheet.Set("dimen/edge-button", "24,10");
			sheet.Set("dimen/edge-select", "24,10,66,10");
			sheet.Set("dimen/edge-chip", "16,4");
			sheet.Set("dimen/edge-list", "16,8,16,8");
			sheet.Set("dimen/edge-tip", "16,12,16,12");
			sheet.Set("dimen/edge-body", "16,24,16,16");
			sheet.Set("dimen/edge-header", "16,16,16,0");
			sheet.Set("dimen/edge-title", "16,16,16,8");
			sheet.Set("dimen/edge-rail", "16,0,16,16");
			sheet.Set("dimen/edge-item", "32,8,16,8");

			sheet.Set("number/size-display", 30f);
			sheet.Set("number/size-heading", 26f);
			sheet.Set("number/size-title", 24f);
			sheet.Set("number/size-action", 22f);
			sheet.Set("number/size-subtitle", 20f);
			sheet.Set("number/size-body", 18f);
			sheet.Set("number/size-caption", 16f);
			sheet.Set("number/size-tile-title", 21f);

			// Geometry of the widgets: the sprite scale that sets the corner radius (larger ppu, tighter
			// corner), the heights of the plates and the sizes of the icons they hold.
			sheet.Set("number/ppu-lg", 4f);
			sheet.Set("number/ppu-md", 5f);
			sheet.Set("number/ppu-sm", 8f);
			sheet.Set("number/ppu-xs", 10f);

			sheet.Set("number/height-control", 64f);
			sheet.Set("number/height-control-sm", 32f);
			sheet.Set("number/height-input", 60f);
			sheet.Set("number/height-search", 50.7f);
			sheet.Set("number/height-item", 96f);
			sheet.Set("number/height-icon", 48.53f);
			sheet.Set("number/height-icon-button", 40f);
			sheet.Set("number/height-special", 82.53f);
			sheet.Set("number/height-tab", 44f);

			sheet.Set("number/size-icon-list", 40f);
			sheet.Set("number/size-icon-control", 44f);
			sheet.Set("number/size-icon-input", 28f);
			sheet.Set("number/size-icon-sm", 24f);
			sheet.Set("number/size-icon-action", 32.53f);
			sheet.Set("number/size-icon-state", 100f);
			sheet.Set("number/size-icon-special", 42.48f);
			sheet.Set("number/size-icon-tip", 22f);

			sheet.Set("number/min-width-control", 256f);
			sheet.Set("number/width-side-menu", 420f);
			sheet.Set("number/width-switch", 70f);
			sheet.Set("number/switch-track", 36f);
			sheet.Set("number/switch-knob", 32f);
			sheet.Set("number/slider-handle", 48f);
			sheet.Set("number/slider-inset", 16f);
			sheet.Set("number/chevron-inset", 22f);
			sheet.Set("number/header-gap", 17f);
			sheet.Set("number/width-action", 150f);
			sheet.Set("number/height-action", 100f);
			sheet.Set("number/ppum", UiDensity.BASE);
			sheet.Set("number/size-icon-tile", 48f);
			sheet.Set("number/height-banner", 157.33f);
			sheet.Set("number/size-avatar", 128f);

			sheet.Set("color/wash", ThemeAsset.ContainerSurface);
			sheet.Set("color/accent-wash", new Color(0.125f, 0.588f, 0.953f, 0.149f));
			sheet.Set("color/text-strong", new Color(0.93333334f, 0.9372549f, 1f));
			sheet.Set("color/button", Color.white);
			sheet.Set("color/tips", new Color(1f, 1f, 1f, 0.05f));
			sheet.Set("color/tips-border", new Color(0.4f, 0.4f, 0.4f, 0.125f));
			sheet.Set("color/switch-off", new Color(0.18039216f, 0.18039216f, 0.18039216f, 1f));
			sheet.Set("color/option", new Color(0.18039216f, 0.18039216f, 0.18039216f, 1f));
			sheet.Set("color/option-hover", new Color(0.2509804f, 0.2509804f, 0.2509804f, 1f));
			sheet.Set("color/option-pressed", new Color(0.30980393f, 0.30980393f, 0.30980393f, 1f));
			sheet.Set("color/switch-on", new Color(0f, 0.6f, 1f, 1f));
			sheet.Set("color/knob", new Color(0.89411765f, 0.89411765f, 0.89411765f, 1f));

			sheet.Set("drawable/panel", "textures/normal_background.png");
			sheet.Set("drawable/border", "textures/normal_border.png");
			sheet.Set("drawable/button", "textures/large_background.png");
			sheet.Set("drawable/row", "textures/normal_overlay.png");
			sheet.Set("drawable/avatar", "textures/large_background.png");
			sheet.Set("material/background", "materials/background.mat");

			sheet.SetStyle(
				"style/surface",
				("src", "@drawable/panel"),
				("slice", "true"),
				("ppu", "@number/ppu-lg"),
				("background", "@color/surface")
			);

			sheet.SetStyle(
				"style/screen",
				("src", "@drawable/panel"),
				("slice", "true"),
				("ppu", "@number/ppu-lg"),
				("width", "fill"),
				("height", "fill"),
				("padding", "@dimen/padding-lg"),
				("gap", "@dimen/gap-lg"),
				("background", "@color/surface-deep")
			);

			sheet.SetStyle(
				"style/card",
				("src", "@drawable/panel"),
				("slice", "true"),
				("ppu", "@number/ppu-lg"),
				("material", "@material/background"),
				("background", "white"),
				("border", "@color/outline"),
				("padding", "@dimen/padding-lg"),
				("gap", "@dimen/gap")
			);

			sheet.SetStyle(
				"style/tile",
				("src", "@drawable/panel"),
				("slice", "true"),
				("ppu", "@number/ppu-xs"),
				("background", "@color/control"),
				("hover", "@color/control-active"),
				("pressed", "@color/control-pressed"),
				("padding", "@dimen/padding-sm")
			);

			sheet.SetStyle(
				"style/item",
				("src", "@drawable/panel"),
				("slice", "true"),
				("ppu", "@number/ppu-md"),
				("background", "@color/control"),
				("hover", "@color/control-active"),
				("pressed", "@color/control-pressed"),
				("height", "@number/height-item")
			);

			sheet.SetStyle(
				"style/item-label",
				("src", "@drawable/row"),
				("slice", "true"),
				("ppu", "@number/ppu-xs"),
				("material", "@material/background"),
				("background", "white")
			);

			sheet.SetStyle(
				"style/box",
				("src", "@drawable/panel"),
				("slice", "true"),
				("ppu", "@number/ppu-md"),
				("background", "transparent"),
				("hover", "@color/hover"),
				("padding", "@dimen/padding-md"),
				("gap", "@dimen/gap-lg")
			);

			sheet.SetStyle(
				"style/input",
				("src", "@drawable/panel"),
				("slice", "true"),
				("ppu", "@number/ppu-md"),
				("background", "@color/wash"),
				("color", "@color/text"),
				("caret", "@color/caret"),
				("selection", "@color/selection"),
				("size", "@number/size-title"),
				("height", "@number/height-input")
			);

			sheet.SetStyle(
				"style/row",
				("gap", "@dimen/gap"),
				("align", "middle-left")
			);

			sheet.SetStyle(
				"style/column",
				("gap", "@dimen/gap"),
				("align", "top-left")
			);

			sheet.SetStyle(
				"style/title",
				("size", "@number/size-title"),
				("color", "@color/text")
			);

			sheet.SetStyle(
				"style/header-icon",
				("src", "@drawable/panel"),
				("slice", "true"),
				("ppu", "@number/ppu-xs"),
				("background", "@color/control"),
				("hover", "@color/control-active"),
				("pressed", "@color/control-pressed")
			);

			sheet.SetStyle(
				"style/avatar",
				("src", "@drawable/panel"),
				("slice", "true"),
				("ppu", "@number/ppu-md"),
				("background", "@color/wash")
			);

			sheet.SetStyle(
				"style/thumbnail",
				("src", "@drawable/button"),
				("slice", "true"),
				("ppu", "@number/ppu-xs"),
				("background", "@color/control")
			);

			sheet.SetStyle(
				"style/header-button",
				("src", "@drawable/panel"),
				("slice", "true"),
				("ppu", "@number/ppu-xs"),
				("background", "@color/control"),
				("hover", "@color/control-active"),
				("pressed", "@color/control-pressed"),
				("color", "@color/text-strong"),
				("size", "@number/size-caption"),
				("height", "@number/height-control-sm"),
				("padding", "@dimen/edge-chip")
			);

			sheet.SetStyle(
				"style/action-tile",
				("src", "@drawable/panel"),
				("slice", "true"),
				("ppu", "@number/ppu-md"),
				("background", "@color/control"),
				("hover", "@color/control-active"),
				("pressed", "@color/control-pressed"),
				("color", "@color/text"),
				("align", "middle-center"),
				("padding", "@dimen/gap"),
				("gap", "@dimen/gap")
			);

			sheet.SetStyle(
				"style/body",
				("size", "@number/size-body"),
				("color", "@color/text")
			);

			sheet.SetStyle(
				"style/caption",
				("size", "@number/size-caption"),
				("color", "@color/text-muted")
			);

			sheet.SetStyle(
				"style/primary",
				("src", "@drawable/button"),
				("slice", "true"),
				("ppu", "@number/ppu-lg"),
				("background", "@color/accent-wash"),
				("color", "@color/text-strong"),
				("size", "@number/size-body"),
				("padding", "@dimen/edge-button")
			);

			sheet.SetStyle(
				"style/special",
				("src", "@drawable/button"),
				("slice", "true"),
				("ppu", "@number/ppu-lg"),
				("back", "@color/control"),
				("background", "@color/surface"),
				("hover", "@color/surface-hover"),
				("pressed", "@color/surface-pressed"),
				("color", "@color/text-strong"),
				("size", "@number/size-body"),
				("padding", "0")
			);

			sheet.SetStyle(
				"style/ghost",
				("src", "@drawable/button"),
				("slice", "true"),
				("ppu", "@number/ppu-lg"),
				("background", "@color/control"),
				("hover", "@color/control-hover"),
				("pressed", "@color/control-pressed"),
				("color", "@color/text-strong"),
				("size", "@number/size-body"),
				("padding", "@dimen/edge-button")
			);

			sheet.SetStyle(
				"style/search-bar",
				("padding", "@dimen/padding-md"),
				("gap", "@dimen/gap"),
				("align", "middle-left"),
				("width", "fill"),
				("height", "auto")
			);

			// Shared by the search field and the action button next to it so both
			// render the exact same surface (sprite, radius, resting tint).
			sheet.SetStyle(
				"style/search-control",
				("src", "@drawable/panel"),
				("slice", "true"),
				("ppu", "@number/ppu-md"),
				("background", "@color/control"),
				("hover", "@color/control-active"),
				("pressed", "@color/control-pressed"),
				("color", "@color/text"),
				("caret", "@color/caret"),
				("selection", "@color/selection"),
				("size", "@number/size-body"),
				("height", "@number/height-search"),
				("icon-size", "@number/size-icon-input"),
				("icon-gap", "@dimen/gap")
			);

			sheet.SetStyle(
				"style/search-handler",
				("src", "@drawable/button"),
				("slice", "true"),
				("ppu", "@number/ppu-sm"),
				("background", "@color/control"),
				("hover", "@color/control-hover"),
				("pressed", "@color/control-pressed"),
				("color", "@color/text-strong"),
				("size", "@number/size-body"),
				("height", "@number/height-control"),
				("padding", "0")
			);

			sheet.SetStyle(
				"style/search-handler-active",
				("src", "@drawable/button"),
				("slice", "true"),
				("ppu", "@number/ppu-sm"),
				("background", "@color/accent-wash"),
				("color", "@color/text-strong"),
				("size", "@number/size-body"),
				("height", "@number/height-control"),
				("padding", "0")
			);

			sheet.SetStyle(
				"style/list-icon",
				("width", "@number/size-icon-list"),
				("height", "@number/size-icon-list"),
				("aspect", "true"),
				("raycast", "false")
			);

			sheet.SetStyle(
				"style/state",
				("width", "fill"),
				("height", "fill"),
				("align", "middle-center"),
				("gap", "@dimen/gap-xl"),
				("padding", "@dimen/padding-md"),
				("raycast", "false")
			);

			sheet.SetStyle(
				"style/state-icon",
				("width", "@number/size-icon-state"),
				("height", "@number/size-icon-state"),
				("aspect", "true"),
				("raycast", "false")
			);

			sheet.SetStyle(
				"style/state-label",
				("size", "@number/size-title"),
				("color", "@color/text"),
				("align", "middle-center")
			);

			sheet.SetStyle(
				"style/tile-title",
				("size", "@number/size-tile-title"),
				("color", "@color/text"),
				("align", "middle-center")
			);

			sheet.SetStyle(
				"style/list-item",
				("src", "@drawable/panel"),
				("slice", "true"),
				("ppu", "@number/ppu-md"),
				("background", "@color/control"),
				("hover", "@color/control-active"),
				("pressed", "@color/control-pressed"),
				("color", "@color/text"),
				("size", "@number/size-body"),
				("padding", "@dimen/edge-list"),
				("gap", "@dimen/gap"),
				("align", "middle-left"),
				("height", "@number/height-control")
			);

			sheet.SetStyle(
				"style/icon-button",
				("src", "@drawable/panel"),
				("slice", "true"),
				("ppu", "@number/ppu-md"),
				("background", "@color/control"),
				("hover", "@color/control-active"),
				("pressed", "@color/control-pressed"),
				("color", "@color/text"),
				("width", "@number/height-icon"),
				("height", "@number/height-icon"),
				("padding", "0"),
				("icon-size", "@number/size-icon-action")
			);

			sheet.SetStyle(
				"style/option-button",
				("src", "@drawable/panel"),
				("slice", "true"),
				("ppu", "@number/ppu-md"),
				("background", "@color/option"),
				("hover", "@color/option-hover"),
				("pressed", "@color/option-pressed"),
				("color", "@color/text"),
				("width", "@number/height-icon"),
				("height", "@number/height-icon"),
				("padding", "0"),
				("icon-size", "@number/size-icon-action")
			);

			sheet.SetStyle(
				"style/box-hover",
				("src", "@drawable/panel"),
				("slice", "true"),
				("ppu", "@number/ppu-md"),
				("background", "@color/control-active"),
				("padding", "@dimen/padding-md"),
				("gap", "@dimen/gap-lg"),
				("width", "fill"),
				("height", "auto")
			);

			sheet.SetStyle(
				"style/infobox",
				("src", "@drawable/panel"),
				("slice", "true"),
				("ppu", "@number/ppu-md"),
				("background", "@color/control-active"),
				("padding", "@dimen/padding-md"),
				("gap", "@dimen/gap-xl"),
				("align", "middle-center"),
				("width", "fill"),
				("height", "auto")
			);

			sheet.SetStyle(
				"style/tips",
				("src", "@drawable/panel"),
				("slice", "true"),
				("ppu", "@number/ppu-md"),
				("background", "@color/tips"),
				("border", "@color/tips-border"),
				("padding", "@dimen/padding-md"),
				("gap", "@dimen/gap"),
				("width", "fill"),
				("height", "auto")
			);

			// Built-in `tip` element: notification block with an icon, a title and a body.
			sheet.SetStyle(
				"style/tip",
				("src", "@drawable/panel"),
				("slice", "true"),
				("ppu", "@number/ppu-md"),
				("background", "@color/tips"),
				("border", "@color/tips-border"),
				("padding", "@dimen/edge-tip"),
				("gap", "@dimen/gap"),
				("icon-size", "@number/size-icon-tip"),
				("icon-gap", "@dimen/gap"),
				("title-size", "@number/size-caption"),
				("title-color", "@color/text-strong"),
				("body-size", "@number/size-body"),
				("body-color", "@color/text"),
				("width", "fill"),
				("height", "auto")
			);

			// Settings group box, copied from `box.prefab`: the themed panel of the page, 16px padding and the
			// same gap between the group title and its entries.
			sheet.SetStyle(
				"style/setting-group",
				("src", "@drawable/panel"),
				("slice", "true"),
				("ppu", "@number/ppu-lg"),
				("material", "@material/background"),
				("background", "white"),
				("hover", "@color/control-active"),
				("padding", "@dimen/padding-md"),
				("gap", "@dimen/gap-lg"),
				("width", "fill"),
				("height", "auto")
			);

			// Settings entry, copied from `toggle.prefab` / `range.prefab` / `button.prefab` / `text.prefab`: a
			// control-height row holding the label on the left and the control on the right, 16px apart,
			// without any surface of its own (the list the rows sit in draws it).
			sheet.SetStyle(
				"style/setting-row",
				("gap", "@dimen/gap-lg"),
				("align", "middle-left"),
				("width", "fill"),
				("height", "@number/height-control")
			);

			sheet.SetStyle(
				"style/setting-label",
				("size", "@number/size-title"),
				("color", "@color/text"),
				("align", "middle-left"),
				("width", "fill")
			);

			sheet.SetStyle(
				"style/setting-value",
				("size", "@number/size-title"),
				("color", "@color/text"),
				("align", "middle-right"),
				("width", "auto")
			);

			// Boolean entry: the 70x64 switch of `toggle.prefab`, a 36px track and a 32px knob.
			sheet.SetStyle(
				"style/setting-switch",
				("src", "@drawable/panel"),
				("slice", "true"),
				("ppu", "@number/ppu-sm"),
				("background", "@color/surface"),
				("active", "@color/accent-deep"),
				("knob", "@color/knob"),
				("track-height", "@number/switch-track"),
				("knob-size", "@number/switch-knob"),
				("knob-ppu", "@number/ppu-sm"),
				("width", "@number/width-switch"),
				("height", "@number/height-control")
			);

			// Range entry: the bar of `range.prefab`, as tall as the row, filled with the accent, a 48px grab
			// area (the handle is invisible in the prefab) and the value and the unit written inside the bar.
			sheet.SetStyle(
				"style/setting-range",
				("src", "@drawable/button"),
				("slice", "true"),
				("ppu", "@number/ppu-sm"),
				("track-height", "0"),
				("background", "@color/control"),
				("fill", "@color/accent-deep"),
				("handle-width", "@number/slider-handle"),
				("text-size", "@number/size-title"),
				("text-color", "@color/text"),
				("text-inset", "@number/slider-inset"),
				("width", "fill"),
				("height", "@number/height-control")
			);

			// Action entry: the plate of the search handler rows (same sprite, ppu and 64px height),
			// tinted with the control wash, at least 256px wide.
			sheet.SetStyle(
				"style/setting-button",
				("src", "@drawable/button"),
				("slice", "true"),
				("ppu", "@number/ppu-sm"),
				("background", "@color/control"),
				("hover", "@color/control-hover"),
				("pressed", "@color/control-pressed"),
				("color", "@color/text-strong"),
				("size", "@number/size-title"),
				("padding", "@dimen/edge-button"),
				("min-width", "@number/min-width-control"),
				("height", "@number/height-control")
			);

			// Dropdown entry: the same plate, left aligned text, with the `right.png` chevron of
			// `dropdown.prefab` pinned to its right edge.
			sheet.SetStyle(
				"style/setting-dropdown",
				("src", "@drawable/button"),
				("slice", "true"),
				("ppu", "@number/ppu-sm"),
				("background", "@color/control"),
				("hover", "@color/control-hover"),
				("pressed", "@color/control-pressed"),
				("color", "@color/text-strong"),
				("size", "@number/size-title"),
				("align", "middle-left"),
				("icon-right", "icons/right.png"),
				("icon-size", "@number/size-icon-control"),
				("icon-inset", "@number/chevron-inset"),
				("padding", "@dimen/edge-select"),
				("min-width", "@number/min-width-control"),
				("height", "@number/height-control")
			);

			// Navigation entry of the settings rail: the exact plate of the search handler rows
			// (`style/search-handler`: button sprite, ppu 8, 64px), so the rail matches the sub-pages.
			sheet.SetStyle(
				"style/setting-nav",
				("src", "@drawable/button"),
				("slice", "true"),
				("ppu", "@number/ppu-sm"),
				("background", "@color/control"),
				("hover", "@color/control-hover"),
				("pressed", "@color/control-pressed"),
				("color", "@color/text-strong"),
				("size", "@number/size-body"),
				("padding", "0"),
				("width", "fill"),
				("height", "@number/height-control")
			);

			return sheet;
		}
	}
}
