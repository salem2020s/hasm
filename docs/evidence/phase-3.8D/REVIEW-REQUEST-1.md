# Review request 1 (phase 3.8D, owner session): CompensationJournalWriter, close-probe extension, revaluation write-down arithmetic

Diff: `git diff origin/feature/batch-1-2-cloud...claude/phase-3.8D-owner` (base 48e77c73e). Reviewer: independent Opus accounting review, full diff. Everything is INERT (no registration, no endpoint, no caller, no migration, no protected file).

## Files
* `src/backend/Hasm.Infrastructure/Costing/CompensationJournalBuckets.cs`: pure grouping of approved plan lines into journals, source key `stock-compensation:<plan>:<bucket>`, multiset line equality.
* `.../Costing/CompensationJournalWriter.cs`: real `ICompensationJournalWriter`: DRAFT journals, `DocumentSource.Automatic`, via `JournalService.CreateInWorkAsync` inside the execution transaction, link rows in `CompensationPlanExecutionJournal`, equality check, any refusal rolls the execution back.
* `.../Inventory/InventoryValuationProbe.cs`: one additive OR clause: a compensation journal with status Reversed/Cancelled dated up to the period end blocks the close (never loosens).
* `.../Costing/RevaluationWriteDown.cs`: pure RQ-5(b) per-position write-down (contract 9.1/9.2). No caller; revaluation execution stays closed.
* Tests: `CompensationJournalBucketsTests` (9, run, pass), `RevaluationWriteDownTests` (13, run, pass), `CompensationJournalWriterTests` (3 PostgreSQL facts, compiled, NOT RUN; expected: 1 journal, 2 journal lines, 1 link row, 1 execution, 1 grant use; refusal leaves all counts unchanged; probe blocks pending and cancelled).

## Attack list
1. Grouping choice (CI-Q1/CI-Q2 in OWNERSHIP-STATE): per (date, period), header branch = first line's branch, executor as `CreatedBy`. Is a journal that mixes line branches acceptable to branch-scoped authorization/reports? Is one journal per original posting required instead?
2. Does a plan line set always balance per (date, period)? (calculator emits one Dr/Cr pair per posting; the writer refuses otherwise.) Any multi-currency or rounding-line path that makes the journal's base lines differ from plan lines (equality check would then roll back)?
3. Period equality is NOT checked by the writer (only the future A4 DB check compares period); is a date/period mismatch possible from the calculator?
4. `CreateInWorkAsync` performs no permission or period-state check (draft only; posting rules apply later): confirm drafts in Closed/Final periods cannot later be posted (TM-D8) and that the planner's date guard is sufficient.
5. Source-key collision with a CANCELLED earlier draft (key unique excludes status 6): can a repair-less re-execution ever duplicate? (Execution is UNIQUE per plan.)
6. Probe clause: IN (5,6) for compensation journals: a Reversed one without a repair path blocks forever (intended fail-closed).
7. `RevaluationWriteDown`: rounding of layer targets, E-limit, tie-break older-first, decimal edge cases; the position target uses the sum of layers.
8. New files match none of `PlanExecutionDisabledTests` name regexes (checked by reading); the lead's run of those facts is the proof.
