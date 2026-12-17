//! Offline draft store (Phase 4.7 S3, Q-DSK-001). Pure std, no Tauri types, NOT registered as a command (the OS key provider is a later slice).
//!
//! Layout: `<root>/<scope>/<id>.draft`. `scope` is the hex encoding of (server, company, user), so a scope never collides with or escapes another.
//! Every record is sealed by a [`Sealer`] before it touches the disk. The sealing key is held by the provider (OS credential store in production)
//! and is NEVER written by this module. The scope is part of the sealed payload and re-checked on open, so a file copied between scopes is refused.
//! Records contain no tokens, passwords or licence data: the caller passes opaque draft bytes only.
//!
//! Security note: [`TestSealer`] is reversible obfuscation for unit tests ONLY and provides no confidentiality. The production provider is the
//! Windows DPAPI sealer (`dpapi.rs`); on other platforms no production sealer exists and the store cannot be constructed.
//!
//! Hardening (Q-L13): a scope whose hex directory name would exceed [`MAX_HEX_DIR_NAME`] bytes is named by the SHA-256 of its canonical encoding
//! (`h-<64 hex>`; the hex form only contains `[0-9a-f_]`, so the two forms can never collide); the directory is fsynced after the rename where the
//! platform supports it; `done` drafts are purged after a configurable retention (never any other state); writes are serialised by a store lock
//! (closes the check-then-create race of the case-insensitive id check; one lock per store, so also per scope; single app process assumed).
//! Each sealed record is `[flags byte][draft bytes]`; bit 0 of the flags marks a `done` draft, so the purge needs no knowledge of the payload format.

use std::fs;
use std::io::Write;
use std::path::{Path, PathBuf};
use std::sync::Mutex;
use std::time::Duration;

/// Longest hex scope directory name kept as is (NTFS allows 255 UTF-16 units per component; headroom is left for the root path).
const MAX_HEX_DIR_NAME: usize = 128;
/// Flag bit 0 of the record header: the draft reached the `done` state.
const FLAG_DONE: u8 = 1;
/// Default retention of `done` drafts.
pub const DEFAULT_DONE_RETENTION: Duration = Duration::from_secs(30 * 24 * 3600);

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
    hex_bytes(s.as_bytes())
}

fn hex_bytes(b: &[u8]) -> String {
    b.iter().map(|x| format!("{x:02x}")).collect()
}

