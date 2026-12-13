# LW-M6 PostgreSQL runs (LOCAL EVIDENCE; Cloud keeps the registry and the merge gate)

Command form: `bash scripts/test-pg/local-pg-test.sh --class <Class> [--expect <Class>=<N>]` (isolated 5433 cluster, gate: executed == expected, skipped 0, failed 0).

| Phase | Class | Verified count | Result | Notes |
|---|---|---|---|---|
| P1 | OperationalReportEndpointTests | 5 | PASS 5/5 | run together with the tax class: `--class OperationalReportEndpointTests --class OperationalTaxReportEndpointTests --expect ...=5 --expect ...=3`, TRX total 8 passed, 0 failed, 0 skipped |
| P1 | OperationalTaxReportEndpointTests | 3 | PASS 3/3 | same run |
| P2 | StockValuationEndpointTests | 5 | PASS 5/5 | `--class StockValuationEndpointTests --expect StockValuationEndpointTests=5` |
| P3 | ReceivablesStatementEndpointTests | 3 | PASS 3/3 | first run 2/3 (test miscount of the audit total, fixed), rerun green; unit class ReceivablesReportDocumentsTests 8/8 (dotnet test) |
| P4 | ChequeReportEndpointTests | 4 | PASS 4/4 | first attempt did not compile (missing using), then green; unit class ChequeReportDocumentsTests 4/4 |
| P5 | ReportDesignerRunTests | 6 | PASS 6/6 | two test bugs fixed on the way, then green |
| P5 | ReportDesignerIsolationTests | 5 | PASS 5/5 | green first run |
| final | all seven classes in one run | 31 | PASS 31/31, 0 failed, 0 skipped, executed = expected per class | regression after the designer size-limit fix |

Mutation check P1: with the 403-before-400 pre-check disabled (`HoldsAnywhereAsync` returning true), exactly the two `Authentication_..._in_that_order` tests failed (Forbidden expected, BadRequest actual); reverted, rerun not needed because the code is byte-identical to the green run.
