#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using UnityEngine;

namespace Nox.CCK.Utils {
	internal sealed class WindowsTaskbarBackend : ITaskbarBackend {
		private const string TAG = nameof(WindowsTaskbarBackend);

		private const int WM_SETICON     = 0x0080;
		private const int WM_GETICON     = 0x007F;
		private const int WM_COMMAND     = 0x0111;
		private const int ICON_SMALL     = 0;
		private const int ICON_BIG       = 1;
		private const int THBN_CLICKED   = 0x1800;
		private const int GWLP_WNDPROC   = -4;
		private const int GCLP_HICON     = -14;
		private const int GCLP_HICONSM   = -34;
		private const uint GW_OWNER      = 4;
		private const int MAX_BUTTONS    = 7;
		private const int IDI_APPLICATION = 32512;
		private const int SM_CXSMICON     = 49;

		private const uint THB_ICON    = 0x0002;
		private const uint THB_TOOLTIP = 0x0004;
		private const uint THB_FLAGS   = 0x0008;
		private const uint THBF_ENABLED  = 0x0000;
		private const uint THBF_DISABLED = 0x0001;
		private const uint THBF_HIDDEN   = 0x0008;

		private ITaskbarList3 _list;
		private IntPtr _hwnd;

		private IntPtr _iconBig;
		private IntPtr _iconSmall;
		private IntPtr _overlayIcon;
		private bool _textBadgeActive;
		private IntPtr _badgeIcon;
		private string _badgeIconDescription;
		private bool _originalsSaved;
		private IntPtr _originalBig;
		private IntPtr _originalSmall;
		private IntPtr _originalClassBig;
		private IntPtr _originalClassSmall;
		private IntPtr _appIdHwnd;

#if !UNITY_EDITOR
		private WndProcDelegate _wndProc;
		private IntPtr _previousWndProc;
		private IntPtr _hookedHandle;
		private bool _buttonsAdded;
		private int _buttonCount;
		private readonly Dictionary<int, string> _idToButton = new();
		private readonly List<IntPtr> _buttonIcons = new();
#endif

		public bool IsSupported
			=> _list != null;

		private IntPtr Hwnd {
			get {
				if (_hwnd != IntPtr.Zero && IsWindow(_hwnd))
					return _hwnd;
				_hwnd = FindMainWindow();
				return _hwnd;
			}
		}

		private ITaskbarList3 TaskbarList3 {
			get {
				if (_list == null) {
					try {
						_list = (ITaskbarList3)new TaskbarList();
						_list.HrInit();
					}
					catch (Exception e) {
						Logger.LogWarning($"Taskbar COM unavailable: {e.Message}", tag: TAG);
						_list = null;
					}
				}
				return _list;
			}
		}

		public void Initialize()
			=> TaskbarList3?.HrInit();

		public void SetIcon(string filePath, Color32[] pixels, int width, int height) {
			var hwnd = Hwnd;
			if (hwnd == IntPtr.Zero || pixels == null || width <= 0 || height <= 0)
				return;

			SaveOriginals(hwnd);

			var big = CreateHIcon(pixels, width, height, 64);
			var small = CreateHIcon(pixels, width, height, 32);
			if (big == IntPtr.Zero && small == IntPtr.Zero)
				return;

			// On pose les nouvelles icônes AVANT de détruire les anciennes :
			// sinon la fenêtre référence un HICON détruit pendant un instant (icône vide).
			SendMessage(hwnd, WM_SETICON, (IntPtr)ICON_BIG, big);
			SendMessage(hwnd, WM_SETICON, (IntPtr)ICON_SMALL, small);
			SetClassLongPtr(hwnd, GCLP_HICON, big);
			SetClassLongPtr(hwnd, GCLP_HICONSM, small);

			DestroyIconIfOwned(ref _iconBig);
			DestroyIconIfOwned(ref _iconSmall);
			_iconBig   = big;
			_iconSmall = small;

			// La taskbar n'utilise WM_SETICON que si la fenêtre a son propre groupe.
			// Sinon elle affiche l'icône du raccourci / de l'exe (Unity.exe, épinglé, Hub...).
			ApplyAppId(hwnd, ResolveAppId());
		}

