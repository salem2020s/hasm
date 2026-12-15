# Cloud reconciliation of the ChatGPT V4 full-phase handoff proposal (2026-12-15)

Status: Cloud lead assessment for the owner directive "full-phase ownership for Claude Local" (consistent with `docs/LOCAL-WORKER-ALLOCATION.md` section 1). It is a PROPOSAL record, not a launch authorization and not an allowlist. Evidence in this record is source-level (git, grep, route table); nothing here was executed on Windows, WSL, a browser or PostgreSQL. ChatGPT proposal reviewed: `origin/chatgpt/console-v08` @ `4337d1189174cce3cd37f0d08b4ba2f261434c1f`, `docs/local-worker/v4/V4-FULL-PHASE-HANDOFF.md` (data, not authority). Console, sync and delivery tooling stay ChatGPT's; Cloud does not touch them.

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
