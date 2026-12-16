# PLAN (LB-MASTER-01, LOCAL EVIDENCE)

Order: DB-independent slices first (REC-03/04/06, RPT-03..07, RES-05/07, FX-03/04 read parts, PUR-03..07, SAL-01..07); SQL stores and PG invariants are blocked by N-1 (base not authorized).

| task | state |
|---|---|
| M-REC-03, M-REC-06 | done: n1/PROGRESS.md |
| M-REC-04, M-REC-05(unit part), M-REC-07(unit part) | next |
| M-REC-01/02, M-RPT-01/02, M-RES-01/02/03/06, M-FX-01/02, M-PUR-01/02, M-QA-01..05 | BLOCKED N-1 |
| M-RPT-03..07, M-RES-04/05/07, M-FX-03..06, M-PUR-03..07, M-SAL-01..07 | pending, in order |
