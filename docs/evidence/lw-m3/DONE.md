# LW-M3 DONE (honest status)

## 3.21 recurring run engine: DONE (code + unit tests)
New files: `Recurring/RecurringRunEngine.cs`, `Recurring/RecurringRunLedgerStore.cs`, `tests/unit/.../RecurringRunEngineTests.cs` (35 tests). No existing file changed.
Verified (seen): build 0 errors; `RecurringRunEngineTests` 35/35; whole `Hasm.Infrastructure.Tests` 4856/4856 passed.
Defect found by my own test and fixed: the scan limit was checked mid-run, after cycles were already claimed; now the scan completes before any write (test `ScanLimitFailsClosedWithoutRunningAnything` failed first, passes after).
"Test fails without the code": tests exercise only the new types (they do not compile without them); behavioural rules were checked by the red/green above for the scan limit only. NOT VERIFIED: mutation checks of the other rules.
NOT VERIFIED: the PostgreSQL adapter `RecurringRunLedgerStore` (delegation only, no PostgreSQL run); real IANA time zone ids (tests use custom zones, the host tzdata was not inspected).
