# Needs (open blockers only; N-1..N-13 history is in docs/evidence/lb-next-b3/NEEDS.md)

| id | blocker | evidence | owner | next action |
|---|---|---|---|---|
| N-22 | M2-PUR-01a: no authoritative read of the count of PENDING purchase accounting entries exists on the base while the D-214 gates are closed; `Master2GrniLedgerFactsReader` refuses `grni_pending_entries_unknown` (never zero) unless the lead supplies a `GrniPendingEntriesRead` source | docs/evidence/lb-next/n5/PROGRESS.md; src/backend/Hasm.Infrastructure/Purchasing/Master2GrniLedgerFactsReader.cs | Cloud | name or build the authoritative pending-entry read, or decide the meaning of "pending" |
| N-21 | Review finding L-4: restoring the `Header.Revision == 2` assertion needs `tests/unit/Hasm.Infrastructure.Tests/Reporting/MasterReportPortableServiceTests.cs`, which is NOT in the admission scope | docs/review-records/lbm-lb-master-01c-s1-review-2026-12-16.md (L-4) | Cloud | Cloud restores the assertion (store produces revision 2); no Local edit |
