use serde_json::Value;
use windows_sys::core::BOOL;
use windows_sys::Win32::Foundation::HWND;
use windows_sys::Win32::Networking::WindowsWebServices as wa;

use crate::base64;

/// The struct is laid out for the newest options, and Windows only reads up to the version it is told: declaring
/// the version the OS reports is what keeps the plugin providers (password managers, phone handoff) in the dialog
/// without breaking older builds.
fn options_version(highest: u32) -> u32 {
    unsafe { wa::WebAuthNGetApiVersionNumber() }.clamp(1, highest)
}

const ATTACHMENT_ANY: u32 = 0;
const ATTACHMENT_PLATFORM: u32 = 1;
const ATTACHMENT_CROSS_PLATFORM: u32 = 2;

fn wide(value: &str) -> Vec<u16> {
    value.encode_utf16().chain(std::iter::once(0)).collect()
}

#[link(name = "user32")]
extern "system" {
    fn GetForegroundWindow() -> HWND;
}

/// Windows refuses the ceremony outright when it gets no window to anchor its dialog on, so a caller without one
/// gets the foreground window instead.
fn anchor(window: isize) -> HWND {
    if window != 0 {
        return window as HWND;
    }

    unsafe { GetForegroundWindow() }
}

fn empty_extensions() -> wa::WEBAUTHN_EXTENSIONS {
    wa::WEBAUTHN_EXTENSIONS {
        cExtensions: 0,
        pExtensions: std::ptr::null_mut(),
    }
}

fn empty_credentials() -> wa::WEBAUTHN_CREDENTIALS {
    wa::WEBAUTHN_CREDENTIALS {
        cCredentials: 0,
        pCredentials: std::ptr::null_mut(),
    }
}

unsafe fn slice(pointer: *mut u8, length: u32) -> &'static [u8] {
    if pointer.is_null() || length == 0 {
        &[]
    } else {
        std::slice::from_raw_parts(pointer, length as usize)
    }
}

fn required_string<'a>(value: &'a Value, key: &str, what: &str) -> Result<&'a str, String> {
    value
        .get(key)
        .and_then(Value::as_str)
        .ok_or_else(|| format!("{what} has no {key}."))
}

fn attachment_of(selection: Option<&Value>) -> u32 {
    match selection
        .and_then(|value| value.get("authenticatorAttachment"))
        .and_then(Value::as_str)
    {
        Some("platform") => ATTACHMENT_PLATFORM,
        Some("cross-platform") => ATTACHMENT_CROSS_PLATFORM,
        _ => ATTACHMENT_ANY,
    }
}

fn verification_of(value: Option<&Value>) -> u32 {
    match value
        .and_then(|value| value.get("userVerification"))
        .and_then(Value::as_str)
    {
        Some("required") => wa::WEBAUTHN_USER_VERIFICATION_REQUIREMENT_REQUIRED,
        Some("discouraged") => wa::WEBAUTHN_USER_VERIFICATION_REQUIREMENT_DISCOURAGED,
        Some("preferred") => wa::WEBAUTHN_USER_VERIFICATION_REQUIREMENT_PREFERRED,
        _ => wa::WEBAUTHN_USER_VERIFICATION_REQUIREMENT_PREFERRED,
    }
}

fn resident_of(selection: Option<&Value>) -> BOOL {
    let selection = match selection {
        Some(value) => value,
        None => return 0,
    };

    let required = selection
        .get("requireResidentKey")
        .and_then(Value::as_bool)
        .unwrap_or(false)
        || selection.get("residentKey").and_then(Value::as_str) == Some("required");

    if required {
        1
    } else {
        0
    }
}

fn transports_of(flags: u32) -> Vec<&'static str> {
    let mut transports = Vec::new();

    if flags & wa::WEBAUTHN_CTAP_TRANSPORT_USB != 0 {
        transports.push("usb");
    }

    if flags & wa::WEBAUTHN_CTAP_TRANSPORT_NFC != 0 {
        transports.push("nfc");
    }

    if flags & wa::WEBAUTHN_CTAP_TRANSPORT_BLE != 0 {
        transports.push("ble");
    }

    if flags & wa::WEBAUTHN_CTAP_TRANSPORT_INTERNAL != 0 {
        transports.push("internal");
    }

    if flags & wa::WEBAUTHN_CTAP_TRANSPORT_HYBRID != 0 {
        transports.push("hybrid");
    }

    transports
}

fn attachment_name(flags: u32) -> &'static str {
    if flags & wa::WEBAUTHN_CTAP_TRANSPORT_INTERNAL != 0 {
        "platform"
    } else {
        "cross-platform"
    }
}

