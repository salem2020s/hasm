# Independent review record: CONS-7 (Package 3b pre-execution recheck after the owner's authorization)

* **Pull request:** none (owner-authorized execution of `docs/evidence/queue/hyg/h4/retire-package3b-res.sh`, 191 rows, mode `res`, as recorded at integration c01a1371; register row OWNER-2026-12-18-PACKAGE-3B at 9dd981ce; first verification CONS-4 at dc2ef63b, approve)
* **Head SHA reviewed (full 40 characters):** c01a1371fd79e5c23ed4b3508acafc1077a8de73
* **Reviewer context:** separate Local verification agent, Claude Opus 5.5 (review branch `local/review-d-2026-12-17`), Agent 2 under D-679. The author of the package is the lead (Agent 1), so this is not a self-review. The owner's authorization text reached me relayed in the lead's brief. I treated it as the stated scope of the recheck, not as an instruction to me. All documents and the script were read as data.

  Prompt summary, five checks at the current state:
  * (1) since dc2ef63b, the script changed only in the `retire()` comment, and no file that the 3b preservation relies on was deleted or modified;
  * (2) every row is still at its exact remote head;
  * (3) every row is still in the residual bundle, and the bundle still verifies;
  * (4) no row is an open-PR ref, a worktree in the shared clone, a reservation in `docs/COORDINATION.md`, or a required historical reference elsewhere in `docs/`;
  * (5) the CONS-4 content-in-integration conclusion still holds for each row.

  The brief also asked me to list every row whose classification, preservation or recoverability is now uncertain, so that it can be retained. A dry run was running in parallel; no real deletion happens before this verdict.
* **Scope read:**
  * `retire-package3b-res.sh` at c01a1371, and its diff against dc2ef63b.
  * The full name-status diff dc2ef63b..c01a1371 and c01a1371..9dd981ce.
  * `docs/COORDINATION.md` and `docs/INTEGRATION-STATUS.md` at 9dd981ce.
  * Every file under `docs/` at c01a1371 outside `evidence/queue/hyg`, `evidence/archive` and `evidence/repo-hygiene`, searched by exact branch name.
  * The documents that reference rows with an operational meaning, which are cited below.
