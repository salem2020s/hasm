# MASTER-05 Part B: source checks actually performed (read-only, worktree of `origin/feature/batch-1-2-cloud` @ `3318aadd2`)

| Check | Result |
|---|---|
| `git fetch origin feature/batch-1-2-cloud`; `git log -1` | head `3318aadd2` ("CLI prompt amended for WSL-native execution") |
| Read `docs/evidence/lb-master-04-analysis/ANALYSIS.md` (all), `docs/strategy/WIN-007-FOLLOWUPS.md`, `docs/strategy/VALIDATION-AND-RELEASE-REMAINING.md` (header) | F-01..F-15 table, M4 allowlist (new files only), WIN-007 F1-F3 rows |
| `docs/strategy/REMAINING-WORK-INVENTORY.md` rows T-UI-001..009, T-WIN-001..011, T-DSK-001..003, T-UPD-001..003, T-LNX-001..006, T-QA-001..011, T-LIC, T-BKP | states, rates, blockers as cited |
| `docs/evidence/owner-decisions/OWNER-DECISIONS-2026-12-16.md` rows 1, 5, 6, 9, 10, l.449/461 | installer exemption AUTHORIZED, Linux scope answered, E4-S1 direction answered, OD-ENV-1 and OD-COMM-1 owner acts |
| `docs/evidence/effort-plan/EFFORT-PLAN-2026-12-16.md` rows T-UI/T-WIN/T-DSK/T-LNX/T-QA and MASTER-04 guidance l.304 | rates; "Local code authoring is 2-4 percent of inventory hours" |
| `docs/COORDINATION.md` (c)/(d)/(l)/(o)/(q) | Codex-owned UI files; Tauri host code Claude-owned; LW-V4 row (allowlist `launch/lw-v4` @ dc476ca7); Linux directory reservations to LW-BATCH1/LW-V3; Codex out of usage until 2026-12-19 |
| `docs/strategy/v4/CLOUD-V4-FULL-PHASE-RECONCILIATION-2026-12-15.md` s0, s8.2 | READY/NEEDS-CLOUD-DESIGN table, "implements approved designs only" |
| `docs/strategy/design/README.md`, `DESIGN-GAP-INVENTORY.md` (29 rows), `specs/DS-14`, `DS-15` | G1 OPEN derived specs; SP-1..SP-8 owners and fallbacks |
| `docs/strategy/v4/V4-E2E-TEST-ROLES-2026-12-15.md` | fixture allowlist; `.design` not allowlisted; roles/enrolment recipe |
| `ls src/frontend/apps/web/src/pages/Lw16 Lw26 Lw27`; `find` of Lw26/Lw27 files; heads of ReportDesignsPage, PrintLibraryPage, BankWorkbenchPages, RecurringRunsPage, AllocationPanelPage | read-only kit-based pages with tests already exist; no import page, no aggregation page |
| `src/frontend/apps/web/src/screenRegistry.tsx` | `REGISTERED_SCREENS = []` |
| `src/frontend/packages/api-client/src`, `packages/ui/src`, `e2e-fullstack/specs` listing | no `lw/` adapters; specs end `e2e-019` |
| `src/backend/Hasm.Api/Program.cs` l.154-219 | mapped groups incl. Print API, bank reconciliation, recurring, report discovery, entity lookup, migration templates, allocation read+write(501), cheque write; no ReportDesigner mapping (grep) |
| `src/desktop/src-tauri/src/lib.rs`, `backend_origin.rs` (3 tests), `capabilities/default.json`, `tauri.conf.json`, `Cargo.toml`, `package.json` | only `get/set_backend_origin`, non-atomic `fs::write`, minimal capability, NSIS target, no draft store |
| `.github/workflows/desktop.yml` | hosted `desktop-build` on windows-latest: `tauri build --debug --no-bundle` |
| `.github/workflows/e2e-fullstack.yml`, `.github/required-checks.json`, `tools/verify/check-docs.js` greps | no expected spec-count pin found (only a check entry); NOT VERIFIED beyond grep |
| `docs/PHASE-4.7.md`, `docs/api-contracts/offline-drafts.md`, register Q-DSK-001/002 | S3/S4 slices; contract DRAFT inert; Q-DSK-001 APPROVED |
| `docs/PHASE-4.5-EARLY-PREVIEW-PLAN.md` E5-E11; `git ls-tree origin/claude/lw-m12-installer` + `git show ...Execution/InstallPorts.cs`; `git rev-list --count integration..branch` = 4 | executors and four port interfaces exist only on the branch; OS-slice implementation absent |
| `git ls-files deploy scripts/linux docs/runbooks`; `docs/runbooks/linux/INSTALL.md` | Linux package present, DRAFT, NOT VERIFIED; upgrade/rollback excluded |
| `git diff --stat integration origin/local/LW-V3 -- scripts/linux deploy docs/runbooks` | 4 files, 29 insertions |
| `git ls-remote` for `claude/lw-m12-installer` (2521a5fe), `local/cli-master-04` (f2a34683), `launch/lw-v4` (dc476ca7) | exist |
| `docs/LOCAL-SDK-WINDOWS-EVIDENCE.md` l.1-16, `docs/PRE-MERGE-TARGET-VALIDATION.md`, `docs/VERIFICATION-BACKLOG.md` V-1/V-2/V-3/V-4/V-7 | verified toolchain list (owner-reported); NOT VERIFIED Windows/Tauri acceptance |
| `node scripts/ops/hasm-query.js` | NOT RUN (document reading used instead) |

NOT executed by me: any build, test, npm, cargo, dotnet, Playwright, PostgreSQL, WSL, Windows or interop command. `docs/PROGRESS-REPORT-2026-12-16.md` s13 was read (MASTER-03 delivery, effort re-derivation); `docs/strategy/design/specs/DS-02/03/05/09/10/16/17` were NOT re-read in full beyond their indexed status lines (statuses taken from README and gap inventory).
