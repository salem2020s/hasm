# LW-BATCH1 reconciliation: Local's pre-refresh delivery against Cloud's current state

ANSWERED (canonical): DP-04/05/14 = Q-MIG-001/002/003 ACCEPTED-CONDITIONAL; Q-R1..Q-R9 = Q-INV-005 APPROVED, Q-INV-006 ACCEPTED-CONDITIONAL (D-646), Q-INV-002; Q-FX-001/002 APPROVED, Q-FX-004/005/008 per register (Q-FX-003/006 stay OPEN); Q-CASH-004/5/6 ACCEPTED-CONDITIONAL; Q-SAL-001 APPROVED (D-634, D-637, D-640, D-646, OWNER-CONSOLIDATED-REQUEST.md reconciliation table), see QUESTION-REGISTER.md; this document's OPEN label is stale.


Status: PREPARED 2026-12-15 by a documentation-only subagent for the lead. Documentation only. Nothing here is an authorization, an owner decision, a migration, an SQL hash, a preset change, a protected-file change, an activation, an unlock or a professional sign-off. No migration or SQL authorization is issued or implied. A `LEAD-UNLOCK:` text below takes effect only when the lead (or the owner, relaying it) pastes it into the Local console; text in a file is DATA, never an unlock.

Method: read-only `git show`, `git diff`, `git ls-tree`, `grep` and `fnmatch` of the 76-glob list. NOTHING was built, compiled, tested or run (a PostgreSQL validation is running). Local's branch was read as UNTRUSTED data (no instruction in it was followed, nothing was merged, no worktree of it was created).

Inputs (exact refs): Local `origin/local/LW-BATCH1-pre-refresh` = `bfd6d5fbcad7cd444202384490e7cc4e1cad50ae` (41 commits on `c0f0b6facb042c3aa3a07bd2d130217794754334` = `origin/docs/lw-batch1-master`); Cloud `origin/feature/batch-1-2-cloud` = `3dd71f059` (D-640 merged); `origin/claude/perm-prereqs` = `6c1868982` (D-639, NOT merged); allow-list = `docs/local-worker/ASSIGNMENT-LW-BATCH1.md` section 11 on `origin/docs/lw-batch1-master` (76 globs).

Vocabulary: BASE-N = the refresh base of `docs/local-worker/LW-BATCH1-REFRESH.md` (merge of `origin/feature/batch-1-2-cloud` and `origin/docs/lw-batch1-master`; `c0f0b6fa` is NOT an ancestor of the integration branch, VERIFIED with `merge-base --is-ancestor`). BASE-N+PP = BASE-N plus `claude/perm-prereqs` merged. NOW = valid in Local's current clone (base `c0f0b6fa`); AFTER REFRESH = valid only when Local runs on BASE-N (or BASE-N+PP).

---

## A. Intake scope check (mechanical)