		public void ResetIcon() {
			var hwnd = Hwnd;
			if (hwnd == IntPtr.Zero)
				return;

			if (_originalsSaved) {
				SendMessage(hwnd, WM_SETICON, (IntPtr)ICON_BIG, _originalBig);
				SendMessage(hwnd, WM_SETICON, (IntPtr)ICON_SMALL, _originalSmall);
				SetClassLongPtr(hwnd, GCLP_HICON, _originalClassBig);
				SetClassLongPtr(hwnd, GCLP_HICONSM, _originalClassSmall);
			}

			ClearAppId();

			DestroyIconIfOwned(ref _iconBig);
			DestroyIconIfOwned(ref _iconSmall);
		}

		private static string ResolveAppId() {
			var id = Taskbar.ApplicationId;
			if (!string.IsNullOrEmpty(id))
				return id;
#if UNITY_EDITOR
			return "Nox.CCK.Editor";
#else
			return string.IsNullOrEmpty(Application.companyName)
				? Application.productName
				: Application.companyName + "." + Application.productName;
#endif
		}

		private void ApplyAppId(IntPtr hwnd, string appId) {
			if (string.IsNullOrEmpty(appId))
				return;

			// Ne rien toucher si l'ID est déjà le bon (ex. après un reload de domaine) :
			// chaque changement fait disparaître puis réapparaître le bouton.
			if (GetWindowStringProperty(hwnd, PKEY_AppUserModel_ID) != appId) {
				if (!SetWindowStringProperty(hwnd, PKEY_AppUserModel_ID, appId))
					return;
				RefreshTab(hwnd);
			}

			_appIdHwnd = hwnd;
		}

		private void ClearAppId() {
			var hwnd = _appIdHwnd;
			_appIdHwnd = IntPtr.Zero;
			if (hwnd == IntPtr.Zero || !IsWindow(hwnd))
				return;
			if (SetWindowStringProperty(hwnd, PKEY_AppUserModel_ID, null))
				RefreshTab(hwnd);
		}

		/// <summary>
		/// Changer l'AppUserModelID d'une fenêtre déjà visible retire son bouton de la taskbar
		/// sans le recréer. On le réenregistre explicitement, puis on repose l'overlay,
		/// qu'un nouveau bouton n'a pas.
		/// </summary>
		private void RefreshTab(IntPtr hwnd) {
			var list = TaskbarList3;
			if (list == null)
				return;

			Check(list.DeleteTab(hwnd), nameof(ITaskbarList3.DeleteTab));
			Check(list.AddTab(hwnd), nameof(ITaskbarList3.AddTab));

			if (_textBadgeActive)
				ApplyOverlay(_overlayIcon, null);
			else
				ApplyOverlay(_badgeIcon, _badgeIconDescription);
		}

		private static void Check(int hresult, string call) {
			if (hresult < 0)
				Logger.LogWarning($"{call} failed: 0x{hresult:X8}", tag: TAG);
		}

		private static string GetWindowStringProperty(IntPtr hwnd, PROPERTYKEY key) {
			IPropertyStore store = null;
			var variant = new PROPVARIANT();
			try {
				var iid = typeof(IPropertyStore).GUID;
				if (SHGetPropertyStoreForWindow(hwnd, ref iid, out store) != 0 || store == null)
					return null;

				store.GetValue(ref key, out variant);
				return variant.vt == VT_LPWSTR && variant.p != IntPtr.Zero
					? Marshal.PtrToStringUni(variant.p)
					: null;
			}
			catch {
				return null;
			}
			finally {
				PropVariantClear(ref variant);
				if (store != null)
					Marshal.ReleaseComObject(store);
			}
		}

