# LB-NEXT-2 (Batch 2) state

LOCAL EVIDENCE only. DELIVERED-VALIDATED = all LOCAL-owned acceptance work implemented, tested and committed; Cloud review, wiring and activation are separate and not claimed.

| phase ID | status | evidence or N-number references |
|---|---|---|
| P-REC | DELIVERED-VALIDATED | commit 037e79440; Recurring namespace 202 unit tests passed, 0 skipped; n1b/PROGRESS.md; SqlRecurringTemplateStore (0079) PENDING-CLOUD |
| P-RPT | DELIVERED-VALIDATED | commit 56ae4f96a; Reporting namespace 160 passed, 0 skipped; n2b/PROGRESS.md; SqlReportDesignStore (0077) PENDING-CLOUD |
| P-RES | DELIVERED-VALIDATED | commit 50d852499; Reservations namespace 195 passed, 0 skipped; n3b/PROGRESS.md and REQUEST-warehouse-deactivation-wiring.md; SqlReservationStore (0078) PENDING-CLOUD |
| P-FXS | DELIVERED-VALIDATED | commit d151632cc; FxRates namespace 113 passed, 0 skipped; n4b/PROGRESS.md; SqlFxRateSourceStore (0081) PENDING-CLOUD |
| P-PUR | DELIVERED-VALIDATED | commit e63c31de5; Purchasing namespace 116 passed, 0 skipped; n5b/PROGRESS.md; PostgreSQL clearing register (0076) PENDING-CLOUD |
| P-SAL | DELIVERED-VALIDATED | commit 88483aea1; Sales namespace 111 passed, 0 skipped; n6b/PROGRESS.md |
| P-QA | DELIVERED-VALIDATED | commits a93247d1a (3/3) and c009c781a (2/2); strict PG gate executed=expected, 0 skipped, 0 failed; n7b/PROGRESS.md |
