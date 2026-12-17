# Q-C14 notes: Q-L5 offline drafts corrections (base local/q-l5-offline-drafts 6900fdb5)

Fixed (review q-l5-review-2026-12-17): M-1 TestSealer is `#[cfg(test)]` only (a non-test probe fails to compile); M-2 `maybeDelivered` freezes the payload from `start` until a definite server answer, `key_reused` outcome (`idempotency_key_reused` -> needs_review, payload stays frozen), `forkAsNew` gives a new id/key; M-3 `rebase` event (conflict with a reported server revision), `forkAsNew`, `isDiscardable`; L-1 draft id bound into the sealing context, case-insensitive id collision refused, stale `.tmp` removed by `list`.

Verification: vitest drafts 17 passed (15 + 2); standalone `rustc --test draft_store.rs` 11 passed (8 + 3). Each new test mutation-checked (fix reverted -> test fails). NOT VERIFIED: cargo build of the Tauri crate (gdk-3.0 missing), Windows/DPAPI.

Follow-ups (not done): directory fsync after rename; scope directory name can exceed 255 bytes for server URLs over about 110 chars (hash the scope name); no atomic compare-and-set in the store (caller read-modify-write); done drafts are never purged; the wiring slice must map server `idempotency_key_reused` to `key_reused`, `draft_conflict` to `conflict`, and call `rebase` only after the user reviewed the server version; Q-L5-STATUS.md Windows rustc claim reproduced on Linux only.

## Delta review follow-up (lead, 2026-12-17)
- M-4 (list deleted a concurrent put's live temp file) fixed by the lead at 13a9abcf4a01: only temps older than 600 s are removed; new fresh-temp assertion fails when the age check is removed (rustc --test: 11 pass, mutant 10 pass 1 fail). The M-4 fix itself was not independently re-reviewed (about 20 lines, mutation-tested).
- Follow-ups for the Tauri/TS adapter wiring slice (Q-L10 / Cloud): L-4 `forkAsNew` drops documentId/baseRevision (a fork of a server-draft edit becomes a create: warn or offer discard); L-5 `edit` of a conflict draft clears currentRevision so rebase is no longer possible, a `failed` after start keeps maybeDelivered (fork only); L-6 case check is check-then-create without a lock.

## Q-L10 intake (lead, 2026-12-17; review q-l10-draft-sync-review-2026-12-17, APPROVE)
- Medium (open, Cloud, before activation): `TauriDraftStore` command names `draft_store_put/get/list/delete/wipe/wipe_others` are NOT registered in the Rust `invoke_handler` (only `get_backend_origin`, `set_backend_origin`); names, payload shapes and NotFound handling are an unverified proposal (Cloud request Q-L10-1). Needs the wiring slice with the Tauri build (NOT VERIFIED here: cargo crate).
- Low (open): no test pins the backoff cap (mutation `maxMs*100` survives); a network failure on the dry-run validate leaves `maybeDelivered=true` (conservative); eslint config absent.

## Q-L12 intake (lead, 2026-12-17; review q-l12-admin-guides-review-2026-12-17, APPROVE, documentation only)
- Open Low (Cloud): `docs/admin-guide/cli-reference.md` contradicts the source on exit codes for `backup-retention-apply` and the closed commands and on `identity-tag` (exit 0, `--operator` required); the new guides follow the source (Cloud requests Q-L12-1, Q-L12-2); correct `cli-reference.md` against source.
- Open: independent Arabic editorial review (Q-L12-3) not done; no human sign-off is claimed. Arabic administrative terms mostly outside the glossary.
