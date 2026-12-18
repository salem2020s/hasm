# System 0051 (migration permission seed) reconciled against 0050 and the 0052-0055 sequence

Cloud, 2026-12-18. Documentation only: **no migration artifact is renumbered, renamed, deleted or re-hashed; nothing is authorized or applied.** Follows the owner's instruction to reconcile 0051 first and to propose, not perform, any retirement.

## 1. What 0051 was meant to do
`0051-migration-permission-seed.DRAFT-NOT-READY.md` (sha256 `2fcc1d9a...41e2`, no SQL ever existed): seed role + permission rows so the six D-642 migration duty codes (`company.migration.prepare`, `.approve`, `.apply`, `.accept`, `.profile.request`, `.profile.approve`) are holdable. It listed three missing inputs: (1) which presets hold which duty, (2) whether anything beyond role + permission rows is seeded, (3) an independent SoD review.

## 2. What 0050 now covers
| 0051 need | 0050 |
|---|---|
| Presets holding the six codes | `migration-operator` = prepare, apply, profile.request; `migration-approver` = approve, accept, profile.approve (Company scope, privileged, no assignments). All six codes are covered. |
| Seeds beyond role + permission rows | None required; 0050 inserts exactly roles and role-permission rows (the 0046/0049 pattern, same guard entry style). |
| Independent SoD review | Not yet done for 0050 (Local's independent review, listed in the hand-over). |

Conclusion: **0051 is functionally redundant** once 0050 is reviewed and authorized. Residual dependencies: (a) the owner/lead choice in item (1) is a "role per duty profile" shape (two roles), exactly what the matrix and D-677 propose; if the reviewer or owner instead wants one role per duty (four roles), that is a change to 0050 before authorization, not a reason to keep 0051; (b) TwoPerson/FourPerson duty profiles need two users in each preset, an assignment matter for Local, not a seed.

## 3. Effect on the numbering (dense numbering: the loader refuses gaps)
Nothing is applied or authorized for 0050-0055 today, so no authorization exists that a renumbering could invalidate. What a renumbering does change:
| Artifact | Number appears in the SQL/generator bytes | Consequence of 0052..0055 to 0051..0054 |
|---|---|---|
| `0052_dr_persistent_stores.sql.candidate` (`f838a00d...2659`) | yes (header comment line 1) | SQL hash changes; generator `--check`, guard entry/patch, file name change |
| `0053_session_revoke_reason.sql.candidate` (`e9e289fd...59ff`) | yes (header comment, generator name) | same |
| `0055_licence_state.sql.draft` (`59750180...63ab166`) | yes (header comment "Number 0055 is FINAL") | same; additionally D-640 approved the NUMBER 0055 (Identity R-1) for licence state |
| 0054 stub, 0053 DROP CONSTRAINT guard request | text references | document updates only |

Hash changes are comment-only but still change the bytes the owner would authorize.

## 4. Options
- **A (recommended): keep 0051 reserved until the owner authorizes; at authorization time number the real sequence densely in merge order.** Concretely: 0050 (presets) lands first. 0051 stays a documented reservation (not a file). Whichever of the later candidates the owner actually authorizes first takes the next free number; because none is authorized yet, the candidates are regenerated once, at that point, with their final numbers and the new hashes are what the owner authorizes. No existing authorization is invalidated because none exists. Licence state (D-640 number 0055) is unaffected as long as it is last and gated by D-569 / DP-13: if 0051 is retired the licence migration becomes 0054, which needs the owner to confirm that D-640's approved number follows the dense sequence rather than the literal 0055.
- **B: retire 0051 now and renumber 0052-0055 to 0051-0054.** Same hash effect as A but done early, forcing three re-hashes and re-reviews of candidates that are not on the critical path (0053 needs a guard change first, 0054 is a stub, 0055 is licensing-gated).
- **C: keep every number and fill 0051 with a real migration.** Rejected: no needed content exists; a no-op migration only exists to satisfy the loader and adds journal noise.
- **D: rename files to 0051..0054 but leave the SQL bytes (stale "0052" comments).** Preserves hashes but leaves misleading text and breaks the generators' `--check`; rejected.

## 5. Controlled retirement steps (when the owner confirms 0050 is accepted)
1. Record in the owner-decision register: "system 0051 (migration permission seed) retired as redundant with 0050; numbering of later system migrations follows merge order". Mark the stub `RETIRED (superseded by 0050)`; do not delete it.
2. Update D-659 numbering note and `INDEX.md` (new sequence table, old to new number mapping, old hashes kept as history).
3. Regenerate each later candidate once with its final number (generator `--write`), recompute hashes, re-run the independent database review delta, and only then put the new hashes into the consolidated owner request.
4. Keep the loader's dense-number check as the final gate: the integration branch must contain 0050 before any later system migration.

## 6. What is not decided here
Whether the owner accepts retirement, the exact final numbers, and D-640's number confirmation for licence state remain owner/lead decisions. Cloud made no change to any artifact for this reconciliation.

## 7. OWNER DECISION 2026-12-18: Option A approved (recorded by Cloud; register rows for `docs/INTEGRATION-STATUS.md` and `docs/DECISIONS.md` are for Local/lead to enter on the integration branch)
1. System 0051 stays **temporarily reserved** until 0050 is independently reviewed, authorized and integrated.
2. Once 0050 is confirmed to fully replace the intended functionality of 0051, the reservation is **retired** (stub marked `RETIRED (superseded by 0050)`, never deleted).
3. The later system migrations are renumbered into the **final dense sequence when they are prepared for authorization** (regenerate once, with the final number, at that point).
4. D-640's licensing migration may follow the final dense sequence and move from 0055 to **0054**.
5. This does not change the approved licensing requirements, the D-569 activation restrictions or the exact-hash authorization requirements.
6. All historical provenance is preserved (old numbers and hashes stay in `INDEX.md` as history); no unnecessary regeneration or repeated review.

Status: decision recorded only. No artifact was changed, renumbered or regenerated. Cloud does no further work on this package unless Local reports a specific blocker.
