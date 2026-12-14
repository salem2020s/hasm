# Cross-batch dependencies

Status: documentation only. Recomputed after the Batch 0 reconciliation and ALLOCATION-V2 (five tasks added, 16 edges added, cut unchanged; Codex is not a dependency anywhere). Basis `origin/main` `bdaf9a99`. The cut: BATCH-1 = clusters CORE + SURF (80 tasks), BATCH-2 = clusters PLAT + UI + REL (63 tasks); definitions in `DEPENDENCY-MAP.md`, plans in `BATCH-1-PLAN.md` and `BATCH-2-PLAN.md`. All edges are PROPOSED (my reading), counts VERIFIED by script over the task data.

## 1. Count and direction

174 task-to-task edges exist (158 in the first draft, 16 added); 32 cross the cut (18.4 percent). 7 point from BATCH-1 to a prerequisite in BATCH-2 (E1 to E5 below plus the new E29 and E30); 25 point from BATCH-2 to a prerequisite in BATCH-1 (E6 to E28 plus the new E31 and E32). By type of the cross edges: 16 frontend-to-backend contract edges (UI units), 6 validation edges, 4 functional, 3 migration-order, 1 technical, 1 security, 1 Batch-0/owner. The executing environment does not change an edge: moving T-UI-002..006 to Local keeps every FB edge. In addition there are 7 SHARED-ARTEFACT couplings that are not task edges (section 3). No cycle crosses the cut: the BATCH-1 to BATCH-2 prerequisites (protected diffs, licensing counter, installer service path, migration register) do not themselves depend on BATCH-1 output except `T-LIC-003` (needs `T-ACC-001`), which is the one genuine two-way coupling (E2 versus E7); it resolves because `T-MIG-007` consumes the Trial counter only at the very end of the 3.27 chain.

## 2. Edge list with the earliest point at which each side can proceed

"Dependent proceeds" = the earliest point at which the dependent task can START real work; "prerequisite needed" = what must exist for it to COMPLETE. Both are conditional on the Batch-0/owner answers named in the plans.