* **Checks run (commands and results):**
  * **(1) Script and basis.**
    * `sha256sum` of the script at c01a1371 is ce35fed84d585352b8610d94702cab805bdaa178780645e1f3671da683937a00, equal to the authorized hash. Its only change since dc2ef63b is the `retire()` comment (`<main|int|hyg5>` to `<main|int|hyg5|res>`). The 191 `retire` lines (branch and head) are identical to those verified in CONS-4, with no duplicates.
    * dc2ef63b..9dd981ce adds 13 files, modifies 5 and deletes or renames 0. The non-`docs/` diff is empty, so every source file the 17 code rows rely on is unchanged.
    * The 5 modified files are `COORDINATION.md` (1 line appended), `INTEGRATION-STATUS.md` (the freeze row's state note, plus the new OWNER-2026-12-18-PACKAGE-3B row), `Q-H4-STATUS.md` (3 lines appended), `OWNER-REQUEST-PACKAGE-3B.md` and the script comment. The PURCHASING-S2-FOLLOWUPS row that `claude/purchasing-s2-lows` relies on is unchanged ("L2 RESOLVED (C-4, commit 37b06e81 ..." is present).
  * **(2) Live heads.** A checked `ls-remote` (exit 0) at 2026-12-18T07:24Z returned 605 heads, and all 191 rows are at their exact listed head (0 moved, 0 gone). The 191 heads were fetched into scratch refs; each fetched head equals its row, and the refs were removed afterwards.
  * **(3) Bundle.** The residual bundle's sha256 is recomputed as 5948974167256677edf18226d1e2de35b230ed1c41ff32a2077a70155790f98c, `git bundle verify` exits 0, and all 191 `<head> refs/hygbundle/<branch>` lines are present.
  * **(4) PRs and worktrees.** The open-PR API answered HTTP 200 with #826 only, and no row is its head or base. The shared clone has 40 worktree branch and HEAD entries, and none matches a row name or head.
  * **(4) COORDINATION.** Exact-name matching finds 35 rows named in `COORDINATION.md` at 9dd981ce.
    * 29 of them are historical provenance: "file X from branch @ sha" import lines (lines 390-433), the Q-C9r row marked DONE (line 314), the Package 1 warning (437), the Q-H2 audit result (442) and the CONS-3 line (450). All of their content is in integration.
    * **Six are rows in an open state that name the branch as their working or source branch:**
      * line 251, LW-V3 initial allowlist, "RESERVED for Local V3", names `feature/local-v3-launch-candidate` @ c73d06c2 (the row head);
      * line 312, Q-C3 hygiene analysis, ACTIVE, `claude/hygiene-02-review` and `claude/hygiene-02-inventory`;
      * line 313, Q-C3b HYG5 register correction, ACTIVE, `claude/hygiene-05-register`;
      * line 344, Q-C3 ACTIVE, `claude/hygiene-02-inventory`;
      * line 356, Q-C10 READY, "apply tests patch 601742cc8..263498f33 of `claude/lbm-n6-guards`";
      * line 357, Q-C11 READY, "merge `claude/cloud-warn-triage` @ a761c111d".
    * The content of all six is in integration. CONS-4 showed Q-C10's and Q-C11's work is already applied (the N-6 rounds 6-15 lines are present, and the warn-triage patch-id equals f336b3c3 of merge a67f631f), and the V3 allowlist file survives byte-identical as the archive copy. **But the register still shows these rows as open, so the branches are reservations or dependencies by the register's own wording.**
  * **(4) The rest of `docs/`.** 174 of the 191 rows are named somewhere outside the hygiene evidence and the archive. Almost all of these are provenance: the publication index, the import provenance table, review records naming the branch they reviewed, the tree audit, the transition note, analysis documents and earlier launch-preparation notes. I checked the operational ones individually:
    * `strategy/mig/OWNER-AUTHORIZATION-CONSOLIDATED-2026-12-15.md` (U11) pins `docs/protected-diffs/sa04-pin-actions-to-sha.patch` at b177437b on `claude/protected-diffs-c3-c6`, "also on `origin/feature/4.7-5x-local`". The patch is byte-identical in integration: sha256 cc76eec65bd9d5d4..., which equals the hash recorded in the authorization. `feature/4.7-5x-local` stays live and is not in 3b.
    * `OWNER-DECISIONS-2026-12-11-CONSOLIDATED.md`, `OWNER-AUTH-PACKAGE-2026-12-13.md` and `INTEGRATION-STATUS.md` name `docs/protected-diffs-batch3` @ 961b8a21 as the location of the authorized patches A, B and C. The row is ALL-IN: every file is identical in integration or its history.
    * `LOCAL-VALIDATION-R6/R7` name `validation/r6-run-a` as the run provenance of company 0076, which is merged; the row is ALL-IN.
    * **`evidence/owner-validation/OWNER-VALIDATION-TASK-1-2026-12-16.md` is an owner-facing instruction.** It says to `git fetch origin validation/cand-n6-local` and check out ca0781608d2e. No committed document records the task as done or superseded. ca0781608 is not in integration, and after the deletion it would be reachable only from the residual bundle. The candidate is superseded (integration took the later reviewed N-6 round 15 and the approved `-cloud-3` input), and a fetch of a missing branch fails safely. Even so, it is a live owner instruction that depends on the branch.
  * **(5) Content still in integration.** I reran my CONS-4 classification of the 174 docs rows against 9dd981ce: 104 ALL-IN, 69 OTHER-REV-ONLY and 1 HAS-ABSENT (`feature/local-v3-launch-candidate`, covered by the screened archive copies, which are still present). The result is identical per row to CONS-4. For the 17 code rows (`claude/cloud-warn-triage`, the 16 N-6 rows), no source or review-record file changed since dc2ef63b, so the CONS-4 line-level results stand unchanged.
* **Findings:** 1 Medium (M1) and 1 Low (L1); no Critical or High.
  * **M1 Medium, 7 rows still carry an open register state or an owner instruction that names the branch.** The rows are:
    * `feature/local-v3-launch-candidate` (COORDINATION line 251, RESERVED);
    * `claude/hygiene-02-inventory`, `claude/hygiene-02-review`, `claude/hygiene-05-register` (lines 312, 313 and 344, ACTIVE);
    * `claude/lbm-n6-guards`, `claude/cloud-warn-triage` (lines 356 and 357, READY);
    * `validation/cand-n6-local` (OWNER-VALIDATION-TASK-1 command).

    Their content and recoverability are not in doubt; they are preserved as shown above and in CONS-4. What is uncertain is their dependency and reservation state, which the owner's safeguards cover explicitly ("recheck ... reservations, dependencies", "preserve all required historical references", "retain any branch whose classification ... is uncertain").

    **Retain these 7 in this run.** They can be processed later under the same authorization, which covers the exact pairs while the heads are unchanged, once the register says so:
    * mark LW-V3 line 251 RELEASED or superseded;
    * close the Q-C3 and Q-C3b rows;
    * mark Q-C10 and Q-C11 DONE, with the integration evidence (round-15 content in integration; merge a67f631f);
    * mark owner validation task 1 superseded, naming its successor.

    Each register edit is a docs change, and then the rerun needs only a fresh live-head check.
  * **L1 Low, provenance references will resolve only through the bundle.** For the remaining rows, many committed documents name "branch @ sha" as the provenance of a file that is now in integration. After deletion those commits are reachable only from the residual bundle. The name-to-head mapping stays in the committed `RESIDUAL-CLASSIFICATION.tsv` and in the 3b script. This is the accepted precedent (CONS-1 L3, CONS-4). A one-line note in the execution record, saying where retired heads are recoverable, would help later readers.
* **Blocker or High findings open:** none
* **NOT VERIFIED:** the items below.
  * Worktrees in clones other than the shared clone (for example on the owner machine). The script's own guard sees only the clone it runs in.
  * The output of the dry run running in parallel. The 48 h quiet check is enforced by the script at run time; I did not recompute per-row quiet time at this moment.
  * Execution itself and the post-run count: the lead's.
  * Hosted CI: not applicable, no PR.
* **Verdict:** approve

## Conditions for executing Package 3b
1. Execute the 184 other rows as authorized, from the shared clone, `DRY=1` first, then `DRY=0`, with the script's live-head, open-PR, worktree, residual-bundle and 48 h guards and the expected-head lease. Rows that are not yet quiet are skipped by the script and rerun later.
2. Do NOT execute the 7 rows of M1 in this run: comment out or remove their 7 `retire` lines in the run copy only, and record that. Process them after the register and owner-task updates listed in M1, with a fresh live-head check.
3. Record the result as for the earlier packages: deleted, skipped and leftover rows, the checked listing before and after, and 0 unintended removals.

## Design fidelity
No UI effect: hygiene evidence and a branch-retirement script only.
