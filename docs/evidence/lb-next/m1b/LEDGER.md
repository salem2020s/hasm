# LB-NEXT ledger (STATE / NEEDS mirror) - LOCAL EVIDENCE

The live records STATE.md, NEEDS.md, FINAL.md, METRICS.md, PROGRESS.md cannot be edited by the runtime (N-11); this ledger is the authoritative current state until the owner allows those paths or applies it.

## STATE (one row per phase)
| phase ID | status | evidence or N-number references |
|---|---|---|
| P-REC | BLOCKED-PARTIAL | A1 DONE (m1b/A1.md, PG MasterRecurringTemplateSqlTests 11/11); A7, A9 pending; N-2 (snapshot persistence), N-10 (durable alert sink, D-673 interim), N-11 |
| P-RPT | BLOCKED-PARTIAL | A8 pending; N-6, N-11 |
| P-RES | DELIVERED-VALIDATED (Phase A) | M2-RES-01/03 after S1 |
| P-FXS | DELIVERED-VALIDATED (Phase A) | M2-FXS-03 after S1 |
| P-PUR | BLOCKED-PARTIAL | A4, A5 source+tests done (m1b/A2-A6.md); stale evidence text in existing files: N-11 |
| P-SAL | BLOCKED-PARTIAL | A2, A3, A6 done (m1b/A2-A6.md); mutation proof of A2/A3 needs a path: N-12; N-8 Cloud adapters |
| P-QA | BLOCKED-PARTIAL | M-QA-01 (A7) pending |

## NEEDS (new rows; older N-rows stay as in NEEDS.md, N-3/N-5/N-8/N-9 CLEARED by the base's Cloud work: N-3 contract and N-8/N-9 adapters verified in code, N-5 boundary confirmed by the approved contract)
| id | exact blocker | evidence path | owner | next action |
|---|---|---|---|---|
| N-11 | the runtime refuses edits to the pre-existing records STATE/NEEDS/PLAN/PROGRESS/FINAL/METRICS.md and n1..n7/* (not in edit_existing) although docs/evidence/lb-next/** is admitted | docs/evidence/lb-next/m1b/TEXT-CORRECTIONS.md | Owner | allow those paths for edit, or apply TEXT-CORRECTIONS.md and this ledger |
| N-12 | mutation proofs of A2/A3 need an edit of Sales/MasterSalesDraftWorkflow.cs (outside the admitted write scope) | docs/evidence/lb-next/m1b/A2-A6.md | Owner | optional: add the path; pins are in place and green |
