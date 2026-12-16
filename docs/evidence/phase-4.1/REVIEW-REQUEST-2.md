# Review request 2 (delta confirmation of review round 1, slice 1 of Phase 4.1)

Branch `claude/phase-4.1-owner`; delta range `bbd43b73e..HEAD`. Reviewed record: `docs/review-records/phase-4.1-slice1-review-2026-12-16.md` on `origin/claude/p41-review-1`. No migration, no SQL, no GRANT, no permission code, no protected file.

| finding | change |
|---|---|
| H-1 | `IdentityRotation.RetagUsersAsync` reads `IdentityAnchors.ReadBoundAsync` under the row lock; a row below the bound or with an Unknown bound is not re-signed, counted as `BelowAnchor` and `Remaining` (run not completed). `identity-verify` counts users whose newest valid anchor is under a key and warns instead of claiming "NO live reference" (the old sentence is gone). Plan section 17 corrected. PG fact `A_rolled_back_row_below_its_anchor_bound...` (stale row written back with the revision guard disabled, rotate, retag: not re-signed, not completed, key still referenced, login refused) and `The_usage_report_does_not_call_a_key_unreferenced...`. Remaining open: Q-3 (carry-over of the bound). |
| M-1 | `identity-tag ... --operator <name>` and `identity-retag --operator <name>` required (`operator_required`), sanitised by `OfflineOperator.Sanitize`, in every per-user, per-row, start and summary event. Fact `Retagging_without_a_named_operator_is_refused` and operator assertions in existing facts. |
| M-2 | Retag: start event before the loop, one event per re-signed row inside its transaction, summary event; `EncryptionUnavailableException`/Npgsql/InvalidOperation per row counted failed; unexpected failure sets `run_aborted` (still audited when possible); summary failure sets `summary_not_audited`. The CLI prints that earlier rows each have an event. |
| M-3 | Report: new disposition `MISMATCH_TAG_REMOVED` for an untagged row with a valid anchor under an accepted key or an earlier `identity-tag (reviewed): user tagged` event; not eligible, so an accept line refuses the whole run. Fact `An_untagged_row_with_a_valid_anchor_or_an_earlier_reviewed_tagging_event...`. The report loop was restructured so no command runs while the user reader is open. |
| L-1 | `IdentityDispositions.ParseFile`: absolute path required, stable codes `dispositions_path_not_absolute/_missing/_empty/_too_large/_unreadable`; whitespace-only text is `dispositions_empty` (a file of comments is still valid). Unit test. |
| L-2 | Reason refuses `;`, control, format, separator, private-use and unassigned characters. Unit cases (U+202E, U+200B, `; operator:`). |
| L-3 | Summary event carries the full 64-hex dispositions digest and the operator. |
| L-4 | `Completed` comment corrected. |
| L-5 | `identity-retag` named in the guard test (and `identity-verify` read-only). CLI-driven tests, the digest re-check and CAS-failure seams are still NOT covered (no seam; recorded). |
| L-6 | Bare refusal message points to the reviewed form (keeps OD-3 and S-2c). |
| L-7 | Plan section 17 states that code 1340 is shared and the open question Q-4 (a dedicated code is not invented). |
| test | `IdentityRotationTests` reference comparison replaced by `ReportDigest()` content comparison plus revision equality. |

Counts: unit (filter Identity|Emergency|UpdateOpenMarkerGuard|PrivilegeRouting|ApprovalFrameworkUnit) 185 passed, 0 failed; builds of Hasm.Admin and Hasm.Database.IntegrationTests 0 errors. PostgreSQL facts compiled, NOT RUN: `IdentityReviewedTaggingTests` 6 (was 5, +1), `IdentityRotationTests` 6 (was 3, +3); registry lines for the lead: 6 and 6.
Attack list: the bound check under the lock (Unknown bound with a flood of junk anchors), the evidence queries of M-3 on a report with many users (one anchor query per untagged row), operator injection (sanitised), partial-run audit completeness.
