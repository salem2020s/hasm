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
| Status | BLOCKED (2026-12-17T00:32:32Z): remaining steps need (a) Q-C9 merged to the integration branch (then validate its F2/F3), (b) owner act Q-L4-2 (cargo fetch + npm ci in src/desktop) for cargo test, tauri build --debug --no-bundle and the launch smoke. Everything runnable now is done (table below). |

## WIN-007 F2/F3: WITHDRAWN (duplicate of Cloud-owned Q-C9)
* The lead wrote `origin_store.rs` + a `lib.rs` change in commit f1033f963 (6 standalone rustc tests passed) BEFORE reading the updated queue (integration 60da3d3f2): Q-C9 (Cloud, claimed 2026-12-17T00:00Z, earlier than this claim) is the SOLE WRITER of `lib.rs`, `build.rs`, `capabilities/default.json`, `origin_store.rs`, and F2/F3 already exist on `claude/cloud-ops-1-e`. Per the ownership rules the Local copy is withdrawn by a follow-up commit (no history rewrite); the branch no longer changes any Rust source. Cloud: do NOT take f1033f963's Rust files; use Q-C9's.
* Q-L4 continues as validation/evidence only; after Q-C9 merges, Q-L4 validates its F2/F3 code.

## Validation run (evidence only; LOCAL EVIDENCE, not V-1/V-2/V-4 acceptance; Windows 11 owner host via WSL interop, not a clean VM)
| Step | Command | Result |
|---|---|---|
| test-setup-helpers.ps1 | copy scripts/windows-preview/*.ps1 to %TEMP%\hasm-q4-ps; `powershell.exe -NoProfile -ExecutionPolicy Bypass -File test-setup-helpers.ps1` (as windows-test-smoke.yml, PowerShell 5.1) | PASS exit 0 "all verdicts as expected" (q-l4/test-setup-helpers.txt) |
| test-upgrade-helpers.ps1 | same | PASS exit 0 "all 318 assertions as expected" |
| test-validators.ps1 | same | PASS exit 0 "6 accepted and 41 rejected inputs gave the expected verdict" |
| smoke-login.test.mjs | `node --test smoke-login.test.mjs` (Linux node 24.24.0; Windows node 26.15.0) | PASS 2/2 on both |
| backend_origin.rs tests | standalone `rustc.exe --edition 2021 --test backend_origin.rs` (std-only module, not a crate build) | 3 passed, 0 failed |
| cargo test (src-tauri) | n/a | NOT RUN: no cargo registry (Q-L4-2) |
| `npx tauri build --debug --no-bundle` | n/a | NOT RUN: Tauri CLI not installed, crates not fetched (Q-L4-2) |
| launch smoke of built exe | n/a | NOT RUN: no build |
| pwsh 7 variant | n/a | NOT RUN: only Windows PowerShell 5.1 present |

## Q-L4 follow-up claim (2026-12-17T00:54:24Z, Local lead)
Status: ACTIVE. Trigger: Q-C9 INTEGRATED @ a20b32979, src-tauri reservation released (queue 7c2809b3e). Scope: validate the integrated WIN-007 F2/F3 code (evidence only, no Rust edits). Start: merge of origin/feature/batch-1-2-cloud @ a1776a3f4567.

### Validation of the integrated Q-C9 WIN-007 F2/F3 (branch merged with the integration head a1776a3f4567; no Rust source edited by Q-L4)
| Check | Command | Result |
|---|---|---|
| F3 `origin_store.rs` (std only) | copy to %TEMP%\hasm-q4-c9; `rustc.exe --edition 2021 --test origin_store.rs`; run (Windows 11, rustc 1.100.1, MSVC 14.44) | 6 passed, 0 failed (create/replace without temp leftover, failed write keeps previous content, stale temp file neither blocks nor is touched, name-collision retry keeps the foreign file, unique suffixes, no-parent refusal) |
| `backend_origin.rs` (fail-safe validation) | same | 3 passed, 0 failed |
| F3 wiring | read `lib.rs` line 38 | `set_backend_origin` calls `origin_store::write_atomic` (replaces `std::fs::write`) |
| F2 | read `build.rs`, `capabilities/default.json` | app manifest lists exactly the two commands; `default` capability (windows: `main` only) grants `allow-get-backend-origin`, `allow-set-backend-origin`; `connect-src`/CSP untouched (tauri.conf.json not in the diff) |
| Code review (lead) | F3 write path | sync_all before rename; temp created with create_new (no clobbering); only own temp removed on error; directory fsync on unix only (Windows has no directory fsync: rename durability there relies on NTFS metadata journaling; acceptable, noted) |
| F2 effective at runtime / generated permission identifiers | needs a crate build | NOT VERIFIED (no cargo registry; Q-L4-2) |

Status: BLOCKED (2026-12-17T00:55:17Z): cargo test, `tauri build --debug --no-bundle` and the launch smoke still need owner act Q-L4-2 (`cargo fetch` in src\desktop\src-tauri and `npm ci` in src\desktop on Windows). Everything runnable is done.

## Owner-authorized Windows dependency setup and full validation (claim 2026-12-17T01:54:14Z)
Status: ACTIVE. Owner authorization 2026-12-17: `cargo fetch --locked`, `npm.cmd ci` in a dedicated Windows checkout, then cargo test, debug build without bundling, isolated launch smoke. Candidate: integration head 3d65f6bfafc2 (Q-L5 not integrated; its delivered head is compiled separately as read-only extra evidence). Evidence only, no source edits. Note: this claim was pushed after the run had started (no implementation edit was made at any time).

### Results (Windows 11 owner host via WSL interop; dedicated checkout %USERPROFILE%\hasm-q4-validate at 3d65f6bfafc2, no tracked file changed at any step (no manifest, lockfile or version change); the build leaves ONE untracked folder, `src/desktop/src-tauri/permissions/autogenerated/` (2 files generated by tauri-build from the F2 app manifest: the `allow-`/`deny-` permission definitions of the two commands; q-l4/generated-permissions.txt), neither committed nor git-ignored: Cloud request Q-L4-4; no elevation, nothing installed system-wide)
| Step | Command | Result | Evidence |
|---|---|---|---|
| Rust dependencies | `cargo fetch --locked` (src\desktop\src-tauri) | exit 0 | q-l4/cargo-fetch.txt |
| Desktop npm | `npm.cmd ci` (src\desktop) | exit 0, 2 packages | q-l4/npm-ci-desktop.txt |
| Frontend npm (needed by `beforeBuildCommand` `npm --prefix ../frontend run build`; same lockfile, CI runs it too) | `npm.cmd ci` (src\frontend) | exit 0, 107 packages | q-l4/npm-ci-frontend.txt |
| cargo test (crate build) | `cargo test --locked --offline` | **9 passed, 0 failed** (backend_origin 3, origin_store 6); build 3 min 56 s. The crate build ran `build.rs` with the F2 app manifest and validated `capabilities/default.json` (`allow-get-backend-origin`, `allow-set-backend-origin` resolve) | q-l4/cargo-test.txt |
| Debug build, no bundle (as desktop.yml) | `npx.cmd tauri build --debug --no-bundle` (CARGO_NET_OFFLINE=true) | exit 0 (76 s): frontend production build + `target\debug\hasm-desktop.exe` (13.3 MB); only the usual Vite >500 kB chunk warning | q-l4/tauri-build-debug.txt |
| Isolated launch smoke | launch-smoke.ps1 (isolated APPDATA/LOCALAPPDATA) | **PASS**: window title "HASM — حسم", first-run server-address dialog shown (Arabic RTL) | q-l4/launch-smoke.txt, launch-smoke-first-run-ar.png |
| Address submit through the dialog (runtime F2/F3) | UI Automation | NOT RUN: UIA blocks on the WebView2 window (2 attempts, then stopped) | q-l4/launch-smoke.txt |
| EXTRA: delivered Q-L5 head 6900fdb5d57c in the crate (read-only, separate worktree) | `cargo test --locked --offline` | **17 passed, 0 failed** (draft_store 8, origin_store 6, backend_origin 3): `mod draft_store;` compiles inside the crate | q-l4/cargo-test-q-l5-head.txt |

Statement of scope: LOCAL EVIDENCE on the owner's Windows 11 host (not a clean VM; not V-1/V-2/V-4 acceptance, OD-ENV-1). Full validation of the Rust tests, debug build and first-run launch: PASS. Not validated: runtime address submission + restart, a real loopback backend, the English locale screenshot, bundling/installer/signing (out of scope).

Status: DELIVERED (2026-12-17T01:54Z).


## Review correction (Cloud: user name in 9 files of a public repo; Q-L4 not merged)
Status: ACTIVE (2026-12-17T08:59:59Z, Local lead). Scope: merge the integration branch; replace local user paths (home directory, Windows profile path, WSL user name) in every docs/evidence/queue/** file with neutral placeholders (also in already integrated Q-L2/Q-L3/Q-L5/Q-L8 evidence, which carries the same pattern). History is not rewritten.
Result (2026-12-17T09:00:31Z): 18 files under docs/evidence/queue/ (Q-L2, Q-L3, Q-L4, Q-L5, Q-L8 evidence) now use `<home>`, `%USERPROFILE%`, `/mnt/c/Users/<user>` and `<user>` instead of the local account name; `grep -rIiE "\bsalem\b" docs/evidence/queue` returns nothing (the public GitHub owner handle is not a local path and is untouched elsewhere). Residual: earlier commits keep the old text (history is never rewritten). Status: DELIVERED.

## Correction (2026-12-17T09:54:47Z, Local lead): launch-smoke isolation claim
The launch smoke (`q-l4/launch-smoke.txt`) states that APPDATA/LOCALAPPDATA redirection kept the owner profile untouched. That is only partly true. Tauri resolves its data directories through the Windows known-folder API, which ignores those variables, and WebView2 wrote its profile to the real `%LOCALAPPDATA%\com.hasm.desktop\EBWebView` (created 2026-12-17T02:42). No roaming `com.hasm.desktop` folder exists, so no backend-origin file was written to the real profile, and `origin_file_created=False` was checked against the redirected path only. The folder was left in place. Future runs need real isolation (Cloud request Q-L16-5 on `local/q-l16-desktop-drafts`).
