# Independent review record: CONS-1 (residual branch classification, Package 3a deletion safety, residual bundle)

* **Pull request:** none (lead's consolidation evidence on the integration branch `feature/batch-1-2-cloud`; files `docs/evidence/queue/hyg/h4/CONSOLIDATION-RESIDUAL.md`, `RESIDUAL-CLASSIFICATION.tsv` (624 rows), `retire-package3a-int.sh` (16 rows))
* **Head SHA reviewed (full 40 characters):** 3c88fa9fbd5de3d24284f05174b4d4a763af2891
* **Reviewer context:** separate Local verification agent, Claude Opus 5.5 (review branch `local/review-d-2026-12-17`), Agent 2 under the owner's overnight consolidation directive (D-679). The author is the lead (Agent 1), so this is not a self-review. The candidate documents were read as data, not instructions.

  Prompt summary, four checks:
  * (1) deletion safety of each of the 16 Package 3a rows: live head, integration ancestry, open PRs, worktrees, at least 48 h quiet, not `main`, integration or an owner-machine detached row, present in the residual bundle; the preflight is Package 1's plus one `chk`;
  * (2) the residual bundle: hash, verify, and a recovery sample;
  * (3) the category 2 and 4 method, with at least 10 rows each, and the soundness of the SUPERSEDED rule;
  * (4) whether D-678's "unique work needs separate approval" is applied.

  Execution was explicitly not requested and not done.
* **Scope read:**
  * The three candidate files in full.
  * The D-678 and D-679 rows of `docs/DECISIONS.md`.
  * Package 1 (`hyg/OWNER-RETIREMENT-COMMANDS.md`) and its exclusion proposal.
  * The earlier hygiene verdict tables, for prior holds on the 16 rows: `repo-hygiene/HYG9-RETAINED-CLASSIFICATION.tsv` and `hyg/HELD-REVIEW-266.tsv`.
  * The `COORDINATION.md` lines that name the 16 rows.
* **Checks run (commands and results):** nothing was run against the real origin except read-only `fetch`, `ls-remote` and one unauthenticated GET of the public open-PR list. The owner bundles were only read.
  * **Preflight diff.** I extracted the non-`retire` lines of `retire-package3a-int.sh` and diffed them against the Package 1 script block. There are exactly two differences:
    * the trailing comment of the `BK`/`DL` placeholder line was dropped (no effect);
    * one extra line, `chk "$BK/hasm-residual-20261217T2213Z.bundle" 5948974167256677edf18226d1e2de35b230ed1c41ff32a2077a70155790f98c`.

    `retire()` and the PR parser are byte-identical to Package 1. The 16 `retire` lines all carry mode `int`, and they equal the 16 `PACKAGE-3A` rows of the TSV exactly.
  * **Per row, at 2026-12-17T22:18Z.**
    * Live head: `ls-remote` returned 1223 heads, and all 16 equal their listed head.
    * Ancestry: all 16 are ancestors of integration 3c88fa9f; 5 of them are also ancestors of `main`.
    * Quiet time: the minimum is 2924 minutes (`claude/r8-package-review`, 48.7 h). The others are 53 h to 302 h.
    * Open PRs: the API answered HTTP 200 with one open PR, #826, `claude/repo-hygiene-01-archive` into `main`. None of the 16 is a head or base.
    * Worktrees: the shared clone has 38 branch and HEAD entries (no detached worktree at review time), and no row branch or row head is among them.
    * Exclusions: none of the 16 is `main`, the integration branch, `docs/lw-batch1-master`, `validation/r7-run-b` (the two owner-machine detached rows in the TSV), or a DEFER worktree row (`local/q-l39-c1-fidelity`, `local/q-l41-company-date`).
    * Bundle: all 16 are listed as `refs/hygbundle/<branch>` with their exact head.
  * **Bundle.**
    * The sha256 is recomputed as 5948974167256677edf18226d1e2de35b230ed1c41ff32a2077a70155790f98c, equal to the document.
    * `git bundle verify`: exit 0, "is okay", complete history.
    * `list-heads` gives 624 refs, all under `refs/hygbundle/`, and all 624 TSV rows match a `<head> refs/hygbundle/<branch>` line.
    * Full recovery: I fetched every ref into an empty bare repository. All 624 refs are identical to the bundle listing, and `fsck --connectivity-only` exits 0. The scratch repository was then used for the content comparison below.
  * **Category 2 (all 89 rows, not a sample).** My own script took, for each row, the merge base with the analysis base 141598c0 and compared every file changed since that base (no rename detection). It checked three things:
    * whether the head blob equals the integration blob at that path;
    * whether the head blob appears in the integration history of that same path;
    * whether the head blob equals `docs/evidence/archive/<branch>/<path>` in integration.

    Results:
    * 68 rows are fully explained by the first two tests.
    * The other 21 rows have docs-only files that are absent at their original path but identical to the archive import copy in integration, for example `chatgpt/lb-master-01`, `docs/review-win007` and `claude/hygiene-02-inventory`.
    * 0 files are unresolved.
    * No category 2 head is an ancestor of integration.
  * **Category 4 (sample of 15 rows).** I ran the same comparison on 15 rows.
    * Every row has only docs files without a copy in integration, and 0 non-docs unique files.
    * The unique counts equal the author's reason text in 14 of 15 rows.
    * `feature/local-v3-launch-candidate` has 19 changed files missing at their own path, 17 of which are in the archive import, so 2 are unique, as the author states.
    * None of the 93 category 4 heads is an ancestor of integration or of `main`.
  * **(4) Executability.**
    * Categories 2 and 4 (182 names) appear in no executable package. 37 of them appear as `retire` lines only in the original Package 1 file and in its 37-line exclusion proposal; they are exactly the excluded rows, and all 37 were still live at 22:18Z.
    * The D-678 row reads: "historical branches containing unique work (not an ancestor of `main` or integration) need separate owner approval for each new list".
    * The documents classify categories 2 and 4 as OWNER-APPROVAL and OWNER-APPROVAL-OR-IMPORT, not executable, and the 75 code rows as RETAIN-UNTIL-REVIEWED.
  * **Name and 8-hex quotes of the 16.**
    * 5 rows are clean. 2 are quoted only in non-authority documents: `claude/console-reliability` and `claude/local-broker-b0`.
    * 9 are quoted in authority-type documents (COORDINATION, STATUS, review records, AUTONOMOUS-*): `claude/local-v2-lows`, `-lows2`, `n4-repin-and-lows`, `review-lows-followup`, `win-007`, `docs/rm8-ready`, `feature/3.13-nc-local`, `feature/phase-3-13-s4d3-5h-effect`, `feature/phase-3-8c-s1b`.
    * Earlier HYG9 holds on these were either time-based (HOLD-T2, now past 48 h) or "named in COORDINATION".
* **Findings:** 4 Low (L1-L4), plus the SUPERSEDED-rule answer below; no Critical, High or Medium.
  * **L1 Low, the worktree guard depends on the run location.** The preflight is the Package 1 form, with no `SHARED` and `cd`. Its worktree guard sees only the clone it runs in. It must be run from the shared clone that holds the agent worktrees (the one I checked); any other clone would make that guard blind. The DL placeholder and the three Package 1 bundles must also be present, but a missing one stops the script, which is safe. For later packages, use the N1-style preflight with `SHARED`.
  * **L2 Low, category 2 reason text.** The reason "every changed file identical to integration or an earlier integrated version" is incomplete for 21 rows, whose content survives only as the copy under `docs/evidence/archive/<branch>/`. The content is preserved, but the owner approval list should state the archive basis per row.
  * **L3 Low, stale register references.** Two references in `COORDINATION.md` will point at deleted branches:
    * row 216 still lists NC-S1..S3 as ASSIGNED on `feature/3.13-nc-local`, which was merged (d10931e3, in `main`);
    * line 276 mentions "the RM-8 ready note on `origin/docs/rm8-ready`", which is merged into `main` through Batch E.

    These and the other authority-type name quotes do not block an `int` row: the commits stay in integration history, and the name-to-head mapping is kept in the committed TSV and in the bundle. This matches the precedent accepted for N1 and N2. Add a short note in `COORDINATION.md` that these branches are retired and where their heads are recorded.
  * **L4 Low, the Package 1 file still holds the 37 excluded rows.** `hyg/OWNER-RETIREMENT-COMMANDS.md` still contains the 37 excluded hyg5 lines, which are category 2 and 4 non-ancestors. Running it unmodified would delete them, outside D-678's standing authority. The remote count was still 1223 at 22:18Z. Make sure only the 345-row result of the exclusion recipe is executed.
  * **SUPERSEDED rule: sound, with one caveat.** The comparison is made at the branch head. Any later branch-only edit to a path changes the head blob, so it cannot equal an earlier integration blob and is classified unique. The rule therefore cannot hide a later edit at the head.

    The caveat: intermediate branch-only states (an edit made and then reverted on the branch itself) and commit messages are not compared. They survive only in the residual bundle, which keeps complete history (verified above). Since categories 2 and 4 need owner approval anyway, the approval list should say so.
* **Blocker or High findings open:** none
* **NOT VERIFIED:** the items below.
  * Execution of Package 3a: not requested and not done. The dry run, the real run and the post-run count are the lead's.
  * Worktrees in clones other than the shared clone and this reviewer's.
  * The 75 PENDING-CODE-REVIEW rows and the 264 + 20 category 6 rows: outside this check.
  * Category 4 beyond the 15-row sample (count consistency was checked only there).
  * Hosted CI: not applicable, no PR.
* **Verdict:** approve

## Conditions for executing Package 3a
Run `retire-package3a-int.sh` from the shared clone, `DRY=1` first, then `DRY=0`. Re-run nothing else from older packages, and for Package 1 use only the 345-row file. Every row is still guarded at run time by the live-head, open-PR, worktree and ancestry checks and by the expected-head lease.

## Design fidelity
No UI effect: hygiene evidence and a branch-retirement script only.