/// SHA-256 (FIPS 180-4), std only: a collision-safe name for over-long scopes (no crate may be added).
fn sha256(data: &[u8]) -> [u8; 32] {
    const K: [u32; 64] = [
        0x428a2f98, 0x71374491, 0xb5c0fbcf, 0xe9b5dba5, 0x3956c25b, 0x59f111f1, 0x923f82a4, 0xab1c5ed5, 0xd807aa98, 0x12835b01, 0x243185be, 0x550c7dc3, 0x72be5d74, 0x80deb1fe,
        0x9bdc06a7, 0xc19bf174, 0xe49b69c1, 0xefbe4786, 0x0fc19dc6, 0x240ca1cc, 0x2de92c6f, 0x4a7484aa, 0x5cb0a9dc, 0x76f988da, 0x983e5152, 0xa831c66d, 0xb00327c8, 0xbf597fc7,
        0xc6e00bf3, 0xd5a79147, 0x06ca6351, 0x14292967, 0x27b70a85, 0x2e1b2138, 0x4d2c6dfc, 0x53380d13, 0x650a7354, 0x766a0abb, 0x81c2c92e, 0x92722c85, 0xa2bfe8a1, 0xa81a664b,
        0xc24b8b70, 0xc76c51a3, 0xd192e819, 0xd6990624, 0xf40e3585, 0x106aa070, 0x19a4c116, 0x1e376c08, 0x2748774c, 0x34b0bcb5, 0x391c0cb3, 0x4ed8aa4a, 0x5b9cca4f, 0x682e6ff3,
        0x748f82ee, 0x78a5636f, 0x84c87814, 0x8cc70208, 0x90befffa, 0xa4506ceb, 0xbef9a3f7, 0xc67178f2,
    ];
    let mut h: [u32; 8] = [0x6a09e667, 0xbb67ae85, 0x3c6ef372, 0xa54ff53a, 0x510e527f, 0x9b05688c, 0x1f83d9ab, 0x5be0cd19];
    let mut msg = data.to_vec();
    msg.push(0x80);
    while msg.len() % 64 != 56 {
        msg.push(0);
    }
    msg.extend_from_slice(&((data.len() as u64) * 8).to_be_bytes());
    for chunk in msg.chunks(64) {
        let mut w = [0u32; 64];
        for i in 0..16 {
            w[i] = u32::from_be_bytes([chunk[4 * i], chunk[4 * i + 1], chunk[4 * i + 2], chunk[4 * i + 3]]);
        }
        for i in 16..64 {
            let s0 = w[i - 15].rotate_right(7) ^ w[i - 15].rotate_right(18) ^ (w[i - 15] >> 3);
            let s1 = w[i - 2].rotate_right(17) ^ w[i - 2].rotate_right(19) ^ (w[i - 2] >> 10);
            w[i] = w[i - 16].wrapping_add(s0).wrapping_add(w[i - 7]).wrapping_add(s1);
        }
        let [mut a, mut b, mut c, mut d, mut e, mut f, mut g, mut hh] = h;
        for i in 0..64 {
            let s1 = e.rotate_right(6) ^ e.rotate_right(11) ^ e.rotate_right(25);
            let ch = (e & f) ^ (!e & g);
            let t1 = hh.wrapping_add(s1).wrapping_add(ch).wrapping_add(K[i]).wrapping_add(w[i]);
            let s0 = a.rotate_right(2) ^ a.rotate_right(13) ^ a.rotate_right(22);
            let maj = (a & b) ^ (a & c) ^ (b & c);
            let t2 = s0.wrapping_add(maj);
            hh = g;
            g = f;
            f = e;
            e = d.wrapping_add(t1);
            d = c;
            c = b;
            b = a;
            a = t1.wrapping_add(t2);
        }
        for (slot, v) in h.iter_mut().zip([a, b, c, d, e, f, g, hh]) {
            *slot = slot.wrapping_add(v);
        }
    }
    let mut out = [0u8; 32];
    for (i, v) in h.iter().enumerate() {
        out[4 * i..4 * i + 4].copy_from_slice(&v.to_be_bytes());
    }
    out
}

/// Flushes the directory entry of a just renamed record. Unix: failure is an error. Windows: opening a directory handle for flushing is not
/// supported on every volume, so it is attempted and a failure is ignored (best effort; NTFS journals the rename metadata).
fn sync_dir(dir: &Path) -> Result<(), DraftError> {
    #[cfg(test)]
    SYNC_DIR_CALLS.with(|c| c.set(c.get() + 1));
    #[cfg(unix)]
    {
        fs::File::open(dir).and_then(|d| d.sync_all()).map_err(|_| DraftError::Storage)
    }
    #[cfg(windows)]
    {
        use std::os::windows::fs::OpenOptionsExt;
        const FILE_FLAG_BACKUP_SEMANTICS: u32 = 0x0200_0000;
        let _ = fs::OpenOptions::new().write(true).custom_flags(FILE_FLAG_BACKUP_SEMANTICS).open(dir).and_then(|d| d.sync_all());
        Ok(())
    }
    #[cfg(not(any(unix, windows)))]
    {
        let _ = dir;
        Ok(())
    }
}

#[cfg(test)]
thread_local! {
    static SYNC_DIR_CALLS: std::cell::Cell<u32> = const { std::cell::Cell::new(0) };
}