| # | Dependent (batch) | Prerequisite (batch) | Type | What must exist before the dependent completes | Dependent can start | Prerequisite can proceed |
|---|---|---|---|---|---|---|
| E1 | T-INV-009 3.8D Q4 guard change (B1) | T-SEC-001 consolidated protected diffs (B2) | S | the owner's exact-diff authorization for the `MigrationGuard`/CI diff (DP-20) is recorded | design and contract now (needs DP-09); merge only after DP-20 | immediately (Cloud lead prepares the diffs; owner sitting D) |
| E2 | T-MIG-007 3.27 M9 Trial counter integration (B1) | T-LIC-003 Trial counter wiring (B2) | F | the Trial counter service and its gate (system/company migrations 0050 and 0076 authorized) | after M5 to M8 of 3.27 are in place; independent design can start | after `T-LIC-001` (D-569 re-review) and `T-LIC-002` (exact SQL) |
| E3 | T-ADM-006 4.6 alert-sender wiring (B1) | T-WIN-002 install wizard / service paths (B2) | T | installer service paths that the SMTP alert sender needs (audit: "needs 4.5 service paths") | after the first working wizard build | `T-WIN-001` then `T-WIN-002` (needs DP-23 answers) |
| E4 | T-RPT-006 designer persistence migration (B1) | T-ADM-002 migration register and allocation (B2) | D | company number (proposed 0079), generator with `--check`, exact SQL authorization | code against an in-memory port immediately; SQL after allocation | immediately (Cloud lead: allocate one contiguous block per batch) |
| E5 | T-PRT-002 recurring template migration (B1) | T-ADM-002 (B2) | D | company number (proposed 0078) and exact SQL, after N-321-1/2 and AR-34 answers (DP-02) | scheduler and idempotency code now | as E4 |
| E6 | T-SEC-002 independent security review of the hardening head (B2) | T-ACC-008 consolidated activation pack (B1) | V | a code state to review: the review is bound to the final head, so it follows the last security-relevant merge | preparation and per-component reviews earlier | the activation pack is late in B1 |
| E7 | T-LIC-003 L5 and Trial counter behind the gate (B2) | T-ACC-001 posting activation 3.14 (B1) | F | the Trial limit counts posted business transactions: counting needs a posting path to exist and be reviewed | design, counters and tests against the gate snapshot now (`pkg-lic` is merged) | `T-ACC-001` needs `T-CASH-002` and the D-214 reviews (DP-11) |
| E8 | T-DSK-001 offline-drafts contract (B2) | T-AR-002 allocation posting (B1) | F | the draft and allocation data model that offline drafts replay | contract text after `T-AR-001` decisions | after `T-AR-001`, DP-11 |
| E9 | T-QA-004 5.1 reference run (B2) | T-ACC-004 sales posting activation (B1) | V | P95 for "save/post an ordinary invoice" needs posting enabled on the reference environment | tooling and environment now; the run after activation in a test composition | after `T-SAL-003`, DP-11 |
| E10 | T-QA-007 user/admin documentation (B2) | T-ADM-004 API/CLI reference (B1) | F | the machine-checked route, CLI, permission and error references that the guides link | installation/backup/licensing/update chapters after their tasks | immediately (LW-M15 is prepared and startable) |
| E11 to E14 | T-QA-009 acceptance record (B2) | T-ACC-008, T-QA-001, T-QA-002, T-QA-003 (B1) | V | final test evidence on the release head | last task of the whole program | B1 validation tasks run during the B1 core milestones |
| E15 | T-UI-002 reports screens (B2) | T-RPT-004 LW-M14 wiring (B1) | FB | eight LW-M14 route groups mapped (after DP-01) and contracts (exist: `docs/api-contracts/*`, 9 LW-M14 files) | immediately against contracts and mocks; real-backend E2E after wiring | after DP-01 and the catalog change |
| E16 | T-UI-002 (B2) | T-RPT-001 3.23 dependent reports (B1) | FB | contract files for the reports that depend on 3.16/3.17 | for the other reports now | after `T-AR-004` and `T-SAL-001` |
| E17 | T-UI-003 designers (B2) | T-RPT-006 designer persistence (B1) | FB | designer routes answering 200 for an authorized preset (today 501) | contract and mock now | after the migration of E4 |
| E18 | T-UI-003 (B2) | T-PRT-001 print sources and standard templates (B1) | FB | print-source registration and standard-template catalogue live behind codes | contract and mock now (`print-templates.md` exists) | after DP-02 N-326 answers |
| E19 | T-UI-004 operations screens (B2) | T-CASH-006 bank reconciliation close/correction (B1) | FB | close/correction routes (V-37 design) | statement import and match screens now | after V-37 design |
| E20 | T-UI-004 (B2) | T-PRT-002 recurring (B1) | FB | template/schedule routes | list and run-history screens now | after E5 |
| E21 | T-UI-004 (B2) | T-AR-001 allocation codes and routes (B1) | FB | allocation routes mapped | contract (`allocation-read.md`) now | after DP-01 |
| E22 | T-UI-005 commercial screens (B2) | T-PUR-002 purchasing S7 to S12 (B1) | FB | purchase document routes mapped (activation, DP-11) | contract (`purchase-documents.md`, `docs/PHASE-3.15-UI-CONTRACTS-FOR-CODEX.md`) now | after `T-PUR-001` |
| E23 | T-UI-005 (B2) | T-SAL-003 sales activation composition (B1) | FB | sales routes | contract (`sales-documents.md`) now | after `T-SAL-001` |
| E24 | T-UI-005 (B2) | T-CASH-005 cheque write routes (B1) | FB | cheque register create/transition routes | cheque read screens exist (Wave 3) | after `T-CASH-003` |
| E25 | T-UI-006 (B2) | T-FX-003 period-end remeasurement (B1) | FB | FX screens' routes | none before `T-FX-001` | after `T-FX-002` |
| E26 | T-UI-006 (B2) | T-CASH-004 cheque entries (B1) | FB | cheque entry routes behind policy | read views exist | after R-01/D-550 evidence |
| E27 | T-UI-006 (B2) | T-AR-007 branch reports (B1) | FB | branch report routes | contract first | after `T-AR-005` |
| E28 | T-UI-007 (B2) | T-MIG-008 3.27 apply orchestration (B1) | FB | File>Migrate wizard needs the apply routes | design/contract of the wizard now | after `T-MIG-002..007` |
| E29 | T-RPT-007 restated comparatives (B1, NEW) | T-ACC-009 professional validation package (B2) | Q | the owner's R-1 record and the V-13 specialist confirmation that IAS 8 applies to the target customers | design only after R-1 | the package is prepared early; the specialist is engaged by the owner (DP-22) |
| E30 | T-CASH-008 cheque forward-fix requests (B1, NEW) | T-ADM-002 migration register and allocation (B2) | D | company numbers and generator with `--check`, exact SQL authorization | requests can be written now | immediately (Cloud lead, Q-ADM-010) |
| E31 | T-UI-005 commercial screens (B2) | T-SAL-004 tracked-item sales (B1, NEW) | FB | tracked sales routes (activation per company via T-INV-004) | untracked lines now; tracked-line entry (DS-03) after the routes | after R-1 and `T-SAL-001` |
| E32 | T-UI-008 access administration page (B2, NEW) | T-ADM-001 permission and preset package (B1) | FB | codes and labels in the catalog; preset content only after Sitting A | roles/members tabs against existing `access/*` routes now | sitting A |

