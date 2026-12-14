# M-B RESULTS (LW-M9: 3.20 reconciliation API without close, 3.21 recurring management API)

Delivered: P1 reconciliation API (11 routes, no close/decide), P2 recurring API (runs list/get, retry, pure preview), P3 isolation suites. All inert, fail-closed (501 until catalog + wiring; import 501 without a source store). Contracts `docs/api-contracts/bank-reconciliation.md`, `recurring-documents.md`.
Commits: f916c037 (P1), c041151a (P2), P3 commit follows.

Tests seen:
- PG: BankReconciliationEndpointTests 9, RecurringEndpointTests 6, ReconciliationIsolationTests 4, RecurringIsolationTests 3 (all executed==expected, skipped 0, failed 0).
- Unit: BankReconciliationApiTests 4, RecurringApiTests 5.
Milestone regression: `Hasm.Infrastructure.Tests` 5319 passed, 0 failed; `Hasm.Api.Tests` 441 passed (run with --no-build); node smoke+soak 38 passed; M-A PG classes rerun: DocumentPrintServiceTests 9/9, PrintEndpointTests 7/7.
Defects found and fixed (own tests): wrong expectation for unknown-flag acknowledge (412), scan-limit test start date.
NOT VERIFIED: real-session access classes, wiring, real two-company isolation, any real source store.
