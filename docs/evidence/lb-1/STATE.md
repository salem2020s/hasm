# LB consolidated state

| phase ID | status | evidence or N-number references |
|---|---|---|
| LB-1 | BLOCKED-PARTIAL | Local components for (a)-(f),(h) built and tested, item (g) DONE; wiring PENDING-CLOUD (NEEDS.md, REQUEST-001..007), owner question OQ-LB1-1; evidence docs/evidence/lb-1/PLAN.md, PROGRESS.md, REVIEW-REQUEST.md |
| LB-2 | BLOCKED-PARTIAL | Store and CSV/MT940/CAMT.053 pipeline built and tested (commits cfffd35e8, 7ccc33a8a); PENDING-CLOUD: store registration and import binding, manager integration; evidence docs/evidence/lb-2/PLAN.md, PROGRESS.md, REQUEST-001 |
| LB-3 | BLOCKED-PARTIAL | Contract, eligibility, dry run, inert endpoints, invariant tests built and tested (commit 8261e1a6f); PENDING-CLOUD wiring and owner question OQ-LB3-1; evidence docs/evidence/lb-3/PLAN.md, AUDIT-S1.md, REQUEST-001-wiring.md |

Status meaning: BLOCKED-PARTIAL = every Local-deliverable part is done and locally tested; the remainder needs Cloud wiring, Cloud review or an owner decision. Not DONE, not activated.
