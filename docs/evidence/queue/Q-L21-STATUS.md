# Q-L21 STATUS

- Work item: Q-L21 correct the pre-existing PhysicalEventSchemaDerivationTests failure (names Purchasing/SqlGrniReadSession.cs)
- Implementation owner: Claude Local (CLI)
- Responsible agent: Local agent A
- Working branch: local/q-l21-grni-guard
- Scope: diagnose, then the narrowest fix keeping the guard strongest; ACCOUNTING-SENSITIVE (Opus review requested)
- Reservations: Purchasing/SqlGrniReadSession.cs and the guard test only if justified
- Status: DELIVERED (accounting-sensitive; Opus review requested; Cloud integrates)

## Diagnosis
- `SqlGrniReadSession` (Purchasing) is the production IGrniLedgerReadSession of Q-L7 (S-2); the predicate of `ReceiptLineKeysAsync` was added by Cloud's Q-C17 commit `57445ed4c` ("mirror 0067 predicate") on the integration head. It reads `DocumentPhysicalEvent` (alias DPE) in ONE `EXISTS (SELECT 1 FROM {DPE.Table} e WHERE e.{DPE.DocumentId} = d.{CD.Id})`, read-only, inside a REPEATABLE READ READ ONLY transaction that never commits.
- The guard `PhysicalEventSchemaDerivationTests.No_application_code_writes_or_reads_the_physical_event_tables_...` allow-lists exact files that may name the event table (writers and four read-only readers, each asserted write-free); the session was not on the list. The sibling guard `PurchasingNoPostingScanTests` already knows the session and its DPE alias (updated by Q-C17), so only this guard was missed.
- Sanction: the independent Opus review `docs/review-records/q-c17-grni-predicate-review-2026-12-17.md` verified the predicate as the exact negation of the 0067 line 173 early return (mode, event, valuation rows) and read-only; M-1 was fixed. The spec is `grni-receipt-line-breadth-review-2026-12-17.md`. No alternative abstraction exists that reads in the session's snapshot transaction (`PhysicalEventReader` takes its own connection per document), so option (a) was not available without changing the approved snapshot design. Option (b) taken.

## Fix (test guard only; production code untouched)
`tests/unit/Hasm.Infrastructure.Tests/PhysicalEventSchemaDerivationTests.cs`: the exact file `Hasm.Infrastructure/Purchasing/SqlGrniReadSession.cs` added to the existing allow-list (full relative path, no prefix), with a comment citing the review, plus three narrowing assertions: no write statement in the file; exactly ONE `{DPE.Table}` use and it is `SELECT 1 FROM {DPE.Table} e WHERE` (the EXISTS); no `PhysicalEventRecorded`. Guard not broadened, no test deleted or skipped.

## Executed (LOCAL EVIDENCE; offline restore, flock -o, -nodeReuse:false)
- Guard + Purchasing + Grni filter: 215 passed, 0 failed.
- Mutation checks (each restored afterwards; `git diff` of src empty): (A) a DELETE statement text added to the session: guard FAILS; (B) a second `{DPE.Table}` use in the session: guard FAILS; (C) a second file (`Master2GrniReadAdapter.cs`) mentioning `DocumentPhysicalEvent`: guard FAILS.
- Full Hasm.Infrastructure.Tests: 8412 passed, 0 failed, 2 skipped (Windows-only NTFS).
- GRNI PG classes NOT re-run: no production code changed.

## NOT RUN
PG classes, hosted CI, Api.Tests (no backend change).