impl Scope {
    fn valid(&self) -> bool {
        !self.server.is_empty() && !self.company.is_empty() && !self.user.is_empty()
    }
    fn dir_name(&self) -> String {
        let plain = format!("{}_{}_{}", hex(&self.server), hex(&self.company), hex(&self.user));
        if plain.len() <= MAX_HEX_DIR_NAME {
            return plain;
        }
        // length-prefixed parts: ("ab","c") and ("a","bc") hash differently
        let mut canon = Vec::new();
        for part in [&self.server, &self.company, &self.user] {
            canon.extend_from_slice(&(part.len() as u64).to_be_bytes());
            canon.extend_from_slice(part.as_bytes());
        }
        format!("h-{}", hex_bytes(&sha256(&canon)))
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
    /// Serialises every mutation (put, delete, wipe, purge).
    lock: Mutex<()>,
    /// `done` drafts older than this are removed by [`DraftStore::purge_done`]; `None` keeps them forever.
    done_retention: Option<Duration>,
}

impl<S: Sealer> DraftStore<S> {
    pub fn new(root: impl Into<PathBuf>, sealer: S) -> Self {
        Self { root: root.into(), sealer, lock: Mutex::new(()), done_retention: Some(DEFAULT_DONE_RETENTION) }
    }

    /// Configures the retention of `done` drafts (`None`: never purge).
    #[allow(dead_code)]
    pub fn with_done_retention(mut self, retention: Option<Duration>) -> Self {
        self.done_retention = retention;
        self
    }

    fn guard(&self) -> std::sync::MutexGuard<'_, ()> {
        self.lock.lock().unwrap_or_else(|poisoned| poisoned.into_inner())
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

    /// Atomic write of a draft that is not `done` (see [`DraftStore::put_with_state`]).
    #[allow(dead_code)]
    pub fn put(&self, scope: &Scope, id: &str, data: &[u8]) -> Result<(), DraftError> {
        self.put_with_state(scope, id, data, false)
    }

    /// Atomic write (temp file, fsync, rename, directory fsync): a crash leaves the old record or the new one, never a partial one.
    /// `done` marks a finished draft, eligible for [`DraftStore::purge_done`] once older than the retention.
    pub fn put_with_state(&self, scope: &Scope, id: &str, data: &[u8], done: bool) -> Result<(), DraftError> {
        let path = self.file(scope, id)?;
        let mut record = Vec::with_capacity(data.len() + 1);
        record.push(if done { FLAG_DONE } else { 0 });
        record.extend_from_slice(data);
        let sealed = self.sealer.seal(&scope.context(id), &record)?;
        let _guard = self.guard();
        let dir = path.parent().ok_or(DraftError::Storage)?;
        fs::create_dir_all(dir).map_err(|_| DraftError::Storage)?;
        // ids that differ only by case would collide on case-insensitive file systems (NTFS): refuse the second one on every platform
        // (check and create happen under the store lock, so two concurrent puts cannot both pass the check)
        if self.list(scope)?.iter().any(|existing| existing != id && existing.eq_ignore_ascii_case(id)) {
            return Err(DraftError::Id);
        }
        let tmp = path.with_extension("tmp");
        let mut f = fs::File::create(&tmp).map_err(|_| DraftError::Storage)?;
        f.write_all(&sealed).and_then(|_| f.sync_all()).map_err(|_| DraftError::Storage)?;
        drop(f);
        fs::rename(&tmp, &path).map_err(|_| DraftError::Storage)?;
        sync_dir(dir)
    }

    pub fn get(&self, scope: &Scope, id: &str) -> Result<Vec<u8>, DraftError> {
        let path = self.file(scope, id)?;
        let sealed = fs::read(&path).map_err(|e| if e.kind() == std::io::ErrorKind::NotFound { DraftError::NotFound } else { DraftError::Storage })?;
        let mut record = self.sealer.open(&scope.context(id), &sealed)?;
        if record.is_empty() {
            return Err(DraftError::Seal);
        }
        record.remove(0);
        Ok(record)
    }