## 3. Shared-artefact couplings (not task edges; they serialize the Cloud lead across both batches)

1. `Program.cs` and the `*Foundation` pins: every wiring task of both batches (`T-RPT-003/004`, `T-CASH-005`, `T-MIG-009`, `T-ACC-003/004` in B1; `T-LIC-006`, `T-IDN-003/006`, `T-BKP-001/002`, `T-WIN-006`, `T-LNX-003` in B2) goes through one editor; the earliest point is whenever the owner answers the matching DP item.
2. PostgreSQL expected-count registry (`backend.yml` header 3634): new PostgreSQL facts of both batches raise it; recompute once per integration branch.
3. Permission catalog, presets and pin tests (DP-01, DP-02, DP-03, DP-05, DP-12): both batches add codes; one package `T-ADM-001`.
4. Migration number allocation (`docs/INTEGRATION-STATUS.md`): one contiguous block per batch (DEPENDENCY-MAP section 7); `T-ADM-002` is in B2.
5. Shared UI components: `packages/ui` additions come only from Cloud through `T-UI-009`; Local UI tasks (T-UI-002..006) file requests and continue on existing components (the new edges to `T-UI-009` are inside BATCH-2, not cross-batch).
6. Protected-file approvals (owner sitting D): `T-SEC-001`, `T-LIC-006`, `T-INV-009`, `T-WIN-008`.
7. Cloud independent review capacity (Opus for accounting, security, architecture): both batches consume it; the lead is the single reviewer authority.

## 4. What this means in practice

- BATCH-2 can start many tasks without a single BATCH-1 deliverable (11 of 63 tasks are startable at once, 196 h: the former 9 plus `T-LNX-001`, unblocked by the accepted Linux direction, and `T-UI-009`; taken from the `L0 READY-NOW` rows of the plan).
- BATCH-1 can start 11 of 80 tasks at once (190 h, taken from the `L0 READY-NOW` rows of the plan) without any BATCH-2 deliverable.
- The seven edges E1 to E5, E29 and E30 are the only ones where BATCH-1 waits for BATCH-2, and five of them are resolved by the lead's own early actions (diff package, migration allocation); E2/E7 is a two-way pair resolved by ordering.
- The 25 edges from BATCH-2 into BATCH-1 are 16 UI contract edges (start against contracts today), 6 evidence edges (late) and 3 functional edges (E7, E8, E10).
