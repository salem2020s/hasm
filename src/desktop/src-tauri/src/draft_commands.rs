//! The six `draft_store_*` Tauri commands (Q-L16) over the sealed draft store. Thin wrappers of generic `op_*` functions (unit-tested with the
//! test sealer); the commands are listed in the app manifest (`build.rs`) and granted to the main window only (`capabilities/default.json`).
//!
//! Wire shapes (match `apps/web/src/desktop/drafts/tauriDraftStore.ts`): the scope is passed as three flat string arguments `server`, `company`,
//! `user` (no serde derive, so no extra crate); record bytes as `number[]`; errors are the plain strings `scope`, `id`, `storage`, `seal`,
//! `too_large`, `unavailable`, and the explicit `NotFound` for `draft_store_get` of a missing id (delete of a missing id is success).
//! The store root is `<app data dir>/drafts`. On non-Windows builds there is no production sealer: the state holds the construction error and
//! every command answers `unavailable` (fail closed); nothing is ever stored unsealed.

use crate::draft_store::{DraftError, DraftStore, Scope, Sealer};
use std::path::PathBuf;
use tauri::State;

/// Largest accepted draft record (a draft is one commercial document as JSON).
pub const MAX_DRAFT_BYTES: usize = 4 * 1024 * 1024;

#[cfg(windows)]
pub type ProdSealer = crate::dpapi::DpapiSealer;

/// No production sealer exists off Windows: this uninhabited type can never be constructed.
#[cfg(not(windows))]
pub enum ProdSealer {}

#[cfg(not(windows))]
impl Sealer for ProdSealer {
    fn seal(&self, _context: &[u8], _plain: &[u8]) -> Result<Vec<u8>, DraftError> {
        match *self {}
    }
    fn open(&self, _context: &[u8], _sealed: &[u8]) -> Result<Vec<u8>, DraftError> {
        match *self {}
    }
}

/// The production store, or the reason it is unavailable (fails closed).
pub fn production_store(root: PathBuf) -> Result<DraftStore<ProdSealer>, &'static str> {
    #[cfg(windows)]
    {
        Ok(DraftStore::new(root, crate::dpapi::DpapiSealer))
    }
    #[cfg(not(windows))]
    {
        let _ = root;
        Err("draft store requires the Windows DPAPI sealer; unavailable on this platform")
    }
}

pub struct DraftState<S: Sealer> {
    store: Result<DraftStore<S>, &'static str>,
}

impl<S: Sealer> DraftState<S> {
    pub fn new(store: Result<DraftStore<S>, &'static str>) -> Self {
        Self { store }
    }
    fn store(&self) -> Result<&DraftStore<S>, String> {
        self.store.as_ref().map_err(|_| "unavailable".to_string())
    }
}

fn code(e: DraftError) -> String {
    match e {
        DraftError::Scope => "scope",
        DraftError::Id => "id",
        DraftError::Storage => "storage",
        DraftError::Seal => "seal",
        DraftError::NotFound => "NotFound",
    }
    .to_string()
}

fn scope(server: String, company: String, user: String) -> Scope {
    Scope { server, company, user }
}

pub fn op_put<S: Sealer>(st: &DraftState<S>, sc: Scope, id: &str, data: &[u8], done: Option<bool>) -> Result<(), String> {
    if data.len() > MAX_DRAFT_BYTES {
        return Err("too_large".into());
    }
    st.store()?.put_with_state(&sc, id, data, done.unwrap_or(false)).map_err(code)
}

pub fn op_get<S: Sealer>(st: &DraftState<S>, sc: Scope, id: &str) -> Result<Vec<u8>, String> {
    st.store()?.get(&sc, id).map_err(code)
}

/// Lists the scope; expired `done` drafts are purged first (best effort, a purge failure never hides the list).
pub fn op_list<S: Sealer>(st: &DraftState<S>, sc: Scope) -> Result<Vec<String>, String> {
    let store = st.store()?;
    let _ = store.purge_done(&sc);
    store.list(&sc).map_err(code)
}

pub fn op_delete<S: Sealer>(st: &DraftState<S>, sc: Scope, id: &str) -> Result<(), String> {
    st.store()?.delete(&sc, id).map_err(code)
}

pub fn op_wipe<S: Sealer>(st: &DraftState<S>, sc: Scope) -> Result<(), String> {
    st.store()?.wipe(&sc).map_err(code)
}

pub fn op_wipe_others<S: Sealer>(st: &DraftState<S>, active: Scope) -> Result<(), String> {
    st.store()?.wipe_others(&active).map_err(code)
}

type Prod<'a> = State<'a, DraftState<ProdSealer>>;

#[tauri::command]
pub async fn draft_store_put(state: Prod<'_>, server: String, company: String, user: String, id: String, data: Vec<u8>, done: Option<bool>) -> Result<(), String> {
    op_put(&state, scope(server, company, user), &id, &data, done)
}