    /// Removes `done` drafts of this scope older than the retention; every other state is never touched. A record that cannot be opened is kept.
    /// Returns the number removed.
    pub fn purge_done(&self, scope: &Scope) -> Result<usize, DraftError> {
        let Some(retention) = self.done_retention else { return Ok(0) };
        let _guard = self.guard();
        let mut removed = 0;
        for id in self.list(scope)? {
            let path = self.file(scope, &id)?;
            let old = fs::metadata(&path).and_then(|m| m.modified()).ok().and_then(|t| t.elapsed().ok()).map(|age| age >= retention).unwrap_or(false);
            if !old {
                continue;
            }
            let Ok(sealed) = fs::read(&path) else { continue };
            let Ok(record) = self.sealer.open(&scope.context(&id), &sealed) else { continue };
            if record.first().is_some_and(|flags| flags & FLAG_DONE != 0) && fs::remove_file(&path).is_ok() {
                removed += 1;
            }
        }
        Ok(removed)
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
        let path = self.file(scope, id)?;
        let _guard = self.guard();
        match fs::remove_file(path) {
            Ok(()) => Ok(()),
            Err(e) if e.kind() == std::io::ErrorKind::NotFound => Ok(()),
            Err(_) => Err(DraftError::Storage),
        }
    }

    pub fn wipe(&self, scope: &Scope) -> Result<(), DraftError> {
        let dir = self.scope_dir(scope)?;
        let _guard = self.guard();
        match fs::remove_dir_all(dir) {
            Ok(()) => Ok(()),
            Err(e) if e.kind() == std::io::ErrorKind::NotFound => Ok(()),
            Err(_) => Err(DraftError::Storage),
        }
    }

