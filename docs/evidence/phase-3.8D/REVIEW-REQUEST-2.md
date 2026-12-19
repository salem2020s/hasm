# Review request 2 (phase 3.8D): delta confirmation of the fixes for review round 1

Reviewed head of round 1: 171d7b36. Delta: `git diff 171d7b36...claude/phase-3.8D-owner`. Record of round 1: `docs/review-records/phase-3.8D-slice1-review-2026-12-16.md` (origin/claude/p38d-review-1, f0cef283). Still INERT: no registration, endpoint, caller, migration, permission code or protected file; `InventoryCostingService*.cs` and `CostingModel.cs` untouched. (This delta DOES touch `Ledger/JournalService.cs`: two guard calls, see M-2.)

| Finding | What changed |
|---|---|
| M-1 | `RevaluationWriteDown` rewritten in exact BigInteger minor units: floor share and exact integer remainder per layer, larger remainder first, OLDER layer on a tie. Permanent test of the reviewer counterexample (30.34 / 14.00 / 2.33 / 37.33 / 0). New exact sweep (6000 cases, half tie-prone) against an independent long-integer reference, asserting equality including ties plus bounds; it asserts more than 200 genuine remainder ties were exercised. |
| M-2 | New `Ledger/CompensationJournalProtection` (code `compensation_journal_protected`), called in `JournalService.UpdateDraftAsync` and `WithdrawAsync` (the rejection path is not guarded: it edits no line, and editing stays refused). Cancel stays possible. E5 prerequisites (A4, read-side comparison, period derived from date, P-2) recorded in OWNERSHIP-STATE. |
| M-3 | `CompensationJournalWriterTests` rewritten: 5 PostgreSQL facts (below). Probe fact aligns the ledgers with a balancing manual entry so ONLY the new clause can block after the cancel; asserts silent before execution and silent with ledgers aligned. Refusal fact asserts `Invalid/validation_failed`, byte-identical tables, and that the same grant then executes after re-activating the account (so the refusal came from the writer's journal creation). Added: ledger totals after posting, idempotent repeat, two-date plan, X8 pin both directions, EXCEPT ALL equality both directions, guard fact. |
| L-1 | Executor plan X8 text amended (executor is `CreatedBy`; identify by Automatic source + key prefix; Phase 4.2 counter rule). |
| L-2 | Coded refusals only (`revaluation_input_invalid`, `nothing_to_revalue`, `revaluation_allocation_inconsistent`; no OverflowException: tested at 3e20); unit value limited to 10 decimals; zero-quantity layer skipped, no-quantity position refused (contract 13); doc comment fixed; contract five-layer text corrected. |
| L-3 | `PlanExecutionDisabledTests`: new `ContainerTypeName` (adds `CompensationJournal`) used by the container pin only; the offender scan keeps `PlanTypeName` unchanged (the existing refusing writer/interface are not offenders). The clause being live but inert is recorded. |
| L-4 | Recorded in OWNERSHIP-STATE (later-period close block until P-2, MaxLines now moot, English-only description follows the existing convention). |
| CI-Q2 | `CompensationJournalBuckets.Group` now groups by PostingId (`compensation_bucket_mixed` if a posting mixes date/period); the writer reads the original posting's journal header branch (`HeaderBranchesAsync`), fallback the debit line's branch. |

## Counts (real)
* Unit tests run: `RevaluationWriteDownTests` + `CompensationJournalBucketsTests`: 27 passed, 0 failed (filtered run).
* Builds: `Hasm.Infrastructure.Tests` and `Hasm.Database.IntegrationTests`: 0 errors.
* PostgreSQL facts, written, NOT RUN. Expected counts:
  1. `A_plan_with_compensation_lines_executes_...`: 1 compensation journal, 1 link row, 2 journal lines, 1 execution, 1 grant use; after posting both drafts the probe is silent; repeat: Replayed, counts 1/1/1.
  2. `Two_issues_on_two_dates_...`: 2 journals (keys :1 and :2, dates 12 and 13 March), 4 lines, 2 link rows.
  3. `A_linked_compensation_draft_cannot_be_edited_...`: update and withdraw refused with `Conflict/compensation_journal_protected`, lines unchanged.
  4. `A_refusal_of_the_journal_service_in_the_writer_...`: refused `Invalid/validation_failed`, all tables identical, then success (1 link row).
  5. `The_new_probe_clause_alone_blocks_...`: false, false, then true after cancel.
  Replaces the 3 facts of review 1 (registry line for `CompensationJournalWriterTests` should be 5). `PlanExecutionDisabledTests` must be re-run by the lead (pin changed).

## What to attack
Exactness of M-1 vs contract 9.2 (rounding of layer targets, E-limit); that the guard cannot block the executor's own creation or the posting path; the probe test's alignment assumption (event journal postable, manual entry equals the compensation) since PostgreSQL was not run; whether rejection should also be guarded.
