# Review request 3 (delta confirmation of review round 2; range `ac1c29b8..HEAD`)

No migration, SQL, GRANT, permission code or protected file. Record reviewed: `docs/review-records/phase-4.1-slice1-round2-review-2026-12-16.md` on `origin/claude/p41-review-2`.

| finding | change |
|---|---|
| M-4 | `IdentityAuditReport`: an UNTAGGED row is `MISMATCH_TAG_REMOVED` (not eligible) when its anchor history shows ANY trace: a valid anchor, an Unknown bound, any ignored (junk) anchor, or an earlier reviewed-tag event. A legacy row with no anchors and no event stays MATCHED. PG fact `A_junk_anchor_flood_that_buries_the_valid_anchor...` (stripped tag + replaced hash + 5005 junk anchors: precondition Unknown, disposition TAG_REMOVED, accept line refused, not tagged). |
| L-10 | `NewestValidAnchorKeyAsync` removed; `IdentityRotation.ReadUsageAsync` uses `IdentityAnchors.ReadBoundAsync` (the `Bound` record gained `KeyId`); Unknown-bound users are counted under `IdentityRotation.UnknownBound` and rendered as a warning. PG fact `A_row_with_an_unknown_anchor_bound_is_not_re_signed...` (retag: BelowAnchor 1, not completed, row still k1, usage lists it). |
| L-9 | Misplaced D-575 comment restored to `MismatchEmergency`; stray indented block removed (plain `foreach`). |
| L-11 | New unit class `IdentityAdminCliTests` (3 tests, real Hasm.Admin binary, unreachable DB, no key directory): bare/`--confirm-reviewed` refusal words, reviewed `identity-tag` argument shapes (missing/blank operator, malformed hash, wrong order refuse with usage; well-formed reaches the key-directory check), `identity-retag --operator`, `identity-verify` without arguments. Abort and `summary_not_audited` of retag have no seam: not tested (recorded). |
| L-8 | Not changed (existing code outside the slice); recorded in the state file as a Q-3 prerequisite. |

Counts: unit filter Identity|Emergency|UpdateOpenMarkerGuard|PrivilegeRouting|ApprovalFrameworkUnit 188 passed, 0 failed (was 185); builds 0 errors. PostgreSQL facts compiled, NOT RUN: `IdentityReviewedTaggingTests` 7 (+1), `IdentityRotationTests` 7 (+1); registry lines 7 and 7.
Attack: the new `Ignored > 0` rule (can a legitimate untagged legacy user get an ignored anchor and be locked out of tagging? only via junk, which is the point), N+1 anchor queries in the report.
