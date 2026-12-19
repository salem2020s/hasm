# LW-M21 M-C: PostgreSQL results for the already-wired LW-M14 route classes (refreshed base)

Run through `bash scripts/test-pg/local-pg-test.sh --class <Class>` (expected taken from the registry, executed == expected, skipped 0, failed 0; LOCAL EVIDENCE, subset gate, not a Cloud validation):

| Class | executed | passed | failed | skipped |
|---|---|---|---|---|
| NumberingRegisterEndpointTests | 2 | 2 | 0 | 0 |
| DailyTransactionEndpointTests | 6 | 6 | 0 | 0 |
| TrackingReportEndpointTests | 5 | 5 | 0 | 0 |

No failing fact was found in these three classes, so none needed completion. Not run: the other Lw14 classes (document flow, bank reconciliation report, movement report, route hardening, isolation) and the new E2E scenarios of T-QA-001 (not written). The routes are mapped in `Program.cs` on this base (P-03 appears satisfied for these groups; not verified for all eight groups).