    /// User switch: removes every scope directory except the active one.
    pub fn wipe_others(&self, active: &Scope) -> Result<(), DraftError> {
        let keep = self.scope_dir(active)?;
        let _guard = self.guard();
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

    #[allow(dead_code)]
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

    fn age(path: &Path, secs: u64) {
        let f = fs::OpenOptions::new().write(true).open(path).unwrap();
        f.set_modified(std::time::SystemTime::now() - Duration::from_secs(secs)).unwrap();
    }

    #[test]
    fn sha256_known_vectors() {
        assert_eq!(hex_bytes(&sha256(b"")), "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855");
        assert_eq!(hex_bytes(&sha256(b"abc")), "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad");
        assert_eq!(
            hex_bytes(&sha256(b"abcdbcdecdefdefgefghfghighijhijkijkljklmklmnlmnomnopnopq")),
            "248d6a61d20638b8e5c026930c3e6039a33ce45964ff2167f6ecedd419db06c1"
        );
        // 64 bytes: padding spills into a second block
        assert_eq!(hex_bytes(&sha256(&[b'a'; 64])), "ffe054fe7ae0cb6dc65c3af9b61d5209f439851db43d0ba5997337df154668eb");
    }

    #[test]
    fn long_scope_names_are_hashed_and_short_ones_unchanged() {
        let s = store("long", b"k1");
        let short = scope("u1");
        assert_eq!(short.dir_name(), format!("{}_{}_{}", hex("https://s1"), hex("c1"), hex("u1")));
        let long_a = Scope { server: format!("https://{}.example.com", "a".repeat(200)), company: "c1".into(), user: "u1".into() };
        let long_b = Scope { server: format!("https://{}.example.com", "b".repeat(200)), company: "c1".into(), user: "u1".into() };
        assert!(long_a.dir_name().len() <= 255 && long_a.dir_name().starts_with("h-") && long_a.dir_name().len() == 66);
        assert_ne!(long_a.dir_name(), long_b.dir_name());
        assert_eq!(long_a.dir_name(), long_a.clone().dir_name());
        s.put(&long_a, "d1", b"x").unwrap();
        assert_eq!(s.get(&long_a, "d1").unwrap(), b"x");
        assert!(s.list(&long_b).unwrap().is_empty());
        // the hex form never starts with "h-", so a hashed name cannot equal a plain one
        assert!(!short.dir_name().starts_with('h'));
        // part boundaries are part of the hash: moving a character between fields changes the name
        let c = Scope { server: "x".repeat(150), company: "ab".into(), user: "c".into() };
        let d = Scope { server: "x".repeat(150), company: "a".into(), user: "bc".into() };
        assert_ne!(c.dir_name(), d.dir_name());
        let _ = fs::remove_dir_all(s.root());
    }

    #[test]
    fn put_flushes_the_directory() {
        let s = store("fsync", b"k1");
        let before = SYNC_DIR_CALLS.with(|c| c.get());
        s.put(&scope("u1"), "d1", b"x").unwrap();
        assert_eq!(SYNC_DIR_CALLS.with(|c| c.get()), before + 1);
        #[cfg(unix)]
        {
            assert!(sync_dir(&s.root().join(scope("u1").dir_name())).is_ok());
            assert_eq!(sync_dir(&s.root().join("missing-dir")), Err(DraftError::Storage));
        }
        let _ = fs::remove_dir_all(s.root());
    }

    #[test]
    fn only_old_done_drafts_are_purged() {
        let s = store("purge", b"k1").with_done_retention(Some(Duration::from_secs(3600)));
        let a = scope("u1");
        let dir = s.root().join(a.dir_name());
        s.put_with_state(&a, "old-done", b"1", true).unwrap();
        s.put_with_state(&a, "new-done", b"2", true).unwrap();
        s.put_with_state(&a, "old-pending", b"3", false).unwrap();
        s.put(&a, "old-corrupt", b"4").unwrap();
        fs::write(dir.join("old-corrupt.draft"), b"garbage").unwrap();
        for id in ["old-done", "old-pending", "old-corrupt"] {
            age(&dir.join(format!("{id}.draft")), 7200);
        }
        assert_eq!(s.purge_done(&a).unwrap(), 1);
        assert_eq!(s.list(&a).unwrap(), vec!["new-done", "old-corrupt", "old-pending"]);
        // the flag byte is not part of the returned draft
        assert_eq!(s.get(&a, "new-done").unwrap(), b"2");
        assert_eq!(s.get(&a, "old-pending").unwrap(), b"3");
        // retention None: nothing is ever purged
        let keep = store("purge-none", b"k1").with_done_retention(None);
        keep.put_with_state(&a, "d1", b"x", true).unwrap();
        age(&keep.root().join(a.dir_name()).join("d1.draft"), 10_000_000);
        assert_eq!(keep.purge_done(&a).unwrap(), 0);
        assert_eq!(keep.list(&a).unwrap(), vec!["d1"]);
        let _ = fs::remove_dir_all(s.root());
        let _ = fs::remove_dir_all(keep.root());
    }

    #[test]
    fn concurrent_puts_of_case_variant_ids_admit_exactly_one() {
        use std::sync::{Arc, Barrier};
        for round in 0..40 {
            let s = Arc::new(store(&format!("race{round}"), b"k1"));
            let a = scope("u1");
            let barrier = Arc::new(Barrier::new(2));
            let handles: Vec<_> = ["Ab-1", "aB-1"]
                .into_iter()
                .map(|id| {
                    let (s, a, b) = (Arc::clone(&s), a.clone(), Arc::clone(&barrier));
                    std::thread::spawn(move || {
                        b.wait();
                        s.put(&a, id, id.as_bytes())
                    })
                })
                .collect();
            let results: Vec<_> = handles.into_iter().map(|h| h.join().unwrap()).collect();
            assert_eq!(results.iter().filter(|r| r.is_ok()).count(), 1, "round {round}: {results:?}");
            assert_eq!(s.list(&a).unwrap().len(), 1);
            let _ = fs::remove_dir_all(s.root());
        }
    }
}
