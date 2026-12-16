# Phase 3.8D ownership state (phase owner session; branch `claude/phase-3.8D-owner`, base `origin/feature/batch-1-2-cloud` 48e77c73e)

Resumable state. Real counts only; anything not run is NOT VERIFIED. Proposed register edits are at the end (shared registers are not edited here).

## Completion criteria of the phase (ROADMAP 3.8D) and status
| # | Criterion | Met? |
|---|---|---|
| 1 | Impact analysis and cost preview for back-dated documents | Merged earlier (CostImpactPreview, CostFlow*): not re-verified here |
| 2 | Recalculation of affected FIFO layers/averages across chained warehouses (replay executor E1..E3) | Code merged, unwired; not callable (no endpoint, grant not returned): NOT MET as a usable feature |
| 3 | Separate adjustment documents approved before posting (compensation journals as drafts, workstream CI) | Writer built here (item 1); DB binding A4 (migration) and E5 registration open: NOT MET |
| 4 | Controls for changing the valuation method with revaluation (Q4 conversion, Q3 revaluation) | NOT BUILT: blocked on owner/migration (see blockers): NOT MET |
| 5 | Final Closed periods refused | Closed-period refusal merged earlier (CompensationDateGuard etc.); extended close probe added here: partly |
| 6 | PostgreSQL tests: scenario 21.5, chained transfers, FIFO/average, closed-period refusal, reproducibility | Existing tests merged; new tests written here NOT RUN (lead runs via cloud-validate.sh) |
The phase is NOT complete.

## Item table
| id | item | class | status | commit |
|---|---|---|---|---|
| CI-1 | `CompensationJournalBuckets` (pure grouping, source key, line equality) + 9 unit tests | a | DONE; unit tests run: 9 passed | see git log |
| CI-2 | `CompensationJournalWriter` (real `ICompensationJournalWriter`, inert, drafts of system source via `JournalService.CreateInWorkAsync`, link rows, equality check) | a | DONE; compiles; PG behaviour NOT VERIFIED | see git log |
| CI-3 | `CompensationJournalWriterTests` (3 PostgreSQL facts, expected counts in the class summary) | a | WRITTEN; NOT RUN | see git log |
| P-1 | Close probe: compensation journals cancelled/reversed block (`InventoryValuationPeriodCloseProbe`, additive OR clause; never loosens) | a | DONE; PG test (in CI-3 third fact) NOT RUN | see git log |
| P-2 | Repair action re-creating a CANCELLED compensation draft (TM-D5) | c | BLOCKED: the link table accepts inserts only inside an execution's own transaction (trigger 0036 `f_23ba2963`), so a repair link row needs a migration (relax or add a repair link) | none |
| P-3 | Audit-verification probe (T2 choice (b), second probe) | b | needs the owner's T2 (a)/(b) choice; see T2 design section 7 | none |
| A4/M-A | DB journal binding: deferred check, EXCEPT ALL equality of journal lines vs plan lines, at commit (T2 design 4.8) | c | NOT AUTHORIZED (migration; lead allocates number; owner exact-hash authorization) | none |
| E4 | Endpoint slice (plan create/approve/execute) | d/later phase | later phase + owner T2 decision + runtime INSERT grant | none |
| E5 | Register executor + real writer in the container; full N1..N32 matrix with test grant | c/b | BLOCKED on A4, P-2, independent review of the whole path (design 4: depends on CI with M-A and P); registration also changes `PlanExecutionDisabledTests` pins | none |
| Q3 | Revaluation (write-down only, per position) | b/c | document tables, accounts mapping, permission code, RQ-9 representation need a migration; RQ-9 database-safety review OUTSTANDING (D-255 requires it before implementation approval); permission code and audit code not allocated | none |
| Q3-pure | `RevaluationWriteDown` pure RQ-5(b) per-position write-down (contract 9.1/9.2) + 13 unit tests | a | DONE; unit tests run: 13 passed (22 passed together with CI-1) | see git log |
| Q4 | Method conversion (guard `valuation_method_changed` change) | b/c | guard modification still OPEN (D-199: direction approved, exact change must be independently reviewed and authorized); migration | none |
| Q5-WORK | Migration-guard hardening | protected | protected files (tools/verify, tools/schema): never touched | none |
| LOCAL | LB-MASTER-02-FULL etc. | e | not touched; costing engine files (`InventoryCostingService*.cs`, `CostingModel.cs`) NOT edited | |

