# Q-L4 STATUS

| Field | Value |
|---|---|
| Work item | Q-L4 (WIN-007 F2/F3, V-1 Windows/Tauri local validation) |
| Implementation owner | Claude Local (CLI) |
| Responsible | Local lead (no subagent) |
| Working branch | local/q-l4-windows-tauri |
| Starting commit | 9251c12a212f1858dffc96963adb0c34e17c9a7a (origin/feature/batch-1-2-cloud) |
| Functional scope | readiness probe; WIN-007 F3 atomic origin write (+ Rust tests); WIN-007 F2 command capability restriction (as far as the ownership boundary allows; build.rs/app manifest is outside it: Cloud request); Windows/Tauri local validation run with existing assets (evidence only) |
| Shared-file reservations | src/desktop/src-tauri/src/lib.rs is SHARED with Q-L5 (local/q-l5-offline-drafts): Q-L5 adds only one line `mod draft_store;`; every other lib.rs change belongs to Q-L4. capabilities/default.json and src-tauri/src/** other than draft_store.rs: Q-L4 |
| Duplicate check | claude/win-007 (original WIN-007) is fully merged into the integration head; docs/review-win007 adds only a review record; the integration head still uses non-atomic std::fs::write (lib.rs line 37) and has no command ACL: F2/F3 not implemented anywhere |
| Start time (UTC) | 2026-12-17T00:10Z (probe); claim published 2026-12-17T00:14:36Z before any code commit |
| Status | ACTIVE |

## WIN-007 F3 (implemented)
* NEW `src/desktop/src-tauri/src/origin_store.rs` (std only): `write_atomic` = sibling temp file + `sync_all` + rename (+ directory fsync on unix); on any error the temp file is removed and the previous file is untouched. `lib.rs`: `mod origin_store;` and `set_backend_origin` uses it (the only lib.rs changes of Q-L4).
* Executed: standalone rustc test of the pure module on Windows (MSVC 14.44, rustc 1.100.1): copy `origin_store.rs` to `%TEMP%\hasm-q4`, `rustc.exe --edition 2021 --test origin_store.rs -o origin_store_tests.exe`, run: **6 passed, 0 failed**. The existing `backend_origin.rs` tests, same way: **3 passed, 0 failed** (no regression of the validation fail-safe).
* NOT VERIFIED: compilation of `lib.rs` inside the crate (cargo build impossible offline, Q-L4-2), runtime behaviour in the Tauri app.

## WIN-007 F2: Cloud request Q-L4-1 (build.rs outside the boundary); `capabilities/default.json` deliberately unchanged.