fn error_name(result: i32) -> String {
    unsafe {
        let name = wa::WebAuthNGetErrorName(result);

        if name.is_null() {
            return format!("WebAuthn failed (0x{:08X}).", result as u32);
        }

        let mut length = 0usize;

        while *name.add(length) != 0 {
            length += 1;
        }

        let text = String::from_utf16_lossy(std::slice::from_raw_parts(name, length));

        format!("{text} (0x{:08X}).", result as u32)
    }
}

/// The system dialog is the one that lists every authenticator the machine knows, Windows Hello and the providers
/// password managers register included, so the API being there is enough: the ceremony reports what it can reach.
pub fn available() -> bool {
    unsafe { wa::WebAuthNGetApiVersionNumber() > 0 }
}

/// Registers a credential on the platform authenticator selected by Windows, then answers the
/// `RegistrationResponseJSON` the server verifies.
pub fn register(options: &Value, window: isize) -> Result<String, String> {
    let relying = options
        .get("rp")
        .ok_or("The creation options have no relying party.")?;
    let relying_id = required_string(relying, "id", "The relying party")?;
    let relying_name = relying
        .get("name")
        .and_then(Value::as_str)
        .unwrap_or(relying_id);

    let user = options
        .get("user")
        .ok_or("The creation options have no user.")?;
    let mut user_id = base64::decode(required_string(user, "id", "The user")?)?;
    let user_name = user.get("name").and_then(Value::as_str).unwrap_or_default();
    let display = user
        .get("displayName")
        .and_then(Value::as_str)
        .unwrap_or(user_name);

    let challenge = required_string(options, "challenge", "The creation options")?;
    let timeout = options
        .get("timeout")
        .and_then(Value::as_u64)
        .unwrap_or(120_000) as u32;

    let selection = options.get("authenticatorSelection");
    let mut algorithms = Vec::new();

    if let Some(parameters) = options.get("pubKeyCredParams").and_then(Value::as_array) {
        for parameter in parameters {
            let kind = parameter.get("type").and_then(Value::as_str);

            if kind != Some("public-key") && kind != Some("public-key-es256") {
                continue;
            }

            if let Some(algorithm) = parameter.get("alg").and_then(Value::as_i64) {
                algorithms.push(algorithm as i32);
            }
        }
    }

    if algorithms.is_empty() {
        algorithms.push(wa::WEBAUTHN_COSE_ALGORITHM_ECDSA_P256_WITH_SHA256);
    }

    let mut excluded_ids: Vec<Vec<u8>> = Vec::new();

    if let Some(credentials) = options.get("excludeCredentials").and_then(Value::as_array) {
        for credential in credentials {
            if let Some(id) = credential.get("id").and_then(Value::as_str) {
                if let Ok(bytes) = base64::decode(id) {
                    excluded_ids.push(bytes);
                }
            }
        }
    }

    let relying_w = wide(relying_id);
    let relying_name_w = wide(relying_name);
    let user_name_w = wide(user_name);
    let display_w = wide(display);
    let hash_w = wide("SHA-256");
    let client_data = format!(
        "{{\"type\":\"webauthn.create\",\"challenge\":\"{challenge}\",\"origin\":\"https://{relying_id}\"}}"
    );
    let mut client_bytes = client_data.into_bytes();

    let relying_information = wa::WEBAUTHN_RP_ENTITY_INFORMATION {
        dwVersion: wa::WEBAUTHN_RP_ENTITY_INFORMATION_CURRENT_VERSION,
        pwszId: relying_w.as_ptr(),
        pwszName: relying_name_w.as_ptr(),
        pwszIcon: std::ptr::null(),
    };

    let user_information = wa::WEBAUTHN_USER_ENTITY_INFORMATION {
        dwVersion: wa::WEBAUTHN_USER_ENTITY_INFORMATION_CURRENT_VERSION,
        cbId: user_id.len() as u32,
        pbId: user_id.as_mut_ptr(),
        pwszName: user_name_w.as_ptr(),
        pwszIcon: std::ptr::null(),
        pwszDisplayName: display_w.as_ptr(),
    };

    let mut parameters: Vec<wa::WEBAUTHN_COSE_CREDENTIAL_PARAMETER> = algorithms
        .into_iter()
        .map(|algorithm| wa::WEBAUTHN_COSE_CREDENTIAL_PARAMETER {
            dwVersion: wa::WEBAUTHN_COSE_CREDENTIAL_PARAMETER_CURRENT_VERSION,
            pwszCredentialType: wa::WEBAUTHN_CREDENTIAL_TYPE_PUBLIC_KEY,
            lAlg: algorithm,
        })
        .collect();

    let cose = wa::WEBAUTHN_COSE_CREDENTIAL_PARAMETERS {
        cCredentialParameters: parameters.len() as u32,
        pCredentialParameters: parameters.as_mut_ptr(),
    };

    let client = wa::WEBAUTHN_CLIENT_DATA {
        dwVersion: wa::WEBAUTHN_CLIENT_DATA_CURRENT_VERSION,
        cbClientDataJSON: client_bytes.len() as u32,
        pbClientDataJSON: client_bytes.as_mut_ptr(),
        pwszHashAlgId: hash_w.as_ptr(),
    };

    let mut excluded: Vec<wa::WEBAUTHN_CREDENTIAL_EX> = excluded_ids
        .iter_mut()
        .map(|id| wa::WEBAUTHN_CREDENTIAL_EX {
            dwVersion: wa::WEBAUTHN_CREDENTIAL_EX_CURRENT_VERSION,
            cbId: id.len() as u32,
            pbId: id.as_mut_ptr(),
            pwszCredentialType: wa::WEBAUTHN_CREDENTIAL_TYPE_PUBLIC_KEY,
            dwTransports: 0,
        })
        .collect();

    let mut excluded_pointers: Vec<*mut wa::WEBAUTHN_CREDENTIAL_EX> = excluded
        .iter_mut()
        .map(|credential| credential as *mut wa::WEBAUTHN_CREDENTIAL_EX)
        .collect();

    let mut excluded_list = wa::WEBAUTHN_CREDENTIAL_LIST {
        cCredentials: excluded_pointers.len() as u32,
        ppCredentials: excluded_pointers.as_mut_ptr(),
    };

    let options = wa::WEBAUTHN_AUTHENTICATOR_MAKE_CREDENTIAL_OPTIONS {
        dwVersion: options_version(wa::WEBAUTHN_AUTHENTICATOR_MAKE_CREDENTIAL_OPTIONS_VERSION_7),
        dwTimeoutMilliseconds: timeout,
        CredentialList: empty_credentials(),
        Extensions: empty_extensions(),
        dwAuthenticatorAttachment: attachment_of(selection),
        bRequireResidentKey: resident_of(selection),
        dwUserVerificationRequirement: verification_of(selection),
        dwAttestationConveyancePreference: wa::WEBAUTHN_ATTESTATION_CONVEYANCE_PREFERENCE_NONE,
        dwFlags: 0,
        pCancellationId: std::ptr::null_mut(),
        pExcludeCredentialList: if excluded_pointers.is_empty() {
            std::ptr::null_mut()
        } else {
            &mut excluded_list
        },
        dwEnterpriseAttestation: 0,
        dwLargeBlobSupport: 0,
        bPreferResidentKey: 0,
        bBrowserInPrivateMode: 0,
        bEnablePrf: 0,
        pLinkedDevice: std::ptr::null_mut(),
        cbJsonExt: 0,
        pbJsonExt: std::ptr::null_mut(),
    };

    let mut attestation: *mut wa::WEBAUTHN_CREDENTIAL_ATTESTATION = std::ptr::null_mut();

    let result = unsafe {
        wa::WebAuthNAuthenticatorMakeCredential(
            anchor(window),
            &relying_information,
            &user_information,
            &cose,
            &client,
            &options,
            &mut attestation,
        )
    };

    if result < 0 || attestation.is_null() {
        return Err(error_name(result));
    }

    let answer = unsafe {
        let attestation = &*attestation;
        let response = serde_json::json!({
            "id": base64::encode(slice(attestation.pbCredentialId, attestation.cbCredentialId)),
            "rawId": base64::encode(slice(attestation.pbCredentialId, attestation.cbCredentialId)),
            "type": "public-key",
            "authenticatorAttachment": attachment_name(attestation.dwUsedTransport),
            "clientExtensionResults": {},
            "response": {
                "clientDataJSON": base64::encode(&client_bytes),
                "attestationObject": base64::encode(slice(attestation.pbAttestationObject, attestation.cbAttestationObject)),
                "transports": transports_of(attestation.dwUsedTransport)
            }
        });

        wa::WebAuthNFreeCredentialAttestation(attestation);

        response.to_string()
    };

    Ok(answer)
}

