# LB-MASTER-01 state

LOCAL EVIDENCE only.

| phase ID | status | evidence or N-number references |
|---|---|---|
| P-REC | BLOCKED-PARTIAL | N-2, N-3, N-5, N-10 (durable alert dedup); M-REC-03/04/06/07(unit) done, 05 partial; M-REC-01/02 SQL store, 07 PG not started; n1/PROGRESS.md |
| P-RPT | BLOCKED-PARTIAL | M-RPT-01..07 done; real PG MasterReportDesignerSqlTests 7/7; F6 atomic import open: N-9; N-6 (Cloud guard allow-list); n2/PROGRESS.md |
| P-RES | DELIVERED-VALIDATED | M-RES-01..07 done; real PG MasterReservationSqlStoreTests 7/7, MasterReservationResolutionSqlTests 4/4; N-6; n3/PROGRESS.md |
| P-FXS | DELIVERED-VALIDATED | M-FX-01..06 done (N-4 resolved); real PG MasterFxRateSourceSqlTests 6/6; n4/PROGRESS.md |
| P-PUR | DELIVERED-VALIDATED | M-PUR-01..07 done; real PG MasterSupplierClearingSqlTests 7/7; N-6; n5/PROGRESS.md |
| P-SAL | BLOCKED-PARTIAL | M-SAL-01..07 implemented and unit-tested on scoped readers; production tracking-facts/return-lot adapters and the Sales PG seal test are Cloud: N-8; n6/PROGRESS.md |
| P-QA | BLOCKED-PARTIAL | M-QA-02..05 done on real PG (3/4/3/3); M-QA-01 depends on N-5; n7/PROGRESS.md |
