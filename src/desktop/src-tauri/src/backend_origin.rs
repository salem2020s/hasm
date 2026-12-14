//! Backend address rules of the desktop client (4.5 E10, Q-DSK-002). No Tauri types here, so the rules are unit-testable on their own.
//! The shared frontend validates and normalises first; the native layer refuses anything that is not already one normalised origin,
//! because the stored value becomes part of the window's `connect-src` policy and the frontend alone is never the security boundary.

/// The origin the build-time policy allows (see tauri.conf.json); replaced, not extended, once the user has chosen an address.
pub const BUILD_TIME_ORIGIN: &str = "https://localhost:7241";

fn is_loopback(host: &str) -> bool {
    host == "localhost" || host == "127.0.0.1" || host == "[::1]"
}

fn valid_host(host: &str) -> bool {
    if host == "[::1]" {
        return true;
    }
    !host.is_empty()
        && host.len() <= 253
        && !host.starts_with(['.', '-'])
        && !host.ends_with(['.', '-'])
        && host.chars().all(|c| c.is_ascii_lowercase() || c.is_ascii_digit() || c == '.' || c == '-')
}

/// Returns the origin when it is a normalised `https://host[:port]` (or `http://` for a loopback host): lower-case host, no credentials, path, query or fragment.
pub fn validate_origin(origin: &str) -> Result<&str, &'static str> {
    let (https, rest) = if let Some(r) = origin.strip_prefix("https://") {
        (true, r)
    } else if let Some(r) = origin.strip_prefix("http://") {
        (false, r)
    } else {
        return Err("scheme");
    };
    if rest.contains(['@', '/', '?', '#', '\\']) || rest.chars().any(|c| c.is_whitespace() || c.is_control() || !c.is_ascii()) {
        return Err("invalid");
    }
    let (host, port) = match rest.rsplit_once(':') {
        Some((h, p)) if !h.ends_with(':') && !(h == "[" || (h.starts_with('[') && !h.ends_with(']'))) => (h, Some(p)),
        _ => (rest, None),
    };
    if let Some(p) = port {
        match p.parse::<u32>() {
            Ok(n) if (1..=65535).contains(&n) && p.chars().all(|c| c.is_ascii_digit()) && !p.starts_with('0') => {}
            _ => return Err("invalid"),
        }
    }
    if !valid_host(host) {
        return Err("invalid");
    }
    if !https && !is_loopback(host) {
        return Err("scheme");
    }
    Ok(origin)
}

/// The window policy: the build-time one with its single backend origin replaced by the stored, validated origin.
pub fn policy_with_origin(build_policy: &str, origin: &str) -> String {
    build_policy.replace(BUILD_TIME_ORIGIN, origin)
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn accepts_normalised_origins() {
        for o in ["https://hasm.example.com", "https://hasm.example.com:8443", "http://localhost:5000", "http://127.0.0.1", "http://[::1]:5000"] {
            assert_eq!(validate_origin(o), Ok(o), "{o}");
        }
    }

    #[test]
    fn refuses_everything_else() {
        for o in [
            "", "hasm.example.com", "ftp://x.example.com", "http://hasm.example.com", "http://localhost.evil.com",
            "https://user:pw@hasm.example.com", "https://user@hasm.example.com", "https://hasm.example.com/", "https://hasm.example.com/api",
            "https://hasm.example.com?x=1", "https://hasm.example.com#x", "https://", "https://:443", "https://HASM.example.com",
            "https://hasm.example.com:0", "https://hasm.example.com:99999", "https://hasm.example.com:80a", "https://exa mple.com",
            "https://hasm.example.com\\x", "https://-bad.example.com", "https://hasm.example.com; script-src *", "https://*.example.com",
        ] {
            assert!(validate_origin(o).is_err(), "{o:?} must be refused");
        }
    }

    #[test]
    fn policy_replaces_the_build_origin_only() {
        let base = "default-src 'self'; connect-src 'self' ipc: https://localhost:7241";
        assert_eq!(policy_with_origin(base, "https://hasm.example.com"), "default-src 'self'; connect-src 'self' ipc: https://hasm.example.com");
    }
}