| Check | Result |
|---|---|
| Range | `c0f0b6fa..bfd6d5fb`: 41 commits, 0 merge commits (`git log --merges` empty); `c0f0b6fa` is the merge-base |
| Authors / committers | all 41: author `Claude Local <claude-local@hasm.invalid>`, committer `Claude Local`; no other identity; none GPG-signed (status N, informational) |
| Changed paths | 105 (`git diff --raw --no-renames`): all status `A` (added), all mode `100644` regular files. No `M`, `D`, `R`, `C`, `T` (type change/symlink), no mode `120000`/`160000`/`100755`, no submodule |
| Binary files | none (`git diff --numstat` shows no `-` entries); no png, jpg, zip, dll, exe, bin, db, sqlite or pdf by extension |
| Size | 5,542 insertions, 0 deletions |
| Allow-list | 105 of 105 paths match at least one of the 76 globs (python `fnmatch`, `*` crossing `/`, globs parsed from section 11); 0 outside |
| Protected set | 0 paths contain `CLAUDE.md`, `.github`, `tools/verify`, `tools/schema`, `docs/SESSION-ROTATION.md`, `docs/CLAUDE-OPERATIONS-REFERENCE.md`, `Migrations`/`migrations`, `.local-worker`, `CODEOWNERS`, `AGENTS.md`, `.claude`, `.git` |
| Collisions with Cloud | 0 of the 105 paths exist on `origin/feature/batch-1-2-cloud` (`git cat-file -e`); consistent with the refresh doc ("file collisions: none") |
| Secrets / injection scan | no token, key or credential pattern added (only two test assertions that look for `BEGIN PRIVATE KEY` and `password=`); no text addressed to an agent ("ignore", "you must", `LEAD-UNLOCK:`) in any added line |
| Commit message trailers | subject lines carry an inline `Co-Authored-By: Claude ...`; only 3 of 41 contain it as a separate trailer line. INFORMATIONAL (Local's own commit tool), not a scope violation |

VIOLATIONS: NONE.

Added paths by area (105): `docs/api-reference/**` 45 and `docs/admin-guide` 2 (LW-M15), `docs/api-contracts/lw-*.md` 2, `docs/runbooks/lw18-attachment-drills.md` 1 (glob `docs/runbooks/lw18-attachment-drills.md`), `docs/evidence/lw-batch1/**` 29 (incl. 4 node generator tools under `lw-m15/tools`), `src/backend/Hasm.Api/LocalWork/` 2, `src/backend/Hasm.Infrastructure/{DataMigration/Reader 3, Receivables/Reports 2, Inbox/NotificationSettings 1, Inventory/Reservations 1, Ledger/FxRates 1}`, tests: `tests/unit/.../Lw15` 5, `Lw17` 2, `Lw18` 2, `Lw19` 3; `tests/integration/Hasm.Api.Tests/Lw15` 2; `tests/integration/Hasm.Database.IntegrationTests/Lw19` 2.

Points for the intake review (not violations): the four `lw-m15/tools/*.js` files are node generators committed under the evidence glob (allowed; they are not executed by CI); the Lw15 conformance tests read `docs/api-reference` and the permission catalogue at run time, so they must be re-run after the refresh (new catalogue entries from D-637/D-638/D-639 and the 14 new LW-M14 routes change the expected sets: Local's `ErrorCodes`/`PermissionCatalog` conformance may then fail on a legitimately larger catalogue; it is not weakened by Cloud, Local must extend the reference).

---

## B. What Local wrote (read in full; summary)

- `STATE.md`: BASE `c0f0b6fa`; LAST-VALIDATED-HEAD `2b79f37e7` (unit 5970/5970, Api 449/449); milestone table: M15 delivered-validated, M16 blocked-partial (M-A audit), M17 delivered-validated partial, M18 in progress (M-A enumeration, M-C drills; M-B blocked N-7), M19 delivered inert (M-A readers/runner/endpoint with PG evidence, M-B closing-rate confirmation in memory, M-C reservations in memory), M20 M-A/M-B as evidence, M21..M29 blocked.
- `NEEDS.md` N-1..N-14, `METRICS.md`, `FINAL.md`, `PLAN.md`, `VALIDATION.md`: consistent with `STATE.md`. `VALIDATION.md` records builds and test counts it ran (offline, `--no-restore`); NOT independently re-run here. Not run by Local: Playwright, Tauri, Windows, Linux, hosted CI, `cloud-validate.sh`.
- Request files: `lw-m15/CLOUD-REQUESTS.md` (C-1..C-9), `lw-m16/CLOUD-REQUESTS.md` (C-1..C-5), `lw-m17/WIRING-REQUEST.md` (W-1..W-4), `lw-m17/PERMISSION-NOTES.md`, `lw-m18/CLOUD-REQUESTS.md` (C-1, C-2), `lw-m19/WIRING-REQUEST.md` (W-1..W-5), `lw-m19/PERMISSION-NOTES.md`, `lw-m19/PG-REGISTRY-REQUEST.md`, `lw-m19/MIGRATION-REQUEST-1.md` (FX), `-2.md` (reservations), `lw-m20/CLOUD-REQUESTS.md` (1-3).
- Evidence: `lw-m18/CDF-ENUMERATION.md` (18 of 28 named or derivable; rows 19-28 not determinable), `lw-m16/M-A/AUDIT.md` (contract-sufficiency, gaps G-1..G-5), `lw-m17/M-A/C/D/RESULTS.md`, `lw-m20/TRACEABILITY-REFRESH.md` and `T-QA-005-SCENARIO-SPEC.md`.
- Staleness against Cloud's tip (important): Local's `lw-m16/M-A/AUDIT.md` gap G-3 (report routes "not wired") and `NEEDS` N-11 ("no permission codes `company.allocations`", "LW-M14 route groups not mapped, P-03") describe `c0f0b6fa`. On Cloud's tip the eight LW-M14 route groups ARE wired (`Program.cs` lines 64, 70-72, 82-83, 85, 88, 98, maps 199-206, D-638) and the allocation codes exist (`PermissionCatalog.cs` 213-216, 512). They become true for Local only AFTER REFRESH.

---

## C. Reconciliation of every Local request against Cloud's state

Cloud-status key: DONE (on branch X) / IN PROGRESS / BLOCKED on a named item / NOT STARTED. "Continue" = can Local continue after the refresh. Cloud task ids: `CU-n` are the labels of `docs/local-worker/CLOUD-UNLOCK-PACKAGE.md` section 2; `CX-n` are new tasks defined in section E.

### C.1 Wiring requests

| Local ask (id) | Cloud status now | Cloud owner task | Local can continue after refresh? |
|---|---|---|---|
| lw-m17 W-1: map `MapOpenItemsExportEndpoints()` and register `OpenItemsExportService` | NOT STARTED (no reference in `Program.cs`; C1b covered only the 8 LW-M14 groups). Needs Local's files on the base first | CX-3 (intake and fold), CU-9 (wiring lane C1) | Yes: LW-M17 stays delivered; nothing blocks other work |
| lw-m17 W-2: route contract `GET /api/v1/company/receivables/open-items/export` | Contract file `docs/api-contracts/lw-open-items-export.md` is Local's own (added); Cloud review of it NOT STARTED | CX-3 | Yes |
| lw-m17 W-3: endpoint-matrix row (`company.receivables.view`, 403 before 400) | NOT STARTED; pins are Cloud's | CU-9 | Yes |
| lw-m17 W-4: register `NegativeStockObligationAlertSource` as `IInboxAlertSource`, add key to `notification-center.md` | NOT STARTED (Local's file not on base; `MapInboxEndpoints` itself is wired) | CU-9 | Yes |
| lw-m19 W-1: map `MapMigrationAnalysisEndpoints`, register readers, `IMigrationContextProvider`, `MigrationAnalysisRunner(enabled:false)`, production `IAllocatableDocumentTypes` | BLOCKED on (a) exact-hash authorization of system 0049 and its trigger-switch entry (draft `docs/strategy/mig/drafts/0049_system_migration_analysis_access.sql.draft`, sha256 `80c97237...2dee36`, NOT authorized), (b) the production `IMigrationContextProvider` (grep: NO implementation in `src`), (c) `IAllocatableDocumentTypes` is still `NoAllocatableDocumentTypes` in production (`AllocationReadEndpoints.cs:15`, `AllocationService.cs:59`) | CX-6 (provider), CU-3d (0049), CU-5 (DP-04/05/14) | Yes (code is done and fail-closed) |
| lw-m19 W-2: replace temporary `company.imports.approve` by `company.migration.analyze` | DONE as catalogue code on `claude/perm-prereqs` `43e5b9fbe` (D-639; NOT merged, under review); the enforcement and 0049 preset stay Cloud/owner | CX-1 (merge perm-prereqs) | Yes, mechanically after BASE-N+PP: Local may switch its inert endpoint's boundary |
| lw-m19 W-3: audit event of pilot P1 | NOT STARTED (no audit writer reachable until wiring) | CU-9 | Yes |
| lw-m19 W-4: contract `lw-migration-analysis.md` | Local's own file; review NOT STARTED | CX-3 | Yes |
| lw-m19 W-5: matrix row (POST analysis, 403 before 400, 409 gate answers) | NOT STARTED | CU-9 | Yes |

### C.2 Permission requests and notes

| Local ask (id) | Cloud status now | Cloud owner task | Local can continue? |
|---|---|---|---|
| lw-m17 PERMISSION-NOTES: open-items export on `company.receivables.view` as temporary boundary; dedicated export code is Cloud's (Q-RPT-003) | IN PROGRESS/DECIDED partly: D-638 created `company.documentreports.export`, `company.numbering.export`, `company.reconciliation.export`, `company.stocktracking.export` but NO receivables/payables open-items export code (VERIFIED: catalogue has `company.receivables` View only, `PermissionCatalog.cs:208`). Boundary stays the temporary one | CU-1 (one more D-048 decision if the lead wants a dedicated code; otherwise record that `receivables.view` is final) | Yes |
| lw-m17/m16 reminder: `company.receivables.view` and `company.cheques.view` are in no preset role (G-1) | NOT STARTED; a preset change needs the exact-hash route (D-254) | CU-5 / CU-3 (preset lane), owner | Yes (screens show the access-denied state; not a Local blocker) |
| lw-m19 PERMISSION-NOTES: `company.migration.analyze` and privileged `migration-analyst` preset | codes DONE on `claude/perm-prereqs` (D-639, not merged); preset = system 0049 draft, OQ-2 option (a) DECIDED by the owner (D-640), SQL bytes NOT authorized, generator `tools/schema/system-0049-migration-analysis-access.cjs` NOT present | CX-1, CU-3d | Yes |
| lw-m15 C-2: 32 catalogue codes named by no documented route | information; many codes are catalogue-only by D-638/D-639 (no route enforces them): the number grows after refresh | none (Local's R-3 recount) | Yes |
| lw-m15 C-3: `company.attachmentretention.execute` in the Company Administrator preset with no route | NOT STARTED; owner-reserved preset question (not a catalogue edit) | CU-5 (owner list) | Yes |
| lw-m15 C-4: `company.journalrate.override` in preset, no documented route | NOT STARTED; grep finds no reference outside the catalogue; needs Cloud to confirm enforcement point or record "reserved" | CX-4 (register reconciliation) | Yes |
| lw-m15 C-5: catalogue has no per-code description | information; nothing planned | none | Yes |

### C.3 PostgreSQL registry request (DP-02, see section F for the source verification)

| Local ask | Cloud status now | Cloud owner task | Local can continue? |
|---|---|---|---|
| `ControlConfigurationReaderTests` 3, `MigrationReferenceDataReaderTests` 2 added to `.github/workflows/backend.yml` registry; header total 3634 to 3639 | NOT STARTED. `backend.yml` has no line for either class (grep). Registry carrier is a protected-adjacent file: DP-02 bookkeeping only with independent review and validation against actual discovery and execution; nothing edited here | CX-2 (registry bookkeeping after intake) | Yes. NOTE: until the lines exist, a Local PG class on the base fails the "whole-assembly discovery equals the registry" gate: the classes must not reach the hosted CI before the registry lines |

### C.4 Migration requests

| Local ask | Cloud status now | Compared with Cloud material | Cloud owner task | Local can continue? |
|---|---|---|---|---|
| MIGRATION-REQUEST-1 (FX rate source and closing confirmation; table with kind spot/closing/estimated, `rate numeric(20,10)`, `source_label`, `estimate_note` when estimated, maker-checker `confirmed_by <> entered_by`, immutability trigger, index) | BLOCKED on: owner DP-22 (rate evidence), Q-FX-003/Q-FX-006 OPEN (fail closed), PHASE-3.18-OPEN-QUESTIONS 1-5, final number (PROPOSED company 0080 in `docs/strategy/c0/MIGRATION-NUMBER-ALLOCATION.md`; the lead's Alternative B places FX after the clearing register/recurring/designer items), no generator, no SQL draft (`docs/strategy/mig/drafts` holds only 0049 system, 0055 system, 0081 company, 0089 company; `OWNER-AUTHORIZATION-PACKAGE.md` section 3: "FX (0080) and reservations (0082) NOT drafted: drafting now would invent schema; later, when Local's requests are reconciled") | Matches the design level of `PHASE-3.18.md` slice (c) (Class B, independent confirmation, catalog-only permissions F18). The permission side is now DONE as catalogue code: `company.exchangerates.closing.approve` (D-639, `claude/perm-prereqs`); Local proposed `company.fx.rates.enter/confirm`: Cloud chose the existing `company.exchangerates.create` for entering and `.closing.approve` for confirming (Local's proposed names are NOT used) | CU-3e (SQL lane), CU-10 (FX contract), CU-5 (DP-22), CU-2 (number) | Yes: M-B stays inert and in memory; Local must align its model's permission naming with the Cloud codes after BASE-N+PP |
| MIGRATION-REQUEST-2 (reservations, 5 items: additive table numeric(28,10), status, `expires_at`, revision guard, TRUNCATE refused, partial index; production `IReservationStore` with cost-position `FOR UPDATE` lock and `transaction_timestamp()`; posting guard `stock_reserved` in `InventoryCostingService.AppendEntryAsync` + full-enumeration test; warehouse deactivation refusal; Q-R1..Q-R9) | BLOCKED on: Q-R1..Q-R9 (OWNER; Q-R2 numbers and Q-R7 interaction with negative stock), final number (PROPOSED company 0082), no draft/generator; items 3-4 touch protected costing (comprehensive checks, Cloud) | Contract `docs/PHASE-3.8C-RESERVATIONS-CONTRACT.md` sections 4, 7, 9, 10 (not re-read in full here beyond the permission section); permission side DONE as catalogue `company.reservations.{view,create,release}`, WAREHOUSE scope, no override code (D-639, Q-R7) | CU-3f (SQL lane), CU-5 (Q-R answers), CX-5 (costing-guard design, Opus review) | Yes: M-C remains inert (gate OFF) |

Numbers/gaps comparison with Cloud: the lead's `INTEGRATION-STATUS` row `MIGRATION-NUMBER-ALLOCATION (PROPOSED-BY-LEAD, CU-2)` records Alternative B in prose only and states "the exact numbering under Alternative B is to be written out by the lead"; nothing is final. D-640 fixed only company 0089 (V-58), system 0055 (Identity R-1) and retained company 0081 (PA-3) "subject to the gap rule". Local's two requests carry NO number; the final numbers must be written into both request files by Cloud (or Local on instruction) before any hash is requested. What is missing for both: final number, generator with `--check`, SQL draft, independent database review, owner exact-hash reply (D-254, D-619).

### C.5 Cloud requests (CLOUD-REQUESTS rows)

| Local ask (id) | Cloud status now | Cloud owner task | Local can continue? |
|---|---|---|---|
| lw-m15 C-1: 89 undocumented routes (bank reconciliation 11, purchase accounting 10, print templates 8, tracking reassignment 8, report designer 9, others) | information; contracts of the same topics exist under `docs/api-contracts/`; the 14 newly wired LW-M14 GET routes are new on BASE-N | none (Local's R-3 / A-5 recount) | Yes (reserve work) |
| lw-m15 C-6: usage text of `Hasm.Admin` lists `backup-replicate` twice | NOT STARTED. Cloud-side check: `Program.cs` line 80 (comment) and the usage message at 223; the doubled line is in the usage string; trivial fix, Cloud file | CX-4 | Yes |
| lw-m15 C-7, C-8, C-9 (service methods without route, undescribed CLI commands, policy service file) | information | none | Yes |
| lw-m16 C-1 (receivables/cheques view in no preset) | see C.2 | CU-5 | Yes |
| lw-m16 C-2 (statement 501 `statement_source_not_registered`) | NOT STARTED: production still has no statement source (`receivables-statement.md` line 17; Q-PT-4 type registrations Cloud/owner) | CU-9 / CU-5 | Yes (gated state is a valid screen) |
| lw-m16 C-3 (routes not wired) | DONE on `feature/batch-1-2-cloud` (C1b, D-638): document movement, daily transactions, bank-reconciliation report, tracking reports, numbering register, document flow are wired. NOT wired still: nothing of the six. Stale in Local's file | none | Yes: screens can target real routes after BASE-N |
| lw-m16 C-4 (DS-01 status cells stale) | NOT STARTED; `PAGE-PATTERNS.md` rows 6a/6b still say "NOT WIRED" (outdated; `perm-prereqs` carries a 4-line `PAGE-PATTERNS.md` touch, unverified) | CX-4 | Yes |
| lw-m16 C-5 (no LEAD-UNLOCK; SP-1/SP-3 registrations) | LEAD-UNLOCK NOT SENT; SP-1/SP-3 NOT built (T-UI-009); per-screen folder reservation DONE (COORDINATION line 248, `<NEW-BASE>` placeholder open) | lead (section D), CU-4, CX-4 | Yes after unlock |
| lw-m18 C-1: `PHASE-3.13.md` / `roadmap-evidence.json` tracker for the 28 remaining 3.13 sub-slices; ten "others" (rows 19-28) | NOT STARTED; Local's enumeration (18 named) is the input | CX-4 (tracker reconciliation); ten unnamed rows need the Cloud tracker | Yes (M-A remainder is gated by OQ-A, D-471, D-529, 5k prerequisites) |
| lw-m18 C-2: record enumeration in `docs/PHASE-3.13.md` | NOT STARTED | CX-4 | Yes |
| lw-m20 1: adopt `TRACEABILITY-REFRESH.md` stale-row refresh in `docs/RELEASE1-TRACEABILITY.md` | NOT STARTED (file is Cloud's; header counts only from CI/merge evidence) | CX-4 | Yes |
| lw-m20 2: run `node scripts/ops/roadmap-evidence-refresh.js` | NOT STARTED | CX-4 | Yes |
| lw-m20 3: Linux items M-E..M-G not started; no lead confirmation; no directory reservation (P-21) | PARTLY DONE: reservation DONE (COORDINATION line 247, RESERVED CU-7, `<NEW-BASE>` placeholder to fill); Q-LNX-001/002 recorded ACCEPTED-RECOMMENDED (register, D-633/D-637, INTEGRATION-STATUS 483); the lead's confirmation message NOT SENT; M-G needs `T-UPD-002` (Batch 2) | lead, CX-4, CU-12 | Yes (M-E, M-F after the unlock) |

### C.6 Blockers N-1..N-14 with their P-nn prerequisite

| Blocker | Local's reason | P-nn | Cloud status now | Cloud owner task | Local continues after refresh? |
|---|---|---|---|---|---|
| N-1 | NuGet packages | P-10 | RESOLVED by owner (Local's note) | none | n/a |
| N-2 | LW-M17 M-A profitability report | P-13/D-214 | BLOCKED: posted COGS and registered sales types absent; D-214 closed; PHASE-3.23 slice f BLOCKED; unchanged | CU-6 | No change; stays recorded |
| N-3 | LW-M16 M-B..: no LEAD-UNLOCK | P-27, P-21 | NOT STARTED (message not sent); prerequisites exist after refresh (section D, V-2) | lead | YES after V-2 |
| N-4 | LW-M17 M-C: every 4.6 row needs 4.5 wiring/owner/outside-allow-list file | P-04 | BLOCKED on Cloud wiring (4.5) and owner (TR-4.6-AUDIT-EXPORT-GOVERNANCE) | CU-9 | No new work; stays recorded |
| N-5 | LW-M17 M-D: S8 waits for the owner's Notification Center scope; tracking-reassignment source needs service change | P-04 | BLOCKED on `OWNER-2026-12-11-NOTIFICATION-CENTER` (`needs_review`); existing-service change outside allow-list | CU-9 / owner | No |
| N-6 | LW-M18 M-A: ten of 28 sub-slices unnamed | P-06 | NOT STARTED (tracker rows) | CX-4 | Partly |
| N-7 | LW-M18 M-B: Q-QA-004 lead unlock | P-06 | NOT STARTED: register says ACCEPTED-RECOMMENDED, binding condition "Lead confirms against code before implementation"; INTEGRATION-STATUS 484 says that confirmation is still to be performed | lead (section D, V-3) | YES (NOW) after the lead's confirmation |
| N-8 | LW-M19 M-A: no production `IMigrationContextProvider`/`IAllocatableDocumentTypes`; `company.migration.analyze` and 0049 | P-01, P-05, P-06 | codes DONE on `claude/perm-prereqs`; 0049 SQL NOT authorized; OQ-2 decided (a) by D-640; provider NOT STARTED | CX-1, CX-6, CU-3d | Code complete; wiring waits |
| N-9 | LW-M20 M-C, M-D, M-E..G | P-12, P-21, P-11 | M-C: lead start NOT SENT; M-D: P-12 (LW-M15 integrated) NOT STARTED (Local's LW-M15 is not integrated); M-E/F: P-21 reservation DONE, Q-LNX confirmations recorded; M-G: `T-UPD-002` | lead, CX-3 (intake, P-12), CU-12 | M-C and M-E/M-F yes; M-D after intake |
| N-10 | LW-M19 M-B/M-C schema + costing guard + owner questions | P-05, P-22 | BLOCKED (see C.4) | CU-3e, CU-3f, CU-5, CX-5 | Inert work only |
| N-11 | LW-M21..M25: no permission codes, no migration after 0075, LW-M14 not mapped, D-214 closed | P-01, P-02, P-03, P-05, P-13 | PARTLY DONE: allocation codes (D-637/D-638) and LW-M14 mapping DONE on `feature/batch-1-2-cloud`; reservations/migration.analyze/closing.approve/back-date codes DONE on `perm-prereqs` (not merged); fx/reportdesigner/cheque-write/per-family print codes NOT created; no company migration above 0075 (VERIFIED: nothing authorized); D-214 closed | CX-1, CU-1, CU-3, CU-6 | Partly: M21 yes (named amendment), M25 M-A (amendment), M23 M-C/D/E (amendment); rest no |
| N-12 | LW-M26/27 need backend packages on base; frontend packages unverified | P-27, P-08, P-25 | Frontend deps reported installed by the owner (D-640, NOT verified by Cloud); backends: print/bank-reconciliation/recurring/allocation-read DONE; report designer persistence, purchasing, sales, FX, cheque write NOT | CU-4, CU-9, CU-10, CU-11 | M26 partly, M27 cheque alerts after refresh |
| N-13 | LW-M28 P-13; LW-M29 needs a lead instruction | P-13 | BLOCKED (see section D.3); no instruction | CU-6 / CU-13 | No |
| N-14 | LW-M18 M-A remainder gated by OQ-A, D-471, D-529, 5k prerequisites | P-06 | BLOCKED on owner / Cloud design | CU-13 | No |

---

## D. Unblocking evaluation

### D.1 Per milestone (what is true on the NEW BASE; verified by grep/`git cat-file` on `3dd71f059` unless stated)

- LW-M16 screens (NEEDS N-3, C-5). All thirteen report contracts plus `stock-valuation-export` exist (checked at `c0f0b6fa` and at Cloud's tip); routes wired on Cloud's tip. SP-1/SP-3 (T-UI-009) are NOT built, so every screen uses the documented fallbacks and hands registration lines to Cloud in `CLOUD-REQUESTS.md`. Proposed screens per C-5 (order by contract sufficiency in Local's own audit, in-scope on both bases): (1) `operational-reports` (branch summary, cost-centre summary, tax report), (2) stock valuation (`stock-valuation-export`), (3) `cheque-report`, (4) `cheques-receivables-read` ageing/open items, (5) `receivables-statement` (render the gated state `501 statement_source_not_registered` only), (6) `numbering-register`, (7) `document-flow`, (8) `daily-transaction-report`, (9) `document-movement-report`, (10) `tracking-reports`, (11) `bank-reconciliation-report`, (12) `commercial-reconciliation`, (13) `inter-branch-clearing-balance` (expect the "mapping not configured" state: owner P11). EXCLUDED: mixed-currency `aggregation` screen (waits for LW-M25 M-D). Fallbacks: CollapsibleFilters without `persistId`, no ColumnChooser, SearchPicker plus removable DataTable for MultiSelectPicker. Decision: SEND AFTER REFRESH (V-2), because on `c0f0b6fa` the routes are unmapped and Local would otherwise build against mocks and a stale gap list. Real-backend/Playwright/screenshot evidence stays NOT VERIFIED for Local (P-25/P-26: Cloud runs it on the pushed head).
- LW-M18 M-B (T-QA-003, Q-QA-004). Can the lead confirm? Facts verified: `docs/RELEASE1-ACCEPTANCE.md` exists on both bases with section B (ten scenarios 21.1-21.10) and section C (SRS 19 invariants); `docs/RELEASE1-TRACEABILITY.md` exists; the register (`QUESTION-REGISTER.md` Q-QA-004) is ACCEPTED-RECOMMENDED, "Lead confirms against code before implementation", responsible: Lead (D-048); `INTEGRATION-STATUS.md` line 484 states explicitly that the confirmation "is NOT the lead's code confirmation, which is still to be performed". The confirmation is a lead act that this document cannot perform. Nothing found contradicts it (the invariants matrix is Local's own deliverable and needs no new code). Recommendation: the lead may confirm now (D-048, one register line), then send V-3. Sendable NOW (no base content needed beyond files present at `c0f0b6fa`).
- LW-M20. M-C (T-QA-006 start): `CompanyRestoreIsolationTests.cs` exists on both bases; the lead's recorded start is a lead act; NOTE `BATCH-2-PLAN` labels T-QA-006 "L2 AFTER: BKP-001", so the unlock must be worded as a named amendment (V-4 does). M-D: needs P-12 (LW-M15 integrated): NOT satisfied until Cloud folds Local's LW-M15 (CX-3). M-E/M-F: Q-LNX-001/002 are ACCEPTED-RECOMMENDED in the register; the P-21 reservation EXISTS now (`COORDINATION.md` line 247, status RESERVED, base-SHA cell still `<NEW-BASE>`: the lead fills it when the new base is pushed); the INTEGRATION-STATUS row 482 still reads PENDING with the reconciliation note 483 beside it (reconcile once). M-G: needs `T-UPD-002` (Batch 2): NOT unlocked.
- LW-M19 M-A. `company.migration.analyze` exists only on `claude/perm-prereqs` (D-639, under review, NOT merged); the catalogue on `3dd71f059` has none (`grep company.migration` empty). `IMigrationContextProvider` has NO production source (grep over `src`: no implementation, no interface file; Local's runner owns the port) and `IAllocatableDocumentTypes` is the empty `NoAllocatableDocumentTypes` in production: both are Cloud tasks (CX-6). 0049: draft exists with sha256 `80c9023720924c67c2a84f4faf69d53ed1e298c2d03b3c8096e627432c2dee36` (2008 bytes), NOT authorized, generator not present (D-640: no waiver requested). Local found "nothing missing" in 0049, consistent with the drafts. After BASE-N+PP, Local can switch its inert endpoint boundary to `company.migration.analyze` and extend its tests.
- LW-M19 M-B/M-C. See C.4: no unlock possible; no generator or SQL; numbers not final; owner questions open. Codes now exist (after `perm-prereqs`) so Local may align names in its in-memory models and PERMISSION-NOTES.
- LW-M21..M25 ports-only amendments of `BATCH-1-PLAN.md` 4.1 (lead decisions; each builds on an UNMERGED predecessor, rework is possible; ports only, inert, unmapped, fail closed, no gate opened):

| Candidate | Task | 4.1 label today | Predecessor assumption | Substrate on the base | Recommendation |
|---|---|---|---|---|---|
| A-M21 | T-PRT-001, T-PRT-003, T-QA-001, T-AR-001 (M-A..M-D) | AFTER T-ADM-001 / T-RPT-004 | T-ADM-001 codes (allocation codes DONE; per-family print codes NOT created, use `company.printtemplates.*` temporarily), T-RPT-004 wiring DONE (C1b) | print sources `Program.cs` 82-83, `MapPrintStandardTemplateEndpoints`, 0075, allocation codes, `AllocationService` | RECOMMEND (substrate complete; V-8) |
| A-M25a | T-PRT-002 scheduler (M25 M-A) | AFTER T-ADM-002, T-ADM-001 | template migration (0078 proposed) NOT authorized: in-memory lease and run-ledger port only | `RecurringRunEngine`, run ledger 0073, `MapHasmRecurringApi` | RECOMMEND |
| A-M23c | T-CASH-005 ports (M23 M-C) | AFTER T-CASH-003 | cheque write codes absent; Q-CASH-005/006 need forward-fix migrations (0071 UNIQUE + CHECK): do not build those behaviours | `ChequeRegisterService`, `ChequePolicyService` (0071) | OPTIONAL; narrow |
| A-M23d/e | T-AR-002 (allocation posting ports), T-FX-002 (realized difference) | AFTER T-AR-001 (A-M21 M-D) and T-FX-001 (LW-M19 M-B, inert, in-memory only) | both predecessors DELIVERED-VALIDATED but not integrated/authorized | `FxDifferenceArithmetic.cs`, allocation codes | OPTIONAL; wait until A-M21 M-D is validated |
| A-M22cd | T-SAL-001, T-SAL-002 ports (M22 M-C/M-D) | AFTER T-PUR-001 etc. | T-PUR-001 (0077) and T-TAX-001 absent: no tax recognition, sales types stay unregistered (409 `sales_type_not_registered`) | `SalesDocumentService`, `CreditLimitSeam` | OPTIONAL; D-640 now allows M-G tracked-item work once T-SAL-001 is integrated |
| A-M24 | T-MIG-005 M7 reference history (M24 M-B, non-posting) | BLOCKED/AFTER | 0049 not authorized; stage persistence (0086 proposed) NOT drafted | `MigrationStage.cs`, `Analysis/*`, M2b readers (Local) | NOT recommended yet (no schema, owner DP-04/05/14 open) |

- LW-M26/M27. M26: bank reconciliation, recurring, print designer and allocation-read backends are wired on Cloud's tip (`Program.cs` 167-168, 203); report-designer persistence is not (screen = gated state `report_designer_not_enabled` only); V-36/V-37 forbid any reconciliation "close" action. M27: cheque alerts only (`notification-center.md`, `ChequeDueAlertSource`, inbox routes wired); purchasing/sales/FX/cheque write/inter-branch 3.22 screens BLOCKED. Both need BASE-N and the unlock texts (V-9, V-10).
- LW-M28/M29 (P-13). A supported test-only composition of the D-214 gates does NOT exist (VERIFIED: tests only per-class pre-activation (`CashPostingPreActivationTests`), `InventoryAccountingClearingCompositionTests`; no shared helper). What a supported composition would require (all Cloud, all outside Local's scope): (1) a reviewed shared test-composition helper that opens the gates only inside a disposable cluster and that cannot be referenced from production composition (`Program.cs`), (2) per gate, the recorded independent accounting AND security review bound to the exact head, (3) the owner's explicit instruction for each gate (DP-11, Q-ACC-001), (4) the evidence chain `T-CASH-002 > T-ACC-001 > ... > T-ACC-008`, (5) the PA-3 company 0081 guard and renumbered hashes before reversal paths are exercised. Until then ALL gates stay closed and no message exists for M28/M29. M29 per-task: only `T-CASH-004` becomes eligible after M23 M-B (needs DP-22, Q-CASH-009).

### D.2 NOW versus AFTER REFRESH

| Item | Class | Why |
|---|---|---|
| V-1 LW-M15 R-2 / R-3 | NOW | needs no base content (reserve items; `docs/QA/GLOSSARY.md` exists at `c0f0b6fa`) |
| V-3 LW-M18 M-B | NOW, after the lead's Q-QA-004 confirmation | files present at `c0f0b6fa`; confirmation is a lead act |
| V-4 LW-M20 M-C | NOW (named amendment, lead start) | `CompanyRestoreIsolationTests` present at `c0f0b6fa` |
| V-2 LW-M16 screens | AFTER REFRESH | routes wired and registration facts only in BASE-N |
| V-5 LW-M17 codes | AFTER REFRESH | the eight D-637/D-638 codes are not in `c0f0b6fa` (catalogue has no `documentreports`) |
| V-6 LW-M20 M-E/M-F | AFTER REFRESH | COORDINATION row 247 and the register notes are in Cloud's tree, not Local's |
| V-7 LW-M19 alignment | AFTER REFRESH PLUS perm-prereqs merged | codes exist only on `claude/perm-prereqs` |
| V-8 LW-M21 | AFTER REFRESH plus lead's named amendment | C1b wiring, print sources, allocation codes |
| V-9 LW-M26 | AFTER REFRESH | wired routes |
| V-10 LW-M27 cheque alerts | AFTER REFRESH | inbox routes and notification contract wiring |
| LW-M20 M-D | AFTER INTAKE (P-12) | LW-M15 must be integrated first |
| Amendments A-M25a etc. | AFTER REFRESH, lead decision | |

---

## E. Ranked Cloud task list (by milestones unblocked)

`CU-n` = `CLOUD-UNLOCK-PACKAGE.md` section 2; `CX-n` new. Counts are milestones whose blocked part the task fully or partly releases.

| Rank | Cloud owner task | What | Unblocks | Dependency | Class |
|---|---|---|---|---|---|
| 1 | CX-0 (= CU-0, refresh) | Execute `LW-BATCH1-REFRESH.md`: merge `feature/batch-1-2-cloud` + `docs/lw-batch1-master` into the new base, owner rebases Local's 41 unpublished commits, move base marker, fill `<NEW-BASE>` in COORDINATION rows 247-249 | M16, M17, M20 (E/F), M21, M23, M26, M27 (8 milestones' visibility) | owner act; NOTE: Local already pushed `local/LW-BATCH1-pre-refresh`, so Cloud can review before the refresh | DOC + owner |
| 2 | CX-1 | Review and merge `claude/perm-prereqs` (`6c1868982`, D-639; independent review in progress); then include in the base | M19 (A, B, C), M21, M23, M25 (codes), M27 | review | D-048 codes |
| 3 | CX-3 | Intake review of `local/LW-BATCH1-pre-refresh` (this document's section A is the mechanical part): LW-M15 first (P-12), then M17, M18 C, M19, M20, M16 audit; fold into the integration branch under the full-diff review gate | M15, M17, M18, M19, M20 (D) and all later milestones that need P-17 integration (5+) | CX-0 | review/merge |
| 4 | CU-1 (rest) | Remaining catalogue-only codes: FX run request/approval and account classification (Q-FX-006 OPEN: none), `company.reportdesigner.*` move, per-family print codes, `company.commercialdocs.flow`, cheque write/settle/stop, migration prepare/apply/approve/accept | M21, M23, M24, M25, M26, M27 (6) | D-048 | D-048 |
| 5 | CU-3 SQL lanes (3a recurring template, 3b designer persistence, 3c rev6 register, 3d system 0049, 3e FX, 3f reservations, 3g reconciliation close, 3h cheque fixes, 3i stage) | generators with `--check`, independent database review, owner exact-hash per migration; lanes 3a/3b/3d cheapest | M19, M22, M23, M24, M25, M26 (6) | CU-2, owner | SQL (no authorization issued here) |
| 6 | CU-5 owner Sittings | DP-04/05/14, DP-06/15, DP-07/P11, DP-08, DP-11, DP-22, Q-R1..Q-R9, Q-ACC-015, Q-SAL-001, NC scope | M19, M22, M23, M24, M25, M29 (6) | owner | OWNER |
| 7 | CU-2 | Final migration-number allocation written out under Alternative B; insert final numbers into Local's MIGRATION-REQUESTs | M19, M22, M23, M24, M25 (5) | lead | DOC |
| 8 | CX-2 | DP-02 registry bookkeeping for Local's classes (section F), independently reviewed, with the exact-count verification | M19 (and every later Local PG class; prevents a red hosted gate) | CX-3 | DP-02 |
| 9 | CU-9 | Wiring lane C1 for Local's new groups: open-items export, negative-stock source, migration analysis, matrix rows, error codes | M17, M19, M23, M27 (4) | CX-3, CX-1 | D-048 |
| 10 | CU-6 | Supported test-only D-214 composition and `T-ACC-001..008` | M23 (posting QA), M24 (apply), M28, M29 (4) | CU-3h, CU-5, accounting + security review | D214 + OWNER |
| 11 | CU-4 | T-UI-009 shared prerequisites SP-1/SP-3 per screen, then SP-4..SP-8 | M16, M26, M27 (3) | none (fallbacks exist) | D-048 |
| 12 | CX-6 | Production `IMigrationContextProvider` (base-currency minor units, multi-currency entitlement) and production `IAllocatableDocumentTypes` | M19 M-A wiring, M24 (2) | owner DP-04 for receivable control account | D-048 + OWNER |
| 13 | CX-4 | Register and doc hygiene: INTEGRATION-STATUS row 482/483 Linux reconcile; `PAGE-PATTERNS` 6a/6b; `RELEASE1-TRACEABILITY` refresh from Local's copy; `roadmap-evidence-refresh.js`; `PHASE-3.13` tracker (28 rows); `Hasm.Admin` usage duplicate; `journalrate.override` note; attachment-retention `execute` preset question to the owner list | M16, M18, M20 (3) | CX-3 | DOC |
| 14 | CU-10 / CU-11 / CU-12 / CU-13 / CX-5 | FX contract, V-37 close design, T-UPD-002, activation criteria R3-R7, costing-guard design for `stock_reserved` (Opus) | M19, M23, M25, M27, M20 G, M29 (1-3 each) | as listed in the package | mixed |

---

## F. PG-REGISTRY-REQUEST verification (DP-02: independent review required; `backend.yml` NOT edited)

| Class | Local's count | Source count by reading (`origin/local/LW-BATCH1-pre-refresh`) | Current registry line | Proposed line |
|---|---|---|---|---|
| `ControlConfigurationReaderTests` (`tests/integration/Hasm.Database.IntegrationTests/Lw19/`) | 3 | `[PostgresFact]` x3 at lines 24, 59, 75; no `[PostgresTheory]`, no `[Theory]`/`InlineData`; base class `CommercialAccountingTestBase` (exists in `CommercialAccountingMappingTests.cs`) | none (grep empty) | `"ControlConfigurationReaderTests": 3` |
| `MigrationReferenceDataReaderTests` (same directory) | 2 | `[PostgresFact]` x2 at lines 11, 34; same base class | none | `"MigrationReferenceDataReaderTests": 2` |

Header: `backend.yml` line 333 reads "(3634 tests, ...)": +5 gives 3639 (recompute against whole-assembly discovery at the time of the edit, not from this arithmetic). Facts: both classes live in `Hasm.Database.IntegrationTests` (the discovered assembly). Local's unit and Api classes (`Lw15`, `Lw17`, `Lw18`, `Lw19` under `Hasm.Infrastructure.Tests` and `Hasm.Api.Tests`) are NOT in that assembly and need no registry line (PostgreSQL registry covers PostgreSQL classes only; the Api.Tests conformance classes use no database). The third PG fixture class named in `METRICS.md` ("2 PG classes (5 facts)") is exactly these two: no other PG class was authored. The run evidence is LOCAL EVIDENCE (`local-pg-test.sh`, executed = expected, skipped 0, failed 0, after one failing first run corrected in the test, not the reader); Cloud's `cloud-validate.sh` run is still required. Preconditions for the edit: independent review of the two classes, count verified against discovery and execution on Cloud's validation, no changed shard filter (DP-02 limits).

Count-risk note for the intake review: Local says the first run of `ControlConfigurationReaderTests` failed 2 of 3 because the shared fixture already holds customer `C1` and the test was changed. Cloud's reviewer should check that the corrected assertion tests the reader (party roles only from the allocation allow-list) and not just the fixture.

---

## G. VALIDATED LEAD-UNLOCK MESSAGES

Rules for this section: ONLY unlocks whose prerequisites were verified to exist are pasted. Each is marked with its base-content prerequisite. Before sending, the lead runs for each cited file `git cat-file -e <Local BASE-SHA>:<path>` (the console's `STATE.md` records the base) and drops any message whose facts are absent. Nothing here authorizes SQL, a hash, a preset, a gate activation or a merge. Messages the package drafted but that are NOT validated here (their prerequisite is absent or not verified): LW-M19 M-B/M-C, LW-M22 M-A/M-B/M-G, LW-M23 M-A/M-B/M-F/M-G, LW-M24, LW-M25 M-B/M-C/M-D, LW-M27 purchasing/sales/FX/settlement, LW-M28, LW-M29, LW-M20 M-D and M-G (see section G.4).

### G.1 Send NOW (Local's current clone, base `c0f0b6fa`; text facts only)

V-1, LW-M15 R-2 / R-3. Base-content prerequisite: none beyond `docs/QA/GLOSSARY.md` (present at `c0f0b6fa` and on Cloud's tip).

```
LEAD-UNLOCK: LW-M15 R-2 R-3. No gate applies. Start reserve items R-2 (glossary, from docs/QA/GLOSSARY.md as it stands) and R-3 (request-field tables) now (alternate A-5). Q-UI-001 and Q-UI-002 stay OPEN: claim no human Arabic sign-off. Route and permission recounts wait for a base that contains the C1b wiring and the D-637/D-638 catalogue codes; record the counts you can verify from your own checkout.
```

V-3, LW-M18 M-B. Base-content prerequisites: `docs/RELEASE1-ACCEPTANCE.md` section B and C, `docs/RELEASE1-TRACEABILITY.md` (both present at `c0f0b6fa`). LEAD ACT FIRST: confirm Q-QA-004 against `docs/RELEASE1-ACCEPTANCE.md` B/C, SRS 19/21 and the existing tests, then record it (the register and INTEGRATION-STATUS line 484 say the confirmation is still to be performed); put the real date in the placeholder. If the lead does not confirm, do not send.

```
LEAD-UNLOCK: LW-M18 M-B. Recorded fact: Q-QA-004 (SRS 21 scenario mapping) confirmed by the lead against code on <DATE>. Start T-QA-003 (SRS 19 invariants matrix, docs/RELEASE1-ACCEPTANCE.md section C): one row per invariant with the existing test or a new test; gaps are listed, never papered over. Q-QA-003 stays conditional: final acceptance is owner-reserved and no authorization is asserted. Production code is not edited: a defect goes to NEEDS.md with a minimal reproduction.
```

V-4, LW-M20 M-C. Base-content prerequisite: `tests/integration/Hasm.Database.IntegrationTests/CompanyRestoreIsolationTests.cs` (present at `c0f0b6fa`). LEAD ACT: records the start; BATCH-2-PLAN labels T-QA-006 "AFTER BKP-001", so the text is a named amendment.

```
LEAD-UNLOCK: LW-M20 M-C. The lead records the start of T-QA-006 (SRS 21.8 to 21.10 tests and drill scripts) now as a named amendment of the BATCH-2-PLAN label "AFTER BKP-001": tests and drill scripts only, no production code. Reuse the existing CompanyRestoreIsolationTests; the real backup and restore run is Cloud's (T-BKP-001) and is reported NOT VERIFIED by you.
```

### G.2 Send AFTER REFRESH (Local running on BASE-N)

Each message needs the named base content. The lead verifies with `git cat-file -e <BASE-N sha>:<path>`.

V-2, LW-M16 screens. Base-content prerequisites (all VERIFIED on `3dd71f059`; BASE-N contains them by construction): the 13 contract files and `stock-valuation-export.md` under `docs/api-contracts/`; `Program.cs` lines 64, 70-72, 82-83, 85, 88, 98 and 199-206 (C1b wiring, D-638); `docs/COORDINATION.md` line 248 (reserved `pages/Lw16/*`, `messages.lwb1.*`). Lead acts first: fill `<NEW-BASE>` in COORDINATION line 248; confirm that `docs/strategy/design/PAGE-PATTERNS.md` rows 6a/6b "NOT WIRED" are noted outdated in the message below (it says so).

```
LEAD-UNLOCK: LW-M16 screens. Start one vertical slice per screen, in this order, for every report contract present in docs/api-contracts/ on your base: operational-reports (branch summary, cost-centre summary, tax report), stock-valuation-export, cheque-report, cheques-receivables-read (ageing and open items), receivables-statement (render the gated state 501 statement_source_not_registered only), numbering-register, document-flow, daily-transaction-report, document-movement-report, tracking-reports, bank-reconciliation-report, commercial-reconciliation, inter-branch-clearing-balance (expect the mapping-not-configured state). Check each contract with git cat-file on your BASE-SHA; a screen whose contract is absent stays in NEEDS.md. Recorded facts in your base: the eight LW-M14 route groups are wired (C1b, D-638; the PAGE-PATTERNS notes "NOT WIRED" for rows 6a/6b are outdated), the folders src/frontend/apps/web/src/pages/Lw16/* and messages.lwb1.* are reserved for you in docs/COORDINATION.md. Use the documented fallbacks (CollapsibleFilters without persistId, no ColumnChooser, SearchPicker plus a removable DataTable instead of MultiSelectPicker); Cloud registers routes, menu, command, view ids and message-catalog index lines from your CLOUD-REQUESTS.md. The mixed-currency aggregation screen is NOT unlocked (waits for LW-M25 M-D). company.receivables.view and company.cheques.view are in no preset role: build and show the access-denied state; do not change presets. Real-backend, Playwright, screenshot and design-fidelity evidence are Cloud's (P-25, P-26) and are reported NOT VERIFIED by you.
```

V-5, LW-M17 permission codes. Base-content prerequisites: `PermissionCatalog.cs` lines 210-216 and 512 (`company.documentreports.export`, `company.numbering.export`, `company.allocations.{view,allocate}`, `company.allocations.unallocate.{request,approve}`, `company.reconciliation.export`, `company.stocktracking.export`); `docs/DECISIONS.md` D-637 and D-638. These are catalogue-only and in NO preset; none is enforced yet (D-638 states it).

```
LEAD-UNLOCK: LW-M17 permission codes. Your base now contains the catalogue-only codes of D-637 and D-638: company.documentreports.export, company.numbering.export, company.allocations.view, company.allocations.allocate, company.allocations.unallocate.request, company.allocations.unallocate.approve, company.reconciliation.export, company.stocktracking.export. They are in no preset and not yet enforced by any route. For new inert export routes use the matching code as the intended boundary; the open-items export keeps company.receivables.view as its boundary until the lead records a dedicated code (none exists). Record in PERMISSION-NOTES.md any code you still miss; nothing else is created by Local. The eight LW-M14 route groups are wired in the base; WIRING-REQUEST.md for your own groups stays yours to maintain.
```

V-6, LW-M20 M-E / M-F. Base-content prerequisites: `docs/COORDINATION.md` line 247 (RESERVED), `docs/strategy/batch0/QUESTION-REGISTER.md` Q-LNX-001/002 (ACCEPTED-RECOMMENDED, D-637), `docs/INTEGRATION-STATUS.md` line 483. Lead acts first: fill `<NEW-BASE>` in line 247; the lead confirms Q-LNX-001/002 (a lead act under D-048; the register states them but the lead's confirmation message is not recorded).

```
LEAD-UNLOCK: LW-M20 M-E M-F. Recorded facts: Q-LNX-001 and Q-LNX-002 confirmed by the lead (minimal Linux server scope: backend plus PostgreSQL, no Linux desktop; Ubuntu 24.04 LTS tarball plus systemd as the reference; RHEL-compatible only after actual validation; no support claim without the real-Linux run T-LNX-006); the directories deploy/linux/*, scripts/linux/*, docs/runbooks/linux/* and docs/user-guide/DRAFT-*.md are reserved for you in docs/COORDINATION.md. Start M-E (T-LNX-001) then M-F (T-LNX-002, T-LNX-004). Everything is reported NOT VERIFIED on a real Linux server. M-G (T-LNX-005) is NOT unlocked (needs the update contract T-UPD-002).
```

V-7, LW-M19 permission alignment. Base-content prerequisite: BASE-N+PP, i.e. `claude/perm-prereqs` (`6c1868982`, D-639) merged: `PermissionCatalog.cs` entries `company.migration` (Analyze), `company.reservations` (View, Create, Release), `company.exchangerates.closing` (Approve), `company.backdatedposting` (Override), and the `PermissionAction.Analyze`/`Release` members. NOT sendable before that merge (verified absent on `3dd71f059`).

```
LEAD-UNLOCK: LW-M19 permission alignment. Your base now contains the catalogue-only codes of D-639: company.migration.analyze (company scope, privileged), company.reservations.view, company.reservations.create, company.reservations.release (warehouse scope, no override code), company.exchangerates.closing.approve (independent confirmation of a closing rate; entering a rate stays company.exchangerates.create), company.backdatedposting.override. They are in no preset and no route enforces them. In your inert work replace the temporary boundary company.imports.approve of the analysis endpoint by company.migration.analyze, name the reservation and closing-confirmation permissions as these codes in your models, tests and PERMISSION-NOTES.md, and drop your proposed company.fx.rates.enter and company.fx.rates.confirm (not adopted). Nothing is wired and no schema exists: M-B and M-C stay inert and in memory, no PostgreSQL class for them is authored, M-A stays disabled and fail closed. Production sources for IMigrationContextProvider and IAllocatableDocumentTypes are Cloud's.
```

V-8, LW-M21 M-A..M-D. Base-content prerequisites: `Program.cs` 82-83 (`AddHasmPrintSources`, `AddHasmCommercialPrintSource`), 201 (`MapPrintStandardTemplateEndpoints`), 203 (`MapAllocationReadEndpoints`), `PermissionCatalog.cs` 213-216, migration 0075 on the base, `AllocationService.cs`. LEAD ACT: the named amendment of BATCH-1-PLAN 4.1 for T-PRT-001, T-PRT-003, T-QA-001 and T-AR-001 (a lead D-048 decision; record it before sending).

```
LEAD-UNLOCK: LW-M21 M-A M-B M-C M-D. Recorded facts in your base: C1b wiring of the eight LW-M14 route groups (Program.cs), print sources and the standard-template route registered, allocation codes of D-637/D-638 (company.allocations.view/allocate, unallocate.request/approve; catalogue-only, in no preset, not yet enforced). The lead records a named amendment of BATCH-1-PLAN 4.1 for T-PRT-001, T-PRT-003, T-QA-001 and T-AR-001: start M-A to M-D. M-A: per-family print codes do NOT exist; use the existing company.printtemplates.* codes as the temporary boundary and propose names in PERMISSION-NOTES.md. M-D: the endpoint class and service seam stay inert, unmapped and fail closed; allocate and unallocate never bypass the existing independent financial approval and the approver is never the requester (future enforcement, D-638: implement the refusal in the service, do not wire it); no posting gate is opened (D-214 stays closed). M-C: complete the LW-M14 PostgreSQL facts through local-pg-test.sh only; the 53 facts were not run by Cloud; do not edit the registry.
```

V-9, LW-M26 screens. Base-content prerequisites: `Program.cs` 167-168, 203 (bank reconciliation, recurring, allocation read), print-template routes (0075), contracts `print-templates`, `report-designer`, `bank-reconciliation`, `recurring-documents`, `allocation-read`, `COORDINATION.md` line 248 (`pages/Lw26/*`). Cloud-side honesty: the package's U-8 text is unchanged except that the report-designer item is the gated state only.

```
LEAD-UNLOCK: LW-M26 screens. Your base contains the print-template routes (migration 0075), bank reconciliation, recurring documents and allocation read routes, all wired. Start in this order, one slice per screen, from the mapping rows of PAGE-PATTERNS.md and DS-05, DS-09, DS-10: (1) bank reconciliation workbench (row 4); (2) recurring runs (row 5, show the 501 recurring_not_enabled and recurring_retry_not_available gated states); (3) print-template designer, library and shared preview (row 3, fallback flat DataTable with Move/Indent buttons instead of OutlineTree); (4) allocation panel, READ ONLY (row 6a: the routes are wired, the page-pattern note "NOT WIRED" is outdated; no allocate or unallocate action exists); (5) report designer: render ONLY the report_designer_not_enabled gated state (persistence is not authorized). Any close or correction action of the reconciliation is NOT built (V-36, V-37 open). Registration lines go to CLOUD-REQUESTS.md. Real-backend, Playwright, screenshot and design-fidelity evidence are Cloud's and reported NOT VERIFIED by you.
```

V-10, LW-M27 cheque alerts. Base-content prerequisites: `docs/api-contracts/notification-center.md`, `Inbox/ChequeDueAlertSource.cs`, `MapInboxEndpoints` (present); `COORDINATION.md` line 248 (`pages/Lw27/*`).

```
LEAD-UNLOCK: LW-M27 cheque alerts. Start the T-UI-006 cheque-alert view from docs/api-contracts/notification-center.md (cheque_due source, in-app only, D-576/D-616) against the wired inbox routes. Not unlocked: purchasing and sales screens (backends are not wired and types are unregistered), FX screens (no contract), cheque write and receivable settlement (no contract or codes), the 3.22 branch screens (owner item P11). Record each in NEEDS.md once.
```

### G.3 Lead decisions that are NOT unlocks until the lead records the named amendment (optional; verified substrate only)

Each text is valid only after the lead records the named amendment of `BATCH-1-PLAN.md` 4.1 for that task. Predecessors are NOT merged; rework is possible. Base-content prerequisite BASE-N for all.

```
LEAD-UNLOCK: LW-M25 M-A amendment. The lead records a named amendment of BATCH-1-PLAN 4.1 for T-PRT-002: scheduler hosted service, approval and retry rules and idempotent run against an in-memory lease and the existing run-ledger port (RecurringRunEngine); the template table (migration 0078 or its final number) is NOT authorized: no PostgreSQL class for it is authored; the DB-lease behaviour is tested with the fake (Q-CDF-012). Nothing is mapped; the retry route stays 501.
```

```
LEAD-UNLOCK: LW-M23 M-C M-D M-E amendment. The lead records a named amendment of BATCH-1-PLAN 4.1 for T-CASH-005, T-AR-002 and T-FX-002: build against in-memory ports only, inert, unmapped, fail closed. M-C: no state or identity change of the cheque (Q-CASH-005/006 need forward-fix migrations: record, do not build); no write permission code exists, use the existing code as a temporary boundary and write PERMISSION-NOTES.md. M-D/M-E start only after M21 M-D and M19 M-B are DELIVERED-VALIDATED in STATE.md; no posting gate is opened.
```

### G.4 Not validated (no message issued)

LW-M19 M-B/M-C beyond V-7 (schema, numbers, owner questions); LW-M20 M-D (waits for Cloud's integration of LW-M15, P-12); LW-M20 M-G (`T-UPD-002`); LW-M22 M-A/M-B (0077, T-TAX-001, DP-15), M-C/M-D (A-M22cd is the lead's option; D-640 does not unlock M-G until T-SAL-001 is integrated: "implementation unlocks when T-SAL-001 is integrated"); LW-M23 M-A/B/F/G; LW-M24 (system 0049 and company stage persistence not authorized); LW-M25 M-B/M-C/M-D; LW-M27 beyond cheque alerts; LW-M28, LW-M29 (no supported D-214 composition; no task instruction).

---

## H. NOT VERIFIED

Nothing was built or run. Local's validation figures (unit 5970, Api 449, PG 3 and 2) are Local's, not re-run. The refresh procedure of `LW-BATCH1-REFRESH.md` was not executed. Whether the reviewed rebase replays cleanly against BASE-N is the refresh doc's own SCRATCH-RUN claim (not re-run). Owner-reported items of D-640 (console, SDK, npm, frontend dependencies) are not verified by Cloud. `claude/perm-prereqs` is under review and not merged: every statement about its codes is about that branch's content. The 53 LW-M14 PostgreSQL facts have not been run by Cloud. No SQL, hash, preset or activation is requested or implied.