		private static bool SetWindowStringProperty(IntPtr hwnd, PROPERTYKEY key, string value) {
			IPropertyStore store = null;
			var variant = new PROPVARIANT();
			try {
				var iid = typeof(IPropertyStore).GUID;
				if (SHGetPropertyStoreForWindow(hwnd, ref iid, out store) != 0 || store == null)
					return false;

				// value == null => VT_EMPTY, ce qui supprime la propriété.
				if (value != null) {
					variant.vt = VT_LPWSTR;
					variant.p  = Marshal.StringToCoTaskMemUni(value);
				}

				store.SetValue(ref key, ref variant);
				store.Commit();
				return true;
			}
			catch (Exception e) {
				Logger.LogWarning($"Cannot set window property: {e.Message}", tag: TAG);
				return false;
			}
			finally {
				PropVariantClear(ref variant);
				if (store != null)
					Marshal.ReleaseComObject(store);
			}
		}

		public void SetProgress(float value, TaskbarProgressState state) {
			var hwnd = Hwnd;
			var list = TaskbarList3;
			if (hwnd == IntPtr.Zero || list == null)
				return;

			if (state == TaskbarProgressState.None) {
				list.SetProgressState(hwnd, (int)TaskbarProgressState.None);
				return;
			}

			list.SetProgressState(hwnd, (int)state);
			if (state == TaskbarProgressState.Indeterminate)
				return;

			var clamped = value < 0f ? 0f : value > 1f ? 1f : value;
			list.SetProgressValue(hwnd, (ulong)(clamped * 1000f), 1000UL);
		}

		public void ClearProgress()
			=> SetProgress(0f, TaskbarProgressState.None);

		public void SetBadge(string text) {
			var hwnd = Hwnd;
			var list = TaskbarList3;
			if (hwnd == IntPtr.Zero || list == null)
				return;

			var icon = CreateBadgeIcon(text);
			if (icon == IntPtr.Zero)
				return;

			DestroyIconIfOwned(ref _overlayIcon);
			_overlayIcon     = icon;
			_textBadgeActive = true;
			Check(list.SetOverlayIcon(hwnd, _overlayIcon, text), nameof(ITaskbarList3.SetOverlayIcon));
		}

		public void ClearBadge() {
			_textBadgeActive = false;
			// Le badge image permanent reprend sa place, sinon on retire l'overlay.
			ApplyOverlay(_badgeIcon, _badgeIconDescription);
			DestroyIconIfOwned(ref _overlayIcon);
		}

		public void SetBadgeIcon(Color32[] pixels, int width, int height, string description) {
			var size = OverlaySize(Hwnd);
			var icon = CreateHIcon(pixels, width, height, size);
			if (icon == IntPtr.Zero)
				return;

			DestroyIconIfOwned(ref _badgeIcon);
			_badgeIcon            = icon;
			_badgeIconDescription = description;

			if (!_textBadgeActive)
				ApplyOverlay(_badgeIcon, _badgeIconDescription);
		}

		public void ClearBadgeIcon() {
			if (!_textBadgeActive)
				ApplyOverlay(IntPtr.Zero, null);
			DestroyIconIfOwned(ref _badgeIcon);
			_badgeIconDescription = null;
		}

		private void ApplyOverlay(IntPtr icon, string description) {
			var hwnd = Hwnd;
			var list = TaskbarList3;
			if (hwnd == IntPtr.Zero || list == null)
				return;
			// La taskbar copie l'icône : on garde quand même la nôtre pour pouvoir la réappliquer.
			Check(list.SetOverlayIcon(hwnd, icon, icon == IntPtr.Zero ? null : description), nameof(ITaskbarList3.SetOverlayIcon));
		}

		/// <summary>
		/// Taille d'un overlay : celle d'une petite icône (16 px à 100 %), mise à l'échelle du DPI de la fenêtre.
		/// </summary>
		private static int OverlaySize(IntPtr hwnd) {
			try {
				var dpi = hwnd != IntPtr.Zero ? GetDpiForWindow(hwnd) : 0u;
				if (dpi > 0) {
					var size = GetSystemMetricsForDpi(SM_CXSMICON, dpi);
					if (size > 0)
						return size;
				}
			}
			catch (EntryPointNotFoundException) {
				// Windows < 10 1607.
			}

			var fallback = GetSystemMetrics(SM_CXSMICON);
			return fallback > 0 ? fallback : 16;
		}

