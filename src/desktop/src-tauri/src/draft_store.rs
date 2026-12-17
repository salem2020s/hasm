//! Offline draft store (Phase 4.7 S3, Q-DSK-001). Pure std, no Tauri types, NOT registered as a command (the OS key provider is a later slice).
//!
//! Layout: `<root>/<scope>/<id>.draft`. `scope` is the hex encoding of (server, company, user), so a scope never collides with or escapes another.
//! Every record is sealed by a [`Sealer`] before it touches the disk. The sealing key is held by the provider (OS credential store in production)
//! and is NEVER written by this module. The scope is part of the sealed payload and re-checked on open, so a file copied between scopes is refused.
//! Records contain no tokens, passwords or licence data: the caller passes opaque draft bytes only.
//!
//! Security note: [`TestSealer`] is reversible obfuscation for unit tests ONLY and provides no confidentiality. The Windows provider (DPAPI) is not
//! implemented here; until it exists nothing may construct a [`DraftStore`] in production code.

#![allow(dead_code)] // not registered as a command yet (OS key provider is a later slice)

use std::fs;
use std::io::Write;
use std::path::{Path, PathBuf};
use std::time::Duration;

/// A temp file younger than this may belong to a put in progress and is never removed.
const STALE_TMP_AGE: Duration = Duration::from_secs(600);

/// The identity a store is scoped to. All parts must be non-empty.
#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Scope {
    pub server: String,
    pub company: String,
    pub user: String,
}

#[derive(Debug, PartialEq, Eq)]
pub enum DraftError {
    Scope,
    Id,
    Storage,
    Seal,
    NotFound,
}

/// Authenticated sealing of one record. Implementations: the OS provider (key from the credential store, never exported) and [`TestSealer`].
pub trait Sealer {
    /// Encrypts and authenticates `plain`; `context` (the scope key) is bound into the result.
    fn seal(&self, context: &[u8], plain: &[u8]) -> Result<Vec<u8>, DraftError>;
    /// Reverses `seal`; any tampering or context mismatch returns `Err(DraftError::Seal)`.
    fn open(&self, context: &[u8], sealed: &[u8]) -> Result<Vec<u8>, DraftError>;
}

fn hex(s: &str) -> String {
    s.bytes().map(|b| format!("{b:02x}")).collect()
}

impl Scope {
    fn valid(&self) -> bool {
        !self.server.is_empty() && !self.company.is_empty() && !self.user.is_empty()
    }
    fn dir_name(&self) -> String {
        format!("{}_{}_{}", hex(&self.server), hex(&self.company), hex(&self.user))
    }
    /// Sealing context for one record: scope and draft id, so a file renamed or copied to another id or scope is refused on open.
    fn context(&self, id: &str) -> Vec<u8> {
        format!("{}/{}", self.dir_name(), id).into_bytes()
    }
}

/// Draft ids are client generated (uuid-like); only `[A-Za-z0-9-]`, at most 64 characters, so an id can never form a path.
fn valid_id(id: &str) -> bool {
    !id.is_empty() && id.len() <= 64 && id.bytes().all(|b| b.is_ascii_alphanumeric() || b == b'-')
}

pub struct DraftStore<S: Sealer> {
    root: PathBuf,
    sealer: S,
}

impl<S: Sealer> DraftStore<S> {
    pub fn new(root: impl Into<PathBuf>, sealer: S) -> Self {
        Self { root: root.into(), sealer }
    }

    fn scope_dir(&self, scope: &Scope) -> Result<PathBuf, DraftError> {
        if !scope.valid() {
            return Err(DraftError::Scope);
        }
        Ok(self.root.join(scope.dir_name()))
    }

    fn file(&self, scope: &Scope, id: &str) -> Result<PathBuf, DraftError> {
        if !valid_id(id) {
            return Err(DraftError::Id);
        }
        Ok(self.scope_dir(scope)?.join(format!("{id}.draft")))
    }

