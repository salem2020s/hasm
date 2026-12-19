# Remaining-work inventory (whole project, source-verified, two-batch strategy input)

ANSWERED (canonical): DP-04/05/14 = Q-MIG-001/002/003 ACCEPTED-CONDITIONAL; Q-R1..Q-R9 = Q-INV-005 APPROVED, Q-INV-006 ACCEPTED-CONDITIONAL (D-646), Q-INV-002; Q-FX-001/002 APPROVED, Q-FX-004/005/008 per register (Q-FX-003/006 stay OPEN); Q-CASH-004/5/6 ACCEPTED-CONDITIONAL; Q-SAL-001 APPROVED (D-634, D-637, D-640, D-646, OWNER-CONSOLIDATED-REQUEST.md reconciliation table), see QUESTION-REGISTER.md; this document's OPEN label is stale.


Status: DOCUMENTATION ONLY, analysis for the Product Owner and the lead. Nothing here decides, authorizes, applies or merges anything. Prepared 2026-12-14 on `origin/main` = `bdaf9a996e02c44a602d6ae9555453079d28e5a8` (merge of PR #817 "Batch-2 integration part 1"); the open PR #818 (lows cleanup, head `e64bb245`) is NOT merged at the time of writing (the final `origin/main` SHA is stated in the last section of this file). Batch-0 question ids (`Q-<AREA>-NNN`) refer to [`batch0/QUESTION-REGISTER.md`](batch0/QUESTION-REGISTER.md). The first draft of this file used `Q-<AREA>-TBD <text>` placeholders because the register did not exist yet; they were all replaced by real register ids on 2026-12-14 (mapping rule and the two added questions in [`RECONCILIATION-LOG.md`](RECONCILIATION-LOG.md)). The owner decision-package ids `DP-01..DP-25` of [`docs/owner-requests/OWNER-DECISION-PACKAGE-2026-12-14.md`](../owner-requests/OWNER-DECISION-PACKAGE-2026-12-14.md) (merged into main) are quoted where they exist.

Labels: VERIFIED(source) = read by me today from a named file, ref, REST response or command output; ESTIMATE = my numeric judgement, plus or minus 30 to 50 percent; PROPOSED = a suggestion for the lead or owner, not a decision; UNVERIFIED = could not be confirmed. What I executed: `git fetch`, `git ls-tree`/`git grep`-style greps on the `docs/strategy-batches` worktree (equal to main), `git merge-base --is-ancestor`, `git diff --stat`, `gh api` read calls, reading of the documents named in the brief. What I did NOT execute: any build, unit test, PostgreSQL test, E2E, Windows or native check.

## Update note (Batch 0 reconciliation and re-allocation, 2026-12-14)

Documentation only. Inputs: `batch0/reconciliation/R1..R3` with their REVIEW files (Part 5 of each), `ALLOCATION-V2.md`, `design/` and `CI-AND-PUSH-ASSESSMENT.md`. Changes in this file: (1) five new tasks with unused ids: T-SAL-004 (tracked-item sales, R2, owner-gated by R-1), T-RPT-007 (presentation-only restated comparatives, R1, owner-gated by R-1 and V-13), T-CASH-008 (cheque forward-fix migration requests Q-CASH-004/005/006, Cloud-owned), T-UI-008 (access administration page, DS-16), T-UI-009 (shared component requests); (2) T-UI-002..006 move to Local (exec L) by owner directive, implemented directly on the approved Revision 5 system and shared `packages/ui`, shared components only by request to T-UI-009, geometry/screenshot gates run by Cloud; (3) T-LNX-001 is startable (R3: Linux direction accepted), LNX-002/004/005 and the test/document parts of T-QA-005..008 are in the Local queue; (4) reconciliation notes on T-ACC-008/009, T-FX-001/003, T-PRT-001/002, T-MIG-004, T-CASH-006, T-SAL-001, T-ADM-001/002; (5) new edges listed in `DEPENDENCY-MAP.md`. Totals and counts below were recomputed by script from the task tables (143 tasks, 2,347 h). Codex is not a dependency of any task: UI continuity is Cloud-owned design on reusable page patterns (`design/`). State words: a task is "implemented" only when merged code exists, "wired" only when a route/command references it, "operational" only when enabled for a role, "validated" only with recorded evidence; none of the new tasks is any of these yet.

## Update note (2026-12-16 reconciliation, documentation only)

Basis: `origin/main` `e1da17897` (no code change since `bdaf9a99` apart from Lows cleanup and documentation; the register of section 2.1 still describes main, with 3.25 and 4.7 now off the unstarted list) and `origin/feature/batch-1-2-cloud` `0c0d7b5ac`. Read-only source verification (git grep of named symbols and files); nothing was built or run. Effort sums recomputed by script from the 143 task rows: 2,347 h realistic (1,254 / 5,317) equal to section 3; split by a fixed rule: validation 17 tasks 455 h (245 / 1,028), integration (dominant state 2, 3, 4) 22 tasks 232 h (123 / 529), implementation 104 tasks 1,660 h (886 / 3,760). Integration-branch effect on tasks (VERIFIED(source) files in `docs/PROGRESS-REPORT-2026-12-16.md` section 1.2; state words per this file, nothing is operational, wired-by-route or validated because of it; the exact-hash migration files 0076 to 0082 exist on the branch):

| Task | Change on the integration branch | New dominant state (no activation anywhere) |
|---|---|---|
| T-INV-003 reservations (D-257) | inert reservation service, store ports, `ReservationEndpoints.cs`, company 0078 (D-647); warehouse deactivation serialization | 3 (code merged on the branch, unwired); evidence 3.8C R |
| T-INV-002 returns of tracked goods | `TrackedReturnRule.cs` only | 5 in progress (owner question OQ-5 stays) |
| T-INV-005 CI writer | `CompensationJournalWriter.cs` (round-2 review APPROVE, D-674 journal shape) | 3 (unwired; the owner label 8 remains for activation) |
| T-INV-006 close-probe | close-probe clause delivered with 3.8D slice 1 | 3 |
| T-INV-008 revaluation Q3 | pure write-down arithmetic only; contract and posting absent | 5 in progress |
| T-FX-001 rate source and closing confirmation | `ClosingRateConfirmation.cs`, `MasterFxClosingRateReadService.cs`, company 0081 | 3 |
| T-FX-003 period-end remeasurement | `FxRemeasurementRunKey.cs`, `MasterFxRemeasurementPreparation.cs`, `Master2FxPeriodEndPreflight.cs`; no posting | 5 in progress |
| T-CDF-004 / T-CDF-005 (3.13) | receivable and payable due alert source, same-purchase bonus cost allocator (S5b-b), both inert | partly 3; the remainder stays 6 |
| T-CASH-006 / T-CASH-005 | encrypted statement source store (LB-2); cheque write routes `ChequeWriteEndpoints.cs` (POST register, POST transitions) exist on the branch, gated by D-214 | 3 / 2 candidate (needs the human read, not reclassified) |
| T-IDN-002 / T-IDN-003 | 4.1 slice 1 (reviewed, 4 rounds): emergency account create/activate/deactivate/rotate and `mfa-dr-reset` in `Hasm.Admin`, fail-closed `dr_verifier_unavailable` until the S7 stores exist; anchor retag/verify commands | 2 wired-gated (CLI) |
| T-UPD-002 | apply readiness `Updates/UpdateApplyReadiness.cs` (LB-1) | 3 for that part; 7 for the remainder |
| T-DSK-001 / T-DSK-002 | offline drafts server half (`OfflineDraftService.cs`, `LocalWork/OfflineDraftsEndpoints.cs`, LB-3); Tauri queue absent; migration still open | 5 in progress |
| T-PRT-002, T-PUR-002, T-SAL-001 | M2 recurring draft adapter, GRNI clearing read adapters, sales draft adapter (LB-MASTER-02-FULL), unwired; slice mapping is an ESTIMATE | partly 3 |
| T-UI-004 / T-UI-005 | screens `pages/Lw16/*` (11), `Lw26/*` (5), `Lw27/*` (1) exist on the branch, no route, no `api-client/lw` adapters; `local/LW-V3` (88 files) not integrated | still 7 for routing; implementation partly delivered |

All other tasks: unchanged (no change evidenced). No task changed to complete and merged on `main` since `bdaf9a99`. Net effect on the sums: implementation about 1,582 h (844 / 3,583), integration about 247 h (131 / 563), validation 455 h (245 / 1,028); total about 2,284 h (1,220 / 5,174) on the integration branch (ESTIMATE; method in the report section 5). Task-level re-verification of the other 120 tasks was NOT repeated; their states are those of section 5 at `bdaf9a99`.

## 1. What this file is, and how it relates to the 350-slice audit

The unit below the roadmap phase is the slice of `docs/PROGRESS-AUDIT-2026-12-14.md` (section 3: T = 350 slices over 29 incomplete coding phases, 8 mutually exclusive categories, 24 complete phases and the UI track NOT in T). This inventory does three things: (1) it restates the slice state at the current main (section 2), (2) it groups every non-live slice and every non-slice requirement into 143 TASKS (138 in the first draft; five added after the Batch 0 reconciliation, see the update note) with identifiers `T-<AREA>-<NNN>` (section 5), each with a definition of completion, and (3) it proves the grouping is exhaustive by reconciliation (section 2.3).

Important change against the audit text: the audit (sections 14.4 and 20.4) still lists `claude/pkg-m2b`, `pkg-purch`, `pkg-backup`, `pkg-lic` and `local/LW-M14` as unmerged branches. VERIFIED(source) `git merge-base --is-ancestor origin/<ref> origin/main` is true for all five and for `local/LW-M13`, `claude/pkg-lic`, `docs/4-1-s5-owner-request` (PR #817, merge `bdaf9a99`, 166 files). The LW-M14 report, print, allocation, numbering and flow endpoint classes are therefore on main but NOT mapped: VERIFIED(source) `grep -c` of `DocumentMovement`, `DailyTransaction`, `AllocationRead`, `NumberingRegister`, `TrackingReport`, `PrintStandardTemplate`, `BankReconciliationReport` in `src/backend/Hasm.Api/Program.cs` returns 0 for each, and the 8 endpoint files exist under `src/backend/Hasm.Api/Company/`. They are category 3 (implemented, unwired), not operational. Still genuinely unmerged: `claude/lw-m12-installer` (installer executors and tests that exist only there, plus an exemption patch awaiting the owner's exact hash; the branch is behind main: a two-dot diff against main lists 301 files), PR #806 and `claude/local-direct-push` (Local-environment tooling), PR #797 (frozen), `docs/lw-m15-package` (a prepared, NOT launched, assignment), `docs/owner-decision-package-2026-12-14` (owner package), the Codex review/design branches (none holds unmerged product code except `codex/privileged-approval-read-design`, 10 files, design/read contract).

## 2. Slice state at main `bdaf9a99` and reconciliation

### 2.1 Slice table (T = 350; categories of audit section 3.1; derived from audit section 5.1 plus the verified deltas of PR #816 and PR #817 as listed in audit section 20.5; the totals equal the audit section 20.5 "incl. package branches" column after merging them)

Category key: 1 implemented, merged, operational (live); 2 wired but gated or not validated; 3 implemented but not wired or inert; 4 complete, not merged; 5 in progress; 6 remaining, startable now; 7 blocked by a technical dependency; 8 blocked by an owner decision or owner-arranged evidence. ESTIMATE for the per-phase split of the 15 phases the audit did not source-verify (audit section 0, limit 2); VERIFIED(source) for the five-category totals below, because they equal the audit totals (45 / 94 / 82 / 1 / 1 / 35 / 36 / 56) once the merges of PR #817 are applied.

| Phase | T | 1 live | 2 wired-gated | 3 inert | 4 unmerged | 5 in progress | 6 startable | 7 tech-blocked | 8 owner-blocked | Open (4-8) | To wire/activate (2+3) |
|---|---|---|---|---|---|---|---|---|---|---|---|
| 3.8C | 17 | 5 | 9 | 0 | 0 | 0 | 1 | 1 | 1 | 3 | 9 |
| 3.8D | 15 | 0 | 0 | 10 | 0 | 0 | 0 | 2 | 3 | 5 | 10 |
| 3.8E | 7 | 3 | 1 | 2 | 0 | 0 | 0 | 0 | 1 | 1 | 3 |
| 3.12 | 9 | 3 | 3 | 0 | 0 | 0 | 1 | 0 | 2 | 3 | 3 |
| 3.13 | 74 | 1 | 26 | 20 | 0 | 0 | 11 | 8 | 8 | 27 | 46 |
| 3.14 | 15 | 7 | 3 | 0 | 0 | 0 | 1 | 0 | 4 | 5 | 3 |
| 3.15 | 15 | 0 | 2 | 11 | 0 | 1 | 0 | 1 | 0 | 2 | 13 |
| 3.16 | 12 | 0 | 0 | 4 | 0 | 0 | 0 | 3 | 5 | 8 | 4 |
| 3.17 | 14 | 0 | 1 | 6 | 0 | 0 | 2 | 2 | 3 | 7 | 7 |
| 3.18 | 7 | 1 | 0 | 1 | 0 | 0 | 0 | 2 | 3 | 5 | 1 |
| 3.19 | 8 | 1 | 1 | 3 | 0 | 0 | 1 | 1 | 1 | 3 | 4 |
| 3.20 | 8 | 0 | 6 | 0 | 0 | 0 | 1 | 0 | 1 | 2 | 6 |
| 3.21 | 6 | 0 | 4 | 0 | 0 | 0 | 1 | 1 | 0 | 2 | 4 |
| 3.22 | 5 | 0 | 1 | 1 | 0 | 0 | 0 | 0 | 3 | 3 | 2 |
| 3.23 | 11 | 0 | 2 | 4 | 0 | 0 | 0 | 3 | 2 | 5 | 6 |
| 3.24 | 5 | 1 | 1 | 0 | 0 | 0 | 1 | 1 | 1 | 3 | 1 |
| 3.25 | 7 | 0 | 4 | 0 | 0 | 0 | 2 | 1 | 0 | 3 | 4 |
| 3.26 | 6 | 0 | 4 | 0 | 0 | 0 | 1 | 1 | 0 | 2 | 4 |
| 3.27 | 13 | 0 | 0 | 5 | 0 | 0 | 0 | 0 | 8 | 8 | 5 |
| 4.0 | 10 | 10 | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 0 |
| 4.1 | 15 | 7 | 2 | 1 | 0 | 0 | 5 | 0 | 0 | 5 | 3 |
| 4.2 | 12 | 0 | 0 | 6 | 0 | 0 | 2 | 2 | 2 | 6 | 6 |
| 4.3 | 13 | 0 | 10 | 3 | 0 | 0 | 0 | 0 | 0 | 0 | 13 |
| 4.4 | 6 | 0 | 3 | 0 | 0 | 0 | 0 | 2 | 1 | 3 | 3 |
| 4.5 | 11 | 0 | 0 | 4 | 1 | 0 | 2 | 2 | 2 | 7 | 4 |
| 4.6 | 8 | 0 | 5 | 1 | 0 | 0 | 2 | 0 | 0 | 2 | 6 |
| 4.7 | 5 | 0 | 0 | 0 | 0 | 0 | 0 | 3 | 2 | 5 | 0 |
| 5.1 | 4 | 0 | 3 | 0 | 0 | 0 | 0 | 0 | 1 | 1 | 3 |
| 5.2 | 12 | 6 | 3 | 0 | 0 | 0 | 1 | 0 | 2 | 3 | 3 |
| **Total** | **350** | **45** | **94** | **82** | **1** | **1** | **35** | **36** | **56** | **129** | **176** |

NEW slices outside T (audit section 3.2): the 9 LW-M14 slices (document movement report, daily transaction report, print sources I and II, allocation read surface, bank-reconciliation report, tracking exports/expiry register, numbering register, document flow). They were category 4 in the audit and are category 3 now (merged by PR #817, unwired). T plus NEW = 359.

### 2.2 Non-slice denominators

UI units: about 46 (ESTIMATE, audit section 7.2), about 10 delivered, about 36 remaining; they are NOT in T and are covered by tasks T-UI-001..009 (352 h; T-UI-008 and T-UI-009 added after the Batch 0 reconciliation and design review). Phases: 55 baseline phases (audit section 3.2). 24 complete phases and the live 45 slices have no remaining work in this inventory. The SRS requirement view `docs/RELEASE1-TRACEABILITY.md` is stale (the file states MERGED 23, PARTIAL 38, NOT STARTED 59 in its own header, 116 rows in the audit's count: the two disagree, UNVERIFIED which is current) and is used only as a cross-check; its refresh is task T-QA-008.

### 2.3 Reconciliation: tasks versus slices

| Quantity | Slice register (section 2.1) | Sum over tasks of this inventory | Match |
|---|---|---|---|
| Open slices (categories 4 to 8) | 129 (1 + 1 + 35 + 36 + 56) | 129 (column "open" of section 5, summed by script from the task data) | yes |
| Slices to wire or activate (categories 2 and 3) | 176 (94 + 82) | 176, plus 9 NEW LW-M14 slices = 185 | yes |
| Live (category 1) | 45 | 0 (nothing remains; no task) | by construction |
| NEW slices (LW-M14) | 9 | 9 (T-RPT-004) | yes |

Method: the two columns "open/wire" of each task state how many register slices the task consumes; the per-phase sums of those columns were checked against the table of section 2.1 by script (`check` of the per-phase open and wire counts: all 29 phases and the NEW set match; the three UI-owned slices 3.18 g, 3.19 g and 3.27 M11 are counted in the UI tasks T-UI-006 and T-UI-007). The 9 slices of "LW-M14 (nine milestones M-A to M-I)" and the 9 "NEW" slices of the audit are the same nine items; the tenth part, M-J, is consolidation (request files) and is not a slice. Items that are not slices and are therefore not in the open/wire columns (hours only): activation instructions, validation, owner-run evidence, documentation, Linux scope, integration lanes, professional accounting validation.

## 3. Counts

| Measure | Value |
|---|---|
| Tasks | 143 (B1 80, B2 63; +5 after the Batch 0 reconciliation: T-SAL-004, T-RPT-007, T-CASH-008, T-UI-008, T-UI-009) |
| Open slices consumed (categories 4 to 8) | 129 (B1 96, B2 33) |
| Wire/activate slices consumed incl. 9 NEW | 185 (B1 150, B2 35) |
| Tasks needing a migration / exact-SQL authorization (Y) / unverified (U) | 21 / 12 |
| Tasks needing frontend work | 16 |
| Tasks needing some owner authorization, decision, hash, activation or owner-run evidence | 89 (recomputed by script from the Owner-auth column: 86 before the five new tasks, the earlier text said 87) |
| Realistic agent-hours (ESTIMATE) | 2347 (optimistic 1254, conservative 5317) |

Tasks by dominant state (task count; the slice counts are in section 2.1):

| State | Tasks |
|---|---|
| 2 wired, gated | 9 |
| 3 implemented, unwired/inert | 11 |
| 4 complete, not merged | 2 (T-ADM-008, T-WIN-008) |
| complete and merged | 1 (T-ADM-007, PR #818) |
| 5 in progress | 1 |
| 6 startable now | 33 (T-LNX-001 unblocked by R3, T-UI-009 new) |
| 7 technically blocked | 54 |
| 8 owner-blocked | 31 (T-LNX-001 left this state; T-SAL-004, T-RPT-007, T-CASH-008 added) |
| out of Release 1, do not start | 1 (T-IDN-005, D-080 (7)) |

Tasks and realistic hours by cluster (clusters are defined in `DEPENDENCY-MAP.md`: CORE financial and commercial core, SURF reporting/documents/operations surface, PLAT platform, security and delivery, UI, REL validation and release):

| Cluster | Tasks | Realistic hours |
|---|---|---|
| CORE | 66 | 892 |
| SURF | 14 | 273 |
| PLAT | 41 | 508 |
| UI | 9 | 352 |
| REL | 13 | 322 |

## 4. Index by remaining-work category

State words: "unstarted" and "partially implemented" are classified by the evidence text of each task (ESTIMATE); "implemented, unmerged", "implemented, unwired" and "wired, inactive" follow the audit states 4, 3 and 2 of the task's dominant state. A task can appear in several rows (for example missing backend and missing database changes).

| Category | Tasks (count) | IDs |
|---|---|---|
| Implemented, unmerged (state 4) | 3 | ADM-007, ADM-008, WIN-008 |
| Implemented, unwired (state 3: merged, no route/command) | 11 | ACC-003, ACC-004, ACC-005, ACC-006, ACC-007, CASH-005, MIG-009, LIC-006, BKP-001, BKP-002, WIN-006 |
| Wired, inactive/fail-closed (state 2) | 9 | ACC-001, ACC-002, INV-004, CASH-007, ADM-006, RPT-003, IDN-006, SEC-003, BKP-003 |
| Unstarted (no code found for the task; ESTIMATE classification by evidence text) | 14 | SAL-004, RPT-007, CASH-008, UI-008, UI-009, IDN-001, SEC-002, LNX-001, LNX-003, LNX-004, LNX-005, DSK-001, QA-004, QA-007 |
| Partially implemented (some merged parts, open remainder) | 72 | CDF-001, CDF-002, CDF-003, CDF-004, CDF-005, CDF-006, INV-001, INV-002, INV-003, INV-005, INV-006, INV-007, INV-008, INV-009, INV-010, PUR-001, PUR-002, SAL-001, SAL-002, SAL-003, AR-001, AR-002, AR-003, AR-004, AR-005, AR-006, FX-001, FX-002, FX-003, FX-004, CASH-001, CASH-002, CASH-003, CASH-004, CASH-006, MIG-002, MIG-003, MIG-004, MIG-005, MIG-006, MIG-007, MIG-008, ACC-010, ADM-005, RPT-001, RPT-002, RPT-005, RPT-006, PRT-001, PRT-002, IDN-002, IDN-003, IDN-004, IDN-005, SEC-001, LIC-002, LIC-003, LIC-004, LIC-005, UPD-001, UPD-002, UPD-003, WIN-001, WIN-002, WIN-003, WIN-004, WIN-005, WIN-007, DSK-002, DSK-003, UI-006, UI-007 |
| Missing backend | 77 (adds SAL-004, RPT-007, CASH-008) | CDF-001, CDF-002, CDF-003, CDF-004, CDF-005, CDF-006, INV-001, INV-002, INV-003, INV-005, INV-006, INV-007, INV-008, INV-009, INV-010, PUR-001, PUR-002, SAL-001, SAL-002, SAL-003, AR-001, AR-002, AR-003, AR-004, AR-005, AR-006, FX-001, FX-002, FX-003, FX-004, CASH-001, CASH-002, CASH-003, CASH-004, CASH-006, MIG-002, MIG-003, MIG-004, MIG-005, MIG-006, MIG-007, MIG-008, ACC-010, ADM-005, RPT-001, RPT-002, RPT-005, RPT-006, PRT-001, PRT-002, IDN-001, IDN-002, IDN-003, IDN-004, IDN-005, SEC-001, SEC-002, LIC-002, LIC-003, LIC-004, LIC-005, UPD-001, UPD-002, UPD-003, WIN-001, WIN-002, WIN-003, WIN-004, WIN-005, WIN-007, DSK-001, DSK-002, DSK-003, QA-004 |
| Missing frontend | 16 | WIN-002, WIN-004, WIN-007, DSK-002, DSK-003, QA-005, QA-006, UI-001, UI-002, UI-003, UI-004, UI-005, UI-006, UI-007, UI-008, UI-009 |
| Missing database changes (migration Y; U = unverified whether needed) | 33 | CDF-003, INV-001, INV-003, INV-007, INV-008, INV-009, PUR-001, SAL-001, SAL-002, AR-005, FX-001, CASH-001, CASH-006, CASH-007, CASH-008, MIG-001, MIG-002, MIG-003, MIG-004, MIG-005, MIG-006, MIG-007, ADM-001, ADM-002, RPT-006, PRT-002, IDN-001, IDN-005, IDN-006, LIC-002, BKP-001, BKP-002, DSK-001 |
| Missing API contracts or contract updates | 12 | CDF-001, CDF-004, CDF-005, INV-003, INV-008, INV-010, SAL-003, MIG-009, PRT-003, UPD-003, DSK-001, UI-002 |
| Missing integration / activation work (wire or activate) | 31 | ACC-001, ACC-002, ACC-003, ACC-004, ACC-005, ACC-006, ACC-007, ACC-008, INV-004, INV-007, INV-010, FX-002, CASH-007, MIG-009, ACC-010, ADM-006, RPT-003, RPT-004, RPT-005, RPT-006, PRT-001, PRT-002, IDN-006, SEC-003, LIC-006, BKP-001, BKP-002, BKP-003, UPD-002, WIN-006, QA-004 |
| Remaining accounting | 62 (adds SAL-004, RPT-007, CASH-008) | CDF-001, CDF-002, CDF-003, CDF-004, CDF-005, CDF-006, ACC-001, ACC-002, ACC-003, ACC-004, ACC-005, ACC-006, ACC-007, ACC-008, ACC-009, INV-001, INV-002, INV-003, INV-004, INV-005, INV-006, INV-007, INV-008, INV-009, INV-010, PUR-001, PUR-002, TAX-001, SAL-001, SAL-002, SAL-003, AR-001, AR-002, AR-003, AR-004, AR-005, AR-006, AR-007, FX-001, FX-002, FX-003, FX-004, CASH-001, CASH-002, CASH-003, CASH-004, CASH-005, CASH-006, CASH-007, MIG-001, MIG-002, MIG-003, MIG-004, MIG-005, MIG-006, MIG-007, MIG-008, MIG-009, ACC-010 |
| Remaining security | 12 | IDN-001, IDN-002, IDN-003, IDN-004, IDN-005, IDN-006, SEC-001, SEC-002, SEC-003, SEC-004, SEC-005, SEC-006 |
| Remaining licensing | 6 | LIC-001, LIC-002, LIC-003, LIC-004, LIC-005, LIC-006 |
| Installation and deployment: Windows standalone and Windows server | 17 | BKP-001, BKP-002, BKP-003, UPD-001, UPD-002, UPD-003, WIN-001, WIN-002, WIN-003, WIN-004, WIN-005, WIN-006, WIN-007, WIN-008, WIN-009, WIN-011, WIN-010 |
| Installation and deployment: Linux server | 6 | LNX-001, LNX-002, LNX-003, LNX-004, LNX-005, LNX-006 |
| Performance / validation | 12 | ACC-009, QA-001, QA-002, QA-003, SEC-002, BKP-003, WIN-009, LNX-006, QA-004, QA-005, QA-006, QA-010 |
| Release / acceptance | 6 | ACC-009, SEC-004, QA-007, QA-008, QA-009, QA-011 |

Note on API contracts: the table above lists only tasks whose text names a contract. The largest contract gap is not a slice: `docs/api-contracts/` holds 32 files, while `src/backend/Hasm.Api` maps 488 `.Map*(` routes (VERIFIED(source) count today; the LW-M15 brief states 474 and 57 route groups at `e8f3a807`); T-ADM-004 (LW-M15, prepared, NOT launched) closes it. The permission catalog has 264 code literals (VERIFIED(source) `PermissionCatalog.cs`; the LW-M15 brief states 257 at `e8f3a807`).

## 5. The tasks

Reading guide. Columns: State = audit category of the task's dominant open part (2 wired-gated, 3 unwired/inert, 4 complete-unmerged, 5 in progress, 6 startable, 7 technically blocked, 8 owner-blocked). Phase (open/wire) = register slices consumed. Dependencies = task ids with a type: F functional, T technical, D database/migration order, A accounting, P API contract, S security, FB frontend-to-backend, ACT activation order, V validation (full legend in `DEPENDENCY-MAP.md`). Mig: Y = a migration or exact-SQL authorization is needed, U = unverified whether one is needed, N = none. FE: Y = needs frontend work. Owner auth = owner decision, exact hash, activation instruction or owner-run evidence is needed. Effort = realistic agent-hours (ESTIMATE) with optimistic and conservative in brackets (factors 0.54 and 2.26 taken from the audit's 2.5 / 4.6 / 10.4 h per-slice rates; they are a scaling, not independent estimates). Batch / exec: B1 or B2 is the batch of `BATCH-1-PLAN.md` / `BATCH-2-PLAN.md`; exec L = implementable by Claude Local inside its allow-list, M = Local implements a part and Cloud owns the rest (migration SQL, Program.cs wiring, permission catalog, review), C = Cloud-owned slice (protected files, migrations and generators, security, accounting policy, activation, owner interface, independent review). The Local-share factors behind L/M/C are ESTIMATES (share of the hours Local may execute under `docs/LOCAL-WORKER-ALLOCATION.md` section 1.5).

### CDF: Commercial document framework (3.13)

| ID | Name | Phase (open/wire slices) | State | Source evidence | Definition of completion | Dependencies | Batch-0 / DP ids | Mig | FE | Owner auth | Effort r (o/c) h | Batch / exec | Notes |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| T-CDF-001 | 3.13 effect slices S4d3-5i, 5j, 5k (manual COGS re-creation API contract (j), exact-body 5k review) | 3.13 (6/0) | 7 tech-blocked | docs/PHASE-3.13.md; COORDINATION (j); B/CommercialAccounting/*; claude/nc-s7... merged | Slices merged with PG facts + Opus record; effects stay unregistered | none | Q-CDF-006 (OQ-A/D-471/ODP-10 re-confirmation); Q-ACC-013 (D-527) | N | N | Y: 5k exact-body review | 36 (19/81) | B1 / M | Opus review mandatory |
| T-CDF-002 | 3.13 S4d-8 activation criteria R3-R7 and effects registration design and tests | 3.13 (4/0) | 7 tech-blocked | B/Commercial/CommercialDirectOutboundEffect.cs, CommercialInboundEffect.cs (merged, unregistered); A/CommercialEndpoints.cs:19 registers only purchase_order | Criteria document + tests that registering a type activates exactly the reviewed effect set | CDF-001:F | Q-CDF-008 (activation criteria) | N | N | Y: activation instruction | 24 (13/54) | B1 / M | design is Cloud, tests Local |
| T-CDF-003 | V-12 rounding reconciliation and recovery mechanism for partial-delivery discrepancies | 3.13 (2/0) | 8 owner-blocked | docs/VERIFICATION-BACKLOG.md V-12 (OPEN, NOT IMPLEMENTED) | Deterministic auditable mechanism with PG facts; fail-closed Pending state replaced | CDF-001:A | Q-ACC-015 - V-12 mechanism (D-471, P1-3); Q-TAX-002 (rounding policy) | UNVERIFIED | N | Y: mechanism choice | 16 (9/36) | B1 / M | accounting policy: Cloud/owner |
| T-CDF-004 | Notification Center remainder (settings, S8, cheque-alert follow-ups, document activity contracts for UI) | 3.13 (5/0) | 6 startable | B/Inbox/*; NC S1-S7 merged (#816); docs/api-contracts/notification-center.md | Remaining NC slices merged, contract files current, E2E-015 extended | none | Q-CDF-015, Q-CDF-013 - NC S8 scope (OWNER-2026-12-11-NOTIFICATION-CENTER needs_review) | N | N | N | 22 (12/50) | B1 / L | which NC slices remain is UNVERIFIED (evidence file says S4-S8, audit says S1-S7 merged) |
| T-CDF-005 | 3.13 other not-started sub-slices (three batches: contracts, catalog notes, sealed-document E2E) | 3.13 (9/0) | 6 startable | docs/roadmap-evidence.json 3.13 remaining-subslices (28 aggregate, not enumerated) | All remaining enumerated sub-slices merged; enumeration recorded in PHASE-3.13.md | none | Q-CDF-001, Q-CDF-002, Q-CDF-003 | N | N | N | 44 (24/99) | B1 / M | enumeration of the 28 is UNVERIFIED: first sub-task is to enumerate |
| T-CDF-006 | Production registration of sales and purchase document types beyond purchase_order (types, prefixes, pins) | 3.13/3.15/3.16 (1/0) | 7 tech-blocked | A/CommercialEndpoints.cs:19; docs/PHASE-3.16.md Q-S11; PurchaseFoundation/SalesFoundation pins | Types registered in one reviewed PR behind the posting gate; pins updated | CDF-002:ACT, PUR-002:F, SAL-003:F | Q-SAL-001 (Q-S11 activation of quotation/order); Q-PUR-012 | N | N | Y: activation instruction | 8 (4/18) | B1 / M | pins forbid any Program.cs reference: Cloud |

### ACC: Accounting activation, attachments, professional validation

| ID | Name | Phase (open/wire slices) | State | Source evidence | Definition of completion | Dependencies | Batch-0 / DP ids | Mig | FE | Owner auth | Effort r (o/c) h | Batch / exec | Notes |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| T-ACC-001 | D-214 gate: 3.14 cash voucher and transfer posting activation | 3.14 (0/3) | 2 wired-gated | A/CashVoucherEndpoints.cs:16 cash_posting_not_enabled; B/Cash/CashVoucherPostingService.cs; PA-5 policy inert | Independent accounting+security review bound to exact head; gate opened by owner-instructed PR; drill evidence | CASH-002:F | DP-11; Q-ACC-001 (staged activation order) | N | N | Y: explicit activation instruction | 14 (8/32) | B1 / C | Cloud only (activation) |
| T-ACC-002 | D-214 gate: 3.13 revenue/COGS effects activation | 3.13 (0/46) | 2 wired-gated | 46 merged sub-slices, effects unregistered (A/CommercialEndpoints.cs:19) | Effects registered per reviewed set; real-backend E2E; review record | CDF-002:ACT, ACC-001:ACT | DP-11 | N | N | Y | 28 (15/63) | B1 / C | 46 includes merged-unregistered family; activation is per-gate, not per-slice |
| T-ACC-003 | D-214 gate: purchase posting (3.15) activation incl. LW-M13 M-D/M-E wiring | 3.15 (0/13) | 3 inert/unwired | B/Purchasing/*, B/PurchaseAccounting/*; PR #815 endpoints unmapped by pin | Purchase types registered, mapping drafts approved (AR-35), pins updated, review | PUR-002:ACT, ACC-002:ACT | DP-11; DP-07 | N | N | Y | 18 (10/41) | B1 / C |  |
| T-ACC-004 | D-214 gate: sales posting (3.16) activation incl. M-F wiring | 3.16 (0/4) | 3 inert/unwired | B/Sales/*; PR #815 M-F unmapped | Sales types registered and posting reviewed | SAL-003:ACT, ACC-002:ACT | DP-11 | N | N | Y | 12 (6/27) | B1 / C |  |
| T-ACC-005 | D-214 gate: receipts, payments and allocation posting activation | 3.17 (0/7) | 3 inert/unwired | B/Receivables/*; allocation records 0070 | Allocation posting enabled; no duplicate receipt (SRS 21.6) | AR-002:ACT, ACC-001:ACT | DP-11 | N | N | Y | 14 (8/32) | B1 / C |  |
| T-ACC-006 | D-214 gate: cheque entries activation | 3.19 (0/4) | 3 inert/unwired | B/Cheques/*; policy cannot be enabled before R-01/D-550 evidence | Policy enabled per company with evidence | CASH-004:ACT | DP-11; DP-22 | N | N | Y | 8 (4/18) | B1 / C |  |
| T-ACC-007 | D-214 gate: inter-branch clearing posting activation | 3.22 (0/2) | 3 inert/unwired | B/InterBranch/*, M-C report merged (#816) | Settlement posting enabled with maker-checker mapping | AR-006:ACT | DP-11; DP-07 | N | N | Y | 8 (4/18) | B1 / C |  |
| T-ACC-008 | Consolidated activation instruction pack: drills, evidence, per-gate review bindings | ACC (0/0) | 7 tech-blocked | docs/DECISIONS.md D-214, D-259; OD-1 | One owner-signable instruction listing every gate with exact-head evidence | ACC-001:ACT, ACC-007:ACT | DP-11 | N | N | Y | 10 (5/23) | B1 / C | Cloud lead; R1: staged-instruction form (Q-ACC-001); PA-2 rerun on exact head (Q-ACC-019); back-date control B+C (Q-ACC-008) as activation criterion |
| T-ACC-009 | Professional accounting validation package V-13/V-48 (prepare; specialist engaged by owner) | ACC/5.3 (0/0) | 8 owner-blocked | docs/VERIFICATION-BACKLOG.md V-13, V-48; D-472, D-609 | Package covering revenue, purchase, tax, rounding, valuation, FX, opening balances delivered to specialist; findings recorded | none | DP-22; Q-ACC-017, Q-ACC-016 (specialist and sources) | N | N | Y: owner arranges specialist | 24 (13/54) | B2 / C | calendar-bound, weeks; R1/R3: add IAS 8 restated comparatives (Q-ACC-004), IAS 29 (Q-FX-003), IAS 21 exchangeability (Q-FX-006), Syrian IFRS applicability (Q-ACC-016) as specialist questions |
| T-ACC-010 | 3.12 attachments: key-rotation drill, 0072 activation, purge enablement, retention legal basis (D-600) | 3.12 (3/3) | 6 startable | B/Attachments/AttachmentService.cs; 0072 on main (activation not authorized) | Drill recorded; activation instructed; purge gated | none | Q-SEC-003, Q-SEC-009 (D-600 retention basis); DP-25 | N | N | Y: activation | 14 (8/32) | B1 / M | id kept as T-ACC-010 (area ATT not in Batch-0 list: area ACC) |

### INV: Inventory (3.8C, 3.8D, 3.8E)

| ID | Name | Phase (open/wire slices) | State | Source evidence | Definition of completion | Dependencies | Batch-0 / DP ids | Mig | FE | Owner auth | Effort r (o/c) h | Batch / exec | Notes |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| T-INV-001 | 3.8C S3c expired-stock disposal exit (company expiry-disposal account mapping) | 3.8C (1/0) | 8 owner-blocked | docs/PHASE-3.8C-IMPLEMENTATION-PLAN.md line 180; B/Inventory/ExpiryCorrection.cs | S3c merged with mapping and refusal-until-configured | none | DP-08; Q-INV-001 (OQ-1 mapping shape) | UNVERIFIED | N | Y: OQ-1 answer | 6 (3/14) | B1 / M | **RECONCILED 2026-12-16 (`docs/evidence/owner-decisions/OWNER-DECISIONS-2026-12-16.md`): ANSWERED: Q-INV-001 ACCEPTED-CONDITIONAL option (a) (D-633, D-637); remaining condition is the accounting reviewer confirming the debit class.** |
| T-INV-002 | 3.8C S6 returns of tracked goods | 3.8C (1/0) | 7 tech-blocked | D-257; needs commercial returns | Returns restore tracking lineage; PG facts | SAL-002:F, SAL-004:F | Q-INV-003 - OQ-5 (lead decision) | N | N | N | 8 (4/18) | B1 / M |  |
| T-INV-003 | 3.8C reservations contract and slices (D-257) | 3.8C (1/0) | 6 startable | COORDINATION (i) contract | Reservation contract approved and implemented behind gate | none | Q-INV-005, Q-INV-006, Q-INV-002 (D-257 contract) | Y | N | Y: schema if any | 10 (5/23) | B1 / M | design first |
| T-INV-004 | 3.8C tracked posting activation per company (gate default OFF; S2a-e, S3a, S4a) | 3.8C (0/9) | 2 wired-gated | CompanyRuntimePrivileges.cs:173; S2f activation tooling | Activation drill on a test company; operator procedure documented | ACC-002:ACT | DP-11 | N | N | Y: activation | 8 (4/18) | B1 / C |  |
| T-INV-005 | 3.8D CI: real ICompensationJournalWriter | 3.8D (1/0) | 8 owner-blocked | B/Costing/CompensationPlanExecutor.cs (refuses compensation_not_integrated) | Writer merged; executor E3 can journal behind gate | none | DP-09; Q-INV-010 - journal writer contract (D-214) | N | N | Y: contract | 14 (8/32) | B1 / C | Opus only |
| T-INV-006 | 3.8D P close-probe, compensation repair, audit-verification block | 3.8D (1/0) | 7 tech-blocked | docs/PHASE-3.8D-*.md | Probe and repair merged with PG facts | INV-005:T | DP-09 | N | N | N | 10 (5/23) | B1 / C | Opus only |
| T-INV-007 | 3.8D E4/E5 endpoint wiring, DI registration, full-matrix verification (10 unwired slices) | 3.8D (1/10) | 7 tech-blocked | B/Costing/* unwired (UNWIRED-INVENTORY) | Executor reachable only through gated routes; matrix verified | INV-005:T, INV-006:T | DP-09; Q-INV-007, Q-INV-008 (runtime INSERT grant) | Y | N | Y: grant, activation | 10 (5/23) | B1 / C | Opus only |
| T-INV-008 | 3.8D Q3 revaluation (REVALUATION-CONTRACT RQ-1..16) | 3.8D (1/0) | 8 owner-blocked | docs/REVALUATION-CONTRACT* | Revaluation journals per contract with PG facts | INV-007:F | DP-09; Q-INV-008 (RQ-1..16) | UNVERIFIED | N | Y | 14 (8/32) | B1 / C | Opus only **RECONCILED 2026-12-16 (`docs/evidence/owner-decisions/OWNER-DECISIONS-2026-12-16.md`): ANSWERED: REVALUATION-CONTRACT D-255, Q-INV-008 ACCEPTED-APPROVED; the blocker is the RQ-9 database-safety review and a company migration, not an owner decision.** |
| T-INV-009 | 3.8D Q4 cost-method conversion and guard diff (B-4) | 3.8D (1/0) | 8 owner-blocked | CONVERSION-CONTRACT; MigrationGuard | Conversion implemented; guard diff authorized exactly | INV-007:F, SEC-001:S | DP-09; DP-20 | UNVERIFIED | N | Y: protected diff | 12 (6/27) | B1 / C | protected file involved |
| T-INV-010 | 3.8E cost-of-sales statement | 3.8E (1/3) | 7 tech-blocked | 3.8E phase; needs posted COGS | Statement service+endpoint contract; fail-closed until COGS posts | ACC-002:A | Q-INV-015 | N | N | N | 6 (3/14) | B1 / L |  |

### PUR: Purchasing (3.15)

| ID | Name | Phase (open/wire slices) | State | Source evidence | Definition of completion | Dependencies | Batch-0 / DP ids | Mig | FE | Owner auth | Effort r (o/c) h | Batch / exec | Notes |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| T-PUR-001 | 3.15 S6 supplier-invoice clearing register: design revision, generator, exact SQL, persistence | 3.15 (1/0) | 5 in progress | claude/pkg-purch merged (#817): docs/drafts/company-supplier-invoice-clearing-register-rev6.sql.draft, S6 inert services | Register migration (company 0077 proposed) authorized by exact hash, PG-tested, cluster-run C31..C40 | none | DP-06; DP-15; Q-PUR-001, Q-PUR-002, Q-PUR-003, Q-PUR-004, Q-PUR-005, Q-PUR-006, Q-PUR-007, Q-PUR-008 (Q-CP4a-1..7) | Y | N | Y: exact-SQL hash | 20 (11/45) | B1 / M | SQL Cloud; Local writes request/tests |
| T-PUR-002 | 3.15 S7-S12 matching, wiring, returns, landed cost, E-7 partial-invoice policy, S12 facts | 3.15 (1/0) | 7 tech-blocked | B/Purchasing/*; PR #815 M-D/M-E (unmapped) | S7-S12 merged; endpoints mapped only at activation (T-ACC-003) | PUR-001:D, TAX-001:A | DP-06; DP-07; Q-PUR-009, Q-PUR-010, Q-PUR-011, Q-PUR-013 | N | N | Y: policies | 34 (18/77) | B1 / M | E-7 fail-closed until policy |

### TAX: Tax source

| ID | Name | Phase (open/wire slices) | State | Source evidence | Definition of completion | Dependencies | Batch-0 / DP ids | Mig | FE | Owner auth | Effort r (o/c) h | Batch / exec | Notes |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| T-TAX-001 | Authoritative tax source E-2/E-9 for purchase and sales (effective-dated rules, rounding, recoverable split) | 3.15/3.16/3.10 (0/0) | 8 owner-blocked | D-602 PENDING-EVIDENCE; ExpectedTaxSource.cs fail-closed | Tax source wired with specialist evidence; or documented fail-closed scope | none | DP-06 Q-CP4a-6; DP-22; Q-TAX-001, Q-TAX-002 | N | N | Y: evidence | 8 (4/18) | B1 / C | cannot complete without external source |

### SAL: Sales (3.16)

| ID | Name | Phase (open/wire slices) | State | Source evidence | Definition of completion | Dependencies | Batch-0 / DP ids | Mig | FE | Owner auth | Effort r (o/c) h | Batch / exec | Notes |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| T-SAL-001 | 3.16 sales delivery and invoice slices (S5+, price/tax snapshot, credit-limit seam) | 3.16 (4/0) | 7 tech-blocked | B/Sales/SalesModel.cs; docs/PHASE-3.16.md S1-S4 | Delivery and invoice flows merged inert; no duplicate stock/ledger effect (21.1) | PUR-001:F, CDF-005:F | Q-SAL-001 (Q-S11/S13/S14); Q-SAL-009 (Q-PT-1..5) | UNVERIFIED | N | Y: decisions | 20 (11/45) | B1 / M | R2: must not freeze Q-S9 refusal in code before R-1 (RECONCILIATION-LOG C-14) |
| T-SAL-002 | 3.16 sales returns and credit notes | 3.16 (2/0) | 7 tech-blocked | 3.16 plan | Return flows with lineage; PG facts | SAL-001:F | Q-SAL-007, Q-SAL-008 | UNVERIFIED | N | N | 10 (5/23) | B1 / M |  |
| T-SAL-003 | 3.16 type registration, activation test composition and review package | 3.16 (2/0) | 7 tech-blocked | PR #815 M-F unmapped; SalesFoundation pins | Activation composition test; UI contracts | SAL-001:F | Q-SAL-001 (Q-S11) | N | N | Y | 10 (5/23) | B1 / M |  |
| T-SAL-004 | 3.16 tracked-item (lot/serial) sales and delivery lines into the merged 3.8C S2d issue path; expired-dispatch refusal; per-company gate | 3.16 (0/0) (carved from the T-SAL-001 scope; no additional register slice) | 8 owner-blocked (R-1, Q-SAL-004) | R2 Part 5; D-530 (Q-S9 refusal, option B not chosen); D-219; D-256 CQ-4/5/10/11; D-488; B/Inventory 3.8C S2d (merged) | Delivery and invoice lines carry explicit lot/serial entries into S2d; expired dispatch refused; unsupported goods identified (CQ-10/11); no duplicate stock/ledger effect; PG facts; activation only per company via T-INV-004 | SAL-001:F | Q-SAL-004 (D3 APPROVED by the owner 2026-12-14, D-634: tracked-item sales, deliveries and returns are in Release 1; the D-530 refusal is an interim restriction) | N | N | Y: activation gates and per-company activation (not the scope) | 16 (9/36) | B1 / L | NEW (R2). Owner-approved scope; activation still subject to existing gates. Reserved-stock refusal unchanged. T-INV-002 sales direction and T-UI-005 tracked-line entry (DS-03) depend on it |

### AR: Receivables, payables and inter-branch (3.17, 3.22)

| ID | Name | Phase (open/wire slices) | State | Source evidence | Definition of completion | Dependencies | Batch-0 / DP ids | Mig | FE | Owner auth | Effort r (o/c) h | Batch / exec | Notes |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| T-AR-001 | 3.17 allocation permission codes and routes | 3.17 (2/0) | 6 startable | docs/api-contracts/*; LW-M14 allocation read (merged unwired); no company.allocations code | Codes decided, catalog+preset PR, routes mapped fail-closed | ADM-001:Q | DP-01; Q-AR-002 (allocation codes) | N | N | Y: codes | 12 (6/27) | B1 / M | catalog edit is Cloud |
| T-AR-002 | 3.17 allocation posting (voucher to invoice; un-allocation; no second entry) | 3.17 (2/0) | 7 tech-blocked | B/Receivables/Allocation*; 0070 | Allocation posting merged behind gate; SRS 10.2-10.4 tests | AR-001:F, FX-001:D | DP-11; Q-AR-001, Q-AR-004 | N | N | Y | 14 (8/32) | B1 / M | Opus (accounting) |
| T-AR-003 | 3.17 credit-limit wiring, credit/debit note skeleton wiring, statement entry source (Q-PT-4) | 3.17 (2/0) | 6 startable | CreditLimitEvaluator.cs, CreditNoteSkeleton.cs unwired; statement route returns nothing (no source) | Evaluator active only through approval seam behind gate; statement source registered | SAL-001:F | Q-AR-006, Q-AR-009 (Q-PT-4) | N | N | Y | 12 (6/27) | B1 / M |  |
| T-AR-004 | 3.17 ageing/statement exports remainder and payables views | 3.17 (1/0) | 6 startable | R1/R2 merged; #811 statement | Exports complete | none | Q-AR-005, Q-AR-006 | N | N | N | 8 (4/18) | B1 / L |  |
| T-AR-005 | 3.22 clearing account mapping and approval rule (AR-35/P11) incl. M-E mapping drafts | 3.22 (2/0) | 8 owner-blocked | INTEGRATION-STATUS vs OWNER-DECISION-REPORT conflict; ClearingBalanceReport merged (#816) | Mapping per company with maker-checker implemented | none | DP-07; Q-ACC-009 (P11 status) | UNVERIFIED | N | Y | 8 (4/18) | B1 / M | **RECONCILED 2026-12-16 (`docs/evidence/owner-decisions/OWNER-DECISIONS-2026-12-16.md`): ANSWERED: Q-ACC-009 ACCEPTED-APPROVED (P11 preserved by D-633); the owner-blocked label is stale, the mapping store still needs its own migration number and hash.** |
| T-AR-006 | 3.22 settlement posting | 3.22 (1/0) | 7 tech-blocked | B/InterBranch/* | Posting merged behind gate | AR-005:A | DP-11 | N | N | Y | 8 (4/18) | B1 / M |  |
| T-AR-007 | 3.22 branch reports and screens (backend part) | 3.22 (0/0) | 7 tech-blocked | 3.22 plan | Branch reports merged | AR-005:F | Q-ACC-010, Q-ACC-011 | N | N | N | 6 (3/14) | B1 / L | screens: T-UI-006 |

### FX: Foreign-exchange differences (3.18)

| ID | Name | Phase (open/wire slices) | State | Source evidence | Definition of completion | Dependencies | Batch-0 / DP ids | Mig | FE | Owner auth | Effort r (o/c) h | Batch / exec | Notes |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| T-FX-001 | 3.18 c rate source and closing confirmation (migration Class B) | 3.18 (1/0) | 6 startable | B/Ledger/FxDifferenceArithmetic.cs unwired; central rate validator live | Rate-source migration authorized and merged; confirmation workflow | none | Q-FX-002, Q-FX-009 - rate source evidence (Q-FX-1..3 answered 2026-12-11 per ODR-2026-12-13); DP-22 | Y | N | Y: exact SQL | 12 (6/27) | B1 / M | company number after 0076 (see DEPENDENCY-MAP); R1: add exchangeability-assessment field and fail-closed path when evidence is insufficient (Q-FX-006) |
| T-FX-002 | 3.18 d realized difference at settlement | 3.18 (1/1) | 7 tech-blocked | FxDifferenceArithmetic | Realized difference posted at settlement behind gate | FX-001:D, AR-002:A | Q-FX-007 | N | N | Y | 10 (5/23) | B1 / M | Opus |
| T-FX-003 | 3.18 e period-end remeasurement | 3.18 (1/0) | 7 tech-blocked | 3.18 plan | Remeasurement entries behind gate; year-end checks | FX-002:A | Q-FX-004, Q-FX-005 | N | N | Y | 12 (6/27) | B1 / C | Opus; R1: same exchangeability fail-closed path; no automatic selection among official/parallel rates |
| T-FX-004 | 3.18 f year end and carry-forward (replace foreign-balance check) | 3.18 (1/0) | 7 tech-blocked | 3.18 plan | Year-end closing handles FX balances | FX-003:A | Q-FX-011, Q-ACC-021 | N | N | Y | 10 (5/23) | B1 / C | Opus |

### CASH: Cash, cheques, bank reconciliation (3.14, 3.19, 3.20)

| ID | Name | Phase (open/wire slices) | State | Source evidence | Definition of completion | Dependencies | Batch-0 / DP ids | Mig | FE | Owner auth | Effort r (o/c) h | Batch / exec | Notes |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| T-CASH-001 | 3.14 PA-3 reversal-line guard migration (draft docs/drafts/company-0067-reversal-dimension-guard.cjs) | 3.14 (1/0) | 6 startable | docs/PHASE-3.14.md PA-3 | Migration authorized by exact hash and merged | none | Q-CASH-002 (PA-3 authorization) | Y | N | Y: exact SQL | 6 (3/14) | B1 / C |  |
| T-CASH-002 | 3.14 S6 completeness pass and PA-1, PA-4, PA-8 offline two-review command | 3.14 (4/0) | 6 startable | B/Cash/*; Admin command not yet | S6 verified/closed; PA items merged | CASH-001:D | Q-CASH-001 (PA-1/4/8) | N | N | Y: PA owner items | 18 (10/41) | B1 / M |  |
| T-CASH-003 | 3.19 d links to parties, invoices and receivables | 3.19 (1/0) | 6 startable | B/Cheques/ChequeRegisterService.cs unwired | Link service merged | AR-003:F | Q-CASH-007 (Q-CHQ-4 permission codes) | N | N | Y: codes | 8 (4/18) | B1 / M |  |
| T-CASH-004 | 3.19 e cheque entries (posting) and policy | 3.19 (1/0) | 8 owner-blocked | ChequePolicyService.cs unwired; R-01/D-550 | Entries per company policy behind gate | CASH-003:F | DP-22; Q-CASH-009, Q-ACC-016 (R-01) | N | N | Y: evidence | 10 (5/23) | B1 / M | Opus |
| T-CASH-005 | 3.19 register create/transition routes, policy routes (inert) and activation wiring | 3.19 (0/0) | 3 inert/unwired | A/ChequeReadEndpoints.cs (read only) | Write routes mapped fail-closed | CASH-003:F, CASH-008:D | Q-CASH-004, Q-CASH-005, Q-CASH-006, Q-CASH-007 | N | N | Y | 14 (8/32) | B1 / M |  |
| T-CASH-006 | 3.20 remaining: adjustment documents, close/correction (V-37 design), statement source store, matches list read | 3.20 (2/0) | 7 tech-blocked | B/BankReconciliation/*; A/BankReconciliationEndpoints.cs (no close); LW-M14 M-E NEEDS N-E-1 | Close/correction merged per V-37/V-36 | CASH-007:T | DP-02 N-320-2..5; Q-CASH-012, Q-CASH-011 (V-37) | Y | N | Y: 0074 activation | 14 (8/32) | B1 / M | R2: follows Q-CASH-010..014 (V-57 first) |
| T-CASH-007 | 3.20 wiring/activation (0074 activation, presets, statement import 501 removal) | 3.20 (0/6) | 2 wired-gated | Program.cs:78,154 (fail-closed) | Presets decided; activation drill | ADM-001:Q | DP-02 | Y | N | Y | 6 (3/14) | B1 / C |  |
| T-CASH-008 | 3.19 forward-fix migration requests for the cheque register: identity key (Q-CASH-004: bank master or normalized key), re-presentation (Q-CASH-005) and outgoing Returned/Stopped state (Q-CASH-006) | 3.19 (0/0) | 8 owner-blocked (exact-hash authorization) | 0071_company_cheque_register.sql (merged: UNIQUE direction, bank name, cheque number; CHECK state 0..5; log UNIQUE; rule function f_de1c4b3e); R2 C3/C4; REVIEW-R2 M-3/M-4 | Each request has exact rule-function, CHECK, trigger and consistency changes, tests list and rollback story; Cloud drafts, independent review, owner exact hash | ADM-002:D | Q-CASH-004, Q-CASH-005 (RP-04 practice/legal validation), Q-CASH-006 (stop-payment legality, PROF) | Y | N | Y: exact SQL hashes | 12 (6/27) | B1 / C | NEW (R2). Cloud-owned migration requests; Local writes none; number via Q-ADM-010; T-CASH-005 write routes wait |

### MIG: Opening balances and legacy migration (3.27)

| ID | Name | Phase (open/wire slices) | State | Source evidence | Definition of completion | Dependencies | Batch-0 / DP ids | Mig | FE | Owner auth | Effort r (o/c) h | Batch / exec | Notes |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| T-MIG-001 | 3.27 M2b: snapshot reader, analysis endpoint (fail-closed), system migration 0049 exact SQL | 3.27 (0/0) | 6 startable | claude/pkg-m2b merged (#817): B/DataMigration/Analysis/* unwired; docs/owner-requests/3.27-M2B-0049..draft | Reader with PG facts; endpoint mapped; 0049 authorized | none | DP-04; DP-05; DP-14 | Y | N | Y: OQ-1/2 + exact SQL | 14 (8/32) | B1 / M | hash is NOT presentable until generator exists |
| T-MIG-002 | 3.27 M4b stage persistence, duty-profile setting, permissions seed | 3.27 (1/0) | 8 owner-blocked | B/DataMigration/MigrationStage.cs unwired | Persistence migration authorized; permissions seeded | MIG-001:D | DP-05 | Y | N | Y | 12 (6/27) | B1 / M |  |
| T-MIG-003 | 3.27 M5 opening receivable/payable open items | 3.27 (1/0) | 8 owner-blocked | PHASE-3.27-M2B-DESIGN.md | M5 merged behind gate | MIG-002:F, AR-002:A | DP-04; Q-MIG-004, Q-MIG-001 (D-578) | UNVERIFIED | N | Y | 10 (5/23) | B1 / M |  |
| T-MIG-004 | 3.27 M6 opening inventory movements and clearing | 3.27 (1/0) | 8 owner-blocked | same | M6 merged | MIG-002:F | Q-MIG-004, Q-MIG-006 (D-578) | UNVERIFIED | N | Y | 10 (5/23) | B1 / M | R1: Q-MIG-006 conditions are acceptance criteria |
| T-MIG-005 | 3.27 M7 reference history (non-posting) | 3.27 (1/0) | 7 tech-blocked | same | M7 merged | MIG-002:F | Q-MIG-004 | UNVERIFIED | N | N | 6 (3/14) | B1 / L |  |
| T-MIG-006 | 3.27 M8 encrypted originals, evidence retention, legal hold | 3.27 (1/0) | 7 tech-blocked | same; 3.12 key mgmt | M8 merged with key use | MIG-002:F, ACC-010:F | Q-MIG-004, Q-SEC-003 | Y | N | Y | 8 (4/18) | B1 / M |  |
| T-MIG-007 | 3.27 M9 Trial counter integration and anti-circumvention | 3.27 (1/0) | 7 tech-blocked | same | Counter integrated | LIC-003:F | Q-LIC-007 | UNVERIFIED | N | N | 6 (3/14) | B1 / M | cross-batch (LIC in B2) |
| T-MIG-008 | 3.27 M10 apply orchestration | 3.27 (1/0) | 8 owner-blocked | same | Apply with full evidence behind gate | MIG-003:F, MIG-004:F, MIG-005:F, MIG-006:F, MIG-007:F | DP-11; Q-MIG-009, Q-MIG-008 | N | N | Y | 12 (6/27) | B1 / M | Opus |
| T-MIG-009 | 3.27 wiring of M1, M2a, M3, M4a (5 slices), contracts, third accounting review of revision 3 | 3.27 (0/5) | 3 inert/unwired | B/DataMigration/* unwired; M-B template endpoint wired (#816) | Routes mapped fail-closed; review record | MIG-002:F | DP-05 | N | N | Y | 10 (5/23) | B1 / M |  |

### ADM: Administration: permissions, migrations, integration, API reference, operations (4.6)

| ID | Name | Phase (open/wire slices) | State | Source evidence | Definition of completion | Dependencies | Batch-0 / DP ids | Mig | FE | Owner auth | Effort r (o/c) h | Batch / exec | Notes |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| T-ADM-001 | Permission, preset and export-code package (LW-M6, M12, M13, M14, allocations, migration.analyze): catalog, pins, AR/EN labels, preset migration drafts | 3.20/3.21/3.23/3.25/3.26/3.17/3.27 (0/0) | 8 owner-blocked | docs/owner-requests/LW-M12-OWNER-REQUESTS.md, LW-M6-CATALOG-REQUEST.md; V-85/V-86; PermissionCatalog.cs (264 code literals) | Owner decisions recorded; catalog+pin tests+translations PR; preset migration authorized | none | DP-01; DP-02; DP-03; DP-05 | Y | N | Y: per-code decisions + preset hash | 16 (9/36) | B1 / C | Cloud only; Local writes nothing here; R3: waits for Sitting A preset authorization; presets never auto-grant (D-254); catalogue-only codes are lead work (D-048) |
| T-ADM-002 | Migration number allocation and exact-SQL request packages; generators with --check | ADM (0/0) | 8 owner-blocked | OWNER-DECISION-PACKAGE section 5 (system 0049-0052, company 0076-0079); tools/schema | Allocation recorded in INTEGRATION-STATUS; generators exist; requests presented once | none | DP-12; DP-13; DP-14; DP-15; DP-16; DP-17 | Y | N | Y: each hash | 20 (11/45) | B2 / C | Cloud only (tools/schema protected for Local); shared service: 5 of 7 dependents are in B2, placed there; R3: consumes Q-ADM-010 allocation; now also carries the T-CASH-008 numbers |
| T-ADM-003 | Integration lanes for the core batch: Program.cs wiring, endpoint matrix, error codes, PG registry, review records | ADM (0/0) | 7 tech-blocked | LW-M14 WIRING-REQUEST.md, PG-REGISTRY-REQUEST.md, ENDPOINT-MATRIX-REQUEST.md | Requests consumed; registry raise-only recomputed once per integration | ADM-001:Q | DP-01 | N | N | N | 60 (32/136) | B1 / C | Cloud only; audit CP-OH ~94h for ~14 PRs |
| T-ADM-007 | Close pending Lows of merged Batch-1/Batch-2 (PR #818 MERGED 2026-12-14 as a5952f7c, head e64bb245, 31 files, no features, registry unchanged) | ADM (0/0) | 4 complete (MERGED, see RECONCILIATION-LOG C-01) | gh api pulls/818 (open at the time of the first draft, merged afterwards); docs/review-records/lows-cleanup-review.md on docs/review-lows-cleanup | Merged by the existing per-PR gates; this is the LAST legacy PR before the strategy switch | none | none | N | N | N | 2 (1/5) | B1 / C | already complete; integration only |
| T-ADM-008 | Local-environment tooling branches: console interactive launch (PR #806 closed unmerged, branch kept, 4a51c1c2) and direct push (claude/local-direct-push 5cbec2a0); PR #797 frozen | tooling (0/0) | 4 complete-unmerged | git rev-list origin/main..origin/<branch>; PRE-MERGE-TARGET-VALIDATION requires real Windows/WSL run | Merged after owner Windows/WSL validation on the exact head, or explicitly dropped | none | Q-ADM-011 | N | N | Y: owner Windows/WSL run | 4 (2/9) | B1 / C | not product scope; supports the Local environment |
| T-ADM-004 | LW-M15 API reference (about 400 routes), Hasm.Admin CLI reference, permission/error catalogs with conformance tests | docs/UI/release J (0/0) | 6 startable | origin/docs/lw-m15-package ASSIGNMENT-LW-M15.md (prepared, NOT launched); only 32 files in docs/api-contracts | 10 milestones merged; conformance tests green | none | DP-24 n/a | N | N | N | 40 (22/90) | B1 / L | new files in new directories only |
| T-ADM-005 | 4.6 S2 and S8 (diagnostics, operations) | 4.6 (2/0) | 6 startable | B/Diagnostics/, B/Alerts/ | Slices merged | none | Q-ADM-006, Q-ADM-007 | N | N | N | 10 (5/23) | B1 / L |  |
| T-ADM-006 | 4.6 wiring: SMTP alert sender, bundle, retention (needs 4.5 service paths) | 4.6 (0/6) | 2 wired-gated | B/Alerts/SmtpAlertSender.cs unwired | Wired after service paths exist | WIN-002:T | Q-ADM-006, Q-ADM-007 | N | N | N | 8 (4/18) | B1 / M |  |

### RPT: Reports and wiring (3.23, 3.24, 3.25, 3.8E, LW-M14)

| ID | Name | Phase (open/wire slices) | State | Source evidence | Definition of completion | Dependencies | Batch-0 / DP ids | Mig | FE | Owner auth | Effort r (o/c) h | Batch / exec | Notes |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| T-RPT-001 | 3.23 reports depending on 3.16/3.17 (customer/supplier invoice movement, statements, ledgers) | 3.23 (3/0) | 7 tech-blocked | B/Reporting/*; REPORTING-REQUIREMENTS.md RR-3..RR-n | Reports + exports merged against seeded and real data | AR-004:F, SAL-001:F | Q-RPT-001 | N | N | N | 14 (8/32) | B1 / L | consumer of core data model; testable with seeded data |
| T-RPT-002 | 3.23 remaining operational reports, exports, definitions catalog | 3.23 (2/0) | 6 startable | LW-M6/M14 delivered reports | Remaining reports merged | none | Q-RPT-001, Q-RPT-002 | N | N | N | 10 (5/23) | B1 / L |  |
| T-RPT-003 | Wire and activate 3.23/3.8E/3.25-3.26-3.20-3.21 delivered APIs (LW-M6, M12, M13): presets, fail-closed removal where authorized | 3.23 (0/6) | 2 wired-gated | Program.cs MapHasmReportEndpoints etc. | Operational use by a preset role verified | ADM-001:Q | DP-02; DP-03 | N | N | Y | 10 (5/23) | B1 / C | Cloud |
| T-RPT-004 | LW-M14 integration: wire 8 route groups (V-85), 14 matrix rows, 53 PG facts registry, error mappings, templates catalogue | NEW 9 (0/9) | 8 owner-blocked | Program.cs has 0 references to the LW-M14 endpoint classes (VERIFIED by grep); src/backend/Hasm.Api/Company/*Endpoints.cs merged (#817); docs/evidence/lw-m14/WIRING-REQUEST.md | Eight routes mapped, matrix pins, PG facts green via cloud-validate | ADM-001:Q | DP-01 | N | N | Y: DP-01 codes | 20 (11/45) | B1 / C | Cloud only (Program.cs, matrix, registry) |
| T-RPT-005 | 3.24 mixed-currency aggregation and three further reports | 3.24 (3/1) | 8 owner-blocked | A/AggregationEndpoints.cs (same-currency, live) | Mixed currency with rates (T-FX), reports merged | FX-001:F | Q-FX-008; Q-RPT-009 | N | N | Y | 14 (8/32) | B1 / M | **RECONCILED 2026-12-16 (`docs/evidence/owner-decisions/OWNER-DECISIONS-2026-12-16.md`): ANSWERED: Q-FX-008 and Q-RPT-009 ACCEPTED-RECOMMENDED, Responsible Lead (D-048); waits on T-FX-001.** |
| T-RPT-006 | 3.25 report designer: persistence migration, catalog codes, remaining backend slices | 3.25 (3/4) | 7 tech-blocked | B/Reporting/Designer/ merged fail-closed (501); docs/owner-requests/LW-M6-MIGRATION-REQUEST-1.md | Designer persistence authorized and merged; routes answer 200 for authorized preset | ADM-001:Q, ADM-002:D | DP-03; DP-17 | Y | N | Y: exact SQL | 24 (13/54) | B1 / M | migration Cloud; code Local |
| T-RPT-007 | 3.23/3.24 presentation-only restated comparatives for statements (IAS 8 style; never posts into Final Closed periods) | NEW (not a register slice) | 8 owner-blocked (D1 decided 2026-12-14; target conditional on specialist confirmation of IAS 8 applicability, V-13) | R1 Part 5; Q-ACC-004 ACCEPTED-CONDITIONAL; SRS 19 item 5; P1-6 | Design then implementation of restated comparative columns with disclosure; only if the owner makes it a Release 1 target | RPT-001:F, RPT-002:F, ACC-009:Q | Q-ACC-004 (R-1) | N | N | Y: V-13 specialist confirmation | 12 (6/27) | B1 / M | NEW (R1). OWNER DECISION D1 (2026-12-14, D-634): current-period controlled correction and disclosure for Beta; presentation-only restated comparatives are a Release 1 target where the qualified specialist confirms applicability; Final Closed ledger periods never reopened; no IAS 8 compliance claim without functionality and evidence |

### PRT: Print, designer and recurring (3.21, 3.26)

| ID | Name | Phase (open/wire slices) | State | Source evidence | Definition of completion | Dependencies | Batch-0 / DP ids | Mig | FE | Owner auth | Effort r (o/c) h | Batch / exec | Notes |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| T-PRT-001 | 3.26 print: commercial/operations print sources in production, labels provider, standard templates, designer backend remainder | 3.26 (2/4) | 7 tech-blocked | B/PrintTemplates/* merged (LW-M12, M14 M-C/M-D unwired) | Print sources registered; labels; standard templates catalogue live | ADM-001:Q | DP-02 N-326; Q-PRT-001, Q-PRT-005, Q-PRT-007 | N | N | Y | 14 (8/32) | B1 / L | R1: Opus security review of label rules (Q-PRT-005) and reprint-event distinction (Q-PRT-003) before activation |
| T-PRT-002 | 3.21 recurring: template migration, scheduler hosted service, approval/retry rules | 3.21 (2/4) | 6 startable | B/Recurring/*, A/RecurringEndpoints.cs (retry 501) | Scheduler runs idempotently; retry implemented | ADM-002:D | DP-02 N-321-1/2; DP-17; Q-CDF-010, Q-CDF-011, Q-CDF-012 (AR-34) | Y | N | Y: exact SQL | 20 (11/45) | B1 / M | scheduler hosting may touch 4.5 service host; R2: Q-CDF-010 is CONDITIONAL on owner record R-2 (D-024, SRS 19.5/21.7) before any 3.21 posting design is frozen; scheduler design can start |
| T-PRT-003 | 3.26 designer UI contracts and shared print preview contract (backend side) | 3.26 (0/0) | 7 tech-blocked | docs/api-contracts/print-templates.md | Contracts current | PRT-001:P | Q-RPT-006, Q-RPT-007 | N | N | N | 4 (2/9) | B1 / L |  |

### QA: Validation, E2E, documentation and release (4.0, 5.1, 5.3)

| ID | Name | Phase (open/wire slices) | State | Source evidence | Definition of completion | Dependencies | Batch-0 / DP ids | Mig | FE | Owner auth | Effort r (o/c) h | Batch / exec | Notes |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| T-QA-001 | LW-M16 E2E scenarios for newly wired routes, completion of failing PG facts, export tests | 4.0/QA (0/0) | 6 startable | audit LP-16; 11 LW-M13 PG facts failing before fixes | Specs merged; all new PG facts green via cloud-validate | RPT-004:T | Q-QA-004 | N | N | N | 49 (26/111) | B1 / L |  |
| T-QA-002 | SRS 21 scenarios 21.1-21.7 as automated tests (posting, back-dating, voucher allocation, scheduler) | 5.3 (0/0) | 7 tech-blocked | docs/RELEASE1-ACCEPTANCE.md B.1-B.7 | Seven automated scenarios green on activated test composition | ACC-008:V | Q-QA-004 | N | N | N | 30 (16/68) | B1 / L | requires gates opened in the test composition |
| T-QA-003 | SRS 19 invariants matrix (C) with concurrency tests | 5.3 (0/0) | 7 tech-blocked | RELEASE1-ACCEPTANCE C | Matrix with test per invariant | none | Q-QA-004 | N | N | N | 24 (13/54) | B1 / L |  |
| T-QA-004 | 5.1 reference-environment run, P95 report (8 vCPU, 32 GB, 500 GB; 60-minute load) | 5.1 (1/3) | 6 startable | tools/loadtest/ stages 1-3 merged; no run recorded | Recorded results or NOT VERIFIED statement | QA-005:T, ACC-004:V | DP-24 | N | N | Y: environment | 8 (4/18) | B2 / C | owner-provided environment |
| T-QA-005 | 4.0 V-7 remainder: preferences and assistance-guide real-backend scenarios | 4.0 (0/0) | 6 startable | VERIFICATION-BACKLOG V-7 | Specs merged | none | Q-QA-004 | N | Y | N | 8 (4/18) | B2 / M | ALLOCATION-V2: test/doc/script parts in the Local queue, Cloud keeps validation and sign-offs |
| T-QA-006 | SRS 21 scenarios 21.8-21.10 (single-company restore, cascading menus, physical-name drills) | 5.3 (0/0) | 7 tech-blocked | RELEASE1-ACCEPTANCE B.8-B.10; CompanyRestoreIsolationTests exist | Tests/drills recorded | BKP-001:V | Q-QA-004 | N | Y | N | 14 (8/32) | B2 / M | ALLOCATION-V2: test/doc/script parts in the Local queue, Cloud keeps validation and sign-offs |
| T-QA-007 | User and administrator documentation (RELEASE1-ACCEPTANCE J): installation, backup/restore, licensing, updates, operations | 5.3 (0/0) | 7 tech-blocked | no complete guide found (UNVERIFIED) | Guides reviewed bilingual | WIN-005:F, LIC-003:F, ADM-004:F | Q-QA-005 | N | N | N | 36 (19/81) | B2 / M | depends on final behaviour; ALLOCATION-V2: test/doc/script parts in the Local queue, Cloud keeps validation and sign-offs |
| T-QA-008 | Traceability and evidence refresh (RELEASE1-TRACEABILITY stale since 2026-12-11; roadmap-evidence.json 23 entries) | 5.3 (0/0) | 6 startable | docs/RELEASE1-TRACEABILITY.md | Every row MERGED/CONSTRAINT/NOT MANDATORY or NOT VERIFIED with missing means named | none | Q-QA-003 | N | N | N | 14 (8/32) | B2 / M | ALLOCATION-V2: test/doc/script parts in the Local queue, Cloud keeps validation and sign-offs |
| T-QA-009 | Final regression, release-candidate checklist and acceptance record (A-J) | 5.3 (0/0) | 7 tech-blocked | RELEASE1-ACCEPTANCE.md | All A-J met or recorded NOT VERIFIED | QA-007:F, SEC-002:V, ACC-008:V, QA-001:V, QA-002:V, QA-003:V, QA-006:V, QA-004:V, QA-008:V, WIN-009:V, LNX-006:V, ACC-009:V, BKP-003:V, QA-011:V | DP-22; DP-25 | N | N | Y: final acceptance | 20 (11/45) | B2 / C | owner reserved |
| T-QA-010 | Pre-merge target-platform validation program and final integration CI management (SHA-pinned commands, one CI run) | 5.3 (0/0) | 7 tech-blocked | docs/PRE-MERGE-TARGET-VALIDATION.md | Evidence per head recorded | none | Q-QA-003 | N | N | N | 30 (16/68) | B2 / C | lead |
| T-QA-011 | Human sign-offs and native acceptance: V-3 screen reader, V-5/V-6 Arabic terminology, RM-9/RM-10, owner visual sign-off | 4.8/5.3 (0/0) | 8 owner-blocked | V-3,V-5,V-6; D-626 (native acceptance deferred to RC1) | Sign-offs recorded by humans | UI-001:V | Q-UI-001, Q-UI-002, Q-QA-008 | N | N | Y: owner/humans | 40 (22/90) | B2 / C | never claimed without evidence |

### IDN: Identity (4.1)

| ID | Name | Phase (open/wire slices) | State | Source evidence | Definition of completion | Dependencies | Batch-0 / DP ids | Mig | FE | Owner auth | Effort r (o/c) h | Batch / exec | Notes |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| T-IDN-001 | 4.1 S5b lost-authenticator recovery workflow (file, approve with evidence, cancel, execute, cooling-off) | 4.1 (1/0) | 8 owner-blocked | docs/owner-requests/4.1-S5-MFA-RECOVERY-REQUEST.md (merged); no code | Workflow merged; session-revoke reason resolved (option A needs system migration + protected MigrationGuard change) | ADM-002:D, SEC-001:S | DP-12; Q-IDN-001 (S5 option) | Y | N | Y: DP-12 + exact SQL + protected diff | 14 (8/32) | B2 / C | security, Opus |
| T-IDN-002 | 4.1 S6b emergency account create/activate/deactivate/rotate, allow-list, session flag, alerts | 4.1 (1/0) | 6 startable | S6a flag inert (Identity/UserIntegrity.cs:7); system 0048 | Emergency account lifecycle with drills | none | Q-IDN-005 | N | N | N | 10 (5/23) | B2 / C | security, Opus |
| T-IDN-003 | 4.1 S7b mfa-dr-reset command, installation id, key registry, runbook; register DrTokenVerifier | 4.1 (1/0) | 6 startable | B/Approvals/DrTokenVerifier.cs unwired; grant-first-approver refuses | DR reset works end to end; runbook | none | Q-IDN-005, Q-SEC-007 | N | N | N | 8 (4/18) | B2 / C | security |
| T-IDN-004 | 4.1 S8 key-retire and restore.execute approvals wired, runbook | 4.1 (1/0) | 6 startable | evidence PARTIAL | Approvals wired | none | Q-BKP-002, Q-SEC-007 | N | N | N | 6 (3/14) | B2 / M |  |
| T-IDN-005 | 4.1 optional Active Directory/Kerberos sign-in | 4.1 (1/0) | out of Release 1 (D-080 (7)); DO NOT START unless the owner reverses Q-IDN-003 | phases.js 4.1 | Only if the owner reverses D-080 (7): implemented; otherwise nothing (its 12 h are outside the Release 1 total) | none | Q-IDN-003 (AD in Release 1 scope?) | UNVERIFIED | N | N (decided, D-080) | 12 (6/27) | B2 / C | scope question already answered; excluded from startable sets |
| T-IDN-006 | 4.1 wiring and activation: S5a notices gate (D-575), exact GRANT D-597 mark-read, S6a | 4.1 (0/3) | 2 wired-gated | A/Security notices reads wired (#798) | Gate opened per decision; GRANT authorized | ADM-002:D | DP-12 D-3/D-597 | Y | N | Y: exact GRANT | 6 (3/14) | B2 / C |  |

### SEC: Security (5.2) and release blockers

| ID | Name | Phase (open/wire slices) | State | Source evidence | Definition of completion | Dependencies | Batch-0 / DP ids | Mig | FE | Owner auth | Effort r (o/c) h | Batch / exec | Notes |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| T-SEC-001 | 5.2 SA-04 (pin Actions by SHA) and SA-05 (cargo-audit job) protected diffs; C-1/C-3/C-5/C-6 consolidated exact-diff request | 5.2 (2/0) | 8 owner-blocked | docs/SECURITY-AUDIT-5.2-PREP-2026-12-11.md; V-38 | Diffs authorized, label applied by owner, merged | none | DP-20 | N | N | Y: protected diffs, label | 10 (5/23) | B2 / C | protected files: Cloud + owner only |
| T-SEC-002 | 5.2 independent security review of the hardening head (and final tree) | 5.2 (1/0) | 7 tech-blocked | no review bound to hardening head | Review record, no Critical/High | LIC-001:S, LIC-006:S, IDN-001:S, ACC-008:V | Q-QA-009 | N | N | N | 30 (16/68) | B2 / C | Opus; independent session |
| T-SEC-003 | 5.2 activation: SA-08 hosting header with production Web host; SA-09/10 strict mode procedures | 5.2 (0/3) | 2 wired-gated | vite.config.ts sidecar; ProductionConfigGuard.cs | Applied by installer hosting; verified on target | WIN-006:T | Q-QA-009, Q-SEC-005 | N | N | N | 6 (3/14) | B2 / C |  |
| T-SEC-004 | V-10/V-11 independent approver identity and workflow-file protection mechanism (release blockers) | 5.3 (0/0) | 8 owner-blocked | V-10, V-11, D-599 | Mechanism defined and operating | none | DP-25 | N | N | Y: owner | 8 (4/18) | B2 / C | owner only |
| T-SEC-005 | CT-4 residual hardening (V-55, V-58, V-19), Local lows, launcher lows | 5.2 (0/0) | 6 startable | PROGRESS-AUDIT B-42 | Lows closed or recorded | none | Q-SEC-001, Q-SEC-002 | N | N | N | 10 (5/23) | B2 / M |  |
| T-SEC-006 | Installer exemption patch hash authorization (DP-18) | 4.5 (0/0) | 8 owner-blocked | docs/owner-requests/PLAN-EXECUTION-INSTALLER-EXEMPTION-* on claude/lw-m12-installer | Owner authorizes exact bytes | none | DP-18 | N | N | Y | 2 (1/5) | B2 / C | owner **RECONCILED 2026-12-16 (`docs/evidence/owner-decisions/OWNER-DECISIONS-2026-12-16.md`): ANSWERED: AUTHORIZED 2026-12-15 (INTEGRATION-STATUS row OWNER-2026-12-15-INSTALLER-EXEMPTION-AUTHORIZED); only the owner-applied label and real-Windows evidence at merge remain.** |

### LIC: Licensing and Trial (4.2)

| ID | Name | Phase (open/wire slices) | State | Source evidence | Definition of completion | Dependencies | Batch-0 / DP ids | Mig | FE | Owner auth | Effort r (o/c) h | Batch / exec | Notes |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| T-LIC-001 | 4.2 D-569 remediation B1-B9 and independent exact-head security re-review of licensing | 4.2 (0/0) | 6 startable | claude/pkg-lic merged N1/N2 (#817); docs/PHASE-4.2-D569-BLOCKER-AUDIT.md (B1..B9) | All High/Medium resolved; independent exact-head review record | none | DP-13; DP-21 | N | N | N | 40 (22/90) | B2 / C | Opus; blocker for any licensing activation |
| T-LIC-002 | 4.2 L4a/L4b migrations: licence state (system 0050 proposed, status_token), Trial counter (company 0076), selection tables, local floor; generators; exact SQL | 4.2 (2/0) | 8 owner-blocked | docs/drafts/0049_system_licence_state.sql.draft, 0076_company_trial_counter.sql.draft | Migrations authorized and merged | LIC-001:S, ADM-002:D | DP-13 | Y | N | Y: exact SQL | 20 (11/45) | B2 / C |  |
| T-LIC-003 | 4.2 L5 activation flow and Trial counter wiring behind the gate (D-595 option A) | 4.2 (2/0) | 7 tech-blocked | Licensing/Gate/CountedActionGate.cs unwired | Trial 1/2/1/1/100 enforced server-side | LIC-002:D, ACC-001:F | DP-10; DP-13 | N | N | Y | 20 (11/45) | B2 / C | counts posted transactions: needs posting active |
| T-LIC-004 | 4.2 central licensing service hosting package and key custody | 4.2 (1/0) | 8 owner-blocked | docs/LICENSING-AZURE-OPTIONS.md (PROPOSAL); service outside the solution | Hosting decided and package ready | none | DP-21 | N | N | Y: hosting+custody | 16 (9/36) | B2 / C |  |
| T-LIC-005 | 4.2 L6-L10 remainder (offline activation, transfer, support policy, L10 restore rule) | 4.2 (1/0) | 7 tech-blocked | docs/PHASE-4.2-LICENSING-ARCHITECTURE.md | Remaining licence slices merged | LIC-003:F | Q-LIC-008 | N | N | N | 14 (8/32) | B2 / C |  |
| T-LIC-006 | 4.2 wiring/activation of verifier, gate, state (6 unwired slices) and licensing CI patches (DP-19) | 4.2 (0/6) | 3 inert/unwired | LicenceStateService etc. unreferenced (VERIFIED grep) | Wired; licensing-tests workflow active | LIC-001:S | DP-19 | N | N | Y: protected workflow patches | 14 (8/32) | B2 / C | protected |

### BKP: Backup and restore (4.3)

| ID | Name | Phase (open/wire slices) | State | Source evidence | Definition of completion | Dependencies | Batch-0 / DP ids | Mig | FE | Owner auth | Effort r (o/c) h | Batch / exec | Notes |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| T-BKP-001 | 4.3 slice 7 cutover persistence (system migration 0052 proposed) and CUTOVER-ACT activation | 4.3 (0/3) | 3 inert/unwired | claude/pkg-backup merged inert (#817): Backup/Cutover/*; docs/owner-requests/CP-9A-BACKUP-OWNER-REQUESTS.md R1 | Persistence authorized; cutover drill on target; activation instruction | ADM-002:D | DP-16; DP-25 | Y | N | Y: exact SQL + activation | 14 (8/32) | B2 / C |  |
| T-BKP-002 | 4.3 retention apply (4.3-ACT), S8d-3 operations rows (R2), lost-tail accounting review (R3) | 4.3 (0/4) | 3 inert/unwired | ClosedBackupCommands.cs refuse | Operations rows authorized; accounting review recorded | IDN-001:F | DP-16; DP-25 | Y | N | Y | 10 (5/23) | B2 / C |  |
| T-BKP-003 | 4.3 acceptance items G.1-G.4: production recovery test with offline kit, TLS to DB during backup/restore, full-installation restore, measured RPO/RTO | 4.3/5.3 (0/6) | 2 wired-gated | docs/RELEASE1-ACCEPTANCE.md G recorded limitations | Evidence recorded for each item on target | BKP-001:V, WIN-009:V | DP-25 | N | N | Y: REL-ACC | 20 (11/45) | B2 / C |  |

### UPD: Signed updates (4.4)

| ID | Name | Phase (open/wire slices) | State | Source evidence | Definition of completion | Dependencies | Batch-0 / DP ids | Mig | FE | Owner auth | Effort r (o/c) h | Batch / exec | Notes |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| T-UPD-001 | 4.4 signed release pipeline: signing and key custody | 4.4 (1/0) | 8 owner-blocked | docs/PHASE-4.4.md; signing key custody owner matter | Signed package verified end to end | none | DP-21 | N | N | Y: key custody | 8 (4/18) | B2 / C |  |
| T-UPD-002 | 4.4 install integration: apply ports supplied by 4.5, readiness prerequisites (9 unbuilt) | 4.4 (1/3) | 7 tech-blocked | UpdateApplyReadiness.cs refuses; Hasm__Update__ApplyEnabled | Apply runs on target with rollback | WIN-005:T | Q-UPD-004 | N | N | N | 10 (5/23) | B2 / C |  |
| T-UPD-003 | 4.4 update UI contracts | 4.4 (1/0) | 7 tech-blocked | phases.js 4.4 | Contract + UI (T-UI-007) | UPD-002:P | Q-UPD-003, Q-UPD-004 | N | N | N | 3 (2/7) | B2 / M |  |

### WIN: Windows installer, desktop and validation (4.5)

| ID | Name | Phase (open/wire slices) | State | Source evidence | Definition of completion | Dependencies | Batch-0 / DP ids | Mig | FE | Owner auth | Effort r (o/c) h | Batch / exec | Notes |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| T-WIN-001 | 4.5 E5 secure key and credential generation/storage | 4.5 (1/0) | 6 startable | docs/PHASE-4.5-E4-INSTALLER-LAYOUT.md | Keys generated, stored with ACLs, tested on Windows | WIN-010:Q | DP-23; Q-WIN-002, Q-SEC-007 | N | N | Y: E4-S1 answers | 12 (6/27) | B2 / M | validated on real Windows only |
| T-WIN-002 | 4.5 E6 integrated install/config wizard | 4.5 (1/0) | 7 tech-blocked | B/Installer/* (E1-E4) | Wizard installs a single-machine system | WIN-001:F | DP-23 | N | Y | Y | 20 (11/45) | B2 / C | UI + Windows |
| T-WIN-003 | 4.5 E7 PostgreSQL installation by the installer | 4.5 (1/0) | 7 tech-blocked | PostgresPreflight.cs (E3) | PG installed or external DB configured | WIN-002:F | DP-23 | N | N | Y | 18 (10/41) | B2 / C |  |
| T-WIN-004 | 4.5 E8 licensing/Trial wizard step | 4.5 (1/0) | 7 tech-blocked | phases.js | Step works with offline activation | WIN-002:F, LIC-003:F | Q-WIN-003 | N | Y | N | 8 (4/18) | B2 / C |  |
| T-WIN-005 | 4.5 E9 signed packages, update, rollback, upgrade tests | 4.5 (1/0) | 7 tech-blocked | windows-upgrade-rehearsal.yml (hosted rehearsal) | Signed package passes upgrade rehearsal on clean Windows VM | UPD-001:F, WIN-003:F | DP-21; DP-23 | N | N | Y: certificate | 20 (11/45) | B2 / C |  |
| T-WIN-006 | 4.5 hosting wiring: invoke WindowsServiceHost (E2), E3, E4 from installer; Web host headers | 4.5 (0/4) | 3 inert/unwired | B/Hosting/WindowsServiceHost.cs invoked by nobody | Installer invokes layout/service/preflight | WIN-002:F | DP-23 | N | N | N | 8 (4/18) | B2 / C |  |
| T-WIN-007 | 4.5 E10 desktop first-run backend address dialog | 4.5 (1/0) | 6 startable | src/desktop/src-tauri | Dialog in shared frontend + Tauri adapter | none | Q-DSK-002 | N | Y | N | 8 (4/18) | B2 / C | UI + Tauri |
| T-WIN-008 | 4.5 E11 safe uninstall preserving data: merge installer executors branch, exemption patch, Windows run | 4.5 (1/0) | 4 complete-unmerged | claude/lw-m12-installer 2521a5fe: InstallExecutor.cs, InstallPorts.cs, UninstallExecutor.cs and tests exist only there (VERIFIED git ls-tree: 0 files under Installer/Execution on main); 4 further commits carry the exemption request; branch is behind main (needs main merged); patch sha256 fb900110...ee86e | Executors merged with PlanExecutionDisabledTests exemption; Windows evidence on exact head | SEC-006:ACT | DP-18 | N | N | Y: DP-18 hash + owner Windows run | 10 (5/23) | B2 / C | protected test patch |
| T-WIN-009 | Windows validation program: V-1 Tauri launch smoke, V-2 clean install/upgrade on real Windows 11 + PG, V-4 old-schema restore, WIN scripts | 5.3/4.5 (0/0) | 8 owner-blocked | docs/VERIFICATION-BACKLOG.md V-1,V-2,V-4; windows-*.yml workflows; scripts/windows-preview | Evidence bound to exact head with environment versions | WIN-005:V, WIN-008:V | DP-24; Q-WIN-005 | N | N | Y: owner VM | 90 (49/203) | B2 / C | owner machine; agents prepare commands |
| T-WIN-011 | Deployment models: Windows central server and separate application/database servers (service accounts, TLS to database, external PostgreSQL, firewall guidance) | 4.5/2.6 (0/0) | 7 tech-blocked | docs/RELEASE1-TRACEABILITY.md row 2.6 (stale); B/Hosting/WindowsServiceHost.cs, Installer/PostgresPreflight.cs (E2/E3) | All three SRS deployment models installable and verified on target Windows hosts | WIN-003:F, WIN-006:F | DP-23; Q-WIN-004, Q-WIN-005 (server models scope) | N | N | Y | 14 (8/32) | B2 / C | validated on real Windows Server only |
| T-WIN-010 | E4-S1 installer layout questions answered; installer ACL decisions | 4.5 (0/0) | 8 owner-blocked | docs/PHASE-4.5-E4-INSTALLER-LAYOUT.md section 12 | Answers recorded (D-544 defaults accepted item by item) | none | DP-23 | N | N | Y | 2 (1/5) | B2 / C | owner **RECONCILED 2026-12-16 (`docs/evidence/owner-decisions/OWNER-DECISIONS-2026-12-16.md`): ANSWERED as direction: D-544 defaults and Q-WIN-002 ACCEPTED-CONDITIONAL (D-633, D-637); real-Windows verification remains evidence.** |

### LNX: Linux server (4.5 deployment models)

| ID | Name | Phase (open/wire slices) | State | Source evidence | Definition of completion | Dependencies | Batch-0 / DP ids | Mig | FE | Owner auth | Effort r (o/c) h | Batch / exec | Notes |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| T-LNX-001 | Linux server package: systemd unit, environment file, build/packaging script | 4.5 (0/0) | 6 startable (implementation scope accepted: Q-LNX-001/002, R3; T-LNX-006 environment stays an owner item) | none exist (VERIFIED: no deploy/ or scripts/linux/ dir; grep finds only docs); docs/ARCHITECTURE.md line 39 | Package installs and starts the backend on a Linux server | none | DP-24; Q-LNX-001 (scope) | N | N | N | 20 (11/45) | B2 / L | new directories; Local allow-list reservation UNVERIFIED; ALLOCATION-V2: LNX-002/004/005 are Local alternates |
| T-LNX-002 | Linux TLS/reverse-proxy templates and external PostgreSQL connectivity check | 4.5 (0/0) | 6 startable | same | Templates and check script documented and tested | LNX-001:F | Q-LNX-002, Q-SEC-005, Q-SEC-006 | N | N | N | 12 (6/27) | B2 / L | ALLOCATION-V2: test/doc/script parts in the Local queue, Cloud keeps validation and sign-offs |
| T-LNX-003 | Linux health/readiness endpoints (Cloud-owned route reservation) | 4.5 (0/0) | 6 startable | none | Endpoints with tests | LNX-001:F | Q-LNX-003 | N | N | N | 6 (3/14) | B2 / M | route/Program.cs: Cloud |
| T-LNX-004 | Linux log/audit/attachment path permissions and backup scheduling units | 4.5/4.3 (0/0) | 6 startable | none | Units and permission script tested | LNX-001:F | Q-LNX-004, Q-BKP-005 | N | N | N | 12 (6/27) | B2 / L | ALLOCATION-V2: test/doc/script parts in the Local queue, Cloud keeps validation and sign-offs |
| T-LNX-005 | Linux upgrade/rollback runbook and smoke script | 4.5 (0/0) | 7 tech-blocked | none | Runbook executed on a real Linux server | LNX-002:F, UPD-002:F | Q-LNX-002, Q-LNX-003 | N | N | N | 12 (6/27) | B2 / L | ALLOCATION-V2: test/doc/script parts in the Local queue, Cloud keeps validation and sign-offs |
| T-LNX-006 | Linux target-platform validation (pre-merge rule): install, upgrade, backup/restore on a real Linux server | 5.3 (0/0) | 8 owner-blocked | PRE-MERGE-TARGET-VALIDATION.md | Evidence bound to head | LNX-005:V | DP-24 | N | N | Y: environment | 10 (5/23) | B2 / C | owner or Cloud VM; Cloud VM is a Linux host (UNVERIFIED suitability) |

### DSK: Desktop offline drafts (4.7)

| ID | Name | Phase (open/wire slices) | State | Source evidence | Definition of completion | Dependencies | Batch-0 / DP ids | Mig | FE | Owner auth | Effort r (o/c) h | Batch / exec | Notes |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| T-DSK-001 | 4.7 offline drafts: contract, data model, migration (4.7-Q1) | 4.7 (2/0) | 7 tech-blocked | docs/ROADMAP.md 4.7 (contract text only) | Contract approved; migration authorized | AR-002:F, ADM-002:D | Q-DSK-001 (4.7-Q1) | Y | N | Y | 8 (4/18) | B2 / C | needs migration |
| T-DSK-002 | 4.7 local store and queue in Tauri adapter | 4.7 (2/0) | 7 tech-blocked | src/desktop | Offline draft survives disconnect (SRS 19.6) | DSK-001:P | Q-DSK-001 | N | Y | N | 10 (5/23) | B2 / C | Tauri adapter |
| T-DSK-003 | 4.7 sync and conflict handling | 4.7 (1/0) | 7 tech-blocked | same | Idempotent sync with optimistic concurrency | DSK-002:F | Q-DSK-001 | N | Y | N | 5 (3/11) | B2 / C |  |

### UI: UI/UX and design fidelity (4.8)

| ID | Name | Phase (open/wire slices) | State | Source evidence | Definition of completion | Dependencies | Batch-0 / DP ids | Mig | FE | Owner auth | Effort r (o/c) h | Batch / exec | Notes |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| T-UI-001 | UI fidelity closure: F-3 short-height panel, RM-5-F3, RM-8a-1..4, RM-8b, RM-8d, RM-8e, scroll adoption, SA-08 header | 4.8 (0/0) | 6 startable | docs/QA/design-fidelity-audit/RM-8-READY-2026-12-14.md; codex/ui-f1-f6 merged via #808 | All applicable rows verified with AR/EN screenshots at 3 sizes, geometry gate | none | Q-UI-005 (CV-REF baseline status) | N | Y | Y: pins via owner label | 56 (30/127) | B2 / C | Cloud-owned; Cloud carried #808; Codex is not a dependency |
| T-UI-002 | UI reports screens (11 units: operational, tax, valuation, statement, ageing, cheque, aggregation, movement, daily, bank-rec, tracking, numbering, flow) | 3.23/NEW (0/0) | 7 tech-blocked | contracts in docs/api-contracts (32 files) | Screens against contracts with mock tests; real-backend E2E after wiring | RPT-004:FB, RPT-001:FB, UI-009:F | Q-RPT-001, Q-UI-001 | N | Y | N | 88 (48/199) | B2 / L | Local per ALLOCATION-V2 s1 (owner directive: direct implementation on the Revision 5 system and shared `packages/ui`,); new shared components/tokens/tabs only by request to T-UI-009; geometry/screenshot gates run by Cloud |
| T-UI-003 | UI designers (report designer 2, print-template designer 2) and shared print preview | 3.25/3.26 (0/0) | 7 tech-blocked | contracts report-designer.md, print-templates.md | Designer screens live behind preset codes | RPT-006:FB, PRT-001:FB, UI-009:F | Q-RPT-007, Q-UI-001 | N | Y | N | 32 (17/72) | B2 / L | Local per ALLOCATION-V2 s1 (owner directive: direct implementation on the Revision 5 system and shared `packages/ui`,); new shared components/tokens/tabs only by request to T-UI-009; geometry/screenshot gates run by Cloud |
| T-UI-004 | UI operations screens (bank reconciliation 2, recurring 1, allocation 1) | 3.20/3.21/3.17 (0/0) | 7 tech-blocked | contracts bank-reconciliation.md, recurring-documents.md; allocation read | Screens complete | CASH-006:FB, PRT-002:FB, AR-001:FB, UI-009:F | Q-CASH-010, Q-UI-001 | N | Y | N | 32 (17/72) | B2 / L | Local per ALLOCATION-V2 s1 (owner directive: direct implementation on the Revision 5 system and shared `packages/ui`,); new shared components/tokens/tabs only by request to T-UI-009; geometry/screenshot gates run by Cloud |
| T-UI-005 | UI commercial screens (purchasing 2, sales 2) and cheque write / receivable settlement screens | 3.15/3.16/3.19 (0/0) | 7 tech-blocked | docs/PHASE-3.15-UI-CONTRACTS-FOR-CODEX.md; purchase-documents.md; sales-documents.md | Screens complete | PUR-002:FB, SAL-003:FB, CASH-005:FB, UI-009:F, SAL-004:FB | Q-SAL-001, Q-UI-001 | N | Y | N | 32 (17/72) | B2 / L | Local per ALLOCATION-V2 s1 (owner directive: direct implementation on the Revision 5 system and shared `packages/ui`,); new shared components/tokens/tabs only by request to T-UI-009; geometry/screenshot gates run by Cloud; tracked-line entry DS-03 needs T-SAL-004 |
| T-UI-006 | UI FX, cheque and inter-branch screens (3.18 g, 3.19 g, 3.22 branch screens) plus NC settings and cheque alerts | UI (2/0) | 7 tech-blocked | slices 3.18 g, 3.19 g; 3.22 branch screens (UI unit) | Screens complete | FX-003:FB, CASH-004:FB, AR-007:FB, UI-009:F | Q-FX-008, Q-UI-001 | N | Y | N | 24 (13/54) | B2 / L | Local per ALLOCATION-V2 s1 (owner directive: direct implementation on the Revision 5 system and shared `packages/ui`,); new shared components/tokens/tabs only by request to T-UI-009; geometry/screenshot gates run by Cloud |
| T-UI-007 | UI licensing (2), update, security-notice/approval inbox (CT-2-F6), File>Migrate wizard (M11, 2 units) | UI (1/0) | 7 tech-blocked | UI-LIC-1/2; CT-2-F6; M11 | Screens complete | LIC-003:FB, UPD-003:FB, IDN-006:FB, MIG-008:FB, UI-009:F | Q-LIC-005, Q-UI-001 | N | Y | N | 48 (26/108) | B2 / C |  |
| T-UI-008 | Access administration page (roles, members, policy tabs) per design DS-16: no frontend role page exists today | UI (0/0) | 7 tech-blocked | design/specs/DS-16; privileged-access-approval.md; X4-PRESET-ROLES-PLAN.md; grep of `pages/*.tsx` finds no role page | Page complete on shared components with server-decided permissions, AR/EN, three sizes, geometry gate; preset content only after Sitting A | UI-009:F, ADM-001:FB | Sitting A (preset content); D-254; D-096 | N | Y | Y: preset content (Sitting A) | 24 (13/54) | B2 / C | NEW. Security-sensitive: Cloud-owned. CONFIRMED IN SCOPE by the owner 2026-12-14 (D-634): access/role/preset administration page using the approved reusable administration page patterns, no visual redesign |
| T-UI-009 | Cloud-owned shared-package prerequisites SP-1..SP-8 of `design/README.md` (SP-1 view-id registration for ColumnChooser/persisted filters, SP-2 ImportWizard extraction from `Imports.tsx`, SP-3 route/menu/command/launcher registration, SP-4..SP-8 the component requests: multi-select picker, chart view, outline tree, progress/step list, modal/banner/stepper/permission checklist/print-preview frame; candidates, the lead verifies each against `apps/web/src/components.tsx` before building). Waiting Local UI tasks: T-UI-002..007 on SP-1/SP-3; T-UI-007 also SP-2/SP-7; T-UI-003 SP-5/SP-6; T-UI-005/006 SP-4/SP-8; Local builds against the documented fallbacks meanwhile | UI (0/0) | 6 startable | design/README.md; DS-00 s2 component mapping; `packages/ui/src` has no Dialog/Banner/Stepper | Components with AR/EN tests on the shared system; Local UI tasks consume them | none | none | N | Y | N | 16 (9/36) | B2 / C | NEW. Local may not create shared components, tokens or tabs; it files requests here |

## 6. Work that exists outside main (completed implementation: not re-assigned; remaining work listed as tasks)

| Ref | Head | What exists (VERIFIED(source) unless stated) | Remaining work (task) |
|---|---|---|---|
| `claude/lw-m12-installer` | `2521a5fe` | InstallExecutor, InstallPorts, UninstallExecutor and tests (absent from main, VERIFIED `git ls-tree`); 4 commits ahead of its merge base `f9378ce2` carry the exemption request; two-dot diff against main is 301 files because the branch lacks later merges; exemption patch revision 3, sha256 `fb900110a3b8d13368cc4007a365467e92c0a0e636bbb50bdaee88d50d1ee86e` (owner's exact hash still pending) | T-WIN-008 (merge main in, owner hash, Windows run), T-SEC-006 |
| PR #806 (CLOSED unmerged 2026-12-14, branch kept) `claude/console-interactive-launch` | `4a51c1c2` | 9 files, interactive console launch fix; needs real Windows/WSL run | T-ADM-008 |
| `claude/local-direct-push` | `5cbec2a0` | 13 files, direct push through one fixed console command | T-ADM-008 |
| PR #797 `claude/batch-f` | `3205c419` | Broker core, frozen (Broker discontinued 2026-12-14) | none (out of scope) |
| PR #818 `claude/lows-cleanup` (MERGED 2026-12-14, merge `a5952f7c`) | `e64bb245` | 31 files, Lows of Batch-1/Batch-2, independent review recorded on `docs/review-lows-cleanup` | T-ADM-007 |
| `docs/lw-m15-package` | `d9c5af9a` | assignment brief and launch note for the API/CLI reference package (prepared, NOT launched) | T-ADM-004 |
| `docs/owner-decision-package-2026-12-14` | `adc326b9` | the 25-item owner decision package (draft) | all tasks citing DP-nn |
| `codex/privileged-approval-read-design` | `a7327a77` | 10 files, +235, design/read contract for privileged approvals | T-UI-007 (approval inbox), T-IDN-006 |
| `codex/rm8-frontend`, `codex/ui-f1-f6`, `codex/nc-d1-frontend`, `codex/ui-mod-wave1`, `codex/ui-mod-wave3` | n/a | fully contained in main (zero commits ahead, VERIFIED `git log origin/main..origin/<ref>` empty for rm8-frontend; the other four are recorded as merged in the audit) | nothing to re-assign |
| `codex/file-import-visual-fixture` | `3cf267c8` | 1 file, test-only | T-UI-001 |

## 7. Merged-but-not-operational inventory (cross-reference to `docs/UNWIRED-INVENTORY-2026-12-13.md`)

The 176 + 9 wire/activate slices are never classed as operational. They are consumed by these tasks: activation program T-ACC-001..008 (posting gates, D-214), T-INV-004 and T-INV-007 (tracked posting and 3.8D executor), T-RPT-003 and T-RPT-004 (reports, designer, LW-M12/M13/M14 routes: permission codes in no preset), T-CASH-005 and T-CASH-007 (cheques, bank reconciliation), T-MIG-009 (3.27 M1/M2a/M3/M4a/M2b), T-LIC-006 (licensing verifier, gate, state), T-IDN-006 (4.1 notices and first-approver path), T-BKP-001..003 (backup cutover, retention, acceptance), T-UPD-002 (apply engine), T-WIN-006 (installer layout and service host), T-ADM-006 (alerts), T-SEC-003 (hardening headers and strict mode), T-PRT-001/002 (print and recurring). VERIFIED(source) examples of the "unwired" test (no reference in `Hasm.Api`/`Hasm.Admin`): see the sample in section 9.

## 8. Effort model and reconciliation to the audit (ESTIMATE)

Task hours are my realistic judgement per task (not 4.6 h times slices); optimistic and conservative are 0.54 and 2.26 times realistic, the audit's ratios. The inventory sum is 2,347 h realistic (1,254 / 5,317; 2,267 h in the first draft plus 80 h for the five new tasks; of which 12 h for T-IDN-005 are outside Release 1, D-080 (7), and are not to be started), against the audit's 1,507 h realistic (788 / 3,190) for the same scope. Differences, by the audit's seven buckets: functional development 1,062 h (audit 589: the audit prices 128 open slices at 4.6 h each; I price multi-slice tasks such as 3.13 remainder, S7-S12, 3.27 chain and Opus-only 3.8D work individually, and I include LW-M15 documentation and LW-M16 tests which the audit counted separately), UI 312 h (audit 288), integration and activation 354 h (audit 198: the activation program alone is 112 h in both; I add the permission/preset package, migration-request packages, LW-M14 wiring and 60 h of integration lanes), accounting and security validation 94 h (audit 162: only items the agents can do; the independent re-reviews are priced at their agent hours), Windows 92 h plus installer slices (audit 90 + 32), Linux 72 h (audit 60), release validation 281 h (audit 120; I add 49 h LW-M16, scenario automation 44 h, invariants 24 h, documentation 36 h and the target-platform program 30 h which the audit prices elsewhere). Hours include about 180 h of agent preparation for owner-run or human-run evidence (T-WIN-009, T-QA-011, T-LNX-006, T-ACC-009, T-SEC-004); the owner's and specialists' own time is NOT included. Use the audit range (1,507 to 3,190) as the outer bound; my realistic total sits between its realistic and conservative columns, which I judge plausible because the enumeration is finer, not because the work grew.

## 9. Source verification sample (58 checks, all executed today against the worktree equal to `bdaf9a99`)

Each line is one mechanical check of a statement used in this inventory. "files=0" for a class name means no file in `src/backend/Hasm.Api` or `src/backend/Hasm.Admin` mentions it (unwired confirmed). Areas covered: 3.8D (CompensationPlanExecutor), 3.15/3.16 (SupplierInvoiceClearingService, GrniRegister, LandedCostAllocation, purchase/sales mapping), 3.17 (CreditLimitEvaluator, CreditNoteSkeleton), 3.18 (FxDifferenceArithmetic), 3.19 (cheque services), 3.20/3.21/3.26 (wired APIs), 3.23/3.24/3.25 (reports), 3.27 (migration classes), 4.1 (DrTokenVerifier), 4.2 (licensing gate/state), 4.3 (CutoverEngine), 4.4 (apply guard), 4.5 (installer executors on main), 4.6 (SmtpAlertSender), 5.x (registry, workflows), Linux (no deployment artefacts).

| # | Check | Result |
|---|---|---|
| 1 | unwired: FxDifferenceArithmetic referenced from Api/Admin | files=0 (0 = unwired CONFIRMED) |
| 2 | unwired: ChequeRegisterService referenced from Api/Admin | files=0 (0 = unwired CONFIRMED) |
| 3 | unwired: ChequePolicyService referenced from Api/Admin | files=0 (0 = unwired CONFIRMED) |
| 4 | unwired: CompensationPlanExecutor referenced from Api/Admin | files=0 (0 = unwired CONFIRMED) |
| 5 | unwired: SupplierInvoiceClearingService referenced from Api/Admin | files=0 (0 = unwired CONFIRMED) |
| 6 | unwired: GrniRegister referenced from Api/Admin | files=0 (0 = unwired CONFIRMED) |
| 7 | unwired: LandedCostAllocation referenced from Api/Admin | files=0 (0 = unwired CONFIRMED) |
| 8 | unwired: CreditLimitEvaluator referenced from Api/Admin | files=0 (0 = unwired CONFIRMED) |
| 9 | unwired: CreditNoteSkeleton referenced from Api/Admin | files=0 (0 = unwired CONFIRMED) |
| 10 | unwired: CountedActionGate referenced from Api/Admin | files=0 (0 = unwired CONFIRMED) |
| 11 | unwired: LicenceStateService referenced from Api/Admin | files=0 (0 = unwired CONFIRMED) |
| 12 | unwired: DrTokenVerifier referenced from Api/Admin | files=0 (0 = unwired CONFIRMED) |
| 13 | unwired: ControlAnalysisService referenced from Api/Admin | files=0 (0 = unwired CONFIRMED) |
| 14 | unwired: MigrationStage referenced from Api/Admin | files=0 (0 = unwired CONFIRMED) |
| 15 | unwired: CutoverEngine referenced from Api/Admin | files=0 (0 = unwired CONFIRMED) |
| 16 | unwired: RecurringRunEngine referenced from Api/Admin | files=0 (0 = unwired CONFIRMED) |
| 17 | unwired: SmtpAlertSender referenced from Api/Admin | files=0 (0 = unwired CONFIRMED) |
| 18 | unwired: CanonicalMigrationReader referenced from Api/Admin | files=0 (0 = unwired CONFIRMED) |
| 19 | unwired: DocumentFlowService referenced from Api/Admin | files=0 (0 = unwired CONFIRMED) |
| 20 | wired: MapHasmPrintApi in Program.cs | count=1 (>=1 = wired CONFIRMED) |
| 21 | wired: MapHasmBankReconciliationApi in Program.cs | count=1 (>=1 = wired CONFIRMED) |
| 22 | wired: MapHasmRecurringApi in Program.cs | count=1 (>=1 = wired CONFIRMED) |
| 23 | wired: MapStockTrackingEndpoints in Program.cs | count=1 (>=1 = wired CONFIRMED) |
| 24 | wired: MapHasmReportEndpoints in Program.cs | count=1 (>=1 = wired CONFIRMED) |
| 25 | wired: MapInterBranchEndpoints in Program.cs | count=1 (>=1 = wired CONFIRMED) |
| 26 | wired: MapAggregationEndpoints in Program.cs | count=1 (>=1 = wired CONFIRMED) |
| 27 | wired: MapChequeReadEndpoints in Program.cs | count=1 (>=1 = wired CONFIRMED) |
| 28 | wired: MapCommercialReconciliationEndpoints in Program.cs | count=1 (>=1 = wired CONFIRMED) |
| 29 | wired: MapMigrationTemplateEndpoints in Program.cs | count=1 (>=1 = wired CONFIRMED) |
| 30 | LW-M14 DocumentMovement referenced in Program.cs | count=0 (0 = merged-unwired CONFIRMED) |
| 31 | LW-M14 DailyTransaction referenced in Program.cs | count=0 (0 = merged-unwired CONFIRMED) |
| 32 | LW-M14 AllocationRead referenced in Program.cs | count=0 (0 = merged-unwired CONFIRMED) |
| 33 | LW-M14 NumberingRegister referenced in Program.cs | count=0 (0 = merged-unwired CONFIRMED) |
| 34 | LW-M14 TrackingReport referenced in Program.cs | count=0 (0 = merged-unwired CONFIRMED) |
| 35 | LW-M14 PrintStandardTemplate referenced in Program.cs | count=0 (0 = merged-unwired CONFIRMED) |
| 36 | LW-M14 BankReconciliationReport referenced in Program.cs | count=0 (0 = merged-unwired CONFIRMED) |
| 37 | LW-M14 endpoint files present in src/backend/Hasm.Api/Company | 8 of 8 |
| 38 | PostgreSQL registry header (backend.yml) | Registry of the expected PostgreSQL test counts (3634 tests |
| 39 | company migration generators max | company-0075 ; system max system-0048 |
| 40 | Installer executors on main (Installer/Execution) | 0 files (0 = only on claude/lw-m12-installer) |
| 41 | Linux deploy artefacts (deploy/, scripts/linux, *.service) | 0 (0 = none) |
| 42 | cash_posting_not_enabled gate string in code | 5 files |
| 43 | update_apply_not_wired guard in code | 3 files |
| 44 | required checks in manifest | 15 |
| 45 | workflows count | 18 |
| 46 | api-contracts files | 32 |
| 47 | PermissionCatalog code literals | 264 |
| 48 | routes (.MapGet/Post/Put/Delete/Patch) in Hasm.Api | 488 |
| 49 | Hasm.Admin Program.cs lines | 2053 |
| 50 | e2e-fullstack specs | 19 |
| 51 | review-records files | 1079 |
| 52 | PURCHASE endpoints mapped in Program.cs | 0 (0 = unmapped by pin) |
| 53 | SalesFoundation/PurchaseFoundation pin tests exist | 2 test files |
| 54 | Purchasing S6 rev6 draft SQL in docs/drafts | 1 |
| 55 | licensing status_token in code (N1) | 4 files |
| 56 | Tauri src-tauri present | 7 entries |
| 57 | ARCHITECTURE.md Linux Server statement (line 39) | 1 |
| 58 | traceability file self-reported counts line | MERGED: **23** · PARTIAL: **38** · NOT STARTED: **59 |

## 10. Uncertainties, conflicts and limits

1. Slice-level evidence is only machine-checked for 14 phases (`docs/roadmap-evidence.json`, stamp `152851e2`, 234 entries); the other 15 phases and the 3.13 family (74 sub-slices, 28 not enumerated) are tracker-derived (UNVERIFIED per slice); the first sub-task of T-CDF-005 is to enumerate them.
2. Source conflicts: (a) AR-35/P11 clearing mapping decided versus open (`docs/INTEGRATION-STATUS.md` 2026-12-14 versus `docs/OWNER-DECISION-REPORT-2026-12-13.md`; treated as OPEN, DP-07); (b) Q-FX-1..3 "answered 2026-12-11" versus slices c to f needing exact SQL and D-214; (c) `docs/RELEASE1-TRACEABILITY.md` header counts versus the audit's count of the same file; (d) Notification Center: the evidence file says S4 to S8 remain, the audit says S1 to S7 are merged (T-CDF-004 first checks); (e) the audit's registry header 3580 is 3634 on main now (PR #817 raise-only lines).
3. Whether Local's allow-list can cover new top-level directories (Linux deployment artefacts) is UNVERIFIED (also stated in the audit, LP-15).
4. Nothing in this inventory is validated natively: no Windows, Linux-server, screen-reader or professional-accounting evidence exists (V-1 to V-3, V-13 are NOT VERIFIED).
5. The per-task Local-share factor and effort are my judgement; they were not measured and are meant for ordering and capacity planning only.

## 11. Final main SHA

At the last check (2026-12-14T19:14Z) `origin/main` was `bdaf9a996e02c44a602d6ae9555453079d28e5a8` (unchanged since the start of this work); the only open pull request was #818 (head `e64bb245`). If #818 or anything else has merged since, the slice table of section 2.1 changes only by the Lows already described in its body (no slice, no wiring, no migration, registry unchanged).
