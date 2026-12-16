# LB-MASTER-04 remaining-product-work analysis (read-only, FIRST COMMIT, 2026-12-16)

Author: Cloud analysis subagent (Sonnet 5.5). Branch `claude/lb-master-04-analysis` from `origin/feature/batch-1-2-cloud` @ `b6950e0feb9b76ac8a9ddb269d089ad68be5c97d` (the head moved from `0c0d7b5ac` while the analysis ran; the extra commits are tests, PG fixes and documentation, no `src/` change). Nothing was built or run; no code, protected file, register or migration was touched. Every "absent" was checked with `git grep` / `git ls-tree` on the integration head, `origin/main` (`e1da17897`), `origin/local/lb-master-03-full` (`a6ff814d`, base `9b9a8a9b`), `origin/local/LW-V3`, and per-ref `git ls-tree -r --name-only <ref> -- <path>` over ALL 1,016 remote refs; the 510 refs ahead of the integration and all `codex/*` were also diffed with `git diff --name-only <integration>...<ref>`.

Inputs reused: `docs/evidence/lb-master-03-recon/REMAINING-WORK-RECONCILIATION.md`, `docs/strategy/REMAINING-WORK-INVENTORY.md`, `docs/PROGRESS-AUDIT-2026-12-14.md` s8, `docs/PROGRESS-REPORT-2026-12-16.md` (progress-recon, already merged at `b6950e0fe`, not duplicated), `docs/COORDINATION.md` (c)/(l)/(o)/(p)/(q), `docs/strategy/v4/*`, `docs/strategy/design/*`, MASTER-03 prep (`origin/claude/lb-master-03-full-prep:docs/local-worker/next-d/*`) and `docs/evidence/lb-master-03-full/FINAL.md`.

## 0. Plain answer