    /// Atomic write (temp file, fsync, rename): a crash leaves the old record or the new one, never a partial one.
    pub fn put(&self, scope: &Scope, id: &str, data: &[u8]) -> Result<(), DraftError> {
        let path = self.file(scope, id)?;
        let sealed = self.sealer.seal(&scope.context(id), data)?;
        fs::create_dir_all(path.parent().ok_or(DraftError::Storage)?).map_err(|_| DraftError::Storage)?;
        // ids that differ only by case would collide on case-insensitive file systems (NTFS): refuse the second one on every platform
        if self.list(scope)?.iter().any(|existing| existing != id && existing.eq_ignore_ascii_case(id)) {
            return Err(DraftError::Id);
        }
        let tmp = path.with_extension("tmp");
        let mut f = fs::File::create(&tmp).map_err(|_| DraftError::Storage)?;
        f.write_all(&sealed).and_then(|_| f.sync_all()).map_err(|_| DraftError::Storage)?;
        drop(f);
        fs::rename(&tmp, &path).map_err(|_| DraftError::Storage)
    }

    pub fn get(&self, scope: &Scope, id: &str) -> Result<Vec<u8>, DraftError> {
        let path = self.file(scope, id)?;
        let sealed = fs::read(&path).map_err(|e| if e.kind() == std::io::ErrorKind::NotFound { DraftError::NotFound } else { DraftError::Storage })?;
        self.sealer.open(&scope.context(id), &sealed)
    }

    /// Ids of this scope, sorted. Other scopes are never visible.
    pub fn list(&self, scope: &Scope) -> Result<Vec<String>, DraftError> {
        let dir = self.scope_dir(scope)?;
        let mut ids = Vec::new();
        let entries = match fs::read_dir(&dir) {
            Ok(e) => e,
            Err(e) if e.kind() == std::io::ErrorKind::NotFound => return Ok(ids),
            Err(_) => return Err(DraftError::Storage),
        };
        for entry in entries.flatten() {
            let name = entry.file_name().to_string_lossy().into_owned();
            // leftover temp file of a crashed put: never a valid record. Only temps older than STALE_TMP_AGE are removed, so the
            // live temp of a concurrent put (which also calls list for its case check) is never deleted (best effort)
            if name.ends_with(".tmp") {
                let old = entry.metadata().and_then(|m| m.modified()).ok().and_then(|t| t.elapsed().ok()).map(|age| age >= STALE_TMP_AGE).unwrap_or(false);
                if old {
                    let _ = fs::remove_file(entry.path());
                }
                continue;
            }
            if let Some(id) = name.strip_suffix(".draft") {
                if valid_id(id) {
                    ids.push(id.to_owned());
                }
            }
        }
        ids.sort();
        Ok(ids)
    }

    pub fn delete(&self, scope: &Scope, id: &str) -> Result<(), DraftError> {
        match fs::remove_file(self.file(scope, id)?) {
            Ok(()) => Ok(()),
            Err(e) if e.kind() == std::io::ErrorKind::NotFound => Ok(()),
            Err(_) => Err(DraftError::Storage),
        }
    }

    pub fn wipe(&self, scope: &Scope) -> Result<(), DraftError> {
        match fs::remove_dir_all(self.scope_dir(scope)?) {
            Ok(()) => Ok(()),
            Err(e) if e.kind() == std::io::ErrorKind::NotFound => Ok(()),
            Err(_) => Err(DraftError::Storage),
        }
    }

    /// User switch: removes every scope directory except the active one.
    pub fn wipe_others(&self, active: &Scope) -> Result<(), DraftError> {
        let keep = self.scope_dir(active)?;
        let entries = match fs::read_dir(&self.root) {
            Ok(e) => e,
            Err(e) if e.kind() == std::io::ErrorKind::NotFound => return Ok(()),
            Err(_) => return Err(DraftError::Storage),
        };
        for entry in entries.flatten() {
            let path = entry.path();
            if path != keep && path.is_dir() {
                fs::remove_dir_all(&path).map_err(|_| DraftError::Storage)?;
            }
        }
        Ok(())
    }

    pub fn root(&self) -> &Path {
        &self.root
    }
}

/// TEST ONLY (compiled only under `cfg(test)`, so production code cannot construct a store with it): keyed XOR stream plus a checksum.
/// Gives tamper and context detection for tests, no confidentiality.
#[cfg(test)]
pub struct TestSealer {
    pub key: Vec<u8>,
}

#[cfg(test)]
impl TestSealer {
    fn stream(&self, context: &[u8], data: &[u8]) -> Vec<u8> {
        data.iter().enumerate().map(|(i, b)| b ^ self.key[i % self.key.len()] ^ context[i % context.len()]).collect()
    }
    fn tag(&self, context: &[u8], body: &[u8]) -> u64 {
        let mut h: u64 = 0xcbf29ce484222325;
        for b in self.key.iter().chain(context).chain(body) {
            h = (h ^ u64::from(*b)).wrapping_mul(0x100000001b3);
        }
        h
    }
}

