# M-B DONE: daily transaction report (3.13 / REPORTING-REQUIREMENTS item 6)

Status: IMPLEMENTED: yes. WIRED: not wired (Cloud-owned). OPERATIONAL: no (not claimed by Local).

## Delivered vs planned
P1 `DailyTransactions/*` service (own single-transaction read; reuses `DocumentSnapshotVerifier` and `DocumentReportScope` of M-A), P2 documents and definitions, P3 `DailyTransactionEndpoints.cs`, P4 tests, P5 contract. Planned filters all delivered (date range, party, representative, warehouse, branch, type, status).

## Tests (seen)
Unit `DailyTransactionUnitTests` 4/4. PostgreSQL `DailyTransactionEndpointTests` executed 6 passed 6; `DailyTransactionIsolationTests` executed 2 passed 2 (failed 0, skipped 0). One compile error in my own test (collection expression with a method call) fixed.

## ACTIVATION BOUNDARY
Permission now: `company.commercialdocs.view` + `company.sales.view`/`company.purchasing.view` per branch for read and export (TEMPORARY fail-closed). Proposed code: `company.documentreports.export` (shared with M-A; not privileged; branch scope). Routes remain functions only.

## NOT VERIFIED
The "cancelled number never reused is shown as such" case: in this composition a cancelled document is cancelled in draft and carries no official number, so it was not exercised with a numbered cancelled document. Totals of non-approved documents are null by D-048 (fail closed), including submitted documents that do carry a submit-time quote.
