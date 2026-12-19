//! Windows production [`Sealer`]: DPAPI (`CryptProtectData` / `CryptUnprotectData`), `CurrentUser` scope (no `CRYPTPROTECT_LOCAL_MACHINE`), no UI.
//!
//! The key is derived and held by Windows for the signed-in user and never reaches this process or the disk. The record context (scope and draft id)
//! is passed as the optional entropy, so a blob copied to another scope or id, or opened by another user or machine, is refused by the OS itself.
//! No crate is added: the two functions are declared directly (`crypt32`, `kernel32`).

#![cfg(windows)]

use crate::draft_store::{DraftError, Sealer};
use std::ffi::c_void;
use std::ptr::{null, null_mut};

#[repr(C)]
struct DataBlob {
    cb_data: u32,
    pb_data: *mut u8,
}

const CRYPTPROTECT_UI_FORBIDDEN: u32 = 0x1;

#[link(name = "crypt32")]
extern "system" {
    fn CryptProtectData(
        data_in: *const DataBlob,
        description: *const u16,
        entropy: *const DataBlob,
        reserved: *mut c_void,
        prompt: *mut c_void,
        flags: u32,
        data_out: *mut DataBlob,
    ) -> i32;
    fn CryptUnprotectData(
        data_in: *const DataBlob,
        description: *mut *mut u16,
        entropy: *const DataBlob,
        reserved: *mut c_void,
        prompt: *mut c_void,
        flags: u32,
        data_out: *mut DataBlob,
    ) -> i32;
}

#[link(name = "kernel32")]
extern "system" {
    fn LocalFree(mem: *mut c_void) -> *mut c_void;
}

/// DPAPI sealer for the signed-in Windows user.
pub struct DpapiSealer;

fn blob(bytes: &[u8]) -> Result<DataBlob, DraftError> {
    Ok(DataBlob { cb_data: u32::try_from(bytes.len()).map_err(|_| DraftError::Seal)?, pb_data: bytes.as_ptr() as *mut u8 })
}

/// Copies the OS-allocated output and frees it.
unsafe fn take(out: DataBlob) -> Vec<u8> {
    let v = if out.pb_data.is_null() { Vec::new() } else { std::slice::from_raw_parts(out.pb_data, out.cb_data as usize).to_vec() };
    if !out.pb_data.is_null() {
        LocalFree(out.pb_data as *mut c_void);
    }
    v
}

impl Sealer for DpapiSealer {
    fn seal(&self, context: &[u8], plain: &[u8]) -> Result<Vec<u8>, DraftError> {
        if context.is_empty() {
            return Err(DraftError::Seal);
        }
        let (input, entropy) = (blob(plain)?, blob(context)?);
        let mut out = DataBlob { cb_data: 0, pb_data: null_mut() };
        // SAFETY: the blobs point into slices that outlive the call; the output blob is OS allocated and released by `take`.
        let ok = unsafe { CryptProtectData(&input, null(), &entropy, null_mut(), null_mut(), CRYPTPROTECT_UI_FORBIDDEN, &mut out) };
        if ok == 0 {
            return Err(DraftError::Seal);
        }
        Ok(unsafe { take(out) })
    }

    fn open(&self, context: &[u8], sealed: &[u8]) -> Result<Vec<u8>, DraftError> {
        if context.is_empty() || sealed.is_empty() {
            return Err(DraftError::Seal);
        }
        let (input, entropy) = (blob(sealed)?, blob(context)?);
        let mut out = DataBlob { cb_data: 0, pb_data: null_mut() };
        // SAFETY: as in `seal`; the description out-parameter is not requested.
        let ok = unsafe { CryptUnprotectData(&input, null_mut(), &entropy, null_mut(), null_mut(), CRYPTPROTECT_UI_FORBIDDEN, &mut out) };
        if ok == 0 {
            return Err(DraftError::Seal);
        }
        Ok(unsafe { take(out) })
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn round_trip_under_the_same_user() {
        let s = DpapiSealer;
        let sealed = s.seal(b"scope/d1", b"customer-name-ACME").unwrap();
        assert!(!String::from_utf8_lossy(&sealed).contains("ACME"));
        assert_eq!(s.open(b"scope/d1", &sealed).unwrap(), b"customer-name-ACME");
        // an empty payload round-trips as well
        let empty = s.seal(b"scope/d1", b"").unwrap();
        assert_eq!(s.open(b"scope/d1", &empty).unwrap(), b"");
    }

    #[test]
    fn wrong_entropy_tampering_and_empty_context_are_refused() {
        let s = DpapiSealer;
        let sealed = s.seal(b"scope/d1", b"payload").unwrap();
        assert_eq!(s.open(b"scope/d2", &sealed), Err(DraftError::Seal));
        let mut bad = sealed.clone();
        let last = bad.len() - 1;
        bad[last] ^= 1;
        assert_eq!(s.open(b"scope/d1", &bad), Err(DraftError::Seal));
        assert_eq!(s.open(b"scope/d1", b"not a blob"), Err(DraftError::Seal));
        assert_eq!(s.open(b"scope/d1", b""), Err(DraftError::Seal));
        assert_eq!(s.seal(b"", b"x"), Err(DraftError::Seal));
        assert_eq!(s.open(b"", &sealed), Err(DraftError::Seal));
    }

    #[test]
    fn works_as_the_store_sealer() {
        use crate::draft_store::{DraftStore, Scope};
        let root = std::env::temp_dir().join(format!("hasm-dpapi-test-{}", std::process::id()));
        let _ = std::fs::remove_dir_all(&root);
        let store = DraftStore::new(&root, DpapiSealer);
        let a = Scope { server: "https://s1".into(), company: "c1".into(), user: "u1".into() };
        store.put(&a, "d1", b"secret-draft").unwrap();
        let raw = std::fs::read(root.join(std::fs::read_dir(&root).unwrap().next().unwrap().unwrap().file_name()).join("d1.draft")).unwrap();
        assert!(!String::from_utf8_lossy(&raw).contains("secret-draft"));
        assert_eq!(store.get(&a, "d1").unwrap(), b"secret-draft");
        let _ = std::fs::remove_dir_all(&root);
    }
}
