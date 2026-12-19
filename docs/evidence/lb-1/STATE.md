# LB consolidated state

| phase ID | status | evidence or N-number references |
|---|---|---|
| LB-1 | BLOCKED-PARTIAL | Blocked on: Cloud wiring of REQUEST-001..007 (docs/evidence/lb-1/REQUEST-001..007), Cloud Opus review of slices a-h (REVIEW-REQUEST.md), runtime_grants_after_migration (Cloud only), owner answer OQ-LB1-1. Done locally: (g) rollback-failure audit and components for (a)-(f),(h); evidence PLAN.md, PROGRESS.md, METRICS.md |
| LB-2 | BLOCKED-PARTIAL | Blocked on: Cloud request A (store registration and import binding) and request B (manager integration MT940/CAMT.053), both in docs/evidence/lb-2/REQUEST-001, plus Cloud review (REVIEW-REQUEST.md). Done locally: store and CSV/MT940/CAMT.053 pipeline (commits cfffd35e8, 7ccc33a8a); evidence PLAN.md, PROGRESS.md |
| LB-3 | BLOCKED-PARTIAL | Blocked on: Cloud wiring docs/evidence/lb-3/REQUEST-001-wiring.md, Cloud review (REVIEW-REQUEST.md), owner answer OQ-LB3-1. Done locally: contract, eligibility, dry run, inert endpoints, invariants (commit 8261e1a6f); evidence PLAN.md, AUDIT-S1.md, PROGRESS.md |

Status meaning: BLOCKED-PARTIAL = every Local-deliverable part is done and locally tested; the named dependencies above are external (Cloud or owner). Not DONE, not activated.
