# MASTER-05 preparation, PART B: frontend, desktop (Tauri 2), installer/packaging, Windows and frontend/E2E testing

Analysis only (documentation). Author: Cloud analysis subagent (Sonnet 5.5). Base analysed: `origin/feature/batch-1-2-cloud` @ `3318aadd2` (fetched 2026-12-16). Branch `claude/lb-master-05-prep-b`. Nothing was built, run or executed: every statement is read-only source evidence (file paths in `SOURCE-CHECKS.md`); anything about WSL, Windows, Chromium, Rust or PostgreSQL behaviour is NOT VERIFIED unless the source says it was run. Companion files: `REJECTED.md` (rejected items with exact blocker), `SOURCE-CHECKS.md`. Part A (backend) is written by another agent; boundaries are marked "BOUNDARY".

## 0. Plain answer

1. The FRONTEND screen scope that is startable on approved designs is nearly exhausted by what already exists plus MASTER-04. `REGISTERED_SCREENS` is still empty, the READY-FOR-LOCAL set of `docs/strategy/v4/CLOUD-V4-FULL-PHASE-RECONCILIATION-2026-12-15.md` s8.2 is delivered (Lw16: 11 report folders; Lw26: allocation-panel, bank-workbench (read), print-library, recurring-runs, report-designs; Lw27: cheque-due-alerts) or assigned to MASTER-04 (aggregation page, Screen A). Every other remaining screen is a DERIVED design (G1 OPEN, DESIGN-GAP-INVENTORY rows 2-4, 6-18, 21-29), so under the standing rule "Local implements only approved designs" it is HELD until Cloud records a per-screen clearance (section 4 lists them as CONDITIONAL, not in the committed package).
2. The committed Part B package therefore is not frontend-screen-heavy. It is six workstreams across desktop/Tauri, Linux/Windows packaging and real-backend E2E (section 2): about **70-130 agent-hours (mid ~100), including the readiness probe**, plus a **conditional** screen block of about **125-185 h** that becomes startable only on recorded clearance. No task was manufactured; the sizes follow the inventory rates (T-DSK-002/003 15 h, T-WIN-007 8 h, T-LNX 6-20 h, T-QA-001 49 h) and the MASTER-04 analysis rates.
3. Honest limit: several items can only produce LOCAL EVIDENCE (WSL Ubuntu is a real Linux, but not the owner's acceptance Linux server; the dev Windows host is not a clean Windows 11 VM). Native Windows/Tauri acceptance stays NOT VERIFIED (D-626, owner VM).

## 1. Execution environment: verified versus NOT VERIFIED

| Capability | Status | Source |
|---|---|---|
| WSL2 Ubuntu-24.04, PostgreSQL 16, .NET SDK 10.0.116, Node 24.24.0, Python 3.12.3, Windows interop | owner-reported VERIFIED (2026-12-13, d17bdfe1) | `docs/LOCAL-SDK-WINDOWS-EVIDENCE.md` l.6 |
| Frontend `npm run typecheck|build|test` in WSL | NOT VERIFIED here (not run); commands exist: `src/frontend/package.json` | package.json |
| Real-backend E2E runner `scripts/e2e-fullstack/run.sh` (isolated cluster, private namespace) and harness fixture roles | exists; WSL execution NOT VERIFIED; workflow has no spec-count pin (grep of `e2e-fullstack.yml` found none) | `scripts/e2e-fullstack/run.sh`, `docs/strategy/v4/V4-E2E-TEST-ROLES-2026-12-15.md` |
| Playwright browsers (Chromium) in WSL | NOT VERIFIED | MASTER-04 analysis s11 |
| Rust/Cargo/Tauri on Windows via interop | NOT VERIFIED (stated by the owner as available; no evidence file). Hosted `desktop-build` job builds `tauri build --debug --no-bundle` on windows-latest | `.github/workflows/desktop.yml`; `docs/VERIFICATION-BACKLOG.md` V-1 ("local `cargo check` could not run in the cloud sandbox: no GTK/webkit") |
| Tauri build on Linux/WSL | NOT VERIFIED (needs webkit2gtk-4.1 dev libraries) | V-1 |
| `systemd` inside WSL | NOT VERIFIED (distro setting) | none |
| Windows code signing | owner-reserved (T-UPD-001, Q-UPD-002), never Local | OWNER-DECISIONS-2026-12-16 row OD-COMM-1 |
| Geometry/visual baselines, `qa:screens`, design fidelity (G1) | Cloud-only: baselines are protected pins, fidelity is Cloud/Opus | CLAUDE.md design governance; `docs/strategy/design/README.md` |

First action of the Part B lead is a READINESS PROBE (one commit, `docs/evidence/lb-master-05/part-b-probe/`): record versions and a pass/fail of `npm ci`, typecheck, vitest on `apps/web`, `playwright --version` + one smoke project, `cargo --version` (Linux and `cargo.exe`), `tauri --version`, `systemctl is-system-running`, `scripts/e2e-fullstack/run.sh` dry start. Anything failing downgrades the dependent workstream to PARTIAL and Cloud runs the exact head.

## 2. Committed workstreams

Legend: DEP-M4 = dependency on MASTER-04 (P-M4-1..3, branch `local/cli-master-04`, allowlist `docs/local-worker/v4/LW-V4-ALLOWLIST.txt`). Effort = agent-hours, ESTIMATE, range about -35/+60 percent.

| Id | Workstream | Effort h | DEP-M4 | Cloud pre-conditions (blocking) | Status |
|---|---|---|---|---|---|
| B1-1 | Real-backend E2E for mapped routes not covered by MASTER-04 (print API, standard templates, entity lookup, report discovery, migration template download, gated 501 routes: allocation write, cheque write) | 14-26 | YES: same fixtures/naming and `api-client/lw` transport; start after M4 specs exist so no spec overlaps; base on M4 head | allowlist for `e2e-lwv3-*.spec.ts` continuation; harness allowlist (`fixture-permissions.mjs`) extension for any code not yet allowlisted (existing file, Cloud) | READY after M4 |
| B2-1 | WIN-007 follow-ups F2 (command-level capability manifest for `get/set_backend_origin`) and F3 (atomic temp-file + rename write), with Rust tests | 5-9 | NO | Cloud assigns `src/desktop/src-tauri/**` (Tauri host code is Claude-owned, COORDINATION (d)); F2 touches `capabilities/` + `build.rs`: security change, Cloud security review | READY on assignment |
| B2-2 | Phase 4.7 S3/S4 client foundation, NON-VISUAL: `DraftStore` interface + in-memory fake (TS), Rust secure-store command surface with key-provider trait, sync state machine and queue logic (pure), tests | 14-28 | NO | Cloud decides Rust dependency set (`Cargo.lock` change; DPAPI/credential-store crate; needs network at fetch: NOT VERIFIED), reviews `offline-drafts.md` (DRAFT by Local, REQUEST-001) and assigns `src/desktop/**`; no UI strings until a design exists | READY on assignment |
| B2-3 | Windows/Tauri LOCAL validation run through WSL interop: `cargo test`, `tauri build --debug --no-bundle`, PowerShell test scripts, launch smoke against a loopback backend; evidence file only | 6-12 | NO | none (docs only); executes existing scripts, edits none | READY after probe; result is LOCAL EVIDENCE |
| B3-1 | Linux server package validated on real Linux (WSL): build package, install layout, `check-postgres.sh`, unit verify, nginx template syntax, API health smoke on loopback PG; fix defects; intake of the code-safe LW-V3 `scripts/linux` delta | 10-18 | NO | Cloud re-reserves `scripts/linux/**`, `deploy/linux/**`, `docs/runbooks/linux/**` (today LW-BATCH1/LW-V3 rows (l)); decides V3 delta intake | READY on reservation; result is LOCAL EVIDENCE |
| B3-2 | Windows OS-slice ports for the merged installer executors: `IInstallFileSystem`, `IAclApplier`, `IServiceController`, `IInstallJournal` (handle-based, create-new, no reparse traversal) with unit tests and a guarded Windows integration test | 20-36 | NO | Cloud merges `claude/lw-m12-installer` (2521a5fe, 4 commits ahead, installer exemption patch sha256 `fb900110...ee86e` AUTHORIZED, owner-applied `ci-change-approved` label at merge); reserve `Installer/Execution/**` ports; BOUNDARY with Part A | CONDITIONAL on that merge |
| **Total committed** | | **69-129** (B1-1 14-26, B2 25-49, B3 30-54) | | | mid about 100 |

(Probe, evidence index and Cloud requests, about 4-8 h, are inside the stream estimates.)

### 2.1 B1-1 Real-backend E2E extension
Features: API-level specs (like `e2e-017`, V4 recipe): 401/403-before-400/200-shape/gated states for: print API (`MapHasmPrintApi`: `POST /{documentType}/{documentId}/print`, template list/get, check), print standard templates (`MapPrintStandardTemplateEndpoints`), entity lookup (`MapEntityLookupEndpoints`, N-4b, `docs/api-contracts/entity-lookup.md`), report discovery (`MapReportDiscoveryEndpoints`, merged by m3-wiring `b02a69cec`), migration templates download (`MapMigrationTemplateEndpoints`, `GET /company/data-migration/templates[/{code}]`), cheque write and allocation write 501 gates (`MapChequeWriteEndpoints`, `MapAllocationEndpoints`, "answers 501 while the write gate is closed").
Source verification: all `app.Map*` calls read in `src/backend/Hasm.Api/Program.cs` l.154-219; contract files exist in `docs/api-contracts/`. Permission fact: R19 standard templates needs `company.printtemplates.design`, NOT allowlisted in `harness/fixture-permissions.mjs` (V4-E2E-TEST-ROLES table): that route can only be covered with a Cloud allowlist addition (existing harness file, owner Cloud/Codex: `src/frontend/e2e-fullstack/harness/*` read-only for Local).
File scope: NEW `src/frontend/e2e-fullstack/specs/e2e-lwv3-print-and-lookup.spec.ts`, `e2e-lwv3-discovery-and-migration-templates.spec.ts`, `e2e-lwv3-write-gates.spec.ts` (titles prefixed `E2E-LWV3-` so the v4 suite filter picks them up); NEW `docs/evidence/lb-master-05/b1/**`. No existing file edited.
Conflicts: M4 owns `e2e-lwv3-*` names it created (four report specs, operations); choose distinct names (above). Dual ownership of the allowlist glob means M5 specs must be added to the M5 allowlist explicitly.
Acceptance: executed equals expected, zero skipped, each denied/gated case asserted as the documented status (403 for default admin on no-preset routes is the EXPECTED result, 501 stays 501); no spec asserts undocumented behaviour; state restored; failures that are product defects are reported with route and code, never worked around; evidence lists run command, environment versions, exact head.
Validation (WSL): `npm --prefix src/frontend run typecheck`, `scripts/e2e-fullstack/run.sh` (or `hasm-e2e v4`) for the new files, `tools/verify/check-qa.js` read-only run. Cloud-only: hosted `e2e-fullstack` check on the exact head.

### 2.2 B2-1 WIN-007 follow-ups
Source: `docs/strategy/WIN-007-FOLLOWUPS.md` (F1 machine-wide option B: installer-dependent, NOT in scope; F2 capability/ACL restriction; F3 non-atomic write) and `src/desktop/src-tauri/src/lib.rs` (`std::fs::write(&file, &origin)` is the non-atomic write; handler registers both commands with no per-command permission), `capabilities/default.json` (only `core:default`, `core:window:allow-destroy`).
File scope: EXISTING `src/desktop/src-tauri/src/lib.rs`, `build.rs`, `capabilities/default.json`, `backend_origin.rs` tests (Tauri host: Cloud-owned, assignment required); NEW test module for the write. Do NOT touch `tauri.conf.json` CSP.
Acceptance: temp-file + atomic rename with fsync; truncated/partial file still fails validation and re-asks (existing fail-safe); app manifest restricts the two commands to the `main` window; Rust unit tests for the write path and validation; no widening of `connect-src`.
Validation: `cargo test` (Linux target for pure modules if libs allow; otherwise `cargo.exe` through interop: NOT VERIFIED), `npm --prefix src/frontend run test` for `backendAddress*.test.*`; Cloud: hosted `desktop-build`, security review.

### 2.3 B2-2 Offline drafts client foundation (4.7 S3/S4, non-visual)
Source: `docs/PHASE-4.7.md` slices S3/S4 ("Tauri adapter: secure store interface ... in-memory fake for Web/tests; shared React logic: queue, state machine pending/syncing/conflict/needs_review/done"), Q-DSK-001 APPROVED (register l.3131), `docs/api-contracts/offline-drafts.md` (server contract, DRAFT, INERT: `OfflineDraftsEndpoints` unmapped), `src/frontend/apps/web/src/platform.ts`, `desktopBackend.ts` (existing adapter pattern). Server half exists only inert (`LocalWork/OfflineDraftsEndpoints.cs`), so no real-backend E2E is possible; Tauri native behaviour NOT VERIFIED.
File scope: NEW `src/frontend/apps/web/src/desktop/drafts/**` (interface, fake, state machine, tests); NEW `src/desktop/src-tauri/src/draft_store.rs` + mod line in `lib.rs` (EXISTING, one line) and command registration (EXISTING `lib.rs`); `Cargo.toml`/`Cargo.lock` change only after Cloud picks the dependency. No UI components, no strings (no approved design: DESIGN-GAP-INVENTORY row 18 "MISSING, not specifiable"); no registration in `App.tsx`.
Acceptance: store scoped by server identity, company, user; key never in the store; encrypted at rest through a key-provider trait (test provider on Linux, OS provider on Windows); no tokens/licence data; wipe on user switch; state machine tests cover replay, conflict, needs_review, license read-only (`draft_license_read_only`), reconnect; no offline posting/approval/numbering; Rust and TS tests.
Validation: vitest, `cargo test`; Windows DPAPI path only via interop: NOT VERIFIED; Cloud: security-focused independent review (PHASE-4.7 completion criteria), Tauri compile check.

### 2.4 B2-3 Windows local validation run
Runs existing assets only: `scripts/windows-preview/test-setup-helpers.ps1`, `test-upgrade-helpers.ps1`, `test-validators.ps1`, `smoke-login.test.mjs`, `cargo test` in `src/desktop/src-tauri`, `npx tauri build --debug --no-bundle` (as `desktop.yml`), a launch smoke of the built exe against a loopback backend (window title "HASM", first-run address dialog appears). Output: `docs/evidence/lb-master-05/windows-local/**` with environment versions, exact head, per-step PASS/FAIL/NOT RUN. Explicitly LOCAL EVIDENCE: not V-1/V-2/V-4 acceptance (clean Windows 11 VM + PostgreSQL is an owner act, OD-ENV-1; `docs/PRE-MERGE-TARGET-VALIDATION.md` rule 5). Edits no source; a defect found is a request to Cloud.

### 2.5 B3-1 Linux package real-Linux validation
Source: `deploy/linux/*` (9 files), `scripts/linux/{build-package,install-layout,check-postgres,V3-health-smoke}.sh` + tests, `docs/runbooks/linux/INSTALL.md` (states "DRAFT. NOT VERIFIED on a real Linux server"; upgrade/rollback explicitly excluded until UPD-002), `origin/local/LW-V3` delta (`install-layout.sh` +28, `hasm-backup.service` +1). Scope: execute the runbook steps in WSL Ubuntu against local PG 16 (loopback, own cluster, never 5432), fix script/unit defects, intake V3 delta where code-safe, correct the runbook, produce evidence. Not in scope: upgrade/rollback runbook (UPD-002), health endpoints (T-LNX-003 route is Cloud), TLS certificates, production hosts. File scope: EXISTING `scripts/linux/**`, `deploy/linux/**`, `docs/runbooks/linux/INSTALL.md` (Claude-owned in (d); LW-BATCH1/LW-V3 reservation rows must be transferred/released first), NEW `docs/evidence/lb-master-05/b3/**`.
Acceptance: each runbook step executed and recorded PASS/FAIL/NOT RUN with output; `systemd-analyze verify` on units (if systemd NOT VERIFIED then unit execution NOT RUN); existing `LinuxDeploymentFilesTests` untouched or updated in step with changed files; shell tests `scripts/linux/tests/*.sh` pass.
Evidence class: LOCAL EVIDENCE; T-LNX-006 acceptance on a real server stays owner/Cloud.

### 2.6 B3-2 Windows installer OS-slice ports (CONDITIONAL)
Source: `origin/claude/lw-m12-installer` `Installer/Execution/InstallPorts.cs` ("Implemented by the OS slice (handle-based, no reparse traversal, create-NEW semantics, NOT VERIFIED on Windows)"), `InstallExecutor.cs`, `UninstallExecutor.cs`; on the integration head only the pure E1-E4 classes exist (`Installer/*.cs`, 10 files) and `WindowsServiceHost.cs`; inventory T-WIN-008, T-WIN-006, T-WIN-003. Owner direction: D-544 defaults and Q-WIN-002 ACCEPTED-CONDITIONAL; exemption patch AUTHORIZED (register l.694).
File scope: NEW `src/backend/Hasm.Infrastructure/Installer/Execution/Windows/*.cs` and tests `tests/unit/Hasm.Infrastructure.Tests/Installer*Windows*`; no edit of the executors, `PlanExecutionDisabledTests` or any protected path. No secrets/keys (the executor input has none by design; E5 key custody stays 4.1).
Acceptance: each port returns false/null (fail closed) on any doubt; unit tests with a fake OS layer on Linux; Windows-only tests guarded and run through `dotnet.exe` on temp directories and a throwaway service name by interop (LOCAL EVIDENCE, NOT VERIFIED until run); `InstallLayout` ACL read-back is the only evidence an apply worked.
Risk: high-privilege Windows operations (service registration, ACLs); Cloud independent security review mandatory; never run against real program directories.

## 3. Streams for the Local lead plus up to three agents (Part B)

| Stream | Agent | Order | Content |
|---|---|---|---|
| B1 | Part B agent 1 | after M4 head available | B1-1 (E2E), then secondary S-1/S-2 (section 5) |
| B2 | Part B agent 2 | start immediately (no M4 dependency), needs only the probe | B2-3 first (cheap, produces the environment truth), B2-1, then B2-2 |
| B3 | Part B agent 3 | start on reservation | B3-1 now; B3-2 only if Cloud has merged the installer branch |
Lead tasks (Part B): readiness probe, reservations check against section 6, evidence index, requests to Cloud. Part A streams are separate; the lead must not run more than four agents in total.

## 4. Conditional UI block (HELD until Cloud records per-screen clearance; not in the committed totals)

All of these have only derived specs (G1 OPEN) and no mapped/complete backend where stated. Clearance means: Cloud/Codex fidelity decision recorded in `docs/COORDINATION.md` plus the shared registration entry values. Local builds the page and tests; Cloud registers.

| Screen | Design status | Backend | Extra blocker | Effort h |
|---|---|---|---|---|
| Bank reconciliation workbench, Screen B visual (PP-12, DS-05 s2-4, DS-16) | PP-12 new interaction, G1 OPEN; DS-16 review pending | match/void/review routes mapped (`BankReconciliationEndpoints.cs`) | Close blocked (0074 unauthorized, N-320-2..5) | 24-40 |
| Allocation panel host (DS-17) | derived, review pending | read mapped; write 501 (D-214) | host is the receivable document editor tab, a Cloud/Codex file | 6-10 |
| Print template designer + print preview dialog (DS-10), report designer (DS-09) | derived, G1 OPEN | print template CRUD mapped; report designer routes NOT mapped (grep of `Program.cs`), 501 until 0078/DP-03/DP-17 | SP-5 ChartView, SP-6 OutlineTree absent (fallbacks documented) | 32 (inventory) |
| Purchasing (DS-02) and sales/tracked lines (DS-03) | derived (C), G1 OPEN | document types unregistered (only `purchase_order`), D-214, endpoints inert | DS-03 needs T-SAL-004; SP-4, SP-8 | 32-48 |
| FX, cheque write/settle, inter-branch, NC settings | M/derived | FX endpoints and codes absent; cheque write gated 501; P11 owner-blocked | Q-FX-008, DP-07 | 24 |
Subtotal about 125-185 h (inventory UI-003 32 + UI-005 32 + UI-006 24 + Screen B 24-40 + host 6-10 plus review rework allowance). NOT committed.

## 5. Secondary independent backlog (use when a committed stream is blocked)

| Id | Item | Effort h | Condition |
|---|---|---|---|
| S-1 | Non-visual typed adapters for MAPPED write/operate routes behind held screens: bank session (match/void/review), print template management (check/publish/retire), cheque and allocation gated-501 handling; fake-transport unit tests | 12-20 | after M4 `api-client/lw` merged; new files in a separate folder (e.g. `api-client/src/lw/ops/`); index re-export is a Cloud line. If M4 delivers its stretch F-06 (`bankSession.ts`), drop the overlap. Value is speculative until screens are cleared: do last |
| S-2 | Selection-state logic for Screen B (never mutates, exact decimals) | 4-8 | only if M4 stretch not delivered |
| S-3 | `messages.errors.ts`/`errorCodes.test.ts` additions for codes B1-1 surfaces | 2-4 | after Cloud errorcodes merge (merge NOT VERIFIED) |

## 6. Reservations, shared files and who must act

| Need | File / line | Owner today | Clearance exists? | Action |
|---|---|---|---|---|
| Tauri host edits | `src/desktop/src-tauri/**` | Claude (Cloud), COORDINATION (d) "Tauri host code" | NO | Cloud request: assign to MASTER-05 B2 |
| Draft store registration | `lib.rs` one `mod` line + handler list | same | NO | same request |
| Rust dependency set | `src/desktop/src-tauri/Cargo.toml`, `Cargo.lock` | Cloud | NO | Cloud decides crates before B2-2 |
| E2E allowlist continuation | `src/frontend/e2e-fullstack/specs/e2e-lwv3-*.spec.ts` | M4 allowlist | M4 only | add M5 explicit names |
| Harness permission allowlist | `src/frontend/e2e-fullstack/harness/fixture-permissions.mjs` | Cloud/Codex (harness) | NO | Cloud adds codes if B1-1 needs more than present |
| Linux directories | `scripts/linux/**`, `deploy/linux/**`, `docs/runbooks/linux/**` | LW-BATCH1 and LW-V3 rows (l) | stale/held (V3 REQUEST CHANGES) | Cloud release or transfer |
| Installer ports | `Installer/Execution/**` | Local LW-M12 delivery, unmerged | exemption authorized | Cloud merge of `claude/lw-m12-installer` first |
| Screen registration | `screenRegistry.tsx` (`REGISTERED_SCREENS`), `App.tsx`, `messages.ts` | Cloud/Codex | NO (Cloud-only) | never Local; requests only |
| `api-client/src/index.ts` re-exports | one line per module | Cloud | NO | Cloud request |
Protected and out of Local scope in every stream: CLAUDE.md, `.github/**`, `tools/**`, migrations, PermissionCatalog and presets, `backend.yml`, `tauri.conf.json` CSP (owner-reserved to widen), signing.

## 7. Minimum reviewed source base

* B2 and B3-1: integration head `3318aadd2` (contains m3-wiring merge `95b7586a2`, `src/desktop` with WIN-007 delivered, `deploy/linux`, `scripts/linux`). No M4 needed.
* B1-1 and S-1..3: integration head AFTER Cloud intake of `local/cli-master-04` (needs the M4 `api-client/lw`, specs and conventions), or stack on `origin/local/cli-master-04` @ `f2a34683` if M4 is complete and reviewed. `origin/main` (`e1da17897`) is NOT sufficient.
* B3-2: integration head after Cloud merges `claude/lw-m12-installer` @ `2521a5fe`; else do not start.
* Do not include `local/LW-V3` wholesale (REQUEST CHANGES); only the code-safe Linux paths of B3-1 by Cloud decision.

## 8. Common acceptance and evidence rules

No migration, protected file, permission code, preset, registration or CSP change; every new user-visible string in AR and EN catalogs (only if a UI exists: none committed); evidence bound to the exact head; separate sections for source, WSL-run, Windows-interop-run and NOT RUN; Linux/Windows runs are LOCAL EVIDENCE; hosted CI, geometry/qa:screens/fidelity, independent review and merge stay Cloud. Commit and push to the assigned branch only; a stream that cannot run its validation is delivered as PARTIAL with exact head for Cloud to run.

## 9. Remaining blockers (Part B)

Probe results (toolchain), Cloud reservations of section 6, Rust dependency decision, installer branch merge, per-screen clearances (section 4), M4 delivery for B1-1. No owner decision blocks the committed streams; owner acts remain: Windows VM acceptance (OD-ENV-1), signing, `ci-change-approved` label at the installer merge.
