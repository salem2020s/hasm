# Consolidated owner request: protected changes not covered by the SQL authorizations (Batch 3)

PREPARATION ONLY. Nothing here is applied; no protected file is edited by this PR. The patches live in `docs/protected-diffs/` and were checked with `git apply --check` on a clean `origin/main` worktree (all three apply, 2026-12-11). Whether they also apply on the fully integrated tree could NOT be shown: merging the seven draft branches into one scratch tree conflicts (CompanySchemaTests.cs, AccessModelTests.cs, DECISIONS.md, CompanyRuntimePrivileges.cs, CompanySchema.cs), so the integrated tree does not exist yet. The three patches touch only lines that no other branch edits (verified by diff against main), so the expected result is a clean apply at assembly; re-run `git apply --check` there.

What the owner label `ci-change-approved` plus an explicit owner instruction covers: only the three patches below, byte for byte. It does not authorize any SQL (the separate SQL authorizations do), activation, D-214, any other protected file, or any weakening of a job, test or count.

## 1. Patch A: `ApprovedTriggerSwitches` entry for system 0046
* File: `docs/protected-diffs/0046-approved-trigger-switch.patch` (`src/backend/Hasm.Infrastructure/MigrationSafety/ApprovedTriggerSwitches.cs`, +4 lines, one entry).
* Scope: one `new(MigrationSet.System, 46, "0046_cash_approver_preset.sql", "a92baf0b0f7c271afe555cf9c35d2f9d8eca425152fa88fe4f74e0f93c2d8a6b", ["t_359332ac/r_d3408f58", "t_3e3d4119/r_2601e368"])`: the same two immutability triggers as the 0036/0041 entries (permission and role-permission rows), bound by number, name and checksum. Any change to the file bytes or number makes the entry fail closed.
* Why: 0046 inserts a preset role and its permission rows and so pauses those two triggers; the migration guard refuses it without the entry.
* Note: the entry comment still says "DRAFT ... NOT authorized"; after authorization the comment text may be refreshed as part of the same owner-approved change (comment only; Version, Name, Checksum, trigger list unchanged).
* Risk: low, narrow; scoped to one exact checksum; reviewed (section 4).

## 2. Patch B: `MigrationGuardTests` pin for system 0048
* File: `docs/protected-diffs/0048-migration-guard-pin.patch` (`tests/unit/Hasm.Infrastructure.Tests/MigrationGuardTests.cs`, 2 changed lines: comment "THREE" to "FOUR", and `System:0048_emergency_flag.sql:pg_has_role` added to the exact list).
* Why: 0048 mentions `pg_has_role` (the system 0035 owner-recognition idiom). The guard test pins the exact set of migrations that mention a `pg_` name; without the edit that test fails.
* Scope limit: the allowed-function list is NOT changed (`pg_current_xact_id`, `pg_has_role`); only the exact mentioning-list grows by one plain call of an already allowlisted function. The rule stays exact (any other `pg_` mention still fails).
* Risk: low; it tightens nothing and loosens only for that one file name.

## 3. Patch C: `--check` generator steps in `.github/workflows/backend.yml`
* File: `docs/protected-diffs/generator-check-steps-backend.patch` (+20 lines: 10 steps, inserted after the company 0063 step, before the load-test smoke step). Additive only; no step removed, reordered or weakened. `backend-selfhosted.yml` has no generator steps, so it is unchanged.
* The index count of 12 (docs/MIGRATION-AUTHORIZATION-INDEX-2026-12-11.md) is now 10 authorized + 2 pending redesign. Steps, each run on the branch head and passing (`--check` exit 0, run in a scratch checkout of that branch, 2026-12-11):

| Migration | Generator | Branch (head checked) |
|---|---|---|
| system 0046 | system-0046-cash-approver-preset.cjs | feature/3.14-pa7-local 8358db2e (same file hash on 4.1 branch) |
| system 0047 | system-0047-security-notice.cjs | feature/4.1-s5-s6-local 0b1f4394 |
| system 0048 | system-0048-emergency-flag.cjs | feature/4.1-s5-s6-local 0b1f4394 |
| company 0067 | company-0067-receipt-valuation.cjs | feature/3.15-s5-local f310483e |
| company 0068 | company-0068-sales-foundation.cjs | feature/3.16-sales-local 84ae721f |
| company 0069 | company-0069-due-date-seal.cjs | feature/3.17-r3-local f790919b |
| company 0070 | company-0070-allocation-records.cjs | feature/3.17-r3-local f790919b |
| company 0071 | company-0071-cheque-register.cjs | feature/3.19-register-local a34d62e3 |
| company 0073 | company-0073-recurring-run-ledger.cjs | feature/b6-drafts-local fc10da35 |
| company 0075 | company-0075-print-templates.cjs | feature/b6-drafts-local fc10da35 |