		public void SetButtons(TaskbarButton[] buttons) {
#if UNITY_EDITOR
			return;
#else
			var hwnd = Hwnd;
			var list = TaskbarList3;
			if (hwnd == IntPtr.Zero || list == null)
				return;

			if (buttons == null || buttons.Length == 0) {
				ClearButtons();
				return;
			}

			InstallHook(hwnd);

			if (_buttonsAdded) {
				if (buttons.Length != _buttonCount) {
					Logger.LogWarning("Taskbar buttons cannot change count once installed.", tag: TAG);
					return;
				}
			}

			ReleaseButtonIcons();
			_idToButton.Clear();

			var count = buttons.Length > MAX_BUTTONS ? MAX_BUTTONS : buttons.Length;
			var data = new THUMBBUTTON[count];
			for (var i = 0; i < count; i++) {
				var button = buttons[i];
				var numericId = i + 1;
				_idToButton[numericId] = button.Id;

				var icon = LoadButtonIcon(button);
				if (icon != IntPtr.Zero)
					_buttonIcons.Add(icon);

				data[i] = new THUMBBUTTON {
					dwMask  = THB_ICON | THB_TOOLTIP | THB_FLAGS,
					iId     = (uint)numericId,
					iBitmap = 0,
					hIcon   = icon,
					szTip   = Truncate(button.Tooltip ?? string.Empty, 259),
					dwFlags = button.Enabled ? THBF_ENABLED : THBF_DISABLED,
				};
			}

			_buttonCount = count;
			if (!_buttonsAdded) {
				list.ThumbBarAddButtons(hwnd, (uint)count, data);
				_buttonsAdded = true;
			} else {
				list.ThumbBarUpdateButtons(hwnd, (uint)count, data);
			}
#endif
		}

		public void ClearButtons() {
#if !UNITY_EDITOR
			var hwnd = Hwnd;
			var list = TaskbarList3;
			if (hwnd == IntPtr.Zero || list == null || !_buttonsAdded || _buttonCount <= 0)
				return;

			var data = new THUMBBUTTON[_buttonCount];
			for (var i = 0; i < _buttonCount; i++) {
				data[i] = new THUMBBUTTON {
					dwMask  = THB_FLAGS,
					iId     = (uint)(i + 1),
					dwFlags = THBF_HIDDEN,
				};
			}
			list.ThumbBarUpdateButtons(hwnd, (uint)_buttonCount, data);
#endif
		}

		private void SaveOriginals(IntPtr hwnd) {
			if (_originalsSaved)
				return;
			_originalsSaved     = true;
			_originalBig        = SendMessage(hwnd, WM_GETICON, (IntPtr)ICON_BIG, IntPtr.Zero);
			_originalSmall      = SendMessage(hwnd, WM_GETICON, (IntPtr)ICON_SMALL, IntPtr.Zero);
			_originalClassBig   = GetClassLongPtr(hwnd, GCLP_HICON);
			_originalClassSmall = GetClassLongPtr(hwnd, GCLP_HICONSM);
		}

		private void InstallHook(IntPtr hwnd) {
#if UNITY_EDITOR
			return;
#else
			if (_hookedHandle == hwnd)
				return;

			_wndProc ??= new WndProcDelegate(OnWndProc);
			_previousWndProc = SetWindowLongPtr(hwnd, GWLP_WNDPROC, Marshal.GetFunctionPointerForDelegate(_wndProc));
			_hookedHandle    = hwnd;
#endif
		}

