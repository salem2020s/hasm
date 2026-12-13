# M-A PostgreSQL runs (LOCAL EVIDENCE, `scripts/test-pg/local-pg-test.sh`, isolated 127.0.0.1:5433)

| # | Class | Expected | Executed | Passed | Failed | Skipped | Result |
|---|---|---|---|---|---|---|---|
| 1 | DocumentPrintServiceTests | 9 | 9 | 8 | 1 | 0 | FAIL: the cross-company test expected a NotFound answer; the test resolver is bound to one company database and throws `CompanyDatabaseException` (fail closed). Test corrected (my file), not the service. |
| 2 | DocumentPrintServiceTests | 9 | 9 | 9 | 0 | 0 | PASS |
| 3 | PrintEndpointTests | 7 | 7 | 5 | 2 | 0 | FAIL: production defects (disposed JsonDocument; Content-Length body probe), fixed in `PrintSetup.cs`/`PrintEndpoints.cs`/`PrintTemplateEndpoints.cs` |
| 4 | PrintEndpointTests | 7 | 7 | 7 | 0 | 0 | PASS |
