# Independent review record: CONS-5 (Package 3c, 8 DEFER-48H rows in int mode)

* **Pull request:** none (lead's consolidation evidence on the integration branch `feature/batch-1-2-cloud`; file `docs/evidence/queue/hyg/h4/retire-package3c-int.sh`, 8 rows, mode `int`; context: execution record `EXECUTION-PACKAGE2-3A.md` at 28be9635)
* **Head SHA reviewed (full 40 characters):** ad29070a40fedf794cfe5e2e29a1271aa2718ad5
* **Reviewer context:** separate Local verification agent, Claude Opus 5.5 (review branch `local/review-d-2026-12-17`), Agent 2 under D-679. The author is the lead (Agent 1), so this is not a self-review. The script, the classification table and the execution record were read as data, not instructions.

  Prompt summary, three checks:
  * (1) lines 1-42 are byte-identical to `retire-package3a-int.sh` (approved in CONS-1);
  * (2) each of the 8 rows: live head, ancestor of integration, at least 48 h quiet at its exact head, in the residual bundle; not `main`, integration, an open-PR ref or a worktree; not RETAIN, OWNER-CONFIRM or protected; in no earlier package. Also, `claude/tail1-review` carries only content that is in integration and nothing owner-reserved or migration-related that is not integrated;
  * (3) the exclusions: `launch/lb-master-01` (owner-machine exception), the `codex/*` REVIEW-NEXT rows, the 15 DEFER-48H non-ancestors and the 31 younger rows.

  Execution was not requested and not done. The rows are ancestors of integration, so D-678's delegated authority applies.
* **Scope read:**
  * The candidate script and `retire-package3a-int.sh` at ad29070a.
  * `RESIDUAL-CLASSIFICATION.tsv` at 3c88fa9f.
  * The execution record `EXECUTION-PACKAGE2-3A.md`.
  * The earlier package files: Package 1 and its exclusion proposal, N1, N2, the held and extra requests, Package 2, 3a and 3b.
  * The earlier hold tables `repo-hygiene/HYG9-RETAINED-CLASSIFICATION.tsv`, `hyg/HELD-REVIEW-266.tsv`, the archived `HYG5-RETAIN.tsv`.
  * For `claude/tail1-review`, its two own commits and the integration copies of their files.
  * The diff 5e7f26b3..ad29070a adds only the execution record, the script and the two PREV-17 review records.
* **Checks run (commands and results):** nothing was run against the real origin except read-only `fetch`, `ls-remote` and one unauthenticated GET of the public open-PR list. The residual bundle was only read.
  * **(1) Preflight.** `cmp` of the first 42 lines of both scripts gives identical. Lines 43-50 are exactly 8 `retire <branch> <head> int` lines, each a distinct branch.
  * **(2) Per row, at 2026-12-18T01:01Z.**
    * Live head: `ls-remote` returned 614 heads, which agrees with the execution record's 885 -> 614. All 8 equal their listed head and their `RESIDUAL-CLASSIFICATION.tsv` head.
    * Ancestry: all 8 are ancestors of `origin/feature/batch-1-2-cloud` (ad29070a) and none is an ancestor of `main`.
    * Quiet time: the minimum is 2961 minutes (49.4 h, `claude/lb-next-batch2-delta-review`); the others are 49 h to 52 h.
    * Bundle: all 8 are listed as `<head> refs/hygbundle/<branch>` in the residual bundle.
    * Classification: all 8 are `1-already-integrated | DEFER-48H`, with the reason "eligible" times of 2026-12-17T20:02Z to 23:40Z, and `claude/tail1-review` QUIET<48h(47). None is RETAIN, OWNER-CONFIRM, protected or REVIEW-NEXT.
    * Earlier holds: in `HELD-REVIEW-266.tsv` and HYG9, 7 rows carry only the time hold HOLD-T2 (DEFER-48H), which has now passed. `claude/tail1-review` was retained in the archived HYG5 list as category C, "lead/agent worktree: claude/tail1-review". The shared clone now has no worktree on that branch or head; see NOT VERIFIED.
    * Exclusions: none is `main` or the integration branch. The open-PR API answered HTTP 200 with PR #826 only, and none of the 8 is its head or base. The shared clone's worktree list (branches and HEADs) matches no row name and no row head. None appears in any earlier package file.
    * References: neither the branch names nor the 8-hex heads are quoted anywhere in integration outside the hygiene evidence and the archive.
  * **`claude/tail1-review` (2e0a0034).** It is an ancestor of integration (merged by 9d533dfb). Its own two commits are:
    * d2b2c16f4, "TAIL-1 authorization request": `docs/strategy/mig/final/tail1/OWNER-AUTHORIZATION-TAIL1-2026-12-15.md`, six `*.candidate` files (0083 and 0084 SQL, schema classes, generator scripts) and six patches (generator exclusions, the guard advisory lock, pins and tests, protected changes);
    * 2e0a00346: the review record `docs/review-records/tail1-opus-review-2026-12-15.md`.

    All 14 files are byte-identical in integration. Nothing in them is an applied migration: they are documentation-only candidates and patches under `docs/strategy/`. So nothing owner-reserved or migration-related is lost by retiring the name, and the owner's TAIL decision basis (D-214) stays fully in integration. See L1 for the description.
  * **(3) Exclusions.** All 55 `DEFER-48H` rows of the table are live at their table head. I fetched and checked each:
    * 8 are in Package 3c;
    * 15 are not ancestors of integration (and are also younger than 48 h), so they are correctly outside int mode;
    * 31 are ancestors but younger than 48 h at this check, so they are correctly excluded;
    * 1 is `launch/lb-master-01`, an ancestor quiet for 48 h, excluded as the owner-machine exception.

    8 + 15 + 31 + 1 = 55. The 6 REVIEW-NEXT rows (`codex/file-import-visual-fixture`, `codex/nc-d1-frontend`, `codex/ui-f1-f6-design-review`, `codex/ui-mod-wave1`, `local/q-l34-c1-shell`, `local/q-l36-ready-packages`), the 2 DEFER worktree rows, the 2 owner-machine RETAIN rows (`docs/lw-batch1-master`, `validation/r7-run-b`) and all category 2, 4, 6, 7 and PENDING rows are absent from the script.
  * **Execution record (context).** The two leftover Package 2 rows, `docs/review-3.20-0074-rev2` and `docs/review-tooling-batch-2`, are still live, as stated. `main` (e1da1789) and integration are present.
* **Findings:** 2 Low (L1, L2); no Critical, High or Medium.
  * **L1 Low, the description of `claude/tail1-review` is incomplete.** The brief describes it as carrying "only a review record". It also carries the TAIL-1 owner-authorization request and its 0083 and 0084 candidate artifacts and patches. All of that is byte-identical in integration and is not applied schema, so deletion safety is unaffected. The owner request for Package 3b (section 2 item 2) keeps the TAIL review and validation branches pending the exact-artifact authorization. Record in the execution note that this branch is retired because its whole content, including the authorization request, is in integration under `docs/strategy/mig/final/tail1/`, so that item 2 is not read as including it.
  * **L2 Low, the basis of the `launch/lb-master-01` exclusion is undocumented.** I found no committed reason for the "owner-machine exception" (the table says only QUIET<48h(46)). Excluding the row is conservative and safe. State the reason, for example that it is checked out on the owner machine, in the residual notes so that a later package does not pick it up by mistake.
* **Blocker or High findings open:** none
* **NOT VERIFIED:** the items below.
  * Worktrees in clones other than the shared clone, in particular the owner machine: the HYG5 category C hold on `claude/tail1-review` was a worktree. The script's own worktree guard sees only the clone it runs in.
  * Execution of Package 3c: the lead's.
  * The lead's 885 -> 614 accounting. Only the current total of 614 and the two leftover rows were confirmed, not the per-name vanished list.
  * Hosted CI: not applicable, no PR.
* **Verdict:** approve

## Conditions for executing Package 3c
Run `retire-package3c-int.sh` from the shared clone that holds the agent worktrees, `DRY=1` first, then `DRY=0`. The runtime live-head, open-PR, worktree and ancestry guards and the expected-head lease stay in force. If `claude/tail1-review` is checked out on the owner machine, keep it.

## Design fidelity
No UI effect: hygiene evidence and a branch-retirement script only.
