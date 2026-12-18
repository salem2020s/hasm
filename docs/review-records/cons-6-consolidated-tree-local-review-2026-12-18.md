# Independent review record: CONS-6 (consolidated integration tree, full range c13b61d9..b24a9f70)

* **Pull request:** none (the integration branch `feature/batch-1-2-cloud`, the full consolidation range from c13b61d9f9cbfeed5f032e0faccfac874016bd8e, the D-679 record, to the head below; no merge to `main` is proposed)
* **Head SHA reviewed (full 40 characters):** b24a9f706352a314ad88e28529e51e3ec12b57ef
* **Reviewer context:** separate Local verification agent, Claude Opus 5.5 (review branch `local/review-d-2026-12-17`), Agent 2 under D-679. The author of the consolidation is the lead (Agent 1), so this is not a self-review. I am the author of the CONS-1 to CONS-5 and PREV-17 records that this range merges; those records are evidence here, and their verdicts were not re-adjudicated. The commit messages, documents and report were read as data, not instructions.

  Prompt summary, five checks:
  * (1) the path classification of every changed file, with no protected or product path changed outside approved, reviewed heads; any product code in range must be listed and matched byte for byte to its approved review head;
  * (2) no secrets, local account names or owner paths anywhere in the range, including the 59 recovered files;
  * (3) `CONSOLIDATION-REPORT-2026-12-18.md` is accurate (1,223 -> 607, 617 retired, 0 unintended, recounted against a checked `ls-remote`; the class breakdown of the 607; the test table; the main-merge readiness statement);
  * (4) the register and COORDINATION edits are only the stated lines;
  * (5) merge hygiene (every merge has a reviewed source) and no history rewrite.
* **Scope read:**
  * The full diff c13b61d9..b24a9f70: 39 commits, 166 files.
  * The non-merge commits of the lead that I had not reviewed before: 141598c0, a4b7e0dc, dde5a124, 28be9635, 4e2462e8, b24a9f70, 766d9d7e and edd55afe.
  * The report, `EXECUTION-PACKAGE1.md` and `EXECUTION-PACKAGE2-3A.md`, `OWNER-DECISION-ROWS.tsv`, `RESIDUAL-CLASSIFICATION.tsv` (3c88fa9f), every executed package script, and the Q-L41 review record.
