const ALPHABET: &[u8; 64] = b"ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_";

/// Base64url without padding, the encoding WebAuthn speaks.
pub fn encode(bytes: &[u8]) -> String {
    let mut text = String::with_capacity((bytes.len() * 4).div_ceil(3));

    for chunk in bytes.chunks(3) {
        let first = chunk[0] as u32;
        let second = chunk.get(1).copied().unwrap_or(0) as u32;
        let third = chunk.get(2).copied().unwrap_or(0) as u32;
        let triple = (first << 16) | (second << 8) | third;

        text.push(ALPHABET[((triple >> 18) & 0x3f) as usize] as char);
        text.push(ALPHABET[((triple >> 12) & 0x3f) as usize] as char);

        if chunk.len() > 1 {
            text.push(ALPHABET[((triple >> 6) & 0x3f) as usize] as char);
        }

        if chunk.len() > 2 {
            text.push(ALPHABET[(triple & 0x3f) as usize] as char);
        }
    }

    text
}

/// Base64url back to bytes, accepting both the padded and the raw form.
pub fn decode(text: &str) -> Result<Vec<u8>, String> {
    let mut bytes = Vec::with_capacity(text.len() * 3 / 4);
    let mut buffer: u32 = 0;
    let mut bits = 0;

    for character in text.chars() {
        let value = match character {
            '=' => break,
            '-' | '+' => 62,
            '_' | '/' => 63,
            'A'..='Z' => character as u32 - 'A' as u32,
            'a'..='z' => character as u32 - 'a' as u32 + 26,
            '0'..='9' => character as u32 - '0' as u32 + 52,
            _ => {
                return Err(format!(
                    "Unexpected character in a base64url value: {character}"
                ))
            }
        };

        buffer = (buffer << 6) | value;
        bits += 6;

        if bits >= 8 {
            bits -= 8;
            bytes.push(((buffer >> bits) & 0xff) as u8);
        }
    }

    Ok(bytes)
}

#[cfg(test)]
mod tests {
    use super::{decode, encode};

    #[test]
    fn round_trip() {
        let value = b"\x01\x02\x03\x04\x05";
        assert_eq!(decode(&encode(value)).unwrap(), value);
    }

    #[test]
    fn known_value() {
        assert_eq!(encode(b"hello"), "aGVsbG8");
    }
}
