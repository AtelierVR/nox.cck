#if UNITY_STANDALONE_OSX || UNITY_EDITOR_OSX
using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace Nox.CCK.Utils {
	internal sealed class MacTaskbarBackend : ITaskbarBackend {
		private const string TAG = nameof(MacTaskbarBackend);
		private const string OBJC = "/usr/lib/libobjc.dylib";

		private static IntPtr _nsApplication;
		private static IntPtr _selSharedApplication;
		private static IntPtr _selSetIcon;
		private static IntPtr _selAlloc;
		private static IntPtr _selInitWithFile;
		private static IntPtr _selDockTile;
		private static IntPtr _selSetBadge;
		private static IntPtr _selDisplay;
		private static IntPtr _selStringWithUtf8;
		private static IntPtr _selImageNamed;
		private static bool _selectorsReady;

		public bool IsSupported
			=> true;

		public void Initialize() { }

		public void SetIcon(string filePath, Color32[] pixels, int width, int height) {
			if (string.IsNullOrEmpty(filePath))
				return;

			EnsureSelectors();
			var image = Send0(Class("NSImage"), _selAlloc);
			image = Send1(image, _selInitWithFile, NSString(filePath));
			if (image == IntPtr.Zero)
				return;
			Send1(Application, _selSetIcon, image);
		}

		public void ResetIcon() {
			EnsureSelectors();
			var image = Send1(Class("NSImage"), _selImageNamed, NSString("NSApplicationIcon"));
			Send1(Application, _selSetIcon, image);
		}

		public void SetProgress(float value, TaskbarProgressState state) { }

		public void ClearProgress() { }

		public void SetBadge(string text) {
			EnsureSelectors();
			var dock = Send0(Application, _selDockTile);
			Send1(dock, _selSetBadge, string.IsNullOrEmpty(text) ? IntPtr.Zero : NSString(text));
			Send0(dock, _selDisplay);
		}

		// Pas d'équivalent natif d'un badge image sur cette plateforme.
		public void SetBadgeIcon(Color32[] pixels, int width, int height, string description) { }
		public void ClearBadgeIcon() { }

		public void ClearBadge() {
			EnsureSelectors();
			var dock = Send0(Application, _selDockTile);
			Send1(dock, _selSetBadge, IntPtr.Zero);
			Send0(dock, _selDisplay);
		}

		public void SetButtons(TaskbarButton[] buttons) { }

		public void ClearButtons() { }

		private static IntPtr Application {
			get {
				EnsureSelectors();
				if (_nsApplication == IntPtr.Zero)
					_nsApplication = Send0(Class("NSApplication"), _selSharedApplication);
				return _nsApplication;
			}
		}

		private static void EnsureSelectors() {
			if (_selectorsReady)
				return;
			_selectorsReady       = true;
			_selSharedApplication = Selector("sharedApplication");
			_selSetIcon           = Selector("setApplicationIconImage:");
			_selAlloc             = Selector("alloc");
			_selInitWithFile      = Selector("initWithContentsOfFile:");
			_selDockTile          = Selector("dockTile");
			_selSetBadge          = Selector("setBadgeLabel:");
			_selDisplay           = Selector("display");
			_selStringWithUtf8    = Selector("stringWithUTF8String:");
			_selImageNamed        = Selector("imageNamed:");
		}

		private static IntPtr NSString(string value) {
			var pointer = Marshal.StringToHGlobalAnsi(value);
			try {
				return Send1(Class("NSString"), _selStringWithUtf8, pointer);
			}
			finally {
				Marshal.FreeHGlobal(pointer);
			}
		}

		private static IntPtr Send0(IntPtr receiver, IntPtr selector)
			=> Interop.Send0(receiver, selector);

		private static IntPtr Send1(IntPtr receiver, IntPtr selector, IntPtr argument)
			=> Interop.Send1(receiver, selector, argument);

		private static IntPtr Class(string name)
			=> Interop.Class(name);

		private static IntPtr Selector(string name)
			=> Interop.Selector(name);

		private static class Interop {
			[DllImport(OBJC, EntryPoint = "objc_getClass")]
			internal static extern IntPtr Class(string name);

			[DllImport(OBJC, EntryPoint = "sel_registerName")]
			internal static extern IntPtr Selector(string name);

			[DllImport(OBJC, EntryPoint = "objc_msgSend")]
			internal static extern IntPtr Send0(IntPtr receiver, IntPtr selector);

			[DllImport(OBJC, EntryPoint = "objc_msgSend")]
			internal static extern IntPtr Send1(IntPtr receiver, IntPtr selector, IntPtr argument);
		}
	}
}
#endif