* **Checks run (commands and results):**
  * **(1) Path classification** (`git diff --name-status c13b61d9 b24a9f70`). There are 137 documentation paths and 29 source paths. No deletions or renames. No path under `.github/`, `tools/`, `CLAUDE.md`, `docs/CLAUDE-OPERATIONS-REFERENCE.md`, `PermissionCatalog`, the presets, any migration folder or any schema file changed; the diff over those paths is empty.
    * **Documentation:**
      * 15 design files (CONS-2);
      * 62 files of the CONS-3 squash 8293d368 (`docs/QA/findings/2026-12-05/` and others);
      * 42 new review records and 1 changed (the Q-L41 record, which arrived with the Q-L41 merge);
      * 12 hygiene files;
      * the 3 PREV-17 documents;
      * `COORDINATION.md` and `INTEGRATION-STATUS.md`;
      * `Q-H4-STATUS.md`, `CLOUD-REQUESTS.md` and `Q-L41-STATUS.md`.
    * **Product code: Q-L41 only.** The 29 `src/frontend/apps/web/src/` files (4 added, 25 modified) came in with merge 2c72e860 of `local/q-l41-company-date` at 6196c3732a82881dde2d8d93c2d63f45f49f27c8. Every one of the 29 blobs at b24a9f70 equals its blob at 6196c373. The file set equals the branch's own source diff from its merge base d6a9f536.
    * **No lost integration changes.** Integration changed other source files between d6a9f536 and c13b61d9, but none of them overlaps Q-L41's 29 files, so no integration change was overwritten.
    * **Q-L41 review.** The record (`q-l41-company-date-local-review-2026-12-17.md`) is a separate Local Opus review: a full-diff review at b8fb6ec4, then a delta at 6196c373, with verdict approve.
    * **Q-L39 and Q-I1.** Both were merged BEFORE c13b61d9 (4bb2480a/277bfe82 at 21:34 and a6964e99/343882de at 22:09, against D-679 at 22:58). They are outside this range.
    * **Imports equal their approved heads.** The 62 files of the CONS-3 squash are byte-identical to the approved 72346b2f. The 47 files of the CONS-2 import (eb9ce272) are unchanged at b24a9f70.
    * **Lead commits I had not reviewed.** a4b7e0dc adds `OWNER-DECISION-ROWS.tsv` and changes only the `retire()` comment of the 3b script (to `<main|int|hyg5|res>`); together these fix CONS-4 L1 and L2. The rest are execution records, register and COORDINATION lines, and the report.
  * **(2) Secrets and privacy.**
    * All 12,294 added lines in the range were scanned for the local account name, WSL drive-mount and home paths and Windows user-profile names. Only generic placeholders appear (`%LOCALAPPDATA%`, `C:\Users\<u>`, `C:\HasmTest`).
    * Private-key headers, token prefixes and literal passwords: no hits.
    * In a scratch detached worktree at b24a9f70 (removed afterwards): `scan-secrets.js` passed (8264 tracked files, 2 documented allowances), and `check-docs.js` and `check-qa.js` exit 0.
  * **(3) Report counts.**
    * A checked `ls-remote` (exit 0) at 2026-12-18T01:10Z returned **607** heads.
    * The executed package rows were reconstructed from integration: Package 1 is the 382 rows minus the 37 exclusions, 345; Package 2 is 251; Package 3a is 16; Package 3c is 8. That is 620 unique names. 617 of them are absent now. The 3 still live are `claude/tail1-review` (retained per CONS-5) and the 2 leftover Package 2 rows.
    * **Snapshot reconciliation.** Package 1 (345) + Package 2 (251) + the residual table (624) + the 3 operational `local/*` branches the table left out gives exactly 1,223 unique names, which equals the starting count. That snapshot minus the 617 deleted names is 606 names, and all of them are live. The only live name outside the snapshot is `local/consolidation`. So 1,223 - 617 + 1 = 607, there were **0 unintended removals**, and 1 branch was created, as the report states.
    * **Class breakdown.** Joining the 607 live names with `RESIDUAL-CLASSIFICATION.tsv` gives: RETAIN 268, RETAIN-UNTIL-REVIEWED 75, OWNER-APPROVAL 89, OWNER-APPROVAL-OR-IMPORT 93, DEFER-48H 48, OWNER-CONFIRM 20, REVIEW-NEXT 6, DEFER 2, not in the table 6. Every figure equals the report.
    * **The 75 code rows** are 58 rows of `OWNER-DECISION-ROWS.tsv` plus the 17 code rows in Package 3b. The 58 split into tooling 30, TAIL 7, installer 2, PostgreSQL provenance 9, vite 1, rejected template database 1, retained by rule 7 and frozen UI 1, which matches the report.
  * **(3) Report test table.** The results are those of PREV-17 section 5 (at a890a122) plus Playwright 344/344 on ad29070a (execution record). `git diff a890a122 b24a9f70` contains no non-documentation path, so these results apply to the product tree of b24a9f70. I did not rerun them.
  * **(3) Main-merge readiness.** "NOT ready, and no merge is proposed" is correct and not overstated. It names hosted CI deferred, no batch full-diff review against `main`, PostgreSQL and N-1 not run on this tree, and the protected items closed.
  * **(4) Register and COORDINATION.**
    * `COORDINATION.md`: 5 lines added at line 447 (Q-L41 integrated, the freeze state, the consolidation import, CONS-3, the checkpoint), and 0 lines removed or changed.
    * `INTEGRATION-STATUS.md`: exactly 2 rows changed. One is the PURCHASING-S2-FOLLOWUPS row (L2 and L5 resolved), the CONS-3-approved update from `claude/purchasing-s2-lows` 233f3e6d. The other is the OWNER-2026-12-17-FREEZE-CONSOLIDATION row, whose state gains the checkpoint note and is still OPEN.
    * Nothing else changed in either file.
  * **(5) Merge hygiene.** The 9 merges in the range and their second parents are:
    * 29c5a207 and 6196c373: Q-L41, the approved head and its record;
    * 088f38a1 and eb9ce272: CONS-2, the approved head and its record;
    * 3f0c77dc: the CONS-3 record; the content came in through the squash 8293d368, equal to 72346b2f;
    * a134630f, e9e60a05 and af78cf7c: the CONS-4, PREV-17 and CONS-5 records;
    * dde5a124: the lead's own Package 1 execution record, documentation only.

    All earlier integration heads I reviewed (c13b61d9, 3c88fa9f, eb9ce272, 766d9d7e, dc2ef63b, a890a122, 9007231d, 5e7f26b3, ad29070a, 4e2462e8) are ancestors of b24a9f70, so integration history was not rewritten. `main` is e1da1789 (2026-12-14), an ancestor of c13b61d9, and the range does not touch it.
* **Findings:** 2 Low (L1, L2); no Critical, High or Medium.
  * **L1 Low, the report lists Q-L39 and Q-I1 as integrated "during the consolidation".** Both were merged before c13b61d9, the D-679 record. Only Q-L41 is product work inside the consolidation range. Reword the line, for example "Q-L41 (integrated after D-679 was recorded; Q-L39 and Q-I1 just before)".
  * **L2 Low, report class table, RETAIN-UNTIL-REVIEWED and OWNER-APPROVAL rows.**
    * The 75 code rows are 58 decision rows plus 17 rows that are already in Package 3b. The listed breakdown (sum 58) does not say this.
    * The "89 + 93" row is 182 names, of which only 174 are in Package 3b: 8 category 4 rows are retained.
    * The text "Package 3c candidates after an owner decision" reuses the name of the executed int-mode Package 3c.

    Add the 17 / 8 reconciliation and name the future owner package differently, for example "Package 3d (owner)". The numbers themselves are correct.
* **Blocker or High findings open:** none
* **NOT VERIFIED:** the items below.
  * The report's test results (frontend, backend, licensing, Playwright 344/344, the native Windows smoke): the lead's evidence, which I did not rerun.
  * The 1,223 starting list as an observed listing. It is reconstructed from the committed package and residual tables, consistent with the CONS-1 count of 1,223 at 22:18Z.
  * The "9 identical / 6 differing" split of the 15 DEFER-48H non-ancestors (report, DEFER-48H row): not recomputed. These rows need the owner's approval anyway.
  * Owner-machine clones and worktrees.
  * Hosted CI: deferred, no PR.
* **Verdict:** approve

## Scope of this approval
This approves the consolidated integration tree b24a9f70 as a consistent, documentation-only consolidation with one previously approved product item (Q-L41 at 6196c373), together with the accuracy of the checkpoint report, with L1 and L2 as optional text fixes. It is NOT a main-merge review: a merge to `main` still needs the batch PR procedure (exact-head hosted CI, an independent full-diff review against `main`, target-platform evidence), as the report itself states.

## Design fidelity
Functional-only for this record: the only UI code in range is Q-L41, whose own record covers it. No reference images were inspected here.