## Blockers (exact)
1. A4/M-A: company migration for the journal binding (and any repair link). Needs lead number allocation + owner exact-hash authorization (D-214 gates closed). Register: 3.8D-Q1..Q5 (D-190), executor plan section 4 CI.
2. E5: gated on A4, P-2 and the independent review (Opus accounting) of the combined E1..E3 + CI + P diff.
3. Q3: REVALUATION-CONTRACT is DECIDED (D-255) but its implementation approval needs (i) the independent database-safety review of contract section 7 (RQ-9) and reader-regression evidence, (ii) company migration, (iii) permission and audit codes (PermissionCatalog is protected). Posting stays closed.
4. Q4: guard change OPEN (3.8D-Q1..Q5 row, D-199).
5. P-3: owner T2 choice.

## Review round 1 (record: docs/review-records/phase-3.8D-slice1-review-2026-12-16.md on origin/claude/p38d-review-1, f0cef283): all findings fixed in slice 2
* M-1 fixed (exact BigInteger allocation, older layer wins ties; counterexample and exact sweep with reference). M-2 fixed in application (`CompensationJournalProtection`, guard in `UpdateDraftAsync` and `WithdrawAsync`); DB binding A4 and the read-side comparison remain E5 prerequisites (below). M-3 fixed (tests rewritten, see REVIEW-REQUEST-2). L-1 plan text amended. L-2 coded refusals, 10-decimal unit value, zero quantity per contract 13, doc comment, contract text corrected. L-3 container pin covers `CompensationJournal*` (`ContainerTypeName`); the P-1 probe clause is LIVE in every close today but inert (reads an empty table, SELECT already granted). L-4 recorded below.
* **E5 prerequisites (explicit):** (1) A4 database journal binding; when A4 compares the "journal period" it must derive it from the entry DATE (a draft has no period until posting) or run at posting; (2) the read-side comparison of journals with the signed lines (T2 4.8, section 9) at every read; (3) P-2 repair; (4) independent review of the whole path. The application guard of M-2 is NOT the database binding.
* **Operational limits (L-4):** a cancelled or reversed compensation journal blocks the close of its period and of every LATER period until repair (P-2, a migration); E5 must not ship without P-2. With one journal per original posting a bucket never reaches `MaxLines`. The journal description is English-only, the same convention as every server-written description (cash voucher, cash transfer, year-end closing); a localized description would need a catalog decision.
* **Rulings applied (lead 2026-12-16):** CI-Q1 = executing user stays `CreatedBy`; the Phase 4.2 Trial counter must exclude compensation journals by `Source = Automatic` AND the `stock-compensation:` key prefix, never by CreatedBy/PostedBy. OWNER QUESTION ONLY IF the lead reads D-215 "user-originated" as the creator column (then Trial counting is affected): not raised by the author. CI-Q2 = one journal per affected original posting, header branch from the original posting's journal. **Rationale for DECISIONS.md (D-048 routine decision, no amount/account/date/period change):** each compensation is a separate adjustment document traceable 1:1 to the document it corrects (D-044); branch-scoped visibility and per-branch numbering match the original; no MaxLines limit on large plans; cost: more drafts to approve. Alternatives considered: per (date, period) journal with mixed branches (visible only to users holding all branches, numbered in the first line's branch).

## Open questions raised by CI (superseded by the rulings above)
* CI-Q1: the roadmap text says compensation journals carry "no user as originator"; the journal table requires a creating user. The writer records the executing user (like every automatic entry). Needs reviewer confirmation that this reading of X8/D-215 (identifiable as automatic by SYSTEM source + key) is intended.
* CI-Q2: "bucket per (period, branch, account)" cannot be a balanced journal by itself. The writer groups per (entry date, period); lines keep their own branch and account; header branch = first line's branch. Alternative (one journal per original posting) is a one-function change in `CompensationJournalBuckets.Group`.

## Next concrete action
Slice 1 pushed; REVIEW-REQUEST-1 written; lead launches the independent Opus accounting review. No class (a) item remains: the rest is blocked (table above).

## Proposed register edits (for the lead)
* `docs/ROADMAP.md` 3.8D state: CompensationJournalWriter (CI) built, inert, unregistered; close-probe extension partly built (cancelled/reversed compensation journal blocks); A4, repair, E4/E5, Q3, Q4 remain.
