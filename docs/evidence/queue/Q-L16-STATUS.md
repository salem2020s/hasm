# Q-L16 STATUS (items Q-L13 + Q-L16)

- Work items: Q-L13 (draft_store.rs hardening: long scope names, directory fsync, done-draft purge, put serialisation) and Q-L16 (six draft_store_* Tauri commands, registration, manifest and capability, Windows DPAPI Sealer)
- Implementation owner: Claude Local (CLI)
- Responsible agent: Local agent B (desktop product implementation)
- Working branch: local/q-l16-desktop-drafts
- Start commit: 8778874d3505 (origin/feature/batch-1-2-cloud)
- Start time UTC: 2026-12-17T09:03Z
- Status: DELIVERED
- Functional scope: `src/desktop/src-tauri/src/draft_store.rs`, new `draft_commands.rs` / `dpapi.rs`, `lib.rs`, `build.rs`, `capabilities/default.json`; `apps/web/src/desktop/drafts/tauriDraftStore.ts` (name/payload alignment only)
- Shared-file reservations: none outside the above; tauri.conf.json, Cargo.toml, Cargo.lock untouched; no UI, no strings, no shell wiring

## Delivered
- Q-L13 (`draft_store.rs`): over-long scope names (hex form above 128 bytes) become `h-<sha256 hex>` of the length-prefixed (server, company, user) (own std-only SHA-256, FIPS vectors tested; the hex form never starts with `h`, so no collision between forms); directory fsync after rename (Unix: error is Storage; Windows: best effort, attempted with FILE_FLAG_BACKUP_SEMANTICS, failure ignored); `done` flag byte in each sealed record plus `purge_done` with configurable retention (`with_done_retention`, default 30 days, `None` = never), only `done` and only older than retention, an unreadable record is kept; store-wide mutex over put/delete/wipe/wipe_others/purge closes the L-6 check-then-create race (also the shared `<id>.tmp`). Record format is now `[flags][draft bytes]` (nothing deployed: the store was never registered).
- Q-L16: `draft_commands.rs` (six async `#[tauri::command]`s over generic `op_*` functions, 4 MiB cap, error strings `scope|id|storage|seal|too_large|unavailable|NotFound`), `dpapi.rs` (`CryptProtectData`/`CryptUnprotectData`, CurrentUser, UI forbidden, entropy = record context, `extern "system"` + `#[link]`, no crate), non-Windows: uninhabited `ProdSealer`, state holds the construction error, every command answers `unavailable`; `lib.rs` setup manages the state with root `<app data dir>/drafts` and registers the commands; `build.rs` manifest + `capabilities/default.json` grants `allow-draft-store-*` to the main window only.
- Wire change (allowed alignment): scope is passed as three flat string arguments (`server`, `company`, `user`) instead of an object, because a serde derive would need a new direct crate; `put` also passes `done`. `tauriDraftStore.ts` and its test aligned (+1 test).

## Executed (real counts)
- Windows, `cargo test --locked --offline` in `src\desktop\src-tauri` of a `git archive` copy of the branch (`%USERPROFILE%\hasm-q16`, empty stub `dist`): 32 passed, 0 failed (draft_store 16, draft_commands 4, dpapi 3 incl. DPAPI round trip and wrong-entropy refusal, backend_origin 3, origin_store 6). The whole lib incl. the Tauri commands and the build script compiled offline. Standalone `rustc --edition 2021 --test draft_store.rs`: 16 passed.
- Mutation checks of draft_store.rs (each mutant fails exactly the named test): rotate constant (sha256_known_vectors), threshold raised (long_scope_names_...), directory sync removed (put_flushes_the_directory), purge ignoring the done flag (only_old_done_drafts_are_purged), purge ignoring age (same), store lock removed from put (concurrent_puts_of_case_variant_ids_admit_exactly_one).
- Frontend: `npm --prefix src/frontend/apps/web run test -- src/desktop/drafts`: 5 files, 112 passed. Typecheck (`npm --prefix src/frontend run typecheck`): `@hasm/web` and `@hasm/ui` clean; `@hasm/api-client` reports one error in `src/lw/ops/recurring.test.ts(4,19)` (unused `opsGate`), a file this item did not touch (pre-existing on the base); the e2e typecheck step did not run because of it.

## NOT RUN
- `tauri build` / running window / real IPC round trip (needs `npm ci`, not authorized here); DPAPI under another user or machine; non-Windows compile of `draft_commands.rs` (no Rust toolchain on Linux; the non-Windows `ProdSealer` branch is source-only, its test `no_production_store_off_windows` not executed); mutation checks for dpapi.rs and draft_commands.rs (only draft_store.rs mutants were run).
- Cloud requests: see `CLOUD-REQUESTS.md` section Q-L16 (Opus security review, shell wiring, tauri build, TS engine code mapping).

## Lead validation (2026-12-17T09:54:33Z; native Windows, exact head ae8cda1820a3)
- `cargo test --locked --offline`: 32 passed, 0 failed (`q-l16/lead-windows-cargo-test.txt`).
- `npx tauri build --debug --no-bundle`: exit 0 (`q-l16/lead-tauri-build-debug.txt`).
- Launch smoke: PASS (app starts, commands registered, state created in setup); real IPC round trip NOT RUN (shell wiring is Codex-owned) (`q-l16/lead-launch-smoke.txt`).
- Isolation finding: the earlier APPDATA/LOCALAPPDATA redirection does not isolate Tauri or WebView2 (see the smoke file); request Q-L16-5.