* NOT in the patch: company 0072 (feature/3.12-remainder-local) and 0074 (also redesign pending; its draft generator passes `--check` on b6 head fc10da35 but its SQL is not authorized). Two further steps are added in a follow-up patch only once their redesigned numbers and hashes are authorized. Because the loader refuses gaps, 0073 and 0075 cannot integrate before 0072 and 0074 exist; the generators keep their file numbers, so the steps are valid only at assembly of the contiguous sequence. Add Patch C at assembly, not earlier, or the new steps fail on a tree that lacks the files.
* Shared helper: 0073 and 0075 use `tools/schema/lib-b6-generator.cjs` (not protected; `tools/verify/**` is).
* Risk: low (CI additions, cannot lower a gate); a failure only means a generator and its committed SQL disagree, which is the point.

## 4. Review evidence pointers
* 0046, 0047, 0048 (Patches A, B and system steps): `origin/docs/review-4156:docs/review-records/BRANCH-4.1-s5-s6-local-review.md` (independent Opus review, rounds at 2fc76a3f and 0b1f4394; ApprovedTriggerSwitches, generators `--check`, pin edit named). See section 6 for the head question on 0046.
* Company 0067 to 0075: review records named in the index (`review-s5-0067`, `review-316`, `review-r3`, `review-319`, `review-b6`).
* Not covered by any recorded review: the three patches themselves as a combined diff; the independent review of the assembled sequence (index section 7, step 5) must include them. Hosted CI has not run (no PR).

## 5. Open question: 0048 emergency flag and the user-row MAC
Question: the user-row MAC (S-2a tag, `Identity/UserIntegrity.cs`, domain `hasm.user.v1`) covers id, login, password hash, state, `IsIdentityAdministrator`, MFA state, security revision and the three enrolment-code columns, plus the key id. It does not cover the new `is_emergency` column. Should it?

What the code does today: the flag is a new column with a partial unique index (at most one true) and a BEFORE INSERT/UPDATE trigger that refuses any insert of true or any change of the flag unless the executing role is the table owner (system 0035 idiom). The runtime role has table-level INSERT/UPDATE (so the trigger is the only DB control against it). Nothing reads the column yet: `IsEmergency` exists only as an `ApprovalActor` parameter (refuses emergency actors), and `emergency-create`/`activate` are unbuilt S6 code. Account state (Disabled by default) is covered by the MAC; the flag is not.

Exposure: a party who can write the table as owner or superuser, or who edits a restored dump, can flip the flag without the tag noticing. Today that has no effect (nothing consumes it). Once S6 consumes it (fixed allow-list, MFA mandatory, never an approver), clearing it on the real account or setting it on another removes or misassigns those restrictions undetected.

Recommendation (evidence: the three files above plus the 0048 SQL and package line 9; nothing executed): (1) authorizing the 0048 SQL does not depend on the MAC decision: the column and trigger are additive and inert, and the MAC is computed in C#, so NO SQL change is needed, the authorized bytes stay intact. (2) Decide it as a hard requirement of the S6 implementation slice, before any code reads the flag: cover the flag in the tag. A way that needs no re-tag of existing rows: append the flag to the MAC input only when it is true (false rows keep their `hasm.user.v1` bytes and existing tags stay valid; a raw false-to-true flip changes the verified input and fails; a true-to-false flip fails against a tag made with it), plus the same field in `ReportDigest`, and read the column in `UserRow.Columns`. The alternative, a domain bump to `hasm.user.v2` for all rows, forces re-tagging every user and `IdentityTagging` only tags untagged rows, so it needs a new defined re-tag step. Whether the "append only when true" framing is unambiguous depends on `MacInput` encoding, which was not verified here. (3) The decision and its tests belong to an S6 security review; this request does not make it.

## 6. 0046 review head check
No review record exists for the head `8358db2e` of `feature/3.14-pa7-local`. The index cites the 4.1 S5/S6 review (reviewed head `0b1f4394`, a descendant of 8358db2e that contains the same 0046 content). Verified by `git diff 8358db2e 0b1f4394`: the 0046 SQL, its generator, `ApprovedTriggerSwitches.cs`, `PermissionCatalog.cs`, `CashApproverPresetTests.cs`, `MigrationTriggerSwitchAllowlistTests.cs` and `CashPresetRolesTests.cs` have no difference between the two heads. The SQL hash `a92baf0b...8a6b` is therefore the reviewed content and the reviewer named 0046 with its allowlist entry as in scope. No delta review of the 0046 artifacts is needed; the gaps are that the pa7 branch's own package text and the later 32-file difference (4.1 work) were not reviewed as part of pa7, and the sole review is a draft-stage branch review (no PR, no hosted CI). The assembled-sequence full-diff review (index section 7) closes that.

## 7. What the owner needs to say
"I authorize protected changes A, B and C exactly as in docs/protected-diffs/*.patch at the commit of this request, for the migrations authorized individually; label ci-change-approved may be applied to the PR that carries them." Without it the lead keeps the allowlist entry, pin and steps out of the integrated PR; the migrations stay unmergeable because the guard tests fail.
