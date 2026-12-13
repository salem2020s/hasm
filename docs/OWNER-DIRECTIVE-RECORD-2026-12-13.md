# Owner directive record, 2026-12-13 (answers to the 41 items of the owner decision report)

Status: RECORD of the owner's consolidated directive of 2026-12-13, given in the owner's direct session message to the Cloud lead and relayed verbatim by the lead to the recording agent (the message itself is not stored elsewhere in the repository; every "Source" below quotes it). It answers the 41 items of [the owner decision report](OWNER-DECISION-REPORT-2026-12-13.md) (PR #769, branch `docs/owner-report-2026-12-13`, head `52e03cdf` when read). Recorded on branch `docs/owner-directive-2026-12-13`, whose commits are also the head of the PR #769 branch `docs/owner-report-2026-12-13` (the directive's FINAL EXECUTION "Update PR #769" is thereby satisfied); `origin/main` (`abbe38a8`, containing the C-2 CLAUDE.md edit merged as PR #771) is merged in. Independent review: `docs/review-records/PR-769-review.md` on `origin/docs/review-pr769` (head `e10ca724`, request changes: M-1 to M-3, L-1 to L-6); this revision addresses them.

Rules applied: each item is recorded once, with a decision ID (D-586 to D-626; D-585 is left reserved because the lead's brief names it for the 5.2 follow-ups, although no branch carried it when checked) and a stable key `ODR-2026-12-13-<item>`. Classifications use only what the directive text supports: OWNER-DIRECTION, EXACT AUTHORIZATION, CONDITIONAL AUTHORIZATION, APPROVAL IN PRINCIPLE, EVIDENCE READ, PENDING-EVIDENCE, FAIL-CLOSED, DEFERRED ACTION, INDEPENDENTLY VERIFIED RESOLUTION. No item is an INDEPENDENTLY VERIFIED RESOLUTION: nothing below has been independently reviewed as resolved. Verification status is NOT VERIFIED unless evidence is named. Accounting entries follow D-472: paragraph and AR/OR citations given by the owner are recorded as "cited by owner, not independently verified" unless `docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md` already records them as read.

Directive preamble (verbatim): "Reconcile the following owner directions against the latest verified repository state, docs/OWNER-DECISION-REPORT-2026-12-13.md, existing decisions and D-472. Do not duplicate previously resolved decisions. Record each item individually, distinguishing OWNER-DIRECTION, exact authorization, conditional authorization, EVIDENCE READ, PENDING-EVIDENCE, FAIL-CLOSED, deferred action and independently verified resolution. Where these directions conflict with an established accounting requirement or approved decision, document the conflict and escalate rather than silently overriding it."

Item coverage: the directive answers exactly the 41 ids of the report (A-1, A-2, C-1..C-7, D-1..D-6, E-1..E-9, F-1..F-6, B-1..B-4, G-1..G-7). The report groups G-2..G-6 in one answer-sheet row but numbers them separately in section G; the directive answers each separately. No id outside the report is answered.

## Summary table

| Item | Key | Decision | Primary classification | Further classifications | Register status |
|---|---|---|---|---|---|
| A-1 | ODR-2026-12-13-A-1 | D-586 | EXACT AUTHORIZATION (0072 rev8 SQL) | OWNER-DIRECTION (Q3 = B); DEFERRED ACTION (code + tests); FAIL-CLOSED (activation) | AUTHORIZED |
| A-2 | ODR-2026-12-13-A-2 | D-587 | EXACT AUTHORIZATION (0074 rev5 SQL) | OWNER-DIRECTION (B.8 accepted); DEFERRED ACTION (correction design); FAIL-CLOSED (activation) | AUTHORIZED |
| C-1 | ODR-2026-12-13-C-1 | D-588 | APPROVAL IN PRINCIPLE | DEFERRED ACTION (exact diff) | APPROVED-IN-PRINCIPLE |
| C-2 | ODR-2026-12-13-C-2 | D-589 | CONDITIONAL AUTHORIZATION (one scope-bounded protected docs edit) | OWNER-DIRECTION (agent counts) | AUTHORIZED (scope-bounded) |
| C-3 | ODR-2026-12-13-C-3 | D-590 | APPROVAL IN PRINCIPLE | DEFERRED ACTION | APPROVED-IN-PRINCIPLE |
| C-4 | ODR-2026-12-13-C-4 | D-591 | APPROVAL IN PRINCIPLE | DEFERRED ACTION | APPROVED-IN-PRINCIPLE |
| C-5 | ODR-2026-12-13-C-5 | D-592 | APPROVAL IN PRINCIPLE | DEFERRED ACTION | APPROVED-IN-PRINCIPLE |
| C-6 | ODR-2026-12-13-C-6 | D-593 | APPROVAL IN PRINCIPLE | DEFERRED ACTION | APPROVED-IN-PRINCIPLE |
| C-7 | ODR-2026-12-13-C-7 | D-594 | DEFERRED ACTION | FAIL-CLOSED (no settings change) | DECIDED (deferred) |
| D-1 | ODR-2026-12-13-D-1 | D-595 | OWNER-DIRECTION (option A) | DEFERRED ACTION (L4b) | DECIDED |
| D-2 | ODR-2026-12-13-D-2 | D-596 | OWNER-DIRECTION | DEFERRED ACTION | DECIDED |
| D-3 | ODR-2026-12-13-D-3 | D-597 | APPROVAL IN PRINCIPLE | DEFERRED ACTION (mechanism, exact GRANT) | APPROVED-IN-PRINCIPLE |
| D-4 | ODR-2026-12-13-D-4 | D-598 | OWNER-DIRECTION | DEFERRED ACTION | DECIDED |
| D-5 | ODR-2026-12-13-D-5 | D-599 | OWNER-DIRECTION | FAIL-CLOSED (release); DEFERRED ACTION | DECIDED |
| D-6 | ODR-2026-12-13-D-6 | D-600 | OWNER-DIRECTION | PENDING-EVIDENCE; FAIL-CLOSED | PENDING-EVIDENCE |
| E-1 | ODR-2026-12-13-E-1 | D-601 | OWNER-DIRECTION (Q-S6-1 = B) | PENDING-EVIDENCE + FAIL-CLOSED (ambiguous S8-2 allocations) | DECIDED |
| E-2 | ODR-2026-12-13-E-2 | D-602 | OWNER-DIRECTION (approach) | PENDING-EVIDENCE; FAIL-CLOSED (OR-19, V-18) | PENDING-EVIDENCE |
| E-3 | ODR-2026-12-13-E-3 | D-603 | OWNER-DIRECTION (Q-S6-7 = C) | DEFERRED ACTION | DECIDED |
| E-4 | ODR-2026-12-13-E-4 | D-604 | OWNER-DIRECTION (Q-S6-3..6) | DEFERRED ACTION (correction design) | DECIDED |
| E-5 | ODR-2026-12-13-E-5 | D-605 | OWNER-DIRECTION (Q-NEW-A) | DEFERRED ACTION | DECIDED |
| E-6 | ODR-2026-12-13-E-6 | D-606 | OWNER-DIRECTION (Q-NEW-B) | DEFERRED ACTION | DECIDED |
| E-7 | ODR-2026-12-13-E-7 | D-607 | OWNER-DIRECTION (partial-invoice policy wanted) | FAIL-CLOSED until value/tax policies resolved; DEFERRED ACTION | DECIDED |
| E-8 | ODR-2026-12-13-E-8 | D-608 | OWNER-DIRECTION (option A) | FAIL-CLOSED; PENDING-EVIDENCE (gifts, zero value) | DECIDED |
| E-9 | ODR-2026-12-13-E-9 | D-609 | PENDING-EVIDENCE (R-01, V-13) | OWNER-DIRECTION (IFRS design reference; review package); DEFERRED ACTION | PENDING-EVIDENCE |
| F-1 | ODR-2026-12-13-F-1 | D-610 | APPROVAL IN PRINCIPLE (shell geometry direction) | DEFERRED ACTION | APPROVED-IN-PRINCIPLE |
| F-2 | ODR-2026-12-13-F-2 | D-611 | OWNER-DIRECTION | DEFERRED ACTION | DECIDED |
| F-3 | ODR-2026-12-13-F-3 | D-612 | APPROVAL IN PRINCIPLE | DEFERRED ACTION | APPROVED-IN-PRINCIPLE |
| F-4 | ODR-2026-12-13-F-4 | D-613 | OWNER-DIRECTION | DEFERRED ACTION (Codex) | DECIDED |
| F-5 | ODR-2026-12-13-F-5 | D-614 | APPROVAL IN PRINCIPLE (conditional exception) | DEFERRED ACTION | APPROVED-IN-PRINCIPLE |
| F-6 | ODR-2026-12-13-F-6 | D-615 | OWNER-DIRECTION | DEFERRED ACTION | DECIDED |
| B-1 | ODR-2026-12-13-B-1 | D-616 | OWNER-DIRECTION (confirmed as written) | none | DECIDED |
| B-2 | ODR-2026-12-13-B-2 | D-617 | OWNER-DIRECTION | PENDING-EVIDENCE (access mechanism) | DECIDED (verification pending) |
| B-3 | ODR-2026-12-13-B-3 | D-618 | FAIL-CLOSED | OWNER-DIRECTION | DECIDED |
| B-4 | ODR-2026-12-13-B-4 | D-619 | OWNER-DIRECTION (no blanket authorization) | none | DECIDED |
| G-1 | ODR-2026-12-13-G-1 | D-620 | DEFERRED ACTION | none | DECIDED (action open) |
| G-2 | ODR-2026-12-13-G-2 | D-621 | DEFERRED ACTION | none | DECIDED (action open) |
| G-3 | ODR-2026-12-13-G-3 | D-622 | DEFERRED ACTION | PENDING-EVIDENCE (Windows evidence) | DECIDED (action open) |
| G-4 | ODR-2026-12-13-G-4 | D-623 | DEFERRED ACTION | PENDING-EVIDENCE | DECIDED (action open) |
| G-5 | ODR-2026-12-13-G-5 | D-624 | FAIL-CLOSED | DEFERRED ACTION | DECIDED |
| G-6 | ODR-2026-12-13-G-6 | D-625 | DEFERRED ACTION | FAIL-CLOSED (automatic push) | DECIDED (action open) |
| G-7 | ODR-2026-12-13-G-7 | D-626 | DEFERRED ACTION (owner acceptance at RC1) | FAIL-CLOSED (no native acceptance claim) | DECIDED |

Counts by primary classification: EXACT AUTHORIZATION 2 (A-1, A-2); CONDITIONAL AUTHORIZATION 1 (C-2); APPROVAL IN PRINCIPLE 9 (C-1, C-3, C-4, C-5, C-6, D-3, F-1, F-3, F-5); OWNER-DIRECTION 19 (D-1, D-2, D-4, D-5, D-6, E-1 to E-8, F-2, F-4, F-6, B-1, B-2, B-4); PENDING-EVIDENCE 1 (E-9); FAIL-CLOSED 2 (B-3, G-5); DEFERRED ACTION 7 (C-7, G-1, G-2, G-3, G-4, G-6, G-7); EVIDENCE READ 0; INDEPENDENTLY VERIFIED RESOLUTION 0. Total 41.

## A. Migration authorizations

### A-1 (D-586, ODR-2026-12-13-A-1): company 0072 rev8, attachment scan and quota
- Classification: EXACT AUTHORIZATION of the SQL bytes (subject to the stated verification condition); OWNER-DIRECTION for Q3 = B; DEFERRED ACTION for the code and test change; activation FAIL-CLOSED (not authorized).
- Source (verbatim): "A-1: AUTHORIZE the exact 0072_company_attachment_scan_quota.sql revision 8, SHA-256 0c14d6908ae5ef3211a63479cdcc421f58d4a1cda0f903cbe0c0e0a563c3d94c, commit d1108298a5e4d02489d657e7ae6a93198eb1afe5, position 0072, subject to independently recomputing the exact hash and confirming the reviewed SQL bytes remain unchanged. Q3=B: legacy unscanned attachments must not be downloadable until successfully scanned, even when scanning is OFF. Preserve existing pending, infected and failed-scan protections. Implement and independently test the code changes, including concurrent scanning paths, before activation." From A-2: "Neither A-1 nor A-2 authorizes production activation."
- Scope: file `src/backend/Hasm.Infrastructure/CompanyDatabase/Migrations/0072_company_attachment_scan_quota.sql`, revision 8, at company position 0072; phase 3.12 remainder.
- Verification of the condition (2026-12-13, by the recording agent, separate from the lead): `git show d1108298a5e4d02489d657e7ae6a93198eb1afe5:<file> | sha256sum` = `0c14d6908ae5ef3211a63479cdcc421f58d4a1cda0f903cbe0c0e0a563c3d94c` = the authorized hash = the hash bound in the independent review (`origin/docs/review-312-rev8:docs/review-records/3.12-0072-rev8-review.md`, as cited by the report; the review record was not re-read here). `origin/feature/3.12-remainder-local` head = `d1108298` (unchanged). The lead's own computation gave the same value. Integration must recompute again at merge time (any byte change voids the authorization).
- Authorization boundary: AUTHORIZED: integrating exactly these bytes at position 0072, in the order 0072 -> 0073 -> 0074 -> 0075, under the existing merge gates. NOT authorized: any other revision or hash (the VOID draft `a4049dd0...058d` at `7f465be1` and all older 0072 hashes stay void); renumbering; production activation; any protected workflow change (the generator `--check` step is C-1, separate); weakening the pending, infected and failed-scan protections.
- Q3 = B consequence: the as-built behaviour (legacy unscanned attachments served while scanning is OFF; reading A in the report) must change before activation: legacy unscanned attachments are refused for download until successfully scanned, also with scanning OFF. This is a code and test change; the SQL hash is unaffected (package line 93 as quoted by the report). It confirms the 2026-12-11 owner text ("Legacy unscanned attachments must be successfully scanned before download", `docs/OWNER-DECISIONS-2026-12-11-CONSOLIDATED.md`, row "0072 Q3").
- Remaining dependencies: Q3 = B code change and its independent test (including concurrent `EnsureScannedAsync` paths, review Low L8-2), V-35; C-1 protected `--check` step; serial integration on fresh `main`, full PostgreSQL suite, independent full-diff review, exact-head CI.
- Next action / owner: lead assigns the Q3 = B code slice and the 0072-0075 integration batch (agent); owner only for C-1's exact diff and label.
- Verification status: hash condition VERIFIED (recomputed, matches); Q3 = B implementation NOT VERIFIED (not started); activation not authorized.

### A-2 (D-587, ODR-2026-12-13-A-2): company 0074 rev5, bank reconciliation
- Classification: EXACT AUTHORIZATION of the SQL bytes (subject to exact-byte re-verification); OWNER-DIRECTION accepting the five B.8 binding activation conditions and the no-forced-closure rule; DEFERRED ACTION (correction/rejection/reopen design); activation FAIL-CLOSED.
- Source (verbatim): "A-2: AUTHORIZE exact 0074_company_bank_reconciliation.sql revision 5, SHA-256 730038594d183887be69fd7d2a216613ec7b50bed8d9ad2555e48dc305479c5b, commit 3bf5513e1e0853e3033fe3dffb1c3f52cc2bd19e, position 0074, subject to exact-byte re-verification. Accept all five B.8 binding activation conditions: authenticated principal and permission binding; hashing and retaining original parsed source bytes; statement number only from source evidence; frozen reviewed sessions; reversal-flag scans at review and close. Do not force closure of a known incorrect reviewed reconciliation. Prepare a separately reviewed correction/rejection/reopen design and any required migration authorization before enabling scenarios that cannot be corrected safely. Neither A-1 nor A-2 authorizes production activation. Re-verify the previously authorized 0073 and 0075 hashes and preserve the sequence 0072→0073→0074→0075."
- Scope: `src/backend/Hasm.Infrastructure/CompanyDatabase/Migrations/0074_company_bank_reconciliation.sql` rev5 at position 0074; phases 3.20 (and 3.26 through 0075 contiguity).
- Verification (2026-12-13, recording agent): `git show 3bf5513e...:<0074 file> | sha256sum` = `730038594d183887be69fd7d2a216613ec7b50bed8d9ad2555e48dc305479c5b` (match); `origin/feature/b6-drafts-local` head = `3bf5513e1e0853e3033fe3dffb1c3f52cc2bd19e` (unchanged). 0073 and 0075 re-verification: at their authorized commit `fc10da3594c62d310e46846073bada1b3078e2b1` and at `3bf5513e` (which descends from `fc10da35`), `0073_company_recurring_run_ledger.sql` = `9732882e17d7e2bbf8559babc531ab959b164f9bec484add4e129b3b3c1b8193` and `0075_company_print_templates.sql` = `2b39056267cc32b2a2d323f88aa5c9087336f63eb6a84aa893c5044a1e899b41`, both equal to the hashes authorized on 2026-12-11 (`docs/MIGRATION-AUTHORIZATION-INDEX-2026-12-11.md` section 9). `main` ends at company 0071 (verified with `git ls-tree`).
- Authorization boundary: AUTHORIZED: integrating exactly these bytes at 0074 in the sequence 0072 -> 0073 -> 0074 -> 0075. NOT authorized: production activation; enabling any scenario that cannot be corrected safely before the correction/rejection/reopen design (and any migration it needs) is separately reviewed and authorized; forcing closure of a known incorrect reviewed reconciliation; the C-1 workflow step; any older 0074 hash (`322d4844...`, `883c1b42...`, `c736044e...`, `755eaf11...` stay void).
- B.8 binding activation conditions (accepted by the owner; to be implemented and tested by the 3.20 activation slice): (1) authenticated principal and permission binding of user ids; (2) hash and retain the original parsed source bytes; (3) statement number only from source evidence; (4) reviewed sessions are frozen; (5) reversal-flag scans at review and at close.
- Remaining dependencies: V-36 (B.8 conditions in the activation slice), V-37 (correction/rejection/reopen design and migration authorization), C-1, the 0072 integration before it.
- Next action / owner: lead (integration batch; activation slice planning); owner only for any later migration authorization and for C-1.
- Conflict with B.8 condition 4 (review M-1; see "Conflicts and escalations" item 10): the package text "If the reviewer finds a problem the session can only be closed and the correction is made in the next session" (`origin/feature/b6-drafts-local:docs/PHASE-3.20-3.26-MIGRATION-AUTHORIZATION-PACKAGES.md:605`) is overridden by the owner's "Do not force closure of a known incorrect reviewed reconciliation". That close-and-correct-next-session fallback is WITHDRAWN: a reviewed session in which the reviewer finds a problem is NOT closed; this scenario stays DISABLED (fail-closed) until the V-37 correction/rejection/reopen design and any migration it needs are separately reviewed and authorized. The frozen-session part of condition 4 (no match, no void after review) stays accepted.
- Verification status: hash conditions VERIFIED (recomputed); B.8 conditions NOT VERIFIED (not implemented); activation not authorized.

## C. Protected-file approvals

### C-1 (D-588, ODR-2026-12-13-C-1): generator `--check` steps for 0072-0075
- Classification: APPROVAL IN PRINCIPLE (direction); DEFERRED ACTION (prepare the exact diff). Not an authorization of any diff.
- Source (verbatim): "C-1: Approve the direction of the four additive generator --check steps; prepare the exact protected workflow diff, identify the two already-authorized steps, preserve every existing check, and present only the new exact protected changes for authorization and owner-applied ci-change-approved."
- Boundary: approved: the direction (four additive steps in `.github/workflows/backend.yml`). NOT authorized: applying any workflow change; the owner applies `ci-change-approved` only after seeing the exact diff of the two NEW steps (0072, 0074). The two already-authorized steps are the 0073 and 0075 steps of the owner-authorized Patch C (index section 9: "the 0073/0075 steps go with their own batch").
- Dependencies: A-1, A-2. A branch `origin/claude/c1-generator-check-steps` (head `3a4cc28f`) exists; its content was NOT read or verified here.
- Next action / owner: lead/agent prepares the exact diff and independent review; owner authorizes and applies the label.
- Scope: the generator `--check` steps for company 0072-0075 in `.github/workflows/backend.yml` (protected).
- Verification status: NOT VERIFIED (no diff presented yet).

### C-2 (D-589, ODR-2026-12-13-C-2): agent count and standing operating instructions
- Classification: CONDITIONAL AUTHORIZATION (one narrowly scoped protected documentation edit, bounded by the stated content); OWNER-DIRECTION (agent counts and operating rules, effective now).
- Source (verbatim): "C-2: Authorize one narrowly scoped protected documentation edit to reconcile the agent-count and standing operating instructions. Cloud remains permanent primary technical lead, maximum five concurrent Cloud agents including lead, target four to five productive total whenever eligible work and resources permit, never an unconditional minimum. Supersede outdated eight-agent wording. Do not interrupt development merely to wait for tests, reviews, approvals or CI. The lead selects and assigns tasks autonomously. Local SDK remains a high-priority optional workstream, not a dependency that blocks product development."
- Boundary: authorized: ONE protected documentation edit (CLAUDE.md and, as needed, `docs/SESSION-ROTATION.md` / `docs/CLAUDE-OPERATIONS-REFERENCE.md`) limited to reconciling agent count and these standing instructions. NOT authorized: any other protected change (workflows, required checks, gates, guards), any weakening of a rule. The edit was made by the lead and is MERGED on `main` as PR #771 (head `63c0b12d`, merge commit `abbe38a8`, verified via `gh api`): CLAUDE.md section "Standing operating instructions: Cloud lead, agent count and Local SDK priority"; this record does not edit any protected file.
- Supersession (not a conflict): see "Conflicts and escalations" item 1.
- Next action / owner: lead (protected edit, independent review, merge under the recorded instruction).
- Scope: one protected documentation edit of CLAUDE.md and, as needed, `docs/SESSION-ROTATION.md` / `docs/CLAUDE-OPERATIONS-REFERENCE.md` (agent count, lead role, Local SDK priority, no waiting on CI/reviews).
- Remaining dependencies: none (the protected edit is merged as PR #771, `abbe38a8`).
- Verification status: edit MERGED (PR #771, `abbe38a8`; merge verified via `gh api`; its content was reviewed in its own PR, not re-reviewed here).

### C-3 (D-590, ODR-2026-12-13-C-3): SA-04 Actions SHA pinning and SA-05 Rust advisory scan and Dependabot
- Classification: APPROVAL IN PRINCIPLE (confirmed); DEFERRED ACTION.
- Source (verbatim): "C-3: Confirm approval in principle of SA-04 immutable GitHub Actions SHA pinning and SA-05 Rust advisory scanning and Dependabot. Independently validate the upstream identity and provenance of every pinned SHA, review the exact current patches, and present the final protected diffs for separate authorization. Register new required checks only after verified hosted success."
- Boundary: confirms the 2026-12-11 approval in principle (no new decision); NOT authorized: applying `origin/feature/4.7-5x-local` patches `sa04-pin-actions-to-sha.patch` (sha256 `cc76eec6...9c50`) or `sa05-rust-audit-and-dependabot.patch` (sha256 `1cb6fcd6...ee6b`) (hashes as stated by the report; NOT re-computed here), or registering required checks before a verified green hosted run.
- Next action / owner: agent validates the provenance of every pinned SHA, independent review; owner authorizes the final diffs.
- Scope: SA-04 (immutable GitHub Actions SHA pinning) and SA-05 (Rust advisory scanning and Dependabot) protected patches.
- Remaining dependencies: provenance validation of each pinned SHA; independent review; green hosted runs before check registration.
- Verification status: NOT VERIFIED.

### C-4 (D-591, ODR-2026-12-13-C-4): licensing service CI workflow
- Classification: APPROVAL IN PRINCIPLE; DEFERRED ACTION.
- Source (verbatim): "C-4: Approve in principle adding the licensing service CI workflow and its required-check registration, preserving independent codec verification. Review and present both exact protected patches; establish a green hosted baseline before registering the new mandatory check. This does not authorize licensing activation."
- Boundary: NOT authorized: applying `docs/protected-diffs/licensing-tests-ci.patch` or `licensing-tests-ci-step2-required-check.patch`; registering the check before a green hosted baseline; licensing activation (D-569 blocker unchanged).
- Next action / owner: agent reviews both patches (independent review); owner authorizes each exact patch.
- Scope: the licensing service CI workflow and its required-check registration (two protected patches).
- Remaining dependencies: independent review of both patches; green hosted baseline; licensing activation stays blocked (D-569).
- Verification status: NOT VERIFIED.

### C-5 (D-592, ODR-2026-12-13-C-5): V-14 MigrationGuard hardening
- Classification: APPROVAL IN PRINCIPLE (direction); DEFERRED ACTION.
- Source (verbatim): "C-5: Approve V-14 MigrationGuard hardening direction, including raw versus canonical NotNullDropText count consistency and binding Set and Version in allowlist entries. Prepare a separately reviewed exact protected diff with adversarial and mutation tests for authorization; no guard weakening."
- Boundary: NOT authorized: any guard change before its exact diff is reviewed and authorized; any weakening.
- Next action / owner: agent prepares the diff with adversarial and mutation tests; owner authorizes.
- Scope: MigrationGuard hardening of V-14 (raw vs canonical NotNullDropText count; Set and Version bound in allowlist entries).
- Remaining dependencies: exact diff with adversarial and mutation tests; independent review.
- Verification status: NOT VERIFIED.

### C-6 (D-593, ODR-2026-12-13-C-6): A13 known-gaps pins
- Classification: APPROVAL IN PRINCIPLE (conditional on evidence); DEFERRED ACTION.
- Source (verbatim): "C-6: Approve in principle removing only obsolete A13 known-gaps pins whose underlying defects are demonstrably fixed. Require exact reference-to-production evidence, geometry verification, independent review and separate protected-diff authorization with the owner-applied label. Never remove a pin merely to make CI pass."
- Boundary: NOT authorized: removing any pin without the evidence, review and separate authorization; whether the pin-removal commit exists: NOT VERIFIED.
- Next action / owner: Codex/UI track presents the commit with evidence; Claude reviews; owner authorizes and labels.
- Scope: A13 known-gaps pins of the geometry gate (`src/frontend/e2e-geometry/known-gaps.json` and its test).
- Remaining dependencies: fixed underlying defects, reference-to-production and geometry evidence, independent review.
- Verification status: NOT VERIFIED.

### C-7 (D-594, ODR-2026-12-13-C-7): Local SDK permanent push, server side
- Classification: DEFERRED ACTION; FAIL-CLOSED for settings changes.
- Source (verbatim): "C-7: Defer permanent Local SDK push enablement until LS-001 succeeds; prepare the GitHub App, server-side ruleset and protected-diff package, but do not activate or alter repository settings without the required owner authorization."
- Boundary: allowed: preparing the package (documents and proposed ruleset JSON). NOT authorized: enabling push, creating the App, applying a ruleset, changing repository settings or CODEOWNERS.
- Dependencies: LS-001 success (G-6); D-4 design decisions.
- Next action / owner: agent prepares the package (V-49); owner performs the account-side steps later.
- Scope: server-side enablement of permanent Local SDK push (GitHub App, ruleset, protected-diff package).
- Verification status: NOT VERIFIED.

## D. Security decisions

### D-1 (D-595, ODR-2026-12-13-D-1): licence limits below existing data (L4a)
- Classification: OWNER-DIRECTION (option A); DEFERRED ACTION (L4b wiring).
- Source (verbatim): "D-1: Choose A for valid licences with limits below existing data: customer selects the companies that remain writable within maxCompanies; enforce seats for writing; every company remains readable, reportable, exportable and backupable within existing permissions. Never delete or hold existing customer data hostage and never disable valid perpetual rights due to time. Preserve D-569 activation blocker and all independent licensing security gates."
- Boundary: decides the over-limit behaviour for the L4b wiring slice; NOT authorized: licensing activation (D-569 blocker and the CLAUDE.md "Licensing blocker" stay), any SQL (the L4a drafts 0049/0076 rev3 are design-stage only).
- Consistency: consistent with D-577 Q-4 read-only scope (checked).
- Next action / owner: agent implements option A in L4b with tests (V-41); independent security review.
- Scope: licensing behaviour (L4a/L4b) when a valid licence's limits are below existing data.
- Remaining dependencies: L4b wiring slice (V-41); D-569 re-review.
- Verification status: NOT VERIFIED (not implemented).

### D-2 (D-596, ODR-2026-12-13-D-2): audit 5.2 access-policy follow-ups
- Classification: OWNER-DIRECTION; DEFERRED ACTION.
- Source (verbatim): "D-2: M-1=B now, refuse execution of role-widening approval when new assignments have appeared after approval filing, with transactional race protection; assess A holder-set binding as a later strengthening. M-2=A, require independent approval before reactivating a user when privileged grants would revive. M-3=B now, treat removal of effective MFA coverage through role substitution as a downgrade requiring independent approval; do not accept C's temporary security exception. L-2 re-check requester eligibility at claim/execution. Independently review and adversarially test all changes; reconcile any slices already implemented instead of duplicating them."
- Boundary: decides M-1 = B (A later, assessment only), M-2 = A, M-3 = B (C rejected), L-2 re-check. Nothing is weakened meanwhile.
- Dependencies: reconcile with `origin/claude/52-followups-low` (5.2 Lows branch; content NOT read here) to avoid duplicate work.
- Next action / owner: lead assigns the 5.2 policy slice (V-39); independent adversarial review.
- Scope: Phase 5.2 access-policy follow-ups M-1, M-2, M-3 and L-2.
- Verification status: NOT VERIFIED.

### D-3 (D-597, ODR-2026-12-13-D-3): 4.1 S5 security-notice mark-read
- Classification: APPROVAL IN PRINCIPLE; DEFERRED ACTION (privilege mechanism and exact GRANT).
- Source (verbatim): "D-3: Approve least-privilege security-notice mark-read functionality in principle. Runtime may record only authorized read receipts bound to the authenticated user and permitted notice, with idempotency, no cross-user spoofing and no modification/deletion of notices. Preserve D-575 TrustedEmergency audience verification. Determine the correct privilege mechanism and present any exact GRANT, protected change or migration separately before authorization."
- Boundary: NOT authorized: any GRANT, migration or protected change; the runtime keeps SELECT only (system 0047) until the exact artifact is authorized.
- Next action / owner: agent determines the mechanism (V-40); owner authorizes the exact artifact.
- Scope: Phase 4.1 S5 security-notice mark-read (read receipts).
- Remaining dependencies: privilege mechanism determination (V-40); D-575 audience verification.
- Verification status: NOT VERIFIED.

### D-4 (D-598, ODR-2026-12-13-D-4): Local SDK permanent push design decisions
- Classification: OWNER-DIRECTION (design decisions); DEFERRED ACTION (provisioning).
- Source (verbatim): "D-4: Permanent Local SDK push design decisions: prefer a dedicated GitHub App with a distinct identity such as hasm-local-sdk[bot]; PAT is a separately reviewed fallback only, no deploy key. Verify account-plan support and actual server-side enforcement of local/** restrictions; detection-only is insufficient for unrestricted automatic push, so keep manual push if the boundary cannot be enforced. Adopt initial configurable limits of 50 MiB per push and 10 pushes/hour, App key rotation every 90 days, installation tokens limited to their supported lifetime of up to one hour, fallback PAT rotation no later than 30 days. Permit owner-controlled or independently reviewed deletion of merged or 14-day-inactive local/** branches only after proving no unique or unrecovered work is lost and no worker remains active; machine identity has no deletion authority. Permit server_enforced verifier mode only after distinct machine identity and live adversarial verification. Use a separate pusher uid, not the broker uid. Preserve broker-only credential custody and never expose credentials to workers. Defer live provisioning and enablement until LS-001 and required authorizations."
- Boundary: answers the eight design questions of `docs/LOCAL-SDK-BROKER-PUSH-DESIGN.md`; NOT authorized: live provisioning, enablement, deletion by the machine identity, `server_enforced` mode before the stated conditions.
- Next action / owner: agent updates the design (V-49); owner does account-side steps after LS-001.
- Scope: the eight design questions of the permanent Local SDK push (`docs/LOCAL-SDK-BROKER-PUSH-DESIGN.md`).
- Remaining dependencies: LS-001 success; account-plan support; server-side enforcement proof; authorizations (C-7).
- Verification status: NOT VERIFIED.

### D-5 (D-599, ODR-2026-12-13-D-5): V-10 / V-11 release identity blockers
- Classification: OWNER-DIRECTION; FAIL-CLOSED (commercial release); DEFERRED ACTION (identity proposal).
- Source (verbatim): "D-5: Keep V-10 and V-11 mandatory commercial-release blockers. Existing internal-development risk acceptance is not production acceptance. Prefer a distinct machine author and independent owner/approver identity with server-enforced protected-workflow and verifier boundaries. Produce and test the final identity proposal before commercial release, including forged-check and protected-push rejection tests; do not claim a Local SDK App alone resolves Cloud identity risks."
- Boundary: no release acceptance; internal-development acceptance (ODP-23) is not production acceptance.
- Possible tension: see "Conflicts and escalations" item 5.
- Next action / owner: agent prepares the identity proposal with tests (V-50); owner decides the final identity.
- Scope: release identity blockers V-10 and V-11.
- Remaining dependencies: final identity proposal and tests (V-50); possible tension, Conflicts item 5.
- Verification status: NOT VERIFIED.

### D-6 (D-600, ODR-2026-12-13-D-6): retention legal basis
- Classification: OWNER-DIRECTION (preserve; no invented periods); PENDING-EVIDENCE; FAIL-CLOSED (no purge).
- Source (verbatim): "D-6: Preserve local_party, inventory_item and audit records; do not enable automatic purge or invent legal retention periods. Obtain jurisdiction- and record-specific legal evidence before implementing a deletion policy, while respecting any independently established mandatory legal obligations."
- Boundary: confirms ODP-19 = A and 4.6 Q1; purge (R2) stays unbuilt and audit deletion stays disabled.
- Next action / owner: owner or a legal reviewer supplies the evidence (part of the V-48 package); agents change nothing meanwhile.
- Scope: retention of `local_party`, `inventory_item` and audit records; purge policy.
- Remaining dependencies: jurisdiction- and record-specific legal evidence (V-48).
- Verification status: PENDING-EVIDENCE.

## E. Accounting directions (D-472; IFRS is the design reference, Syrian applicability R-01 PENDING-EVIDENCE, D-550)

Common rules for E-1 to E-9 (directive, verbatim, from E-9): "For E-1 through E-9, record journal examples, expected balances, statutory versus engineering versus configurable policy distinctions, unresolved evidence, and regression tests; independent accounting and technical review is mandatory before implementation/activation as applicable. Generate a new S6 design revision and present its exact generated SQL SHA-256 for separate authorization; no approval is granted to the old draft hash or future SQL by this directive."
- S6 SQL status: the revision 5 draft `docs/drafts/company-supplier-invoice-clearing-register.sql.draft` on `origin/feature/3.15-s6-register-draft` @ `38d7697b` has sha256 `ca307d1892c3fdfc6b034ae7e5082fd2749977259822bc707e739c3c61c400fa` (recomputed 2026-12-13). It is NOT authorized and is superseded as a candidate: a NEW design revision (E-1, E-3, E-5, E-6 change it) with its exact generated SQL SHA-256 must be presented for separate authorization (V-42). No future SQL is approved by this directive.
- Citation status: AR-01, AR-02, AR-10, AR-14, AR-19 to AR-23 and AR-25 exist in `docs/ACCOUNTING-REFERENCE-PLAYBOOK.md` (headings checked 2026-12-13; AR-19 heading line 111, AR-01 heading line 57, AR-02 line 60, AR-10 line 84, AR-14 line 96, AR-20 line 114, AR-21 line 117, AR-22 line 120, AR-23 line 123, AR-25 line 129). P1-3, OR-2, OR-18, OR-19 exist in `docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md`; D-258, D-528, D-565 exist in `docs/DECISIONS.md`. IAS/IFRS paragraph numbers below are "cited by owner, not independently verified" unless they appear in the S-2 paragraph list of the register (IAS 2.10, 2.11, 2.34; IAS 8.41, 8.42; IAS 21.21, 21.23, 21.28 appear there; IAS 2.15-18, IAS 8.43, IAS 21.22 and IFRS 9.3.3.1 do NOT appear in the S-2 list and stay "cited by owner, not independently verified"; IFRS 9 is listed as read by the PR 635 reviewers in section 2 of the register, who checked the playbook's paragraph pointers; IFRS 9 para 3.3.1 IS cited in the playbook source list (S05, `docs/ACCOUNTING-REFERENCE-PLAYBOOK.md:17`) and used by AR-20/AR-22, but it is not in the S-2 paragraph list and its application to these S6 questions is not independently reviewed, so it stays "cited by owner, not independently verified").
- Journal examples: only examples already recorded in the playbook are reused (AR-19 receipt "Dr inventory 100 / Cr GRNI 100"; AR-20 invoice "Dr GRNI 100 / Cr AP 100; no duplicate inventory"; AR-22 return "Dr AP 20 / Cr inventory 20"; P1-5 bonus example 1,000 over 110 units). Every further example and expected balance is a TODO of the new design revision; none is invented here.

### E-1 (D-601, ODR-2026-12-13-E-1): Q-S6-1 uninvoiced returns
- Classification: OWNER-DIRECTION (Q-S6-1 = B, an engineering design choice); PENDING-EVIDENCE and FAIL-CLOSED for ambiguous S8-2 allocations.
- Source (verbatim): "E-1: Q-S6-1=B, design one append-only clearing register with explicit invoice and uninvoiced-return kinds and shared quantity/value caps. Basis AR-19, AR-20, AR-22, IAS 2.10–11/34 and IFRS 9.3.3.1. Record this as an engineering design choice, not a prescribed IFRS table structure. S8-2 must allocate returns using explicit original transaction lineage and substantiated invoice/receipt/return relationships, not an invented universal invoiced-first or uninvoiced-first rule. Ambiguous allocations remain fail-closed pending evidence and independent accounting review."
- Statutory vs engineering vs policy: engineering = one register with a `kind` column and shared caps (explicitly not an IFRS requirement); policy = S8-2 allocation by lineage (no universal order); statutory/standard basis cited by owner = AR-19/20/22, IAS 2.10-11/34, IFRS 9.3.3.1 (IFRS 9.3.3.1 cited by owner, not independently verified).
- Boundary: no SQL authorized; S8 wiring stays disabled until the new revision is authorized and the S8-2 lineage design is reviewed.
- TODO for the design revision: journal examples for invoice clearing and uninvoiced return clearing against the same receipt (based on AR-19/20/22 only); expected GRNI balance after receipt, partial invoice, uninvoiced return; regression tests: shared caps across kinds, concurrent invoice and return on one receipt line, ambiguous lineage refused.
- Next action / owner: agent (S6 revision 6, V-42; S8-2 design, V-43); independent accounting and technical review.
- Scope: 3.15 S6 clearing register structure for uninvoiced returns (Q-S6-1) and S8-2 return allocation.
- Remaining dependencies: new S6 design revision (V-42); S8-2 lineage design (V-43); independent accounting and technical review.
- Verification status: NOT VERIFIED.

### E-2 (D-602, ODR-2026-12-13-E-2): Q-S6-2 expected tax source (and V-18)
- Classification: OWNER-DIRECTION (approach); PENDING-EVIDENCE and FAIL-CLOSED (OR-19, V-18).
- Source (verbatim): "E-2: Q-S6-2, do not treat sealed purchase-order tax or proportional receipt tax as automatically authoritative for the legally valid supplier invoice. Distinguish recoverable and nonrecoverable acquisition taxes under IAS 2.11 and AR-10. Preserve source evidence, effective-dated jurisdictional tax rules, tax point, actual invoice amounts, approved rounding method and immutable snapshots. Approve database enforcement of verifiable tax consistency and application-level validation of the legal tax rule, but do not generate or activate SQL re-derivation until the authoritative tax source and allocation rule are established. OR-19 and V-18 remain PENDING-EVIDENCE/FAIL-CLOSED; never invent Syrian tax rates or rounding rules or force a valid supplier invoice to fit an unsupported expected-tax cap. Prepare the professional review questions and reference-backed options."
- Statutory vs engineering vs policy: statutory = the jurisdictional tax rule, tax point and rounding (unknown: PENDING-EVIDENCE); standard = IAS 2.11 recoverable vs nonrecoverable (IAS 2.11 is in the S-2 read list; its application here is cited by owner, not independently verified), AR-10; engineering = DB enforcement of verifiable consistency, application validation of the legal rule, immutable snapshots.
- Boundary: approved: DB enforcement of verifiable tax consistency in principle; NOT authorized: SQL re-derivation of expected tax, any invented rate or rounding rule, forcing a valid supplier invoice into an unsupported cap.
- TODO: professional review questions and reference-backed options (V-44, part of V-48); tests: invoice tax differing from order tax is not silently capped; recoverable vs nonrecoverable split; immutable snapshot.
- Next action / owner: agent prepares the questions; owner arranges the professional review (E-9).
- Scope: 3.15 S6 expected tax source (Q-S6-2), OR-19 and V-18.
- Remaining dependencies: authoritative tax source and allocation rule; professional review (V-44, V-48).
- Verification status: PENDING-EVIDENCE.

### E-3 (D-603, ODR-2026-12-13-E-3): Q-S6-7 invoice lines not tied to a receipt line
- Classification: OWNER-DIRECTION (Q-S6-7 = C for Release 1, a product-workflow choice); DEFERRED ACTION.
- Source (verbatim): "E-3: Q-S6-7=C for Release 1: non-receipt commercial lines use separate linked direct/expense/landed-cost documents with correctly classified accounts, source-invoice linkage and no duplicated payable or tax. This is a product-workflow choice, not an IAS requirement. IAS 2.10–11/15–18, AR-20/21 and D-258 require eligible acquisition costs to be capitalized, non-eligible expenses treated appropriately, and late costs allocated consistently between retained and sold inventory under a reviewed replay/adjustment policy. Do not expense eligible landed costs merely because they use a separate document. Reject unsupported composite invoice treatment rather than silently losing amounts. Require exact reconciliation of supported GRNI-related journal components, not an unsafe equality against the entire journal where legitimate tax or other independently accounted components exist."
- Statutory vs engineering vs policy: product workflow = separate linked documents (not an IAS requirement); standard basis cited by owner = IAS 2.10-11 (read list) and 2.15-18 (cited by owner, not independently verified), AR-20/21, D-258 landed-cost decisions; engineering = the S6 journal check reconciles the GRNI-related components exactly, not the whole journal.
- Boundary: no SQL authorized; composite invoices not supported are refused (no silent loss).
- TODO: design of linked direct/expense/landed-cost documents and the late-cost replay/adjustment policy under D-258 (V-45); tests: separate landed-cost document capitalizes eligible cost; no duplicate payable or tax; composite invoice refused; S6 component reconciliation with a tax line present.
- Next action / owner: agent (design; V-42 for the S6 check, V-45 for the documents); independent accounting review.
- Scope: separate-mode supplier invoice lines not tied to a receipt line (Q-S6-7), Release 1.
- Remaining dependencies: linked document design and replay/adjustment policy (V-45); new S6 revision (V-42).
- Verification status: NOT VERIFIED.

### E-4 (D-604, ODR-2026-12-13-E-4): Q-S6-3 to Q-S6-6 confirmations
- Classification: OWNER-DIRECTION; DEFERRED ACTION (correction/reversal design).
- Source (verbatim): "E-4: Q-S6-3 confirm tolerance remains disabled, with any future tolerance requiring an explicit approved accounting policy, account mapping, forward-fix migration and tests. Q-S6-4 accept application-level account-identity enforcement with pinned mappings, supplier control-account validation, transaction integrity and mandatory adversarial integration tests; balanced amounts alone do not prove correct accounts. Q-S6-5 maintain the temporary prohibition on unsupported reversal/cancel/reapproval of approved invoices with clearing rows; design an append-only linked correction/reversal and release-row mechanism with original-document lineage, quantity/value/tax reconciliation, open-period safeguards and independent review. Never delete posted history, automatically reopen closed periods or extinguish a genuine supplier obligation through UI cancellation. IAS 8.41–43, IFRS 9.3.3.1, AR-01/02/22 govern the accounting rationale; implementation requires its own approved design and migration. Q-S6-6 confirm base-currency-only scope until Phase 3.18 is implemented, independently reviewed and activated; IAS 21.21–23/28, D-565."
- Consistency: Q-S6-3 consistent with 2026-12-11 "Exact-match valuation retained; rounding tolerance activation disabled pending evidence" (the rev5 draft contains no tolerance mechanism: `grep -i toleran` on the draft found nothing); Q-S6-6 consistent with D-565 and 2026-12-11 P10.
- Statutory vs engineering vs policy: policy = no tolerance, base currency only; engineering = application-level account identity with adversarial tests, append-only correction design; standard rationale cited by owner = IAS 8.41-43 (41, 42 in the read list; 43 cited by owner, not independently verified), IFRS 9.3.3.1 (cited by owner, not independently verified), IAS 21.21-23/28 (21, 23, 28 in the read list; 22 cited by owner, not independently verified), AR-01/02/22.
- Boundary: NOT authorized: tolerance, reversal/cancel/re-approval of approved invoices with clearing rows, any correction migration.
- TODO: correction/reversal/release-row design (V-46) with tests for lineage, quantity/value/tax reconciliation, closed-period refusal; adversarial account-identity integration tests (V-42).
- Next action / owner: agent; independent accounting review; owner authorizes the later migration.
- Scope: 3.15 S6 confirmations Q-S6-3 (tolerance), Q-S6-4 (account identity), Q-S6-5 (reversal/cancel), Q-S6-6 (currency).
- Remaining dependencies: correction/reversal design and migration (V-46); Phase 3.18 for Q-S6-6.
- Verification status: NOT VERIFIED.

### E-5 (D-605, ODR-2026-12-13-E-5): Q-NEW-A invoice clearing date vs receipt
- Classification: OWNER-DIRECTION; DEFERRED ACTION.
- Source (verbatim): "E-5: Q-NEW-A, in the existing receipt-matched GRNI clearing path, prohibit posting the clearing journal before the linked receipt recognition journal's effective accounting date/period. Preserve original supplier invoice dates separately. Do not interpret this as a universal prohibition of early invoices, advances, goods in transit or liabilities legitimately recognized before physical receipt; those require supported separate recognition paths and source evidence. AR-19/20/25. Test same-date, earlier-date, cross-period and closed-period cases."
- Statutory vs engineering vs policy: product rule for the receipt-matched path only (settles owner question Q-NEW-A; review finding M-L closes only when the check and the four test cases exist, V-42); other early-recognition paths are not prohibited but need their own evidence-backed design.
- TODO: tests same-date, earlier-date (refused), cross-period, closed-period (V-42).
- Next action / owner: agent (in the S6 revision / wiring); independent review.
- Scope: the receipt-matched GRNI clearing path only (date/period of the clearing journal vs the linked receipt journal).
- Authorization boundary: decided: the date/period rule for the receipt-matched path; NOT decided: any prohibition of early invoices, advances, goods in transit or earlier-recognized liabilities (they need their own evidence-backed paths); no SQL authorized.
- Remaining dependencies: new S6 revision or wiring with the four test cases (V-42).
- Verification status: NOT VERIFIED.

### E-6 (D-606, ODR-2026-12-13-E-6): Q-NEW-B purchase-side rounding
- Classification: OWNER-DIRECTION (explicit product policy); DEFERRED ACTION.
- Source (verbatim): "E-6: Q-NEW-B, extend the approved cumulative-difference residual allocation policy to non-tax purchase valuation amounts as an explicit product policy, consistent with P1-3, OR-2, AR-14, D-528 and ODP-08. Use exact decimal arithmetic and approved currency minor units; preserve the total through all partial allocations and the final residual. This is not a mandated IFRS rounding algorithm. Tax allocation remains separately governed by E-2 and applicable law."
- Consistency: extends ODP-08 = B (D-528) to purchases; consistent.
- TODO: tests: totals preserved through partial allocations and final residual (exact decimal, minor units) (V-42).
- Scope: rounding/residual allocation of non-tax purchase valuation amounts.
- Authorization boundary: decided: the product policy for non-tax purchase amounts; NOT covered: tax allocation (E-2, applicable law); not presented as an IFRS algorithm; no SQL authorized.
- Remaining dependencies: new S6 revision (V-42).
- Next action / owner: agent (S6 revision, V-42); independent review.
- Verification status: NOT VERIFIED.

### E-7 (D-607, ODR-2026-12-13-E-7): V-17 partial-invoice policy
- Classification: OWNER-DIRECTION (a partial-invoice policy is wanted); FAIL-CLOSED until the value and tax policies are resolved; DEFERRED ACTION.
- Source (verbatim): "E-7: V-17, a supported partial-invoice policy is wanted; stranded quantities must not become permanent expected behavior. Design and independently test cumulative allocation with prior invoiced and returned amounts, legitimate partial quantities, exact retained valuation caps, concurrent approvals, all partitions and final residual settlement. Never write off an unexplained difference. Keep the affected paths fail-closed until the value and applicable tax policies are resolved and verified."
- Effect: the default "final residual share only" is no longer the intended end state; it stays as the fail-closed interim behaviour. Dependency on E-2 (tax) and E-6 (value).
- TODO: design and tests (V-47).
- Scope: partial invoicing of GRNI receipt quantities (V-17).
- Authorization boundary: decided: a supported partial-invoice policy is wanted; NOT authorized: any write-off of unexplained differences or enabling the paths before value and tax policies are resolved and verified.
- Remaining dependencies: E-2 tax and E-6 value policies resolved and verified; design and tests (V-47).
- Next action / owner: agent (design and tests, V-47); independent accounting review.
- Verification status: NOT VERIFIED.

### E-8 (D-608, ODR-2026-12-13-E-8): S3e zero-valued receipt line
- Classification: OWNER-DIRECTION (option A); FAIL-CLOSED; PENDING-EVIDENCE for gifts and zero-value goods.
- Source (verbatim): "E-8: choose A, continue refusing unsupported genuinely zero-valued receipt lines and independent gifts/donations in Release 1 pending evidence, consistent with OR-18, AR-23 and D-528 ODP-14. Preserve previously approved same-purchase bonus handling: allocate total acquisition cost over paid and qualifying bonus units without premature unit-cost rounding. Never treat missing valuation as zero. Reconcile stale register status against earlier decisions."
- Consistency: consistent with P1-5 (bonus allocation over total units; missing price is never zero) and OR-18.
- Register: row `S3E-ZERO-AMOUNT-2026-12-04` is marked answered by this record.
- Scope: S3e zero-valued receipt lines and independent gifts/donations in Release 1; same-purchase bonus handling.
- Authorization boundary: decided: refusal stays (option A); NOT authorized: any zero-cost rule, treating missing valuation as zero, or changing the approved bonus allocation.
- Remaining dependencies: evidence for gifts and zero-value goods (PENDING-EVIDENCE, OR-18).
- Next action / owner: none for development (refusal as built); owner or reviewer supplies evidence if a zero-cost rule is ever wanted.
- Verification status: refusal exists as built (`receipt_amount_required`, per D-422 and the register; S3e branch state NOT VERIFIED); no new task.

### E-9 (D-609, ODR-2026-12-13-E-9): R-01 / V-13 professional validation and sources
- Classification: PENDING-EVIDENCE (R-01, V-13 stay open); OWNER-DIRECTION (IFRS stays the design reference; prepare the professional review package; extend the reference register); DEFERRED ACTION.
- Source (verbatim): "E-9: keep R-01 and V-13 open until current authoritative Syrian legal/accounting evidence and qualified Syrian accounting specialist validation are obtained. Continue using IFRS as the approved design reference, not as proof that all Syrian entities are legally subject to full IFRS. Prepare a consolidated professional review package for revenue recognition, purchase/return accounting, taxation, rounding, valuation, FX, opening balances and statutory compliance. Extend the approved reference register with exact issuer URLs, paragraphs/articles, effective dates, applicability and independent review; never claim human professional approval that has not occurred." Followed by the reference anchors and the instruction "Verify reporting-period applicability, including amendments linked to IFRS 18, instead of assuming every 2026 issued-edition amendment is already effective."
- Done in this record: the owner-supplied anchors are added to `docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md` as entry S-3 with status PENDING-INDEPENDENT-REVIEW (not read for this entry). No human professional approval exists or is claimed.
- TODO: consolidated professional review package (V-48), IFRS 18 reporting-period applicability check, independent review of the S-3 entry.
- Scope: R-01 and V-13 (Syrian applicability and professional validation), the reference register and the professional review package.
- Authorization boundary: decided: R-01/V-13 stay open, IFRS stays the design reference; NOT authorized: claiming Syrian legal applicability of full IFRS, claiming human professional approval, approving the old S6 draft hash or any future SQL.
- Remaining dependencies: current authoritative Syrian evidence; qualified specialist; independent review of S-3 (V-48).
- Next action / owner: agent prepares the package and the S-3 review (V-48); owner arranges the specialist.
- Verification status: PENDING-EVIDENCE.

## F. UI/UX directions (coordinated with Codex through Issue #741)

Common coordination rule (verbatim, from F-6): "Coordinate all F-items with Codex through Issue #741 as the sole technical lead; do not interrupt active work or create overlapping writers; require independent design-fidelity verification." Issue #741 is open (verified via `gh api`, title "UI-MOD-BATCH-1: HASM Complete UI/UX Modernization Batch (Codex, one consolidated PR)"). All F items: tracker row V-51. Reading of "as the sole technical lead" (review L-5): read with C-2 ("Cloud remains permanent primary technical lead") and D-461, the Cloud lead coordinates the F items as the sole technical lead; it does not make Codex the technical lead. Classification note (review L-6): F-1, F-3 and F-5 are APPROVAL IN PRINCIPLE because each approval is conditioned on a later review or measurement (fidelity proof, a reviewed height policy, measured criteria); F-2, F-4 and F-6 state the outcome directly without such a conditional clause, so they are OWNER-DIRECTION.

### F-1 (D-610, ODR-2026-12-13-F-1): navigation and tool column widths (A8, BLK-O)
- Classification: APPROVAL IN PRINCIPLE (design direction); DEFERRED ACTION.
- Source (verbatim): "F-1: approve adaptive shell design direction: navigation 182 px expanded and 56 px collapsed, tool column default 320 px with the existing adjustable width mechanism, responsive collapse/adaptation where necessary to preserve usable workspace. Reconcile R3/R5 conflicts explicitly and prove design fidelity at all approved sizes and locales before changing any protected geometry pins."
- Boundary: no protected geometry pin change before fidelity is proven and separately authorized (C-6 rules).
- Supersession: see "Conflicts and escalations" item 3.
- Scope: application shell geometry: navigation width (expanded/collapsed) and tool column default width (A8).
- Remaining dependencies: R3/R5 reconciliation; fidelity evidence at all sizes and locales; C-6 rules for pins (V-51).
- Next action / owner: Codex (UI track) via Issue #741; Claude independent design-fidelity review.
- Verification status: NOT VERIFIED.

### F-2 (D-611, ODR-2026-12-13-F-2): document activity placement
- Classification: OWNER-DIRECTION; DEFERRED ACTION.
- Source (verbatim): "F-2: standardize Document Activity within the existing History tab across all document editors, maintaining discoverability, authorization, links, focus and historical evidence, and freeing space for editable lines."
- Scope: placement of Document Activity in all document editors.
- Authorization boundary: decided: the History tab placement; NOT authorized: dropping authorization, links, focus behaviour or historical evidence.
- Remaining dependencies: Codex coordination through Issue #741 (V-51).
- Next action / owner: Codex via Issue #741; Claude review.
- Verification status: NOT VERIFIED.

### F-3 (D-612, ODR-2026-12-13-F-3): Information Panel 28vh cap (L3-CLIP-L1, V-22)
- Classification: APPROVAL IN PRINCIPLE; DEFERRED ACTION.
- Source (verbatim): "F-3: approve replacing the fixed 28vh Information Panel cap with a reviewed responsive height policy that adapts to available workspace, protects editable document rows and action bars, avoids unnecessary clipping and provides visible keyboard-accessible scrolling when needed. Do not simply remove all height constraints or alter protected pins without separate review."
- Supersession: see "Conflicts and escalations" item 4 (R3 reference RG-4).
- Scope: Information Panel height policy (the 28vh cap, L3-CLIP-L1).
- Authorization boundary: approved in principle: a reviewed responsive height policy; NOT authorized: removing all height constraints or altering protected pins without separate review.
- Remaining dependencies: reviewed height policy; separate review for any pin (V-51).
- Next action / owner: Codex via Issue #741; Claude review.
- Verification status: NOT VERIFIED.

### F-4 (D-613, ODR-2026-12-13-F-4): cash voucher editor reference (CV-REF)
- Classification: OWNER-DIRECTION; DEFERRED ACTION (Codex).
- Source (verbatim): "F-4: commission Codex to prepare a dedicated bilingual cash-voucher editor reference consistent with approved R5 design and shared components, compare it to production and present it for design acceptance; production-only evidence is provisional, not automatically a new approved reference."
- Boundary: production-only evidence stays provisional; the new reference needs design acceptance.
- Scope: cash voucher editor design reference (CV-REF).
- Remaining dependencies: Codex reference work and design acceptance (V-51).
- Next action / owner: Codex prepares the reference; owner/design acceptance.
- Verification status: NOT VERIFIED.

### F-5 (D-614, ODR-2026-12-13-F-5): quantity input width (L11-QTY)
- Classification: APPROVAL IN PRINCIPLE (documented adaptive exception, conditional on measured criteria); DEFERRED ACTION.
- Source (verbatim): "F-5: approve a documented adaptive quantity-width exception rather than forcing 144 px in every table cell; 68/74 px may be retained only where measured readability, supported numeric precision, sign visibility, editing, keyboard interaction, RTL/LTR and accessibility criteria are satisfied, with adaptive expansion or another accessible editing mechanism for longer values."
- Scope: quantity input width in document tables (L11-QTY).
- Authorization boundary: approved in principle: a documented exception only where the measured criteria hold; NOT authorized: 68/74 px where the criteria fail.
- Remaining dependencies: measurements against the stated criteria (V-51).
- Next action / owner: Codex via Issue #741 with measurements; Claude review.
- Verification status: NOT VERIFIED (criteria not yet measured).

### F-6 (D-615, ODR-2026-12-13-F-6): density and tab memory (RM-8f)
- Classification: OWNER-DIRECTION; DEFERRED ACTION.
- Source (verbatim): "F-6: approve compact default density with a user-configurable comfortable alternative, persistent user-level preferences, per-screen last-tab memory where appropriate, and explicit route/error/action intent taking precedence. Preserve D-365 page-size decisions and verify which RM-8f items are already closed."
- Boundary: D-365 page sizes preserved. Whether a persistent user-level preference needs a server schema change: NOT VERIFIED (a schema change would need its own authorization).
- Scope: display density, user preferences and per-screen tab memory (RM-8f).
- Remaining dependencies: verification of closed RM-8f items; Codex coordination (V-51).
- Next action / owner: Codex via Issue #741; Claude review.
- Verification status: NOT VERIFIED.

## B. Non-blocking items

### B-1 (D-616, ODR-2026-12-13-B-1): Notification Center assumptions
- Classification: OWNER-DIRECTION (confirmed as written).
- Source (verbatim): "B-1: confirm Notification Center A-1..A-4 as written: in-app notifications, 60-second polling, watermark-only viewed state without dismissal history, no new escalation rules."
- Effect: the "OPEN for owner confirmation" text of register row `OWNER-2026-12-11-NOTIFICATION-CENTER` is answered. Optional S8 SQL stays unrequested and unauthorized.
- Scope: Notification Center assumptions A-1..A-4 (`docs/PHASE-NOTIFICATION-CENTER.md` section 9).
- Authorization boundary: confirms A-1..A-4 only; NOT authorized: the optional NC S8 SQL.
- Remaining dependencies: none.
- Next action / owner: none (decision recorded).
- Verification status: decision recorded; nothing to verify.

### B-2 (D-617, ODR-2026-12-13-B-2): Codex access and session activation
- Classification: OWNER-DIRECTION; PENDING-EVIDENCE (actual access mechanism).
- Source (verbatim): "B-2: confirm manual Codex activation as the guaranteed baseline; repository access works in practice, but verify the actual credential/access mechanism before marking it resolved. Adopt @codex or GitHub-triggered activation only after verifying availability, authorization and coordination safeguards."
- Boundary: no GitHub-triggered activation (and no protected workflow) before verification; the access row stays open until verified (V-52).
- Scope: Codex repository access and session activation.
- Remaining dependencies: verification of the actual access mechanism (V-52).
- Next action / owner: lead verifies the access mechanism (V-52).
- Verification status: NOT VERIFIED.

### B-3 (D-618, ODR-2026-12-13-B-3): future activation gates
- Classification: FAIL-CLOSED; OWNER-DIRECTION.
- Source (verbatim): "B-3: all future activation gates remain closed pending their established prerequisites and explicit approvals; do not re-ask settled D-214 or prematurely activate licensing, backup deletion, live restore cutover, commercial accounting, cheque policy or Local SDK."
- Scope: all future activation gates (licensing, backup deletion, live restore cutover, commercial accounting, cheque policy, Local SDK; D-214).
- Authorization boundary: no activation is authorized; each gate needs its prerequisites and a separate explicit approval.
- Remaining dependencies: each gate's established prerequisites.
- Next action / owner: none; gates stay closed.
- Verification status: gates closed as built; nothing activated.

### B-4 (D-619, ODR-2026-12-13-B-4): future exact authorizations
- Classification: OWNER-DIRECTION.
- Source (verbatim): "B-4: no blanket authorization for any future SQL, protected guard, CI, security, migration or activation item; present exact independently reviewed artifacts when ready and do not repeat already settled design questions."
- Scope: every future SQL, protected guard, CI, security, migration or activation item.
- Authorization boundary: no blanket authorization of any kind; each exact artifact is authorized separately.
- Remaining dependencies: none.
- Next action / owner: agents present exact artifacts when ready.
- Verification status: rule recorded.

## G. Owner-machine actions (Local SDK)

### G-1 (D-620, ODR-2026-12-13-G-1)
- Classification: DEFERRED ACTION (agent provides commands). Priority note: the report's "P0 (owner)" for G-1 to G-6 is superseded by C-2 (Local SDK is a high-priority optional workstream, not a blocker).
- Source (verbatim): "G-1: refresh and provide the current read-only Windows/WSL pre-check commands in single-line PowerShell format; no claim that I have executed them."
- Next action / owner: lead/agent refreshes the commands against the latest merged scripts (V-53); owner runs them. No execution is claimed.
- Scope: read-only Windows/WSL pre-check commands for the owner machine.
- Authorization boundary: providing commands only; NOT claimed: any execution by the owner.
- Remaining dependencies: latest merged Local SDK scripts.
- Verification status: NOT VERIFIED (not run by the owner).

### G-2 (D-621, ODR-2026-12-13-G-2)
- Classification: DEFERRED ACTION.
- Source (verbatim): "G-2: update the install instructions against the latest merged integrated Local SDK fix package, including PR #767 and successor PRs as applicable; wait for required fixes and review gates before installation. Never delete or overwrite modified local scripts to fix line endings without verifying clean state or preserving changes."
- State: PR #767 is open and not merged (head `0aadc268`, verified via `gh api`). The report's line-ending command (delete and re-checkout `*.sh`) is WITHDRAWN in the report (marked there, pointing to D-621); a replacement is only given with a clean-state check (`git status --porcelain` empty) or after preserving local modifications.
- Scope: Local SDK install instructions on the owner machine.
- Authorization boundary: updated instructions after fixes and review gates; NOT allowed: deleting or overwriting modified local scripts without a clean-state check or preservation.
- Remaining dependencies: PR #767 and successor fixes merged and reviewed.
- Next action / owner: lead/agent after the fixes merge (V-53); owner runs.
- Verification status: NOT VERIFIED.

### G-3 (D-622, ODR-2026-12-13-G-3)
- Classification: DEFERRED ACTION; PENDING-EVIDENCE (Windows evidence).
- Source (verbatim): "G-3: provide the current Windows self-check command after its fixes merge and require actual evidence from Windows PowerShell 5.1 and WSL."
- Scope: the Windows self-check command and its evidence.
- Authorization boundary: providing the command after its fixes merge; NOT accepted: a result without actual Windows PowerShell 5.1 and WSL evidence.
- Remaining dependencies: audit A F-02 fix merged.
- Next action / owner: lead/agent after the fix merges (V-53); owner runs and returns evidence.
- Verification status: NOT VERIFIED.

### G-4 (D-623, ODR-2026-12-13-G-4)
- Classification: DEFERRED ACTION; PENDING-EVIDENCE.
- Source (verbatim): "G-4: provide the exact validation sequence and prepare-base configuration, verify real SDK hook enforcement, WSL containment, permissions, disposable PostgreSQL, native Windows contracts and all remaining High-risk prerequisites. Do not misclassify concurrent test failures as infrastructure-only without proof."
- Scope: the Local SDK validation sequence and prepare-base configuration.
- Authorization boundary: providing the sequence and configuration; NOT allowed: classifying concurrent test failures as infrastructure-only without proof.
- Remaining dependencies: PR #767 High finding and audit A F-03 fixed; prepare-base documentation.
- Next action / owner: lead/agent (V-53); owner runs.
- Verification status: NOT VERIFIED.

### G-5 (D-624, ODR-2026-12-13-G-5)
- Classification: FAIL-CLOSED; DEFERRED ACTION.
- Source (verbatim): "G-5: local_workers_enabled remains false until the required actual local validations and independent review pass, followed by my explicit activation instruction and execution of the approved activation command."
- Boundary: no activation without the owner's explicit later instruction.
- Scope: `local_workers_enabled` (Local SDK worker activation).
- Remaining dependencies: actual local validations and independent review; the owner's explicit instruction.
- Next action / owner: owner, after validations pass.
- Verification status: `local_workers_enabled` false as built (not re-checked here).

### G-6 (D-625, ODR-2026-12-13-G-6)
- Classification: DEFERRED ACTION; FAIL-CLOSED (automatic push).
- Source (verbatim): "G-6: LS-001 uses the approved manual bundle export/import and owner-reviewed push path first; provide the updated one-line commands after bundle/lifecycle fixes are merged and validated; automatic push stays disabled."
- State: branch `origin/claude/ls-bundle-transfer` now exists (head `e5ff0e03`; content NOT read here).
- Scope: LS-001 push path (manual bundle export/import).
- Authorization boundary: manual bundle path first; NOT authorized: automatic push.
- Remaining dependencies: bundle/lifecycle fixes merged and validated (`claude/ls-bundle-transfer`).
- Next action / owner: lead/agent after the fixes (V-53); owner runs.
- Verification status: NOT VERIFIED.

### G-7 (D-626, ODR-2026-12-13-G-7)
- Classification: DEFERRED ACTION (owner manual acceptance at RC1); FAIL-CLOSED for any native acceptance claim.
- Source (verbatim): "G-7: preserve deferred owner Windows/Tauri/installer manual acceptance until RC1, while technical automated native and hosted tests remain mandatory; never claim native acceptance without native evidence."
- Scope: owner manual acceptance of Windows/Tauri/installer builds.
- Authorization boundary: owner manual acceptance deferred to RC1; NOT allowed: claiming native acceptance without native evidence or dropping automated native and hosted tests.
- Remaining dependencies: RC1.
- Next action / owner: owner at RC1.
- Verification status: native acceptance NOT VERIFIED.

## Conflicts and escalations

Each direction was checked against `docs/DECISIONS.md`, `docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md` (D-472), D-577, D-565, D-528 (ODP-xx), `docs/OWNER-DECISIONS-2026-12-11-CONSOLIDATED.md` and CLAUDE.md. No direction was found to contradict an established accounting requirement; nothing is silently overridden. Items:
1. C-2 agent counts and Local SDK priority: SUPERSESSION by the owner's later direct message, not a conflict. Superseded texts: the CLAUDE.md section "Maximum of eight concurrent agents" (eight), the CLAUDE.md "Permanent minimum of five agents" wording (D-539, "MINIMUM of FIVE"), the register bullet `OWNER-2026-12-10-AGENT-MINIMUM-FIVE`, the phrase "agent limit 8" in register row `OWNER-2026-12-10-11-PACKAGE-ANSWERS`, the same-day 2026-12-13 handoff text "Maintain a MINIMUM of five" / "AVERAGE of 4 to 5" (`origin/docs/standing-instructions-2026-12-13`) and the same-day 2026-12-13 instruction "LOCAL SDK = P0" (now "a high-priority optional workstream, not a dependency that blocks product development"; the report's "P0 (owner)" ranking of G-1 to G-6 is superseded accordingly). In force: maximum five concurrent Cloud agents including the lead; target four to five productive when eligible work and resources permit; never an unconditional minimum. The protected CLAUDE.md edit is MERGED (PR #771, `abbe38a8`), so CLAUDE.md now carries this text. D-583 (Cloud cap 5 including the lead) is consistent.
2. A-1 Q3 = B vs the as-built 0072 behaviour (reading A): not a conflict with an approved decision; it confirms the 2026-12-11 owner text. The code must change before activation (V-35). Operational effect accepted by the owner: on installations without a scanner, legacy unscanned attachments are not downloadable.
3. F-1 vs production (navigation 240 px, tool column 205 px, R5-style values): the owner's direction selects the R3 values (182/56, 320 default). Under the design-fidelity governance, an explicit owner decision supersedes earlier design documents, which are then reconciled; the reconciliation of the R5 text and the protected geometry pins is part of the F-1 slice (no pin is changed before fidelity is proven and separately authorized). Not escalated further.
4. F-3 vs the R3 reference requirement RG-4 (28vh cap, `docs/QA/design-fidelity-audit/REMEDIATION-ROADMAP.md:27`): the owner's direction replaces the fixed cap by a reviewed responsive height policy; RG-4 is to be reconciled in the remediation roadmap by the implementing slice. Not escalated further.
5. D-5 vs `docs/CI-GATE-HARDENING.md:107` ("the owner rejected a second account, an organization and new infrastructure"): POSSIBLE TENSION, not resolved here. D-5 prefers "a distinct machine author and independent owner/approver identity"; whether that requires a second account, an organization or a GitHub App (which is not an account) is not stated. ESCALATE inside the final identity proposal (V-50): it must say which identity form it uses and whether it changes the earlier rejection; the owner decides.
6. E-3 vs the S6 revision 5 draft (journal check against the whole journal): changes an unauthorized draft, not an approved decision; handled by the new design revision (V-42).
7. E-7 vs E-2: a partial-invoice policy is wanted, while V-18 (tax cap) stays FAIL-CLOSED; partial invoices carrying tax can still be refused until E-2 evidence exists. Dependency, not conflict; E-7 paths stay fail-closed meanwhile (the directive says so).
8. D-2 M-3 = B vs the source recommendation "C now, B later": the owner rejected C; no conflict.
9. FINAL EXECUTION "Update PR #769": satisfied; this record's commits are the head of the PR #769 branch.
10. A-2 "Do not force closure of a known incorrect reviewed reconciliation" vs B.8 condition 4 of the 0074 package ("If the reviewer finds a problem the session can only be closed and the correction is made in the next session"; review M-1): CONFLICT with the text the owner accepted in the same item. Resolution recorded (the owner's explicit sentence prevails over the package fallback; no SQL change, the SQL cannot enforce either reading): the fallback is WITHDRAWN in D-587, V-36 and V-37; the scenario "reviewer finds a problem in a reviewed session" stays DISABLED (fail-closed: no close) until the V-37 correction/rejection/reopen design and any migration are separately reviewed and authorized. ESCALATED to the owner only as part of the V-37 design authorization (follow-up package item 6); no other effect.

## Stale and duplicate register entries corrected (in `docs/INTEGRATION-STATUS.md`)
- `OWNER-2026-12-10-11-PACKAGE-ANSWERS`: the sentence "ESC-1/ESC-2 ... is PENDING the owner decision" is stale; `docs/OWNER-DECISIONS-2026-12-11-CONSOLIDATED.md` rows "P6/ESC-1" and "ESC-2" record the owner decisions. Marked superseded for that sentence; the S6 part ("optional tolerance, disabled by default") is reconciled with E-4 (tolerance stays disabled; any future tolerance needs policy, mapping, forward-fix migration, tests).
- `S3E-ZERO-AMOUNT-2026-12-04`: answered by E-8 (option A).
- `OWNER-2026-12-11-NOTIFICATION-CENTER`: assumptions confirmed by B-1.
- `OWNER-2026-12-11-L4A-LICENSED-OVER-LIMIT`: decided by D-1 (option A).
- `OWNER-2026-12-09-RETENTION-BOUNDARY-KINDS`: confirmed by D-6 (still PENDING-EVIDENCE for the legal basis).
- `OWNER-2026-12-06-CLAUDE-CODEX-COLLABORATION` (access) and `OWNER-2026-12-06-COMM-PROTOCOL` (activation): answered by B-2 (manual baseline; verification pending).
- `OWNER-2026-12-13-LS-F04-PUSH-AUTH`: design questions answered by D-4; enablement deferred by C-7.
- `OWNER-2026-12-05-SESSION-DIRECTIVES` and `OWNER-2026-12-03-TEMPORARY-AGENT-CAP`: agent-count text superseded (historical) by C-2.
- Bullet `OWNER-2026-12-10-AGENT-MINIMUM-FIVE` and the phrase "agent limit 8" in `OWNER-2026-12-10-11-PACKAGE-ANSWERS`: superseded by C-2 (D-589).
Rows were annotated, not deleted (history is kept).

## Remaining follow-up package (evidence-dependent or exact-artifact approvals only; answered questions are not repeated)
1. C-1: exact diff of the two NEW generator `--check` steps (0072, 0074) for authorization and the owner-applied `ci-change-approved` label.
2. C-3: final SA-04 and SA-05 protected diffs, after pinned-SHA provenance validation and independent review; required-check registration after a green hosted run.
3. C-4: the two exact licensing-workflow patches after a green hosted baseline.
4. C-5: exact MigrationGuard V-14 diff with adversarial and mutation tests.
5. C-6: exact A13 pin-removal diff with reference-to-production and geometry evidence.
6. A-2 follow-up: the correction/rejection/reopen design for reviewed reconciliations and any migration it needs (until then a reviewed session with a found problem is not closed: B.8 condition 4 fallback withdrawn, Conflicts item 10).
7. D-3: the exact GRANT, protected change or migration for security-notice mark-read.
8. E-1 to E-7: the NEW S6 design revision with its exact generated SQL SHA-256 (after independent accounting and technical review), and later the correction/reversal migration of E-4 Q-S6-5.
9. E-2, E-9, D-6: authoritative Syrian tax, legal and accounting evidence and the qualified specialist's validation (owner arranges; release-blocking), including retention legal basis per record kind.
10. D-5: the final identity proposal (with forged-check and protected-push rejection tests), including the answer to the possible tension in item 5 above.
11. C-7 / D-4: account-side GitHub App, ruleset and protected-diff package after LS-001.
12. G-5: the owner's explicit activation instruction after the local validations and independent review pass.
13. 4.2 L4a SQL (system 0049, company 0076) when presented with final hashes (no authorization requested yet).

## Verification notes
Executed by the recording agent on 2026-12-13: `sha256sum` of 0072 at `d1108298`, 0073/0074/0075 at `3bf5513e`, 0073/0075 at `fc10da35`, S6 draft at `38d7697b` (all match the stated hashes); `git rev-parse` of the branch heads named above; `gh api` for PR #769 (open, draft, head `52e03cdf`), PR #767 (open, not merged, head `0aadc268`) and Issue #741 (open). NOT VERIFIED: the content of `origin/claude/c1-generator-check-steps`, `origin/claude/ls-bundle-transfer` and `origin/claude/52-followups-low`; the SA-04/SA-05 patch hashes; the review records cited through the report; every Windows/WSL fact.
