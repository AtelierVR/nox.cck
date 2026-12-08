use crate::base64;
use ciborium::value::{Integer, Value as Cbor};
use ctap_hid_fido2::fidokey::make_credential::make_credential_params::{
    Attestation, CredentialSupportedKeyType,
};
use ctap_hid_fido2::fidokey::{GetAssertionArgsBuilder, MakeCredentialArgsBuilder};
use ctap_hid_fido2::public_key_credential_user_entity::PublicKeyCredentialUserEntity;
use ctap_hid_fido2::{Cfg, FidoKeyHid, FidoKeyHidFactory};
use serde_json::{json, Value};

fn text<'a>(value: &'a Value, path: &[&str]) -> Option<&'a str> {
    let mut current = value;

    for key in path {
        current = current.get(key)?;
    }

    current.as_str()
}

/// The client data the authenticator signs: the crate hashes the bytes it is given, so the document goes in as-is.
fn client_data(kind: &str, challenge: &str, relying_id: &str) -> String {
    format!("{{\"type\":\"webauthn.{kind}\",\"challenge\":\"{challenge}\",\"origin\":\"https://{relying_id}\"}}")
}

fn device() -> Result<FidoKeyHid, String> {
    FidoKeyHidFactory::create(&Cfg::init().with_enable_log(false))
        .map_err(|error| format!("No FIDO2 authenticator answered: {error}"))
}

/// The attestation object the server verifies, rebuilt from the fields the crate parsed out of the device answer.
fn attestation_object(attestation: &Attestation) -> Vec<u8> {
    let mut statement = Vec::new();

    if attestation.attstmt_alg != 0 {
        statement.push((
            Cbor::Text("alg".to_owned()),
            Cbor::Integer(Integer::from(attestation.attstmt_alg as i64)),
        ));
    }

    if !attestation.attstmt_sig.is_empty() {
        statement.push((
            Cbor::Text("sig".to_owned()),
            Cbor::Bytes(attestation.attstmt_sig.clone()),
        ));
    }

    if !attestation.attstmt_x5c.is_empty() {
        statement.push((
            Cbor::Text("x5c".to_owned()),
            Cbor::Array(
                attestation
                    .attstmt_x5c
                    .iter()
                    .cloned()
                    .map(Cbor::Bytes)
                    .collect(),
            ),
        ));
    }

    let object = Cbor::Map(vec![
        (
            Cbor::Text("fmt".to_owned()),
            Cbor::Text(attestation.fmt.clone()),
        ),
        (Cbor::Text("attStmt".to_owned()), Cbor::Map(statement)),
        (
            Cbor::Text("authData".to_owned()),
            Cbor::Bytes(attestation.auth_data.clone()),
        ),
    ]);

    let mut bytes = Vec::new();

    ciborium::ser::into_writer(&object, &mut bytes).unwrap_or_default();

    bytes
}

/// Registers a credential on the security key the machine holds, then answers the
/// `RegistrationResponseJSON` the server verifies.
pub fn register(options: &Value, pin: Option<&str>) -> Result<String, String> {
    let relying_id =
        text(options, &["rp", "id"]).ok_or("The creation options have no relying party.")?;
    let challenge =
        text(options, &["challenge"]).ok_or("The creation options have no challenge.")?;
    let user_id =
        base64::decode(text(options, &["user", "id"]).ok_or("The user has no identifier.")?)?;
    let user_name = text(options, &["user", "name"]).unwrap_or_default();
    let display = text(options, &["user", "displayName"]).unwrap_or(user_name);

    let document = client_data("create", challenge, relying_id);

    let user = PublicKeyCredentialUserEntity::new(Some(&user_id), Some(user_name), Some(display));

    let mut builder = MakeCredentialArgsBuilder::new(relying_id, document.as_bytes())
        .key_type(CredentialSupportedKeyType::Ecdsa256)
        .user_entity(&user);

    let selection = options.get("authenticatorSelection");

    let resident = selection
        .and_then(|value| value.get("residentKey"))
        .and_then(Value::as_str)
        == Some("required")
        || selection
            .and_then(|value| value.get("requireResidentKey"))
            .and_then(Value::as_bool)
            .unwrap_or(false);

    if resident {
        builder = builder.resident_key();
    }

    if let Some(credentials) = options.get("excludeCredentials").and_then(Value::as_array) {
        for credential in credentials {
            if let Some(id) = credential.get("id").and_then(Value::as_str) {
                if let Ok(bytes) = base64::decode(id) {
                    builder = builder.exclude_authenticator(&bytes);
                }
            }
        }
    }

    builder = match pin {
        Some(pin) => builder.pin(pin),
        None => builder.without_pin_and_uv(),
    };

    let attestation = device()?
        .make_credential_with_args(&builder.build())
        .map_err(|error| format!("The authenticator refused the registration: {error}"))?;

    let credential_id = base64::encode(&attestation.credential_descriptor.id);
    let object = base64::encode(&attestation_object(&attestation));

    Ok(json!({
        "id": credential_id,
        "rawId": credential_id,
        "type": "public-key",
        "authenticatorAttachment": "cross-platform",
        "clientExtensionResults": {},
        "response": {
            "clientDataJSON": base64::encode(document.as_bytes()),
            "attestationObject": object,
            "transports": ["usb"]
        }
    })
    .to_string())
}

/// Asserts a credential with the security key the machine holds, then answers the
/// `AuthenticationResponseJSON` the server verifies.
pub fn authenticate(options: &Value, pin: Option<&str>) -> Result<String, String> {
    let relying_id =
        text(options, &["rpId"]).ok_or("The request options have no relying party.")?;
    let challenge =
        text(options, &["challenge"]).ok_or("The request options have no challenge.")?;

    let document = client_data("get", challenge, relying_id);

    let mut builder = GetAssertionArgsBuilder::new(relying_id, document.as_bytes());

    if let Some(credentials) = options.get("allowCredentials").and_then(Value::as_array) {
        for credential in credentials {
            if let Some(id) = credential.get("id").and_then(Value::as_str) {
                if let Ok(bytes) = base64::decode(id) {
                    builder = builder.add_credential_id(&bytes);
                }
            }
        }
    }

    builder = match pin {
        Some(pin) => builder.pin(pin),
        None => builder.without_pin_and_uv(),
    };

    let assertions = device()?
        .get_assertion_with_args(&builder.build())
        .map_err(|error| format!("The authenticator refused the assertion: {error}"))?;

    let assertion = assertions
        .first()
        .ok_or("The authenticator returned no assertion.")?;

    let credential_id = base64::encode(&assertion.credential_id);
    let mut answer = json!({
        "id": credential_id,
        "rawId": credential_id,
        "type": "public-key",
        "authenticatorAttachment": "cross-platform",
        "clientExtensionResults": {},
        "response": {
            "clientDataJSON": base64::encode(document.as_bytes()),
            "authenticatorData": base64::encode(&assertion.auth_data),
            "signature": base64::encode(&assertion.signature)
        }
    });

    if !assertion.user.id.is_empty() {
        answer["response"]["userHandle"] = Value::String(base64::encode(&assertion.user.id));
    }

    Ok(answer.to_string())
}
