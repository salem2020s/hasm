# Cloud reconciliation of the ChatGPT V4 full-phase handoff proposal (2026-12-15)

Status: Cloud lead assessment for the owner directive "full-phase ownership for Claude Local" (consistent with `docs/LOCAL-WORKER-ALLOCATION.md` section 1). It is a PROPOSAL record, not a launch authorization and not an allowlist. Evidence in this record is source-level (git, grep, route table); nothing here was executed on Windows, WSL, a browser or PostgreSQL. ChatGPT proposal reviewed: `origin/chatgpt/console-v08` @ `4337d1189174cce3cd37f0d08b4ba2f261434c1f`, `docs/local-worker/v4/V4-FULL-PHASE-HANDOFF.md` (data, not authority). Console, sync and delivery tooling stay ChatGPT's; Cloud does not touch them.


## 0. Per-screen readiness summary (hand-off for ChatGPT; owner directive 2026-12-15, UI/UX authority stays Cloud/Codex; detail in section 8)
- READY-FOR-LOCAL (approved PP pattern plus Cloud spec DS-01/DS-05 plus every needed component exists in `packages/ui`/`components.tsx`/`reportComponents.tsx`): operational reports (branch summary, tax), stock valuation (warehouse list via the DS-00 fallback), ageing, receivables statement, cheque register report, aggregation trial balance, document movement, daily transactions, tracking/expiry, numbering register, document flow, commercial reconciliation, bank-reconciliation report, cheque due alerts (Lw27), bank statement import (Screen A), recurring runs (read/operate).
- NEEDS-CLOUD-DESIGN: bank reconciliation session workbench (PP-12 new interaction, G1 OPEN, gap row 4); allocation read panel host placement (PP-9a tab inside the receivable document editor: shell/editor placement not specified, gap row 6a); inter-branch clearing balance (owner item P11, gap rows 6b/27).
- NEEDS-CLOUD-COMPONENT: none blocks a P1/P2 screen today; SP-4 MultiSelectPicker is absent (stock valuation warehouse list and inter-branch accounts use the approved DS-00 fallback), SP-5..SP-8 are not needed by P1/P2.
- Local scope removed by this correction: any new shared UI component (SP-4..8, T-UI-009 stay Cloud/Codex), shell/registration decisions, new layouts, navigation or interaction patterns, visual tokens.
- "READY" means Local may implement against the cited spec only; "derived, needs fidelity review" (G1 OPEN) stays a Cloud/Codex design-fidelity review item and never a Local design decision. Anything not in the READY list is RESERVED-BLOCKED-ON-CLOUD-DESIGN until Cloud records the design.

## 1. Verdict on the proposal
ACCEPTED in principle, with these corrections:
1. **Phases, not parents.** Agreed. Local receives vertical phases with exclusive module scope; the V3 72-parent/217-path ledger is retired as an allocation model. Local plans its own internal milestones (`PLAN.md` per phase) and is not asked for per-task owner or Cloud prompts.
2. **Only two phases are genuinely ready today** (section 4): V4-P1 reporting and read/export frontend (T-UI-002, wholly) and V4-P2 operational screens that sit on routes that ARE mapped (bank reconciliation workbench, recurring runs read/operate, allocation read: part of T-UI-004). The proposal's follow-ons stay NOT READY with named external prerequisites (section 5): designers (0078 unauthorized), commercial and FX/cheque write screens (D-214 gates, 0081/0082/0083 unauthorized), Linux deployment completion (isolated target host, T-WIN-005/Q-UPD gates). No filler is created.
3. **No parallel shared-file edits.** Shared hot files stay single-writer. Section 3 defines the exact transfer; files outside it remain with their current owner (Codex rows in `docs/COORDINATION.md` for app.css, WorkspaceFrame, adaptiveLayout, calculator; Cloud for generated registries and protected files).
4. **The "hardcoded 72-parent ledger" and kit manifest are ChatGPT's tooling**; Cloud only supplies the phase scope list in section 3.
5. **Evidence honesty.** Local's own earlier "owner-run" results (shell suites passed=44, health smoke 39/0 stub) are LOCAL EVIDENCE of the owner's machine; Cloud's independent runs on the d4813953c bytes were 40/0 and 11/0. Browser, Tauri, native and real-backend E2E stay NOT VERIFIED until run.