#[tauri::command]
pub async fn draft_store_get(state: Prod<'_>, server: String, company: String, user: String, id: String) -> Result<Vec<u8>, String> {
    op_get(&state, scope(server, company, user), &id)
}

#[tauri::command]
pub async fn draft_store_list(state: Prod<'_>, server: String, company: String, user: String) -> Result<Vec<String>, String> {
    op_list(&state, scope(server, company, user))
}

#[tauri::command]
pub async fn draft_store_delete(state: Prod<'_>, server: String, company: String, user: String, id: String) -> Result<(), String> {
    op_delete(&state, scope(server, company, user), &id)
}

#[tauri::command]
pub async fn draft_store_wipe(state: Prod<'_>, server: String, company: String, user: String) -> Result<(), String> {
    op_wipe(&state, scope(server, company, user))
}

/// User switch: removes every scope except the given active one.
#[tauri::command]
pub async fn draft_store_wipe_others(state: Prod<'_>, server: String, company: String, user: String) -> Result<(), String> {
    op_wipe_others(&state, scope(server, company, user))
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::draft_store::TestSealer;

    fn state(name: &str) -> (DraftState<TestSealer>, PathBuf) {
        let root = std::env::temp_dir().join(format!("hasm-cmd-test-{}-{name}", std::process::id()));
        let _ = std::fs::remove_dir_all(&root);
        (DraftState::new(Ok(DraftStore::new(root.clone(), TestSealer { key: b"k".to_vec() }))), root)
    }
    fn sc(u: &str) -> Scope {
        scope("https://s1".into(), "c1".into(), u.into())
    }

    #[test]
    fn six_operations_round_trip_with_explicit_not_found() {
        let (st, root) = state("rt");
        op_put(&st, sc("u1"), "d1", b"{\"a\":1}", None).unwrap();
        op_put(&st, sc("u1"), "d2", b"{}", Some(true)).unwrap();
        assert_eq!(op_get(&st, sc("u1"), "d1").unwrap(), b"{\"a\":1}");
        assert_eq!(op_list(&st, sc("u1")).unwrap(), vec!["d1", "d2"]);
        assert_eq!(op_get(&st, sc("u1"), "missing"), Err("NotFound".to_string()));
        op_delete(&st, sc("u1"), "d1").unwrap();
        op_delete(&st, sc("u1"), "d1").unwrap();
        op_put(&st, sc("u2"), "x1", b"y", None).unwrap();
        op_wipe_others(&st, sc("u2")).unwrap();
        assert!(op_list(&st, sc("u1")).unwrap().is_empty());
        assert_eq!(op_list(&st, sc("u2")).unwrap(), vec!["x1"]);
        op_wipe(&st, sc("u2")).unwrap();
        assert!(op_list(&st, sc("u2")).unwrap().is_empty());
        let _ = std::fs::remove_dir_all(root);
    }

    #[test]
    fn errors_map_to_stable_codes() {
        let (st, root) = state("err");
        assert_eq!(op_put(&st, sc("u1"), "../x", b"x", None), Err("id".to_string()));
        assert_eq!(op_put(&st, scope("".into(), "c".into(), "u".into()), "d1", b"x", None), Err("scope".to_string()));
        assert_eq!(op_put(&st, sc("u1"), "d1", &vec![0u8; MAX_DRAFT_BYTES + 1], None), Err("too_large".to_string()));
        op_put(&st, sc("u1"), "d1", b"x", None).unwrap();
        let other = DraftState::new(Ok(DraftStore::new(root.clone(), TestSealer { key: b"other".to_vec() })));
        assert_eq!(op_get(&other, sc("u1"), "d1"), Err("seal".to_string()));
        let _ = std::fs::remove_dir_all(root);
    }

    #[test]
    fn unavailable_store_fails_closed_for_every_command() {
        let st: DraftState<TestSealer> = DraftState::new(Err("no sealer"));
        let u = "unavailable".to_string();
        assert_eq!(op_put(&st, sc("u1"), "d1", b"x", None), Err(u.clone()));
        assert_eq!(op_get(&st, sc("u1"), "d1"), Err(u.clone()));
        assert_eq!(op_list(&st, sc("u1")), Err(u.clone()));
        assert_eq!(op_delete(&st, sc("u1"), "d1"), Err(u.clone()));
        assert_eq!(op_wipe(&st, sc("u1")), Err(u.clone()));
        assert_eq!(op_wipe_others(&st, sc("u1")), Err(u));
    }

    #[test]
    #[cfg(not(windows))]
    fn no_production_store_off_windows() {
        assert!(production_store(std::env::temp_dir()).is_err());
    }
    #[test]
    #[cfg(windows)]
    fn production_store_is_available_on_windows() {
        assert!(production_store(std::env::temp_dir().join("hasm-prod-store-test")).is_ok());
    }
}
