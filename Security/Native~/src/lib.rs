#[cfg_attr(not(windows), allow(dead_code))]
mod base64;
mod hid;
#[cfg(windows)]
mod windows;

use std::ffi::{c_char, CStr, CString};
use std::sync::Mutex;

/// Message of the last failure, read by the caller right after a `null` answer.
static LAST_ERROR: Mutex<Option<String>> = Mutex::new(None);

fn exchange(action: impl FnOnce() -> Result<String, String>) -> *mut c_char {
    if let Ok(mut slot) = LAST_ERROR.lock() {
        *slot = None;
    }

    match action() {
        Ok(text) => CString::new(text)
            .map(|value| value.into_raw())
            .unwrap_or(std::ptr::null_mut()),
        Err(message) => {
            if let Ok(mut slot) = LAST_ERROR.lock() {
                *slot = Some(message);
            }

            std::ptr::null_mut()
        }
    }
}

unsafe fn document(text: *const c_char) -> Result<serde_json::Value, String> {
    if text.is_null() {
        return Err("The ceremony options are missing.".to_owned());
    }

    let raw = CStr::from_ptr(text)
        .to_str()
        .map_err(|_| "The ceremony options are not valid UTF-8.".to_owned())?;

    serde_json::from_str(raw)
        .map_err(|error| format!("The ceremony options could not be read: {error}"))
}

unsafe fn optional(text: *const c_char) -> Option<String> {
    if text.is_null() {
        return None;
    }

    CStr::from_ptr(text).to_str().ok().map(str::to_owned)
}

/// Version of the C ABI, so the caller can refuse a plugin built for another layout.
#[no_mangle]
pub extern "C" fn nox_passkey_version() -> u32 {
    2
}

/// Whether the platform can run a ceremony: the system keeps an authenticator, or a browser can be opened for it.
#[no_mangle]
pub extern "C" fn nox_passkey_available() -> i32 {
    1
}

/// Runs the ceremony on the platform: the creation options in, the registration response out.
///
/// # Safety
///
/// `options` and `pin` must be NUL-terminated UTF-8 strings that outlive the call, or null.
#[no_mangle]
pub unsafe extern "C" fn nox_passkey_register(
    options: *const c_char,
    window: isize,
    pin: *const c_char,
) -> *mut c_char {
    exchange(|| {
        let options = document(options)?;
        let pin = optional(pin);

        register(&options, window, pin.as_deref())
    })
}

/// Runs the ceremony on the platform: the request options in, the authentication response out.
///
/// # Safety
///
/// `options` and `pin` must be NUL-terminated UTF-8 strings that outlive the call, or null.
#[no_mangle]
pub unsafe extern "C" fn nox_passkey_authenticate(
    options: *const c_char,
    window: isize,
    pin: *const c_char,
) -> *mut c_char {
    exchange(|| {
        let options = document(options)?;
        let pin = optional(pin);

        authenticate(&options, window, pin.as_deref())
    })
}

#[no_mangle]
pub extern "C" fn nox_passkey_last_error() -> *mut c_char {
    let message = LAST_ERROR
        .lock()
        .ok()
        .and_then(|slot| slot.clone())
        .unwrap_or_default();

    CString::new(message)
        .map(|value| value.into_raw())
        .unwrap_or(std::ptr::null_mut())
}

/// # Safety
///
/// `value` must come from this plugin and must not be freed twice.
#[no_mangle]
pub unsafe extern "C" fn nox_passkey_free(value: *mut c_char) {
    if !value.is_null() {
        drop(CString::from_raw(value));
    }
}

/// Windows drives its own authenticators, and the providers password managers register there; the other systems
/// talk CTAP2 to the security key over HID.
fn register(
    options: &serde_json::Value,
    window: isize,
    pin: Option<&str>,
) -> Result<String, String> {
    #[cfg(windows)]
    {
        if windows::available() {
            return windows::register(options, window);
        }
    }

    let _ = window;

    hid::register(options, pin)
}

fn authenticate(
    options: &serde_json::Value,
    window: isize,
    pin: Option<&str>,
) -> Result<String, String> {
    #[cfg(windows)]
    {
        if windows::available() {
            return windows::authenticate(options, window);
        }
    }

    let _ = window;

    hid::authenticate(options, pin)
}