## 2. Verified facts and the integration base
| Fact | Evidence |
|---|---|
| Cloud integration head at the start of this record | `feature/batch-1-2-cloud` (read with `git log -1`; the PIN below replaces it) |
| Latest Local V3 delivery | `origin/local/LW-V3` @ `9ac163e7b935c62b5833c996d378bd14a6b752e5`: 14 commits and 18 files over the reviewed `d4813953c` (review: `docs/review-records/local-v3-delivery-d4813953c-review-2026-12-15.md`, 0C/0H/2M/8L). Touched: `scripts/linux/*` (+tests), Lw16 `kit/{ReportScreen.tsx,reportSpec.ts,entityPicker.test.tsx}`, `RecurringScheduler.cs`, Lw25 tests, `docs/evidence/lw-v3/*`, two operations guides, `docs/runbooks/linux/INSTALL.md`. No protected path, SQL or migration in the delta. NOT YET independently reviewed by Cloud (the delta review is the gate in section 6) |
| Backend routes MAPPED in `Hasm.Api/Program.cs` (read for V4-P1/P2) | branches, cash accounts, cheque read, receivables read, ledger reports, `MapHasmReportEndpoints`, tracking reports, numbering + numbering register, aggregation, financial statements, commercial reconciliation, inter-branch, allocation READ, bank-reconciliation API and report, recurring API, print API, print standard templates |
| Backend NOT mapped / not available | entity lookup routes (`EntityLookupEndpoints`, N-4: inert until Cloud maps them with permission-matrix/route-inventory/registry rows), allocation write routes (D-214), reservation routes, report/print DESIGNER write routes (0078, owner exact-hash), recurring template CRUD (no template table, `recurringTemplate` lookup is a documented gap) |
| Permissions | `company.receivables.view` and `company.cheques.view` exist in `PermissionCatalog` but in no preset (protected, owner exact-hash). Local must use supported custom role grants in test fixtures; production preset policy is never changed by Local and a 403/501 is never faked as success |
| Shell registry | `REGISTERED_SCREENS` in `src/frontend/apps/web/src/screenRegistry.tsx` is EMPTY; the route/menu/command/launcher derivations are pure and tested (SP-3). SP-4..8 are not built (`docs/strategy/v3/CLOUD-V3-SP-AUDIT-2026-12-15.md`) |
| Shared transport | `getJson` / `download` merged in `@hasm/api-client` (paths limited to `/api/v1/company/` and `/api/v1/me/`) |
| Toolchain on the Cloud VM | Chromium/Playwright pre-installed, npm, dotnet. Local's isolated environment: NOT VERIFIED here (ChatGPT/owner kit) |

## 3. Exact module-level reservation proposed (effective at the PIN)
Paths are repo-root relative. "Transfer" = Cloud and Codex stop implementing there; Cloud reviews and may fix findings only in an integration branch.

