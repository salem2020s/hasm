# Q-C14 notes: Q-L5 offline drafts corrections (base local/q-l5-offline-drafts 6900fdb5)

Fixed (review q-l5-review-2026-12-17): M-1 TestSealer is `#[cfg(test)]` only (a non-test probe fails to compile); M-2 `maybeDelivered` freezes the payload from `start` until a definite server answer, `key_reused` outcome (`idempotency_key_reused` -> needs_review, payload stays frozen), `forkAsNew` gives a new id/key; M-3 `rebase` event (conflict with a reported server revision), `forkAsNew`, `isDiscardable`; L-1 draft id bound into the sealing context, case-insensitive id collision refused, stale `.tmp` removed by `list`.

Verification: vitest drafts 17 passed (15 + 2); standalone `rustc --test draft_store.rs` 11 passed (8 + 3). Each new test mutation-checked (fix reverted -> test fails). NOT VERIFIED: cargo build of the Tauri crate (gdk-3.0 missing), Windows/DPAPI.

Follow-ups (not done): directory fsync after rename; scope directory name can exceed 255 bytes for server URLs over about 110 chars (hash the scope name); no atomic compare-and-set in the store (caller read-modify-write); done drafts are never purged; the wiring slice must map server `idempotency_key_reused` to `key_reused`, `draft_conflict` to `conflict`, and call `rebase` only after the user reviewed the server version; Q-L5-STATUS.md Windows rustc claim reproduced on Linux only.