1. The independent BACKEND product scope is exhausted after MASTER-03. Every remaining backend item is gated by an unauthorized migration (company 0083+, system 0049..0055), D-214 posting activation, an unregistered commercial document type, an open owner row, or Cloud-reserved security/accounting scope (sections 2, 8). This confirms `docs/strategy/v4/LOCAL-BACKEND-PHASE-CANDIDATES-2026-12-15.md` s0, updated for migrations 0076..0082 now authorized and merged (their consumers M2 and LB-MASTER-01 are delivered).
2. The substantial startable work is FRONTEND and real-backend E2E under the existing, never-launched LW-V4 reservation (COORDINATION rows LW-V4-P1/P2, RESERVED-AT-PIN). No V4 delivery exists on any origin ref (no `origin/local/LW-V4`, no `docs/evidence/lw-v4/**`).
3. Recommended core = three independent phases, about 54-86 agent-hours (middle ~70), new files only (two one-line edits), nothing blocked, no dependency on MASTER-03 integration or PostgreSQL validation. Optional backend phase and stretch items ranked separately.
4. Launch route: the existing V4 runtime (`hasm_console_v09.py`, `run-local-v4-e2e.sh`, `Invoke-HasmV4OwnerBridge.ps1` on `origin/chatgpt/console-v08`) already carries frontend and E2E capabilities and fixed phases `P-REPORTING`/`P-OPERATIONS`; the MASTER-03 fixed profile (new C# only) cannot carry this (section 10).

## 1. Exclusion baseline

| Delivered by | Evidence | State |
|---|---|---|
| LW-M1..M14, LW-46/47, LW-BATCH1 (Lw16/Lw26/Lw27 screens, Linux files, `LocalWork/*` inert endpoints) | COORDINATION (l); `pages/Lw16` 24 files on integration; Local V2 intake approve at `ce74179d3` (functional-only, design gate open) | integration |
| LW-V3 | `origin/local/LW-V3` @ `9ac163e7b`, review REQUEST CHANGES (M-1 UI evidence) | NOT in integration |
| LB-1/2/3 | `origin/local/lb-launch` @ `3a9ee7f01` | ancestor of integration |
| LB-MASTER-01 / -02-FULL | M2 merged `acfacd265` (round-2 approve), registry `977d6692a` | integration |
| LB-MASTER-03-FULL | `local/lb-master-03-full` @ `a6ff814d`: B-1, B-2, B-3, B-4, B-6; N-1 is Cloud | Cloud intake |
| Cloud branches | `m2-cloud-fixes` (0 ahead: merged), `phase-3.13-owner`, `phase-3.8D-owner`, `phase-4.1-owner`, `pg-fixes-*` | integration |

The Cloud-held areas in the brief (Designer, Purchasing, Sales, Recurring, CompanyDatabase) are no longer held for new-file work: `git rev-list --count integration..origin/claude/m2-cloud-fixes` = 0. Wiring stays Cloud.

## 2. Remaining features and source verification

READY = startable; READY-COND = needs one lead confirmation; HELD = blocked.

| Id | Feature | Status | Verification |
|---|---|---|---|
| F-01 | Typed `api-client/lw` report/read adapters (authorized transport factory, error mapping, upload transport) for the 22 mapped route groups | READY (post V4 PIN) | per-ref `ls-tree` on `src/frontend/packages/api-client/src`: no `api-client/src/lw/` on any of 1,016 refs. `Lw16/kit/reportSpec.ts` l.5-8 declares `ReportTransport` ("Cloud wires it"); V4 row lists NEW `api-client/src/lw/**` plus ONE re-export line as Local scope |
| F-02 | Aggregation trial-balance screen | READY | `git grep -i aggregation -- src/frontend`: 0 hits; backend maps `GET /api/v1/aggregation/trial-balance` (`AggregationEndpoints.cs`); contract `docs/api-contracts/aggregation.md` ("screen belongs to the frontend track"); V4 record 8.2 READY-FOR-LOCAL. Export stays 501 (no code invented) |
| F-03 | Bank statement import, Screen A (DS-05 s1) | READY | `BankWorkbenchPages.tsx` exports only unmatched/difference/flags specs; no import page on any ref; route `POST /accounts/{id}/statements` mapped (`BankReconciliationEndpoints.cs:28`); store registration is Cloud so the gated `501 statement_source_store_not_configured` panel is in the spec |
| F-04 | Real-backend API-level E2E for mapped report and operations routes | READY | specs end at `e2e-019`; no `e2e-lwv3-*` on any ref (V3 N-10 reserved, not delivered). Recipe: `V4-ENDPOINT-READINESS` s5. Runner `v4` suite greps titles `E2E-LWV3-` (`run-local-v4-e2e.sh`) so files are `e2e-lwv3-*`, titles prefixed `E2E-LWV3-` |
| F-05 | V-7 assistance guide / Learning Mode and SRS 21.9 cascading menus real-backend scenarios | READY (capability NOT VERIFIED) | no spec mentions learning/assistance; cascade only in unit tests (`formsMenu.test.tsx`, `widthPolicy.test.tsx`); features exist (`apps/web/src/learning/**`, shell). A spec-count pin in `.github/workflows/e2e-fullstack.yml`: none found by grep (NOT VERIFIED) |
| F-06 | Bank workbench Screen B, non-visual part (match/void/review adapters, selection-state logic, tests) | READY (stretch) | V4 record 8.2: Local may do only non-visual work; none on any ref. Visual workbench is HELD (PP-12, G1 OPEN) |
| F-07 | Recurring engine-side requeue (manual retry) and scheduler tick service | READY-COND (backend) | `RecurringEndpoints.cs:67` comment: needs "an engine-side requeue ... separate slice"; `git grep -E 'Recurring\w*Worker|RecurringHost'` on integration, M3, V3: 0; engine has automatic `Retried` (`RecurringRunEngine.cs:152`) only. D-663 records N-321-1/2 and AR-34 answered (submit-into-approval, catch-up up to 31, 30-minute stale claim, bounded idempotent retry) but `OWNER-DECISION-PACKAGE` DP-02/DP-17 still list them open: lead confirms |
| F-08 | Report/print designer editors and shared preview UI | HELD | gap rows 2-3 spec "C" (Cloud-derived, G1 OPEN); DS-09 and `DS-10-PRINT-TEMPLATE-DESIGNER-AND-PREVIEW.md` exist but need per-screen clearance; designer route 501 until DP-03/DP-17; no preview route (service only); SP-5/SP-6 or fallbacks |
| F-09 | Purchasing and sales document screens | HELD | no `pages/Purchas*`/`Sales*`/`Master3` on any ref; DS-02/03 "C" G1 OPEN; types unregistered, D-214 |
| F-10 | Cost-of-sales statement, payables ageing, statement entry source, movement ledgers | HELD | no data source until D-214/type registration; Q-PT-4 open (statement answers 501 `statement_source_not_registered`) |
| F-11 | Notification Center remainder, security-notice inbox UI | HELD | `Inbox/` reserved NC-S1..S3; S8 needs SQL |
| F-12 | Data migration wizard (DS-14) | HELD | stage/apply SQL 0083/0084 unauthorized; SP-2 Cloud |
| F-13 | Licensing, update, offline queue, role admin, backup UI, tax, FX, cheque write, inter-branch beyond gated panel, allocation panel host | HELD | gap rows 6, 9-12, 16-18, 21, 27: "M"/MISSING/owner-blocked |
| F-14 | 3.15 S6+, 3.16 S5+, posting phases, 3.20 close/reopen, 3.22, 3.27 M5-M10, 3.8C/D wiring, 3.12 purge, 4.1/4.2/4.3/4.5 remainder | HELD | `LOCAL-BACKEND-PHASE-CANDIDATES` s B; `docs/strategy/mig/FINAL-NUMBERING-2026-12-15.md` (0083+ not authorized) |
| F-15 | 4.6 S2 residue/S8; API reference; Linux docs; QA-03; DOC-01/02; B-5 | EXCLUDED/HELD | edits Cloud files, or documentation filler, or covered/delivered (RECONCILIATION B rows; D-673 derived projection already delivered by M2) |

## 3. Phase grouping and exact file scope

Paths are absent on every ref. Existing-file edits only where the V4 reservation text makes them unavoidable.

### 3.1 P-M4-1 Reporting integration layer (V4-P1)
New:
* `src/frontend/packages/api-client/src/lw/{index,reportTransport,uploadTransport,errors,routes}.ts` and tests `lw/{reportTransport,routes,errors}.test.ts`
* `src/frontend/apps/web/src/pages/Lw16/aggregation/AggregationTrialBalancePage.tsx`, `aggregation.test.tsx`; `src/frontend/apps/web/src/messages.lwb1.aggregation.ts`
* `src/frontend/e2e-fullstack/specs/e2e-lwv3-reports-operational.spec.ts`, `e2e-lwv3-reports-documents.spec.ts`, `e2e-lwv3-reports-stock-receivables.spec.ts`, `e2e-lwv3-reports-denials.spec.ts` (API-level: 401, 403-before-400, 200 shape, branch scope, 409/501 gated)
* `docs/evidence/lw-v4/**`
edit_existing: `src/frontend/packages/api-client/src/index.ts` (one re-export line), `src/frontend/apps/web/src/messages.ts` (one import block). Do NOT edit `Lw16/kit/*` (V3 has unmerged edits), `screenRegistry.tsx` (needs Cloud-recorded rows), `App.tsx`, `packages/ui/**`, `components.tsx`, `commands/`. Stretch: `messages.errors.ts`/`errorCodes.test.ts` additions only for surfaced codes, serialized after the Cloud errorcodes merge (merge not verified).

### 3.2 P-M4-2 Operations (V4-P2)
New: `src/frontend/apps/web/src/pages/Lw26/bank-workbench/StatementImportPage.tsx`, `statementImport.test.tsx`; `messages.lwb1.bankimport.ts`; `src/frontend/e2e-fullstack/specs/e2e-lwv3-operations.spec.ts` (import gate 501/413/415/409, bank read routes, recurring runs read, allocation read, cheque due alerts). Stretch F-06: `packages/api-client/src/lw/bankSession.ts` + test, `pages/Lw26/bank-workbench/selectionState.ts` + test. Never: template CRUD, allocation writes, designers, Screen B visual, host placement.

### 3.3 P-M4-3 QA scenarios
New: `src/frontend/e2e-fullstack/specs/e2e-lwv3-assistance-learning.spec.ts`, `e2e-lwv3-cascading-menu.spec.ts`; evidence in `docs/evidence/lw-v4/**`. Capability per docs: `docs/strategy/design/README.md` says browser/geometry/screenshot runs are Cloud's; `V4-PHASE-MANIFEST.json` + `hasm_console_v09.py` grant `frontend-browser` and `real-backend-e2e` to LW-V4 only (`npm --prefix src/frontend run typecheck|build|test`, `hasm-e2e smoke|v4|all`, shared WSL loopback 5433). Not executed by me: NOT VERIFIED. If it fails at launch the deliverable is PARTIAL and Cloud runs the exact head.

### 3.4 P-M4-4 (optional backend) recurring requeue and tick (F-07)
New: `src/backend/Hasm.Infrastructure/Recurring/RecurringRunRequeue.cs`, `RecurringSchedulerTick.cs`; `tests/unit/Hasm.Infrastructure.Tests/Recurring/RecurringRunRequeueTests.cs`, `RecurringSchedulerTickTests.cs`; `tests/integration/Hasm.Database.IntegrationTests/Recurring/RecurringRequeuePgTests.cs` (via `scripts/test-pg/local-pg-test.sh` only). Not touched: `RecurringEndpoints.cs` (retry stays 501), hosting, `RecurringRunEngine.cs`. Needs a backend admission profile.

## 4. Dependencies and reservations

| Phase | COORDINATION rows | Other owners | Dependencies / Cloud later |
|---|---|---|---|
| P-M4-1 | LW-V4-P1 (RESERVED-AT-PIN); overlaps LW-V3 allowlist and `e2e-lwv3-*` (V3 delivered none) | Codex: `App.tsx` route table, `AppShell`, `WorkspaceFrame.tsx`, `Tabs.tsx`, `app.css`, `packages/ui`, `components.tsx`, `commands/`; no codex commit after 2026-12-14, out of usage until 2026-12-19 (COORDINATION (q)) | mapped routes (`V4-ENDPOINT-READINESS` s2); V3 edits `Lw16/kit/ReportScreen.tsx`, `reportSpec.ts` (plan avoids them). Cloud: registration rows, transport injection, errorcodes merge |
| P-M4-2 | LW-V4-P2 | Cloud/Codex for Screen B, allocation host (DS-16/17 review pending) | statement store registration (`BankReconciliationApiSetup.cs:25`), 0074 activation, presets: Cloud |
| P-M4-3 | `e2e-lwv3-*` (V3 row, unused) | none | fixtures `harness/fixture-*.mjs` read-only; spec-count pin if any (NOT VERIFIED) |
| P-M4-4 | `Recurring/*` free beyond M2's 49 paths | `Inbox/` NC-S1..S3 | D-663 confirmation; route wiring/hosting/presets Cloud |
Still reserved: `docs/runbooks/linux/*` (LW-BATCH1), `Inbox/`, `Hasm.Api` wiring, `PermissionCatalog`, presets, PG registry, generated schema files.

## 5. Minimum reviewed source base

* Frontend phases: `acfacd265` (2026-12-16, merge of `claude/m2-cloud-fixes`, round-2 approve, `docs/review-records/lbm-lb-master-02-full-review-2026-12-16.md`) contains the 24 `Lw16` files, `Lw26`, `Lw27`, `messages.lwb1.*`, `screenRegistry.tsx` (empty `REGISTERED_SCREENS`), e2e through `e2e-019`, and the entity-lookup mapping (`claude/n4b-lookup-route-mapping` is an ancestor). Integration head `b6950e0fe` is 10 later commits with no `src/` change; either works. The screens were reviewed functional-only (`local-v2-intake-opus-2026-12-15.md`; integration approve at `ce74179d3`; design gate open). `origin/main` `e1da17897` is NOT sufficient (0 `pages/Lw*` files).
* Do not include: LW-V3 (REQUEST CHANGES; only its three code-safe kit paths `ReportScreen.tsx`, `reportSpec.ts`, `entityPicker.test.tsx` could be carried, with open gate M-1), `local/lb-master-03-full`, console runtime content.
* P-M4-4: integration head (needs `RecurringRunEngine`, ledger, 0079 template store). Lead pins the SHA.

## 6. Acceptance criteria

P-M4-1: adapters unit-tested with a fake transport (each route of ENDPOINT-READINESS s2 typed, unknown query keys rejected, file routes require `format`, errors map to `ApiError` with server code preserved, no client authorization or arithmetic); aggregation page shows exact server strings, `isPartialScope` badge, gated/501/403 states, AR/EN catalog parity, existing kit unchanged, no new shared component or CSS; four E2E specs executed via `hasm-e2e v4` with executed = expected, zero skipped, authorized and denied cases (default-admin 403 on no-preset routes reported as expected, 501 as 501); frontend typecheck, build and unit suite green or failures listed; three-size browser evidence not claimed unless executed; evidence lists tested vs not tested and each Cloud request.
P-M4-2: Screen A exactly per DS-05 s1 (account `Combobox`, CSV-only chooser <= 10 MiB, template link, 200 vs 201 result, `409 statement_file_already_imported` with original reference, 413, 415, gated 501 panel), input preserved on refusal, AR/EN, keyboard, unit tests per refusal, API-level E2E; stretch adapters: selection never mutates, exact decimals.
P-M4-3: each spec asserts only documented existing behaviour (toggle and persistence at documented scope, cascade expand/collapse, active route, keyboard, RTL/LTR, permitted/denied entries, no horizontal overflow at approved sizes), restores state in `finally`, recorded executed or NOT RUN.
P-M4-4: unit tests per port (30-minute stale claim, bounded attempts, idempotent requeue key, company isolation, never produces or posts a document, never auto-approves beyond submit-into-approval); PG class via the wrapper with exact count; retry route stays 501.
Common: no migration, protected file, permission code, preset, registration or other existing-file edit; evidence bound to the exact head.

## 7. Effort (agent-hours, ESTIMATE +/-40%)

Basis: inventory rates (T-UI-002 88 h / 11 units ~8 h per unit with gates; T-QA-005 8 (4/18); T-QA-006 14 (8/32)); delivered LW-M16 kit shows a report page + test + catalog ~4-6 h.

| Phase | Components | Hours |
|---|---|---|
| P-M4-1 | adapters+tests 8-12; aggregation page 5-8; four E2E specs 14-22 | 27-42 |
| P-M4-2 | Screen A 9-14; operations E2E 6-10 | 15-24 |
| P-M4-3 | assistance/learning 6-10; cascading menu 6-10 | 12-20 |
| Core | | 54-86 (mid ~70) |
| Stretch F-06 | adapters, selection logic, tests | 8-14 |
| Stretch errors | after errorcodes merge | 2-4 |
| P-M4-4 optional | requeue 6-9, tick 4-7 incl. PG | 10-16 |

## 8. Owner blockers (none blocks the core package; all concern HELD items)

| Row | Blocks |
|---|---|
| `OWNER-2026-12-14-PENDING-LICENSING-N1`, D-569, `OWNER-2026-12-11-L4A-LICENSED-OVER-LIMIT` | licensing screens, N-1 |
| `OWNER-2026-12-14-PENDING-CP4A-S6-REV6` (DP-06/15) | purchasing S6+ and screens |
| `OWNER-2026-12-14-PENDING-M2B-OQ1-OQ2` (DP-04/05/14), `OWNER-AUTHORIZATION-CONSOLIDATED-2026-12-15`, `MIGRATION-NUMBER-ALLOCATION` | migration wizard, 3.27, migrations 0083+ |
| `OWNER-2026-12-14-PENDING-BACKUP-R1-R5`, `4.3-ACT`, `CUTOVER-ACT`, `REL-ACC` | backup UI, activation |
| `OWNER-2026-12-14-PENDING-S5-SESSION-REVOKE` | identity recovery |
| `OWNER-2026-12-14-PENDING-LINUX-SERVER-SCOPE` (register PENDING, QUESTION-REGISTER records an answer: conflicting) | further Linux work |
| `OWNER-2026-12-10-E4-S1-OPEN-QUESTIONS`, `OWNER-2026-12-14-INSTALLER-EXEMPTION-PATCH` | installer E5-E11 |
| DP-03/DP-17, DP-07 (P11), DP-11 (D-214), Q-PT-4, Q-TAX-001/002, Sitting A presets | designers, inter-branch, posting, statements, tax, role admin |
`OWNER-2026-12-14-PENDING-LWM14-EXPORT-CODES` is RESOLVED by D-638 (catalogue-only codes, no preset): not a blocker; default admins still get 403 on no-preset routes. Lead confirmations needed (not owner): V4 PIN and base, registration rows, D-663 for P-M4-4, per-screen clearance for held UI.

## 9. Ranked recommended package and held list

1. P-M4-1 Reporting integration layer (27-42 h): `api-client/lw` adapters, aggregation screen, four API-level E2E specs.
2. P-M4-2 Operations (15-24 h): statement import Screen A plus operations E2E.
3. P-M4-3 QA scenarios (12-20 h): V-7 assistance/Learning Mode, SRS 21.9 cascading menus.
4. Core total 54-86 h, new files except two one-line edits, startable on `acfacd265` or the head.
5. Stretch A: Screen B non-visual adapters/selection logic (8-14 h).
6. Stretch B: error-catalog additions (2-4 h).
7. Optional separate backend package P-M4-4 (10-16 h) once D-663 is confirmed and a backend admission profile exists.
8. Launch route: LW-V4 on the existing V4 runtime (`P-REPORTING`, `P-OPERATIONS`); P-M4-3 specs fit the same `v4` suite.
9. No padding: no documentation, duplicate tests, review fixes or LB-MASTER-03 redelivery.
10. More than ~80 h is only possible by adding held UI after per-screen clearance (F-08, F-09) or after Cloud decisions unblock backend rows.

Held: designers and preview UI; purchasing/sales screens; Screen B visual and allocation host; inter-branch; NC settings and security-notice inbox; migration wizard; licensing/update/offline/role/backup/tax/FX/cheque-write screens; all posting, migration-dependent and Cloud-security backend; 4.6 S2; documentation items; B-5; QA-03.

## 10. Conflicts and inconsistencies

1. Runtime mismatch: the MASTER-03 candidate runtime (`23ab0bd9f`) is fixed to `lb-master-03-full`, five phases, 17 new C# paths, no UI/npm/E2E (`next-d/RUNTIME-VALIDATION.md`). Only the V4 runtime carries frontend and E2E. A backend "LB-MASTER-04" would need a further owner-approved compatibility update; none is authorized in any record I read.
2. The brief lists "previous Local V3/V4 deliveries"; I found V3 but no V4 delivery on any of 1,016 refs; COORDINATION shows LW-V4-P1/P2 RESERVED-AT-PIN. If V4 was delivered unpushed, P-M4-1/2 are void: lead to confirm.
3. `REMAINING-WORK-RECONCILIATION.md` says "8 report routes unmapped until export codes are decided (DP-01)"; `V4-ENDPOINT-READINESS` shows all route groups mapped and DP-01 is RESOLVED by D-638. The residual is permission (no preset), not mapping.
4. `V4-ENDPOINT-READINESS` row L1 (lookup not mapped) is stale: `claude/n4b-lookup-route-mapping` is an ancestor of the integration.
5. COORDINATION reserves overlapping trees to LW-V3 and LW-V4; V3 is unmerged with open gate M-1 and edits `Lw16/kit/*`. The plan avoids kit edits.
6. Cloud-held `m2-cloud-fixes` areas are stale as a hold (branch merged).
7. `OWNER-2026-12-14-PENDING-LINUX-SERVER-SCOPE` and N-321-1/2 appear both open and answered in different documents.
8. The integration head moved during the work; all SHAs here are exact.

## 11. NOT VERIFIED

Compilation or tests of any proposed path; V4 runtime installation and E2E runner on the owner machine (Chromium, PostgreSQL 16, `node_modules`); a protected spec-count pin for `e2e-lwv3-*`; hosted CI; whether the Cloud errorcodes merge landed; registration rows timing; visual fidelity (Cloud's G1); unpushed local branches (only origin searched).
