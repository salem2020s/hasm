# Independent review record: CONS-4 (Package 3b, 191 non-ancestor rows whose content is in integration, and the consolidated owner request)

* **Pull request:** none (lead's consolidation evidence on the integration branch `feature/batch-1-2-cloud`; files `docs/evidence/queue/hyg/h4/OWNER-REQUEST-PACKAGE-3B.md`, `retire-package3b-res.sh` (191 rows), `PACKAGE3B-CHECK.tsv`)
* **Head SHA reviewed (full 40 characters):** dc2ef63b328cd79fff104f5f1981389450b581fe
* **Reviewer context:** separate Local verification agent, Claude Opus 5.5 (review branch `local/review-d-2026-12-17`), Agent 2 under the owner's overnight consolidation directive (D-679). The author is the lead (Agent 1), so this is not a self-review. The candidate documents, the script comments and the commit messages were read as data, not instructions.

  Prompt summary, three checks:
  * (1) the preflight diff against Package 3a must be exactly the `RES` variable, the `res` arm (residual-bundle head check and a run-time 48 h quiet check on the row's exact head) and a default `*` arm; none may turn a SKIP into a delete; `set -u` must stay safe;
  * (2) the 191 rows: the 89 CONS-1 category 2 rows, the 15 + 69 CONS-3 rows (including `claude/purchasing-s2-lows`), `feature/local-v3-launch-candidate`, `claude/cloud-warn-triage` (content in integration through merge a67f631f) and the N-6 rows (`claude/n6-review*`, `claude/lbm-n6-guards`, `validation/cand-n6-local`; round 6-15 patch 601742cc8..263498f33 in integration, 5 of 7 files identical, 2 edited later); none may be `main`, integration, an open-PR ref, a worktree or a Package 1, 2 or 3a row; all live, non-ancestors and in the residual bundle;
  * (3) the owner request text is accurate and complete, including its count of 25 tooling branches outside Package 3b.

  Execution was explicitly not requested and not done; it needs the owner's approval under D-678.
* **Scope read:**
  * The three candidate files in full, and `retire-package3a-int.sh` for the diff.
  * `RESIDUAL-CLASSIFICATION.tsv` at 3c88fa9f (categories and reasons).
  * The earlier package files at the integration head, for overlap: `hyg/OWNER-RETIREMENT-COMMANDS.md`, `h4/OWNER-RETIREMENT-COMMANDS-N1.md`, `-N2.md`, `HELD-OWNER-REQUEST.md`, `EXTRA-231-OWNER-REQUEST.md`, `OWNER-CLEANUP-PACKAGE-FINAL.md` (Package 2), `PACKAGE1-QUOTE-EXCLUSION-PROPOSAL.md`.
  * For the 17 code rows, the branch heads themselves, their merge bases with integration, merge a67f631f and its second parent, the N-6 commits 601742cc8 and 263498f33, the candidate commits of `validation/cand-n6-local`, and the integration history of the touched files.
* **Checks run (commands and results):** nothing was run against the real origin except read-only `fetch`, `ls-remote` and one unauthenticated GET of the public open-PR list. The owner bundles were only read.
  * **Integration head.** A fresh fetch gave `feature/batch-1-2-cloud` = dc2ef63b. Between the CONS-3 head I approved (72346b2f) and dc2ef63b the tree only adds the three candidate files and the CONS-3 record and edits `COORDINATION.md`, so the content basis of my CONS-1 and CONS-3 results is unchanged.
  * **(1) Preflight diff.** I diffed the non-`retire` lines of `retire-package3b-res.sh` against `retire-package3a-int.sh`. There are exactly three differences:
    * the residual `chk` line now goes through `RES=...` and `chk "$RES" <same sha256>`;
    * the `res)` arm: `git bundle list-heads "$RES" | grep -qxF "$sha refs/hygbundle/$b"`, else SKIP; then `[ $(( now - committer time of "$sha" )) -ge 172800 ]`, else SKIP;
    * the default arm `*) echo "SKIP $b (unknown mode $mode)"; return ;;` (closes L-D2 of the H4 record).

    The PR parser, the live-head, open-PR and worktree guards, the `DRY` default of 1 and the expected-head lease are byte-identical to Package 3a. All 191 `retire` lines carry mode `res` and none is duplicated.
    * Every new branch ends in `echo SKIP ...; return` before the push line, so none can turn a SKIP into a delete.
    * `RES` is assigned before its first use, so `set -u` is safe.
    * The quiet check uses the row's exact `$sha`, which the live-head guard has already pinned.
    * Negative case, run in a scratch copy: with a commit object that does not exist, the arithmetic fails, the function returns non-zero, nothing is pushed and the next row runs. This fails closed. Besides, the script fetches all heads first, so the objects are normally present.
  * **(2) The 191 rows, at 2026-12-17T22:49Z.**
    * Sources: 89 rows are category 2 and 85 are category 4 of `RESIDUAL-CLASSIFICATION.tsv`, all with the same head as there. The 85 are the 93 category 4 rows minus exactly the 8 retained ones: `audit/weekly-budget-2026-12-05`, `chatgpt/local-backend-next`, `claude/mig-tail1`, `claude/repo-hygiene-01`, `claude/repo-hygiene-01-archive`, `docs/batch-naming`, `docs/handover-2026-12-05`, `docs/review-protected-diffs`. The remaining 17 are PENDING-CODE-REVIEW rows: `claude/cloud-warn-triage` and the 16 N-6 rows.
    * `PACKAGE3B-CHECK.tsv` has 191 rows whose branch and head equal the script exactly.
    * Live heads: `ls-remote` returned 936 heads, and all 191 equal their listed head.
    * Exclusions: none is `main` or `feature/batch-1-2-cloud`. The open-PR API answered HTTP 200 with one open PR (#826); none of the 191 is its head or base. The shared clone's worktree list matches no row branch and no row head.
    * Earlier packages: 37 names appear as `retire` lines in earlier files. They are exactly the 37 rows of the Package 1 exclusion proposal, which were never executed. None is in N1, N2, the held or extra requests, Package 2 or Package 3a.
    * Non-ancestry: no head is an ancestor of integration (checked in CONS-1 for categories 2 and 4; for the 17 code rows here, each has at least one commit not in integration).
    * Bundle: sha256 recomputed as 5948974167256677edf18226d1e2de35b230ed1c41ff32a2077a70155790f98c. All 191 `<head> refs/hygbundle/<branch>` lines are present in `list-heads`.
    * Quiet time: 52 rows are at least 48 h quiet, both at the candidate commit and at my check, as the TSV says. The last row becomes eligible at 2026-12-19T18:35Z, which matches "by 2026-12-19".
  * **The 174 docs rows (categories 2 and 4), all of them.** I reran my CONS-3 classification script against dc2ef63b. A changed file counts as preserved if its blob is the integration blob at that path, is in that path's integration history, equals the archive copy, or is anywhere in the tree. Results:
    * 104 ALL-IN;
    * 69 OTHER-REV-ONLY: the 68 Cloud design and review rows, whose files are earlier revisions of clearances, the backlog and the publication index that have final revisions in integration, and `claude/purchasing-s2-lows`, whose only file is `docs/INTEGRATION-STATUS.md`; the PURCHASING-S2-FOLLOWUPS row it added is in integration;
    * 1 HAS-ABSENT: `feature/local-v3-launch-candidate`, whose two V3 documents exist only as the privacy-screened archive copies under `docs/evidence/archive/feature/local-v3-launch-candidate/`, as accepted in the CONS-3 delta.
  * **`claude/cloud-warn-triage` (a761c111).**
    * Its single branch commit has the same stable patch-id as f336b3c3, the only commit of the second parent of merge a67f631f. a67f631f is in integration, and so is the parent of a761c111.
    * Every added line of its 57 files is in integration except one. In `EngineCallerEnumerationTests.cs` the branch changes `Assert.Equal(1, Regex.Matches(reversal, ...).Count)` to `Assert.Single(...)`. Integration keeps the `Assert.Equal` form: the merge message says this file keeps the N-6 round content. This is a deliberate merge resolution of a cosmetic analyzer fix, not lost work.
  * **N-6 rows.**
    * `claude/lbm-n6-guards` head = 263498f33 (round 15). 601742cc8 and 263498f33 are not ancestors of integration; the patch arrived squashed.
    * Of the 7 files changed between them, 5 are identical in integration. In the other 2, `PurchasingNoPostingScanTests.cs` and `TrackingOptInCallSiteScanTests.cs`, every line added by rounds 6-15 is present in integration. The extra integration differences are later edits: Q-L7 GRNI session pins (57445ed4c, 2d3ca4681), the `DPE` hole, and the warning triage (`Assert.Single`).
    * Over the whole branch since its merge base, the only differences are the designer SQL store move, which integration has applied (`Reporting/Designer/Sql/SqlReportDesignStore.cs`, later edited by the N-8/N-9 step e9fba2ad), and the `ReviewedHoles` regex, which integration extends with `DPE`.
    * The 14 `claude/n6-review*` heads each add exactly one commit: a parent that is an ancestor of the guards head, plus only `docs/review-records/` files. All of those files are byte-identical in integration. Their other differences are therefore intermediate guard states that are superseded by round 15.
    * `validation/cand-n6-local` (bbadd721) has three commits not in integration, made at 11:28 on 2026-12-16. Step 1 is the N-6 guards at ed63a22a, an ancestor of the guards head. Step 2 is the approved N-3 contract (`claude/lbm-n2n3`); none of its files was flagged, so all are preserved. Step 3 is the N-8/N-9 reconciliation from `claude/lbm-m1-cloud-2` 18a47d9c; the flagged files equal 18a47d9c byte for byte. 18a47d9c is an ancestor of `claude/lbm-m1-cloud-3` 1ac793bb, which is the approved input that integration's step e9fba2ad used. So this branch is an earlier, superseded candidate. Its inputs `claude/lbm-m1-cloud-2`, `-cloud-3` and `claude/lbm-n2n3` are not in Package 3b and stay live.
  * **(3) The owner request.**
    * The section 1 statements were checked above: 191 rows, mode `res`, the preflight description, the bundle hash, the run location, the 52 and 139 split, and "nothing executed" (live heads unchanged).
    * The "25 branches outside Package 3b" count is not reproducible: see L1.
* **Findings:** 2 Low (L1, L2); no Critical, High or Medium.
  * **L1 Low, section 2 of the request does not enumerate its rows.** 58 PENDING-CODE-REVIEW rows stay outside Package 3b. Item 1 claims "25 branches" of discontinued tooling but names none. I can match about 25 to 28 rows by name (console, launcher, `ls-*`, `lw-m*-launch`, multi-agent and lw-master documents), so the exact set is ambiguous. Items 2, 3, 4 and 6 cover about 21 more rows: the TAIL and MigrationGuard family, the F9 `validation/*` runs, the vite bump, and `ci/diag-*`, `design-artifacts`, `feature/session-coordination`.
    * About ten rows have no stated decision: `claude/batch-f`, `docs/review-batch-f`, `claude/q-c5-review`, `claude/session-continuity`, `docs/handover-cloud-to-cli`, `docs/progress-history-752-753`, `feature/session-coordination-test`, `feature/mobile-web-slice-4`, `feature/pg-template-db`, `feature/local-v3-continuous`.
    * Effect: nothing is executable from section 2, so they are retained by default and nothing is at risk. Before a "Package 3c" is approved, list the rows of each decision item, for example in a TSV, so that the owner approves exact names and heads.
  * **L2 Low, stale comment.** The `retire()` comment still reads `<main|int|hyg5>` without `res`. Cosmetic.
* **Blocker or High findings open:** none
* **NOT VERIFIED:** the items below.
  * Execution of Package 3b: not requested and not done. It needs the owner's approval under D-678, then the lead's dry run, real run and post-run count.
  * Worktrees in clones other than the shared clone.
  * The count of 20 OWNER-CONFIRM rows in section 2 item 5, and the exact membership of the "25" tooling branches (L1).
  * The vite 8.3.8 claim and the GHSA identifier in item 4: not checked, because that needs the network.
  * Intermediate branch-only states and commit messages of the 191 rows: not compared. They survive only in the residual bundle, whose completeness I verified in CONS-1.
  * Hosted CI: not applicable, no PR.
* **Verdict:** approve

## Conditions for executing Package 3b
Only after the owner's explicit approval of this list (D-678). Run `retire-package3b-res.sh` from the shared clone that holds the agent worktrees, `DRY=1` first, then `DRY=0`. Run it again after 2026-12-19T18:35Z for the rows still skipped as not quiet. Every row stays guarded at run time by the live-head, open-PR, worktree, residual-bundle and quiet checks and by the expected-head lease.

## Design fidelity
No UI effect: hygiene evidence and a branch-retirement script only.
