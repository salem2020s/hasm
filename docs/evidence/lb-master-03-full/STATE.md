# STATE

| phase ID | status | evidence or N-number references |
|---|---|---|
| P-B-1 | DELIVERED-VALIDATED | ExtraReportDefinitionsTests 10/10; commit 386a838a3 |
| P-B-2 | DELIVERED-VALIDATED | ReportDiscoveryServiceTests 9/9; ReportDiscoveryPgTests 1/1 via local-pg-test.sh (runtime role); see PROGRESS |
| P-B-3 | DELIVERED-VALIDATED | PrintPreviewServiceTests 16/16 (unit only; no PG required) |
| P-B-4 | DELIVERED-VALIDATED | ChequePrintSourceTests 12/12; ChequePrintSourcePgTests 1/1 (runtime role) |
| P-B-6 | BLOCKED-PARTIAL | N-1; evaluator (13 tests) and replica + disk adapters (6 tests) done and green; licence adapter blocked by pinned scans |