		private IntPtr OnWndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam) {
#if UNITY_EDITOR
			return IntPtr.Zero;
#else
			if (msg == WM_COMMAND) {
				var packed = (long)wParam;
				var id     = (int)(packed & 0xFFFF);
				var code   = (int)((packed >> 16) & 0xFFFF);
				if (code == THBN_CLICKED && _idToButton.TryGetValue(id, out var buttonId))
					Taskbar.RaiseButtonInvoked(buttonId);
			}
			return CallWindowProc(_previousWndProc, hWnd, msg, wParam, lParam);
#endif
		}

		private IntPtr LoadButtonIcon(TaskbarButton button) {
#if UNITY_EDITOR
			return IntPtr.Zero;
#else
			if (!string.IsNullOrEmpty(button.IconPath) && File.Exists(button.IconPath)) {
				var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
				try {
					if (texture.LoadImage(File.ReadAllBytes(button.IconPath))) {
						var icon = CreateHIcon(texture.GetPixels32(), texture.width, texture.height, 16);
						if (icon != IntPtr.Zero)
							return icon;
					}
				}
				catch (Exception e) {
					Logger.LogWarning($"Cannot load taskbar button icon '{button.IconPath}': {e.Message}", tag: TAG);
				}
				finally {
					texture.Destroy();
				}
			}
			return CopyIcon(LoadIcon(IntPtr.Zero, (IntPtr)IDI_APPLICATION));
#endif
		}

		private void ReleaseButtonIcons() {
#if !UNITY_EDITOR
			for (var i = 0; i < _buttonIcons.Count; i++)
				if (_buttonIcons[i] != IntPtr.Zero)
					DestroyIcon(_buttonIcons[i]);
			_buttonIcons.Clear();
#endif
		}

		private static IntPtr CreateBadgeIcon(string text) {
			var size = 32;
			var pixels = RenderBadge(text, size);
			return CreateHIcon(pixels, size, size, size);
		}

		private static IntPtr CreateHIcon(Color32[] pixels, int width, int height, int target) {
			if (pixels == null || width <= 0 || height <= 0)
				return IntPtr.Zero;

			var size = target < width || target < height ? target : Math.Max(width, height);
			var data = width == size && height == size ? pixels : Resize(pixels, width, height, size, size);

			var header = new BITMAPINFOHEADER {
				biSize        = (uint)Marshal.SizeOf<BITMAPINFOHEADER>(),
				biWidth       = size,
				biHeight      = size,
				biPlanes      = 1,
				biBitCount    = 32,
				biCompression = 0,
				biSizeImage   = (uint)(size * size * 4),
			};
			var info = new BITMAPINFO { bmiHeader = header };

			var color = CreateDIBSection(IntPtr.Zero, ref info, 0, out var bits, IntPtr.Zero, 0);
			if (color == IntPtr.Zero)
				return IntPtr.Zero;

			var buffer = new byte[size * size * 4];
			for (var i = 0; i < size * size; i++) {
				var color32 = data[i];
				var alpha   = color32.a;
				var offset  = i * 4;
				buffer[offset]     = (byte)(color32.b * alpha / 255);
				buffer[offset + 1] = (byte)(color32.g * alpha / 255);
				buffer[offset + 2] = (byte)(color32.r * alpha / 255);
				buffer[offset + 3] = alpha;
			}
			Marshal.Copy(buffer, 0, bits, buffer.Length);

			var mask = CreateBitmap(size, size, 1, 1, IntPtr.Zero);
			var iconInfo = new ICONINFO {
				fIcon    = true,
				hbmColor = color,
				hbmMask  = mask,
			};
			var icon = CreateIconIndirect(ref iconInfo);

			DeleteObject(color);
			DeleteObject(mask);
			return icon;
		}

