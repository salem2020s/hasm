# Phase 3.13 readiness check, 2026-12-12 (base origin/main 9c9b876d)

Outcome: NO remaining 3.13 slice is eligible for implementation now under the filter (no new SQL, no open owner decision, no protected file, no invented accounting or business rule, backend). Nothing was implemented; inventing work was rejected. Sources read: `hasm-query phase 3.13`, `docs/PHASE-3.13*.md`, `docs/PHASE-3.13-S4D3-5-IMPLEMENTATION-PLAN.md`, `docs/PHASE-NOTIFICATION-CENTER.md`, `docs/INTEGRATION-STATUS.md` (owner rows OWNER-2026-12-01-S4, OWNER-REVIEW-3.15, OWNER-S4D-6-ZERO-VALUE, OWNER-2026-12-07-P1-DECISIONS, OWNER-2026-12-11-NOTIFICATION-CENTER), `docs/COORDINATION.md`, `git branch -r`. Slice states are taken from those texts, not re-verified by running code; the "closure analysis" of about 26-32 slices was not found as a file, so the count is not reproduced here.

Existing local-first work (do not duplicate): `feature/phase-3-13-s4d3-5h-effect` (5h fixes, reviewed, 6 commits ahead of main, unmerged); `feature/3.13-s4d8-r2` and `feature/3.13-nc-local` (no commits ahead of main; NC-S1..S3 are an ancestor of main already, so that coordination row is stale); `batch/5-migration-free`.

| Slice | What | Lane | SQL | Owner decision / gate | Dependency | Size | Eligible now |
|---|---|---|---|---|---|---|---|
| S4d-6d (PR 471) | reconciliation records, drafted reversal | Claude | no (6a-6c merged) | none open; Opus accounting review | independent review and CI gate | M | no: already an open PR, finish that PR |
| PR 471 follow-ups L-3, L-5, L-6 | derived `ub` finding, deterministic 100-round race tests, effect period-gate test (M11) | Claude | L-3 touches S4b SQL (PR 494 area) | none | PR 471 merged first (its tests are not on main) | S | no: depends on unmerged PR 471 |
| S4d3-5h | shape-1 COGS reclass effect fixes H-1, M-1, M-2 | Claude | no | none | branch reviewed, awaiting batch PR | M | no: exists (cd8c3b58) |
| 5h deferred tests (M-1 list) | fault-injection, concurrency, isolation, permissions through real reader | Claude | no | needs a real differing C (5k, OQ-A) or S4d-8 registration | 5k, S4d-8 | M | no |
| S4d3-5i | shape 2 effect, revenue date at transfer of control | Claude | no | D-527 ODP-02 and D-537 DP-05 answered; design says an independent accounting review is required before code (not done) and verified control evidence is an activation precondition | accounting design review, 5h, 6d | L | no: accounting rule needs review first |
| S4d3-5j | re-creation operation (PR 592, D-473) | Claude | no | OWNER-QUESTION-5J-REGISTER (non-blocking) | merge of PR 592 | done | already built |
| S4d3-3, S4d3-4 | remaining judgments, S4b derivation extension | Claude | S4b SQL changes (PR 494 area) | none | 6d pairing, e, g | M | no: SQL / depends on 6d |
| S4d3-5k | lift of COGS refusals, guard replacement | Claude | MIGRATION 4 | OQ-A: owner authorization of exact SQL (D-471, D-529) | all above | M | no: SQL + owner |
| S4d-5b | rounding / recognition design | Claude | n/a | design unblocked by D-527, V-12 reconciliation pending | design review | M | no: design, review first |
| S4d-7 | document tax wiring | Claude | unknown | D-322: taxed documents stay Pending; tax point not decided | none | L | no: tax rule not decided |
| S4d-8 | activation and Pending-document recovery (D-348, D-351) | Claude | maybe | recovery design needs independent review; activation needs 5k, DP-05 evidence, 5h follow-ups | 5i, 5k | L | no |
| S5b | margin and cost control, bonus allocation | Claude | sealing cost at approval needs a migration (no-migration variant is question Q-S5b-1) | open: Q-S5b-1, OR-12 (below-minimum margin forces approval), Q-S5b-7 (margin-exception role) | S3 | L | no: open owner items and SQL |
| S3 follow-ups (S3d call sites, returns S3f, counting hook) | counting hook call sites | Claude | no | O-4, Phase 4.2 | 4.2 | S | no |
| S3g, S3h | invariant guard | Claude | yes (company migration) | D-272 | numbering | M | no: SQL |
| S5a-policy item | policy table digit limitation | Claude | likely yes | owner item recorded in S5a text | none | S | no |
| S6 and screens | shared document screen, tabs, approval progress | Codex | no | none | backend contracts on main | M | Codex lane only |
| NC-S1..S3 | inbox, summary, seen/mute, low-stock, document activity | Claude | no | OWNER-2026-12-11-NOTIFICATION-CENTER assumptions A-1.. open | none | done | already on main |
| NC-S4 | security notices | Claude | system 0047 (authorized, on 4.1 S5 branch) | none | 4.1 S5 merge | M | no: waits for 4.1 S5 |
| NC-S5, S6 | shell indicator, panels, deep links | Codex | no | none | contracts | M | Codex lane; API contract is the existing `PHASE-NOTIFICATION-CENTER.md` |
| NC-S7 | alert adapters for 3.17, 3.19, 3.21 | Claude | none of its own | none | those phases merge | S each | no |
| NC-S8 | persisted notification history | Claude | NEW SQL, exact-SQL authorization | only if owner asks (A-3) | none | M | no |

Findings: (1) every remaining backend slice is blocked by at least one of: new SQL, an open or unreviewed accounting rule, a dependency on an unmerged PR (471, 592, 494, 4.1 S5), or an activation prerequisite. (2) The best next actions are review and merge of existing work: PR 471 and its follow-ups, the 5h branch, PR 592, then 5i after its accounting review. (3) No Codex API contract doc was added because no new backend endpoints were defined. (4) Not run: local-ci (docs-only change; hosted verification jobs apply).