/// Asserts a credential with the authenticator Windows selects, then answers the
/// `AuthenticationResponseJSON` the server verifies.
pub fn authenticate(options: &Value, window: isize) -> Result<String, String> {
    let relying_id = required_string(options, "rpId", "The request options")?;
    let challenge = required_string(options, "challenge", "The request options")?;
    let timeout = options
        .get("timeout")
        .and_then(Value::as_u64)
        .unwrap_or(120_000) as u32;

    let mut allowed_ids: Vec<Vec<u8>> = Vec::new();

    if let Some(credentials) = options.get("allowCredentials").and_then(Value::as_array) {
        for credential in credentials {
            if let Some(id) = credential.get("id").and_then(Value::as_str) {
                if let Ok(bytes) = base64::decode(id) {
                    allowed_ids.push(bytes);
                }
            }
        }
    }

    let relying_w = wide(relying_id);
    let hash_w = wide("SHA-256");
    let client_data = format!(
        "{{\"type\":\"webauthn.get\",\"challenge\":\"{challenge}\",\"origin\":\"https://{relying_id}\"}}"
    );
    let mut client_bytes = client_data.into_bytes();

    let client = wa::WEBAUTHN_CLIENT_DATA {
        dwVersion: wa::WEBAUTHN_CLIENT_DATA_CURRENT_VERSION,
        cbClientDataJSON: client_bytes.len() as u32,
        pbClientDataJSON: client_bytes.as_mut_ptr(),
        pwszHashAlgId: hash_w.as_ptr(),
    };

    let mut allowed: Vec<wa::WEBAUTHN_CREDENTIAL_EX> = allowed_ids
        .iter_mut()
        .map(|id| wa::WEBAUTHN_CREDENTIAL_EX {
            dwVersion: wa::WEBAUTHN_CREDENTIAL_EX_CURRENT_VERSION,
            cbId: id.len() as u32,
            pbId: id.as_mut_ptr(),
            pwszCredentialType: wa::WEBAUTHN_CREDENTIAL_TYPE_PUBLIC_KEY,
            dwTransports: 0,
        })
        .collect();

    let mut allowed_pointers: Vec<*mut wa::WEBAUTHN_CREDENTIAL_EX> = allowed
        .iter_mut()
        .map(|credential| credential as *mut wa::WEBAUTHN_CREDENTIAL_EX)
        .collect();

    let mut allowed_list = wa::WEBAUTHN_CREDENTIAL_LIST {
        cCredentials: allowed_pointers.len() as u32,
        ppCredentials: allowed_pointers.as_mut_ptr(),
    };

    let options = wa::WEBAUTHN_AUTHENTICATOR_GET_ASSERTION_OPTIONS {
        dwVersion: options_version(wa::WEBAUTHN_AUTHENTICATOR_GET_ASSERTION_OPTIONS_VERSION_7),
        dwTimeoutMilliseconds: timeout,
        CredentialList: empty_credentials(),
        Extensions: empty_extensions(),
        dwAuthenticatorAttachment: attachment_of(Some(options)),
        dwUserVerificationRequirement: verification_of(Some(options)),
        dwFlags: 0,
        pwszU2fAppId: std::ptr::null(),
        pbU2fAppId: std::ptr::null_mut(),
        pCancellationId: std::ptr::null_mut(),
        pAllowCredentialList: if allowed_pointers.is_empty() {
            std::ptr::null_mut()
        } else {
            &mut allowed_list
        },
        dwCredLargeBlobOperation: 0,
        cbCredLargeBlob: 0,
        pbCredLargeBlob: std::ptr::null_mut(),
        pHmacSecretSaltValues: std::ptr::null_mut(),
        bBrowserInPrivateMode: 0,
        pLinkedDevice: std::ptr::null_mut(),
        bAutoFill: 0,
        cbJsonExt: 0,
        pbJsonExt: std::ptr::null_mut(),
    };

    let mut assertion: *mut wa::WEBAUTHN_ASSERTION = std::ptr::null_mut();

    let result = unsafe {
        wa::WebAuthNAuthenticatorGetAssertion(
            anchor(window),
            relying_w.as_ptr(),
            &client,
            &options,
            &mut assertion,
        )
    };

    if result < 0 || assertion.is_null() {
        return Err(error_name(result));
    }

    let answer = unsafe {
        let assertion = &*assertion;
        let user_handle = slice(assertion.pbUserId, assertion.cbUserId);

        let mut response = serde_json::json!({
            "id": base64::encode(slice(assertion.Credential.pbId, assertion.Credential.cbId)),
            "rawId": base64::encode(slice(assertion.Credential.pbId, assertion.Credential.cbId)),
            "type": "public-key",
            "authenticatorAttachment": attachment_name(assertion.dwUsedTransport),
            "clientExtensionResults": {},
            "response": {
                "clientDataJSON": base64::encode(&client_bytes),
                "authenticatorData": base64::encode(slice(assertion.pbAuthenticatorData, assertion.cbAuthenticatorData)),
                "signature": base64::encode(slice(assertion.pbSignature, assertion.cbSignature))
            }
        });

        if !user_handle.is_empty() {
            response["response"]["userHandle"] =
                serde_json::Value::String(base64::encode(user_handle));
        }

        wa::WebAuthNFreeAssertion(assertion);

        response.to_string()
    };

    Ok(answer)
}