		/// <summary>
		/// Réduction par moyenne de zone en alpha prémultiplié (un pixel source = nearest en agrandissement).
		/// Évite le crénelage du nearest neighbor sur les petites tailles (overlay 16 px, petite icône).
		/// </summary>
		private static Color32[] Resize(Color32[] source, int sourceWidth, int sourceHeight, int width, int height) {
			var result = new Color32[width * height];
			for (var y = 0; y < height; y++) {
				var y0 = y * sourceHeight / height;
				var y1 = Math.Max(y0 + 1, (y + 1) * sourceHeight / height);
				for (var x = 0; x < width; x++) {
					var x0 = x * sourceWidth / width;
					var x1 = Math.Max(x0 + 1, (x + 1) * sourceWidth / width);

					float r = 0, g = 0, b = 0, a = 0;
					var count = 0;
					for (var sy = y0; sy < y1; sy++)
						for (var sx = x0; sx < x1; sx++) {
							var c     = source[sy * sourceWidth + sx];
							var alpha = c.a / 255f;
							r += c.r * alpha;
							g += c.g * alpha;
							b += c.b * alpha;
							a += alpha;
							count++;
						}

					result[y * width + x] = a <= 0f
						? new Color32(0, 0, 0, 0)
						: new Color32((byte)(r / a), (byte)(g / a), (byte)(b / a), (byte)(a / count * 255f));
				}
			}
			return result;
		}

		private static Color32[] RenderBadge(string text, int size) {
			var pixels = new Color32[size * size];
			var background = new Color32(211, 47, 47, 255);
			var clear      = new Color32(0, 0, 0, 0);
			for (var i = 0; i < pixels.Length; i++)
				pixels[i] = clear;

			var center  = (size - 1) * 0.5f;
			var radius  = size * 0.5f - 1f;
			var radius2 = radius * radius;
			for (var y = 0; y < size; y++) {
				var dy = y - center;
				for (var x = 0; x < size; x++) {
					var dx = x - center;
					if (dx * dx + dy * dy <= radius2)
						pixels[(size - 1 - y) * size + x] = background;
				}
			}

			var label = string.IsNullOrEmpty(text) ? "0" : text;
			if (label.Length > 3)
				label = label.Substring(0, 3);

			var scale     = 2;
			var glyphWidth = 3 * scale;
			var gap        = scale;
			var textWidth  = label.Length * glyphWidth + (label.Length - 1) * gap;
			var textHeight = 5 * scale;
			var startX     = (size - textWidth) / 2;
			var startY     = (size - textHeight) / 2 - 1;
			var white      = new Color32(255, 255, 255, 255);

			for (var c = 0; c < label.Length; c++) {
				var glyph = GetGlyph(label[c]);
				if (glyph == null)
					continue;

				var originX = startX + c * (glyphWidth + gap);
				for (var row = 0; row < 5; row++) {
					for (var column = 0; column < 3; column++) {
						if (glyph[row][column] != '1')
							continue;
						for (var sy = 0; sy < scale; sy++) {
							for (var sx = 0; sx < scale; sx++) {
								var px = originX + column * scale + sx;
								var py = startY + row * scale + sy;
								if (px < 0 || px >= size || py < 0 || py >= size)
									continue;
								pixels[(size - 1 - py) * size + px] = white;
							}
						}
					}
				}
			}

			return pixels;
		}

		private static readonly string[][] Glyphs = {
			new[] { "111", "101", "101", "101", "111" },
			new[] { "010", "110", "010", "010", "111" },
			new[] { "111", "001", "111", "100", "111" },
			new[] { "111", "001", "111", "001", "111" },
			new[] { "101", "101", "111", "001", "001" },
			new[] { "111", "100", "111", "001", "111" },
			new[] { "111", "100", "111", "101", "111" },
			new[] { "111", "001", "001", "001", "001" },
			new[] { "111", "101", "111", "101", "111" },
			new[] { "111", "101", "111", "001", "111" },
		};

		private static string[] GetGlyph(char value) {
			if (value >= '0' && value <= '9')
				return Glyphs[value - '0'];
			if (value == '+')
				return new[] { "000", "010", "111", "010", "000" };
			return null;
		}

		private static string Truncate(string value, int max)
			=> string.IsNullOrEmpty(value) || value.Length <= max ? value : value.Substring(0, max);