### V4-P1 Reporting and read/export frontend (T-UI-002) , owner: Local
| Scope | Path rule | Rule |
|---|---|---|
| Report pages and kits | `src/frontend/apps/web/src/pages/Lw16/**`; read-only/report views of `Lw26/**` and `Lw27/**` (cheque due alerts) | exclusive Local |
| Catalogs | `src/frontend/apps/web/src/messages.lwb1.*.ts` (new) and ONE import block in `messages.ts`; AR/EN, glossary and `check-qa` clean | exclusive Local for the lwb1 files; the single `messages.ts` block is Local-edited after the Cloud errorcodes branch is merged |
| Error text | additions to `messages.errors.ts` and `errorCodes.test.ts` ONLY for codes the V4 pages actually surface; never relax a classification, floor or pin | shared: serialized (Cloud's `claude/errorcodes-parity` merges first; Codex branch `codex/privileged-approval-read-design` also edits `errorCodes.test.ts`: Local rebases onto the pin) |
| Screen registration | `src/frontend/apps/web/src/screenRegistry.tsx` `REGISTERED_SCREENS` entries and `screenRegistry.test.tsx` | TRANSFERRED to Local for V4 entries (path, access, width, label key, menu, commandOrder, launcher). The derivation code, `App.tsx` route table and the pins stay Cloud/Codex: Local does not edit them; a needed change is a precise contract request |
| Transport/adapters | NEW files under `src/frontend/packages/api-client/src/lw/**` (+tests) and one re-export line in `index.ts` after the Cloud N-4 branch is merged | Local; `index.ts` body and `index.test.ts` stay with their current writers |
| Shared UI | NEW files only under `src/frontend/packages/ui/src/` for SP-4..8 and their tests, each after the design reference is named in `PLAN.md`; additive, backward-compatible edits to `ViewPreferences.tsx` only if its tests stay green | exclusive for the NEW files; `AppShell`, `WorkspaceFrame`, `app.css` (outside the lwb1 block placed before the "Mobile web slice 3" marker), calculator, adaptive layout stay with their Codex/Cloud rows |
| E2E and evidence | `src/frontend/e2e-fullstack/specs/e2e-lwv3-*.spec.ts` (new), existing Lw spec paths, `docs/evidence/lw-v4/**` (new), user guide pages for these screens | exclusive Local; real-backend runs only through the sanctioned fixed entries on isolated infrastructure |
Deliverable bar (from the proposal, accepted): reachable through the shell, secure (existing permission gates, server rechecks), pagination/label lookup/export with stale-request handling, AR/EN, RTL, keyboard, 1920x1080/1366x768/960x600 evidence, unit + contract + browser tests, real-backend E2E where the route is mapped.

### V4-P2 Operational screens on mapped routes (part of T-UI-004), owner: Local
Bank-reconciliation workbench (existing `Lw26/bank-workbench`, routes `MapHasmBankReconciliationApi` and the report routes), recurring runs read/operate (`Lw26/recurring-runs`, `MapHasmRecurringApi`; template CRUD stays out), allocation panel in READ mode (`MapAllocationReadEndpoints`; write stays closed behind D-214). Same path rules as P1 for `Lw26/**`. Starts after P1's shared registry work or in parallel only on disjoint Lw26 folders.

### Stays outside Local (all phases)
Protected files and gates, `.github/**`, `tools/**`, policy JSON, CODEOWNERS, migrations and schema generators, `PermissionCatalog`/`PrivilegedAccess`/presets, accounting decisions, SQL activation, `docs/COORDINATION.md` and other coordination documents, the owner's local-console kit (ChatGPT), Cloud-owned backend (lookup route mapping, label enrichment, reservation/FX/PG work).

## 4. Overlap reconciliation (live branches on origin, source-level)
| Branch | Frontend files it carries | Resolution |
|---|---|---|
| `claude/errorcodes-parity` (Cloud, in delta review) | `errorCodes.test.ts`, `messages.errors.ts` | finish and merge FIRST; then Local edits on the pin |
| `claude/n4-entity-lookup` (Cloud, in delta review) | `packages/api-client/src/index.ts` | finish and merge FIRST; Local then adds `lw/**` adapters over the lookup methods |
| `codex/privileged-approval-read-design` | `errorCodes.test.ts`, `messages.mfa.ts`, `MfaPolicy`, api-client `index.test.ts`, MFA e2e | Codex track, unmerged: no V4 path (not Lw*). Serialization rule above for `errorCodes.test.ts` |
| `codex/ui-f1-f6-design-review` | `app.css`, ledger/attachments/cashTransfers tests, messages.attachments | no V4 path; `app.css` stays Codex (Local never edits it) |
| `codex/file-import-visual-fixture` | `e2e-qa/fileMenu.spec.ts` | no overlap |
No Cloud agent is working in `Lw16/Lw26/Lw27`, `screenRegistry.tsx`, `messages.lwb1.*` or the new V4 paths; the one carried item is the Cloud-owned fix of the `messages.lwb1.*` language-QA failures, which is Local's to fix (it owns the files) and is therefore listed as a P1 entry condition, not a Cloud task.

## 5. Not ready (external prerequisites, never "assigned as if ready")
| Candidate | Blocker (single precise dependency) |
|---|---|
| T-UI-003 report/print designers | company 0078 exact-hash authorization and the designer write routes |
| T-UI-005 commercial screens | D-214 posting gates, Q-SAL-004 tracked-line contract (CW-5 merged, backend T-SAL-004 not built), 0081 |
| T-UI-006 FX/cheque/inter-branch write | 0082/0083, FXQ-6 codes, preset grants |
| Linux deployment completion | isolated target host; update HTTP contract (CW-6 is DRAFT; T-WIN-005, Q-UPD-001/002) |
| `recurringTemplate` lookup, template CRUD | no template table (schema 0073 has the run ledger only) |
| E2E on lookup routes | Cloud route mapping (permission-matrix, route-inventory, registry rows; some are protected generated files) |
| Real-backend/PG E2E by Local | isolated infrastructure and the fixed wrapper (owner/ChatGPT kit) |

## 6. Handoff gate sequence (Cloud commitments)
1. Finish, do not interrupt: the four running Cloud agents (SQL store fixes, TrackedReturnRule review, N-4 delta review, errorcodes delta review). Merge each reviewed branch into `feature/batch-1-2-cloud`.
2. Independent Opus intake review of Local `9ac163e7b` (delta `d4813953c..9ac163e7b`, 18 files; confirms L-7/L-8/L-9 and the secret-scan fix; design gate for Lw16/Lw26 stays OPEN without screenshots). Carry the reviewed Local paths forward by path (`git checkout 9ac163e7b -- <allowlisted paths>`), NEVER by merging the branch, so the 14 stale/foreign paths of that branch are not folded in.
3. PIN: a signed-off commit of `feature/batch-1-2-cloud` containing the merged Cloud contracts and the carried Local V3 commits; its SHA is recorded in `docs/COORDINATION.md` and `docs/INTEGRATION-STATUS.md` and handed to ChatGPT for the kit manifest. Until step 2 passes, the pin is NOT issued and the V4 launch is not announced.
4. Cloud then: maps the lookup routes (Cloud-owned), keeps the independent review, hosted CI and merge authority, and answers contract requests at its next checkpoint.
5. Local owns whole-phase execution from the pin; reports only at milestone/delivery boundaries or true external decisions.

## 7. Owner decisions remaining for V4
1. Accept Local's `9ac163e7b` delivery path (review then path-wise carry-forward) as the base. (Routine; the lead proceeds unless the owner objects.)
2. Provide or confirm the isolated test infrastructure and toolchain provisioning (owner-side/ChatGPT kit), including Playwright and the fixed PostgreSQL wrapper.
3. Existing standing items unchanged: exact-hash authorizations (preset grants for receivables/cheques view, 0078/0081/0082), D-214 staged activation, Q-UPD-001/002.

## 8. UI/UX design authority correction (owner directive 2026-12-15; supersedes the conflicting parts of sections 3 and 4)
Cloud (including Codex where assigned) holds exclusive UI/UX design authority. Local does software development, backend, business logic, API integration, automated tests, defect correction and implementation of ALREADY APPROVED UI designs only. The V4 manifest (`docs/local-worker/v4/V4-PHASE-MANIFEST.json`, acceptance line 1 of both phases) already carries this rule.

### 8.1 Removed from Local's scope (replaces the matching rows of section 3)
| Section 3 row | Correction |
|---|---|
| Shared UI (NEW files under `packages/ui/src/` for SP-4..8) | REMOVED. SP-4 MultiSelectPicker, SP-5 ChartView, SP-6 OutlineTree, SP-7 ProgressList/StepTimeline, SP-8 Disclosure and every other new shared component stay Cloud/Codex under T-UI-009 (`docs/strategy/design/README.md` lines 27-34, `DS-00` section 2). A screen that needs one uses the DS-00 composition fallback or stops and files one request. Local never edits `packages/ui`, `components.tsx`, `reportComponents.tsx` or tokens |
| Screen registration (`REGISTERED_SCREENS`, menu, command, launcher) | Shell and registration decisions are Cloud's (SP-3). Local does NOT decide path, access, width, menu placement, command order or launcher entry; it may type an entry only after Cloud records the exact row values for that screen in `docs/COORDINATION.md`; until then the screen is built and tested unregistered |
| New layouts, navigation, interaction patterns | Not Local. Local follows the cited PP pattern and DS spec exactly; where they are silent the item is a request, not a Local choice |
| Everything else in section 3 (pages, catalogs, error text, adapters, E2E, evidence) | Unchanged, but only for screens marked READY in 8.2 |
Rule: Local implements a screen only when BOTH an approved design reference AND a component specification exist, and every component it needs already exists. Specs marked "derived, needs fidelity review" are Cloud-authored; their fidelity gate (G1, Cloud Opus review, `DS-00` section 7) stays open for Cloud and is not a Local task.

### 8.2 Per-screen table (all files below verified to exist at this base; component column verified in `src/frontend/packages/ui/src`, `apps/web/src/components.tsx`, `apps/web/src/reportComponents.tsx`)
Design reference = `docs/strategy/design/PAGE-PATTERNS.md` (PP-n and mapping row), spec = `docs/strategy/design/specs/`, baseline = `docs/UI-UX-DESIGN-SPECIFICATION-v1.0.md`, `docs/DESIGN-FIDELITY-DOD.md`; no Codex screen-level design exists for any of these (`DESIGN-GAP-INVENTORY.md` section 1; Revision 4/5/6 carry shell and pattern baselines only). Gap ids = `DESIGN-GAP-INVENTORY.md` row numbers; request owner = Cloud (T-UI-009 / Cloud Opus fidelity reviewer).
| Screen (path) | Design reference and spec | Shared components needed | Exist? | Status | Missing item and Cloud request |
|---|---|---|---|---|---|
| Operational reports: branch/cost-centre summary, tax (`Lw16/operational-reports`) | PP-4 row 1; DS-01 section 2 | `ReportShell`, `ReportTable`, `Amount`, `CollapsibleFilters`, `DataTable`, `Pagination`, `Combobox`, `ListToolbar`, `ColumnChooser` | all yes (SP-1 view ids `report.*` DONE in `TASK_VIEW_IDS`) | READY-FOR-LOCAL | none (G1 fidelity review is Cloud's, gap row 1) |
| Stock valuation (`Lw16/export-reports`) | PP-4 row 1; DS-01 | as above plus multi-warehouse picker | MultiSelectPicker NO (SP-4); DS-00 fallback (`SearchPicker` + removable `DataTable`) yes | READY-FOR-LOCAL using the fallback only | SP-4 optional upgrade later: Cloud T-UI-009 |
| Receivables/payables ageing; receivables statement (`Lw16/receivables-statement`, `export-reports`) | PP-4 row 1; DS-01 (bucket labels, no cross-currency sum) | report kit, `SearchPicker` (party), `Combobox` | yes | READY-FOR-LOCAL | none |
| Cheque register report (`Lw16/export-reports`) | PP-4 row 1; DS-01 | report kit, `Combobox`, date fields | yes | READY-FOR-LOCAL | none |
| Aggregation trial balance (`Lw16/export-reports`) | PP-4 row 1; DS-01 (`isPartialScope` badge) | report kit, `Banner` | yes | READY-FOR-LOCAL | none |
| Document movement (`Lw16/document-movement`) | PP-4 row 1; DS-01 (groupBy switch, `unverifiedDocumentIds` drawer) | report kit, `DataTable`, drawer region | drawer: no dedicated component; the spec names a drawer inside the report | READY-FOR-LOCAL as a plain collapsible region built from existing parts; a real drawer component would be a Cloud request | request only if the plain region is judged insufficient: Cloud T-UI-009 |
| Daily transactions (`Lw16/daily-transactions`) | PP-4 row 1; DS-01 | report kit | yes | READY-FOR-LOCAL | none |
| Bank reconciliation report (`Lw16/bank-reconciliation-report`) | PP-4 row 1; DS-01 | report kit | yes | READY-FOR-LOCAL | none (route NOT WIRED per DS-01 line: gated state until wired) |
| Tracking balances, expiry register, trace (`Lw16/tracking-reports`) | PP-4 row 1; DS-01 | report kit, `Tabs` | yes | READY-FOR-LOCAL | none |
| Numbering register (`Lw16/numbering-register`) | PP-4 row 1; DS-01 | report kit | yes | READY-FOR-LOCAL | none |
| Document flow (`Lw16/document-flow`) | PP-4 row 1; DS-01 (indented chain list, no canvas) | report kit, `DataTable` | yes | READY-FOR-LOCAL | none |
| Commercial reconciliation (`Lw16/commercial-reconciliation`) | PP-4 row 1; DS-01 (three sections, flags) | report kit, `Banner` | yes | READY-FOR-LOCAL | none |
| Inter-branch clearing balance (`Lw16/inter-branch`) | PP-4 row 6b; DS-01 | report kit, accounts multi-select (fallback exists) | MultiSelectPicker NO; fallback yes | NEEDS-CLOUD-DESIGN (RESERVED-BLOCKED-ON-CLOUD-DESIGN) | the configured-mapping result state is owner-blocked (P11, AR-35/DP-07; gap rows 6b, 27); only the "mapping not configured" gated panel is specified; Cloud records the answer before Local builds beyond that panel |
| Cheque due alerts, read view (`Lw27/cheque-due-alerts`) | PP-2 row 9 (built list views `chequesReceivables`), `notification-center.md` | `DataTable`, `ListToolbar`, `Banner` | yes | READY-FOR-LOCAL (read only; no write or settle) | none (gap row 9 write side stays out) |
| Bank statement import, Screen A (`Lw26/bank-workbench`) | PP-5 composition row 4; DS-05 section 1 | `Combobox`, `Field`, file chooser (native input as in `Imports.tsx`), `Banner` | yes | READY-FOR-LOCAL | none |
| Bank reconciliation session workbench, Screen B (`Lw26/bank-workbench`) | PP-12 row 4; DS-05 sections 2-4 | two `DataTable`, `Tabs`, `ConfirmDialog`, sticky action bar | components yes; the interaction is NEW with NO approved reference (PP-12: "G1 OPEN") | NEEDS-CLOUD-DESIGN (RESERVED-BLOCKED-ON-CLOUD-DESIGN) | Cloud/Codex fidelity decision on the PP-12 two-table workbench (gap row 4, DS-00 section 7 G1); also Close stays blocked (0074 unauthorized, N-320-2..5). Local may continue only non-visual work: API adapters, state/selection logic tests, message catalogs |
| Recurring runs, read/operate (`Lw26/recurring-runs`) | PP-2/PP-11/PP-10 row 5; recurring-documents.md | `DataTable`, `Combobox`, `Tabs`, `Banner`, sticky bar | yes | READY-FOR-LOCAL (runs only; template CRUD, schedule UI and Retry-enabled out of scope; Retry rendered disabled per row 5) | none; entry route from the template owner is not Local's decision (gap row 5) |
| Allocation read panel (`Lw26/allocation-panel`) | PP-9a row 6a; `allocation-read.md` | `Tabs` panel inside the receivable document editor, `DataTable` | components yes; the HOST (the receivable document editor tab) is not specified and no editor with a tab host exists in `pages/chequesReceivables` | NEEDS-CLOUD-DESIGN (RESERVED-BLOCKED-ON-CLOUD-DESIGN) | Cloud decision on where the panel mounts (gap row 6a, shell/editor placement); the read-only suggestion label text is specified, no Apply until a write route exists (D-214). Local may continue adapter and component-level tests |
Out of V4-P1/P2 and never Local design work: report and print designers (`Lw26/report-designs`, `print-library`; PP-13, DS-09/DS-10, T-UI-003, 0078).

### 8.3 Reservation consequence
`docs/COORDINATION.md` rows LW-V4-P1 and LW-V4-P2 are updated to match: implements approved designs only; the READY screens above are the only startable scope; all other screens are RESERVED-BLOCKED-ON-CLOUD-DESIGN with the exact request ids named in 8.2. A READY screen whose design turns out to be silent on a detail stops that detail and files one request; it is never decided by Local.