#[cfg(test)]
impl Sealer for TestSealer {
    fn seal(&self, context: &[u8], plain: &[u8]) -> Result<Vec<u8>, DraftError> {
        if self.key.is_empty() || context.is_empty() {
            return Err(DraftError::Seal);
        }
        let mut out = self.stream(context, plain);
        out.extend_from_slice(&self.tag(context, &out).to_le_bytes());
        Ok(out)
    }
    fn open(&self, context: &[u8], sealed: &[u8]) -> Result<Vec<u8>, DraftError> {
        if self.key.is_empty() || context.is_empty() || sealed.len() < 8 {
            return Err(DraftError::Seal);
        }
        let (body, tag) = sealed.split_at(sealed.len() - 8);
        if tag != self.tag(context, body).to_le_bytes() {
            return Err(DraftError::Seal);
        }
        Ok(self.stream(context, body))
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    fn scope(u: &str) -> Scope {
        Scope { server: "https://s1".into(), company: "c1".into(), user: u.into() }
    }
    fn store(name: &str, key: &[u8]) -> DraftStore<TestSealer> {
        let root = std::env::temp_dir().join(format!("hasm-draft-test-{}-{name}", std::process::id()));
        let _ = fs::remove_dir_all(&root);
        DraftStore::new(root, TestSealer { key: key.to_vec() })
    }

    #[test]
    fn put_get_list_delete_round_trip() {
        let s = store("rt", b"k1");
        let a = scope("u1");
        s.put(&a, "d2", b"{\"n\":2}").unwrap();
        s.put(&a, "d1", b"{\"n\":1}").unwrap();
        assert_eq!(s.get(&a, "d1").unwrap(), b"{\"n\":1}");
        assert_eq!(s.list(&a).unwrap(), vec!["d1", "d2"]);
        s.delete(&a, "d1").unwrap();
        s.delete(&a, "d1").unwrap();
        assert_eq!(s.get(&a, "d1"), Err(DraftError::NotFound));
        let _ = fs::remove_dir_all(s.root());
    }

    #[test]
    fn plaintext_and_key_never_on_disk() {
        let s = store("disk", b"secret-key-bytes");
        let a = scope("u1");
        s.put(&a, "d1", b"customer-name-ACME").unwrap();
        let raw = fs::read(s.root().join(a.dir_name()).join("d1.draft")).unwrap();
        let text = String::from_utf8_lossy(&raw).into_owned();
        assert!(!text.contains("ACME"));
        assert!(!text.contains("secret-key-bytes"));
        for e in fs::read_dir(s.root().join(a.dir_name())).unwrap() {
            assert!(!e.unwrap().file_name().to_string_lossy().ends_with(".tmp"));
        }
        let _ = fs::remove_dir_all(s.root());
    }

    #[test]
    fn scopes_are_isolated() {
        let s = store("iso", b"k1");
        let (a, b) = (scope("u1"), scope("u2"));
        s.put(&a, "d1", b"x").unwrap();
        assert_eq!(s.get(&b, "d1"), Err(DraftError::NotFound));
        assert!(s.list(&b).unwrap().is_empty());
        let other_company = Scope { company: "c2".into(), ..a.clone() };
        let other_server = Scope { server: "https://s2".into(), ..a.clone() };
        assert!(s.list(&other_company).unwrap().is_empty());
        assert!(s.list(&other_server).unwrap().is_empty());
        let _ = fs::remove_dir_all(s.root());
    }

    #[test]
    fn file_copied_between_scopes_is_refused() {
        let s = store("copy", b"k1");
        let (a, b) = (scope("u1"), scope("u2"));
        s.put(&a, "d1", b"x").unwrap();
        fs::create_dir_all(s.root().join(b.dir_name())).unwrap();
        fs::copy(s.root().join(a.dir_name()).join("d1.draft"), s.root().join(b.dir_name()).join("d1.draft")).unwrap();
        assert_eq!(s.get(&b, "d1"), Err(DraftError::Seal));
        let _ = fs::remove_dir_all(s.root());
    }

    #[test]
    fn wrong_key_and_tampering_are_refused() {
        let s = store("tamper", b"k1");
        let a = scope("u1");
        s.put(&a, "d1", b"payload").unwrap();
        let other = DraftStore::new(s.root(), TestSealer { key: b"k2".to_vec() });
        assert_eq!(other.get(&a, "d1"), Err(DraftError::Seal));
        let path = s.root().join(a.dir_name()).join("d1.draft");
        let mut raw = fs::read(&path).unwrap();
        raw[0] ^= 1;
        fs::write(&path, raw).unwrap();
        assert_eq!(s.get(&a, "d1"), Err(DraftError::Seal));
        fs::write(&path, b"abc").unwrap();
        assert_eq!(s.get(&a, "d1"), Err(DraftError::Seal));
        let _ = fs::remove_dir_all(s.root());
    }

    #[test]
    fn wipe_and_user_switch() {
        let s = store("wipe", b"k1");
        let (a, b) = (scope("u1"), scope("u2"));
        s.put(&a, "d1", b"x").unwrap();
        s.put(&b, "d2", b"y").unwrap();
        s.wipe_others(&b).unwrap();
        assert!(s.list(&a).unwrap().is_empty());
        assert_eq!(s.list(&b).unwrap(), vec!["d2"]);
        s.wipe(&b).unwrap();
        s.wipe(&b).unwrap();
        assert!(s.list(&b).unwrap().is_empty());
        let _ = fs::remove_dir_all(s.root());
    }

    #[test]
    fn bad_scope_and_ids_are_refused() {
        let s = store("bad", b"k1");
        let empty = Scope { server: "".into(), company: "c".into(), user: "u".into() };
        assert_eq!(s.put(&empty, "d1", b"x"), Err(DraftError::Scope));
        for id in ["", "../x", "a/b", "a\\b", "a.b", &"x".repeat(65)] {
            assert_eq!(s.put(&scope("u1"), id, b"x"), Err(DraftError::Id), "{id}");
        }
        assert!(!s.root().exists() || fs::read_dir(s.root()).unwrap().next().is_none());
        let _ = fs::remove_dir_all(s.root());
    }

    #[test]
    fn scope_encoding_cannot_collide() {
        let s = store("coll", b"k1");
        let a = Scope { server: "a_b".into(), company: "c".into(), user: "u".into() };
        let b = Scope { server: "a".into(), company: "b_c".into(), user: "u".into() };
        assert_ne!(a.dir_name(), b.dir_name());
        s.put(&a, "d1", b"x").unwrap();
        assert!(s.list(&b).unwrap().is_empty());
        let _ = fs::remove_dir_all(s.root());
    }

    #[test]
    fn file_renamed_to_another_id_is_refused() {
        let s = store("rename", b"k1");
        let a = scope("u1");
        s.put(&a, "d1", b"x").unwrap();
        let dir = s.root().join(a.dir_name());
        fs::rename(dir.join("d1.draft"), dir.join("d2.draft")).unwrap();
        assert_eq!(s.get(&a, "d2"), Err(DraftError::Seal));
        let _ = fs::remove_dir_all(s.root());
    }

    #[test]
    fn ids_differing_only_by_case_are_refused() {
        let s = store("case", b"k1");
        let a = scope("u1");
        s.put(&a, "Ab-1", b"x").unwrap();
        assert_eq!(s.put(&a, "ab-1", b"y"), Err(DraftError::Id));
        s.put(&a, "Ab-1", b"z").unwrap();
        assert_eq!(s.get(&a, "Ab-1").unwrap(), b"z");
        let _ = fs::remove_dir_all(s.root());
    }

    #[test]
    fn only_stale_tmp_files_are_cleaned_by_list() {
        let s = store("tmp", b"k1");
        let a = scope("u1");
        s.put(&a, "d1", b"x").unwrap();
        let stale = s.root().join(a.dir_name()).join("d9.tmp");
        fs::write(&stale, b"partial").unwrap();
        let f = fs::OpenOptions::new().write(true).open(&stale).unwrap();
        f.set_modified(std::time::SystemTime::now() - Duration::from_secs(3600)).unwrap();
        drop(f);
        // a fresh temp (a put in progress) must survive the same list call
        let fresh = s.root().join(a.dir_name()).join("d8.tmp");
        fs::write(&fresh, b"in progress").unwrap();
        assert_eq!(s.list(&a).unwrap(), vec!["d1"]);
        assert!(!stale.exists());
        assert!(fresh.exists(), "a live temp of a concurrent put must not be deleted");
        let _ = fs::remove_dir_all(s.root());
    }
}