		private static void DestroyIconIfOwned(ref IntPtr handle) {
			if (handle == IntPtr.Zero)
				return;
			DestroyIcon(handle);
			handle = IntPtr.Zero;
		}

		private static IntPtr FindMainWindow() {
			var result = IntPtr.Zero;
			var processId = (uint)Process.GetCurrentProcess().Id;

			EnumWindows((window, _) => {
				GetWindowThreadProcessId(window, out var windowProcessId);
				if (windowProcessId != processId)
					return true;
				if (!IsWindowVisible(window))
					return true;
				if (GetWindow(window, GW_OWNER) != IntPtr.Zero)
					return true;
				result = window;
				return false;
			}, IntPtr.Zero);

			return result;
		}

		[UnmanagedFunctionPointer(CallingConvention.Winapi)]
		private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

		[UnmanagedFunctionPointer(CallingConvention.Winapi)]
		private delegate IntPtr WndProcDelegate(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

		[ComImport, Guid("56FDF344-FD6D-11d0-958A-006097C9A090"), ClassInterface(ClassInterfaceType.None)]
		private class TaskbarList { }

		// IMPORTANT : en interop COM, une interface C# qui "hérite" d'une autre ne reprend PAS
		// les méthodes de la base dans sa vtable. Il faut donc redéclarer toutes les méthodes
		// d'ITaskbarList et d'ITaskbarList2, dans l'ordre exact, avant celles d'ITaskbarList3.
		// Sans ça, SetOverlayIcon appelait en réalité UnregisterTab (le bouton disparaissait)
		// et SetProgressState appelait AddTab (le bouton revenait).
		[ComImport, Guid("EA1AFB91-9E28-4B86-90E9-9E9F8A5EEFAF"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
		private interface ITaskbarList3 {
			// ITaskbarList
			void HrInit();
			[PreserveSig] int AddTab(IntPtr hwnd);
			[PreserveSig] int DeleteTab(IntPtr hwnd);
			void ActivateTab(IntPtr hwnd);
			void SetActiveAlt(IntPtr hwnd);

			// ITaskbarList2
			void MarkFullscreenWindow(IntPtr hwnd, [MarshalAs(UnmanagedType.Bool)] bool fullscreen);

			// ITaskbarList3
			void SetProgressValue(IntPtr hwnd, ulong completed, ulong total);
			void SetProgressState(IntPtr hwnd, int flags);
			void RegisterTab(IntPtr hwndTab, IntPtr hwndMdi);
			void UnregisterTab(IntPtr hwndTab);
			void SetTabOrder(IntPtr hwndTab, IntPtr hwndInsertBefore);
			void SetTabActive(IntPtr hwndTab, IntPtr hwndInsertBefore, uint reserved);
			void ThumbBarAddButtons(IntPtr hwnd, uint count, [MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 1)] THUMBBUTTON[] buttons);
			void ThumbBarUpdateButtons(IntPtr hwnd, uint count, [MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 1)] THUMBBUTTON[] buttons);
			void ThumbBarSetImageList(IntPtr hwnd, IntPtr imageList);
			[PreserveSig] int SetOverlayIcon(IntPtr hwnd, IntPtr icon, [MarshalAs(UnmanagedType.LPWStr)] string description);
			void SetThumbnailTooltip(IntPtr hwnd, [MarshalAs(UnmanagedType.LPWStr)] string tooltip);
			void SetThumbnailClip(IntPtr hwnd, IntPtr clip);
		}

		private const ushort VT_LPWSTR = 31;

		private static readonly PROPERTYKEY PKEY_AppUserModel_ID = new() {
			fmtid = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"),
			pid   = 5,
		};

		[StructLayout(LayoutKind.Sequential, Pack = 4)]
		private struct PROPERTYKEY {
			public Guid fmtid;
			public uint pid;
		}

		[StructLayout(LayoutKind.Sequential)]
		private struct PROPVARIANT {
			public ushort vt;
			public ushort reserved1;
			public ushort reserved2;
			public ushort reserved3;
			public IntPtr p;
			public IntPtr p2;
		}

		[ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
		private interface IPropertyStore {
			void GetCount(out uint count);
			void GetAt(uint index, out PROPERTYKEY key);
			void GetValue(ref PROPERTYKEY key, out PROPVARIANT value);
			void SetValue(ref PROPERTYKEY key, ref PROPVARIANT value);
			void Commit();
		}

		[DllImport("shell32.dll")]
		private static extern int SHGetPropertyStoreForWindow(IntPtr hwnd, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IPropertyStore store);

		[DllImport("ole32.dll")]
		private static extern int PropVariantClear(ref PROPVARIANT value);

		[DllImport("user32.dll")]
		private static extern uint GetDpiForWindow(IntPtr hwnd);

		[DllImport("user32.dll")]
		private static extern int GetSystemMetricsForDpi(int index, uint dpi);

		[DllImport("user32.dll")]
		private static extern int GetSystemMetrics(int index);

		[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
		private struct THUMBBUTTON {
			public uint dwMask;
			public uint iId;
			public uint iBitmap;
			public IntPtr hIcon;
			[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
			public string szTip;
			public uint dwFlags;
		}

		[StructLayout(LayoutKind.Sequential)]
		private struct BITMAPINFOHEADER {
			public uint biSize;
			public int biWidth;
			public int biHeight;
			public ushort biPlanes;
			public ushort biBitCount;
			public uint biCompression;
			public uint biSizeImage;
			public int biXPelsPerMeter;
			public int biYPelsPerMeter;
			public uint biClrUsed;
			public uint biClrImportant;
		}

		[StructLayout(LayoutKind.Sequential)]
		private struct BITMAPINFO {
			public BITMAPINFOHEADER bmiHeader;
			public uint bmiColors;
		}

		[StructLayout(LayoutKind.Sequential)]
		private struct ICONINFO {
			public bool fIcon;
			public int xHotspot;
			public int yHotspot;
			public IntPtr hbmMask;
			public IntPtr hbmColor;
		}

		[DllImport("user32.dll")]
		private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);

		[DllImport("user32.dll")]
		private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);

		[DllImport("user32.dll")]
		private static extern bool IsWindow(IntPtr hwnd);

		[DllImport("user32.dll")]
		private static extern bool IsWindowVisible(IntPtr hwnd);

		[DllImport("user32.dll")]
		private static extern IntPtr GetWindow(IntPtr hwnd, uint command);

		[DllImport("user32.dll", EntryPoint = "SendMessageW")]
		private static extern IntPtr SendMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam);

		[DllImport("user32.dll", EntryPoint = "GetClassLongPtrW")]
		private static extern IntPtr GetClassLongPtr(IntPtr hwnd, int index);

		[DllImport("user32.dll", EntryPoint = "SetClassLongPtrW")]
		private static extern IntPtr SetClassLongPtr(IntPtr hwnd, int index, IntPtr value);

		[DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
		private static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);

		[DllImport("user32.dll", EntryPoint = "CallWindowProcW")]
		private static extern IntPtr CallWindowProc(IntPtr previous, IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);

		[DllImport("user32.dll")]
		private static extern IntPtr LoadIcon(IntPtr instance, IntPtr name);

		[DllImport("user32.dll")]
		private static extern IntPtr CopyIcon(IntPtr icon);

		[DllImport("user32.dll")]
		private static extern bool DestroyIcon(IntPtr icon);

		[DllImport("user32.dll")]
		private static extern IntPtr CreateIconIndirect(ref ICONINFO icon);

		[DllImport("gdi32.dll")]
		private static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFO info, uint usage, out IntPtr bits, IntPtr section, uint offset);

		[DllImport("gdi32.dll")]
		private static extern IntPtr CreateBitmap(int width, int height, uint planes, uint bitCount, IntPtr bits);

		[DllImport("gdi32.dll")]
		private static extern bool DeleteObject(IntPtr handle);
	}
}
#endif
