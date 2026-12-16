# LB-NEXT ledger (STATE / NEEDS mirror) - LOCAL EVIDENCE

The live records STATE.md, NEEDS.md, FINAL.md, METRICS.md, PROGRESS.md cannot be edited by the runtime (N-11); this ledger is the authoritative current state until the owner allows those paths or applies it.

## STATE (one row per phase) - S1 checkpoint
| phase ID | status | evidence or N-number references |
|---|---|---|
| P-REC | BLOCKED-PARTIAL | A1, A7, A9 DONE (m1b/A1.md, A7.md, A8-A9.md; PG 11/11, 7/7, 4/4); remaining only: N-2 (snapshot persistence, replay refused), N-10 (durable alert sink, interim D-673), N-11 |
| P-RPT | DELIVERED-VALIDATED | A8 DONE, F6 closed (m1b/A8-A9.md); N-6 cleared (guards pass in the full run) |
| P-RES | BLOCKED-PARTIAL | Phase A delivered-validated; M2-RES-01/03 not started, waiting for owner budget approval: N-13 |
| P-FXS | BLOCKED-PARTIAL | Phase A delivered-validated; M2-FXS-03 not started, waiting for owner budget approval: N-13 |
| P-PUR | BLOCKED-PARTIAL | A4, A5 source+tests done; record text only: N-11 |
| P-SAL | BLOCKED-PARTIAL | A2, A3, A6 done; mutation proof of A2/A3 needs a path: N-12 (optional); record text N-11 |
| P-QA | DELIVERED-VALIDATED | M-QA-01 DONE (m1b/A7.md) |

## NEEDS (new rows; N-3, N-5, N-8, N-9 CLEARED by the base's Cloud work and verified in code; N-6 CLEARED: guard tests pass; N-1, N-4, N-7 already cleared; N-2 and N-10(a) stay with Cloud/Codex per D-673; N-10(b) CLOSED by D-672)
| id | exact blocker | evidence path | owner | next action |
|---|---|---|---|---|
| N-11 | the runtime refuses edits to the pre-existing records STATE/NEEDS/PLAN/PROGRESS/FINAL/METRICS.md and n1..n7/* (not in edit_existing) although docs/evidence/lb-next/** is admitted | docs/evidence/lb-next/m1b/TEXT-CORRECTIONS.md | Owner | allow those paths for edit, or apply TEXT-CORRECTIONS.md and this ledger |
| N-13 | MANDATORY BUDGET CHECKPOINT S1: owner budget approval (console cost reading) is required before any Part B work (M2-RES-01, M2-RES-03, M2-FXS-03); Part B is not started | docs/evidence/lb-next/m1b/S1-HANDOVER.md | Owner | give the explicit go from the console reading; Local then implements the three slices |
| N-12 | mutation proofs of A2/A3 need an edit of Sales/MasterSalesDraftWorkflow.cs (outside the admitted write scope) | docs/evidence/lb-next/m1b/A2-A6.md | Owner | optional: add the path; pins are in place and green |
