# Q-L16 STATUS (items Q-L13 + Q-L16)

- Work items: Q-L13 (draft_store.rs hardening: long scope names, directory fsync, done-draft purge, put serialisation) and Q-L16 (six draft_store_* Tauri commands, registration, manifest and capability, Windows DPAPI Sealer)
- Implementation owner: Claude Local (CLI)
- Responsible agent: Local agent B (desktop product implementation)
- Working branch: local/q-l16-desktop-drafts
- Start commit: 8778874d3505 (origin/feature/batch-1-2-cloud)
- Start time UTC: 2026-12-17T09:03Z
- Status: ACTIVE
- Functional scope: `src/desktop/src-tauri/src/draft_store.rs`, new `draft_commands.rs` / `dpapi.rs`, `lib.rs`, `build.rs`, `capabilities/default.json`; `apps/web/src/desktop/drafts/tauriDraftStore.ts` (name/payload alignment only)
- Shared-file reservations: none outside the above; tauri.conf.json, Cargo.toml, Cargo.lock untouched; no UI, no strings, no shell wiring
