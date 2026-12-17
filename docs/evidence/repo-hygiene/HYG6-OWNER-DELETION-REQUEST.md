# HYG6: consolidated owner deletion request (NOT AUTHORIZED; nothing has been deleted)

Prepared 2026-12-17 by the Cloud lead from the corrected register HYG5 (`claude/hygiene-05-register` @ 7749cd4674d3) and its independent delta review (`docs/review-records/hygiene-05-register-review-2026-12-17.md`, APPROVE-WITH-CONDITIONS, no Critical/High). The conditions are applied below. Each row carries the exact head SHA, the zero-loss verdict (1 integrated and verified, 3 blob-identical replacement; verdict 2 and 4 rows are not requested) and the recoverability evidence.

## What is requested

| Request | Rows | File (sha256) | Condition |
|---|---|---|---|
| **A: unconditional** | 303 | `HYG6-REQUEST-A-UNCONDITIONAL.tsv` (0820521f7788436c21b1634d3959a8402978738dae5d24f55a21fe236fec8c91) | none beyond the pre-deletion recheck below. 183 are ancestors of `origin/main` (permanent), 120 are blob-identical to merged content and kept in the backup bundle `hyg2-candidate-heads.bundle`. |
| **B: after the batch PR merges** | 31 | `HYG6-REQUEST-B-AFTER-BATCH-MERGE.tsv` (9438fcb4a15bd62676a8438658a4e05513e9ce88925b67ead63f586c94b05adf) | reachable only from the unmerged integration branch `feature/batch-1-2-cloud` (review M2). Delete only after the batch PR merged into `main` as a MERGE COMMIT (not squash/rebase) and the integration history was never rewritten; otherwise re-check `git merge-base --is-ancestor <head> origin/main` per row, or keep. |
| **C: historical-register rows** | 23 | `HYG6-REQUEST-C-HISTORICAL-REGISTER-ROWS.tsv` (f255508cd466cb173fc269e908745c23b805ffbfd4ff2885ef2618f5c426a8f1) | named in `INTEGRATION-STATUS.md` / `AUTONOMOUS-STATE.json` as historical references (review M3); all are ancestors of `main`. Authorize only if you accept those documents naming a deleted branch; otherwise they stay. |

Removed from the eligible set by the review: `claude/lw-v4-launch-candidate` (its head dc476ca75 is the allowlist base of the live LW-V4 reservation). Held (not requested): 230 recent `claude/*` session branches (T2), 13+3 rows resting on analyst notes only (`ci/diag-e2e`, `ci/diag-pr`, `validation/merge-gate-red` and others, no owner record), 7+1 rows whose exact SHA is quoted in the migration authorization index or `AUTONOMOUS-STATE.json`. 409 branches are retained. The 15-30 branch target is not reachable (floor about 139, realistic 40-80).

## Preservation before any deletion
* Backup bundles (owner side; a full mirror also works: `git clone --mirror https://github.com/salem2020s/hasm.git`): `hyg5-unreachable-heads.bundle` (183 heads, 479,522 bytes, sha256 281bb55475a3ef137d01f709eac7f596f5f5dc795afa2edf091d1d6d6057b40f, restore-verified 183/183, clean fsck). Bundles do not contain PR comments, PR metadata, check runs, tags (811 PRs, 332 comments, 15 issues, 8,290 Actions artifacts): export commands in `HYG5-EXPORT.md`.
* Deleting a branch does not delete merged commits or PR history; closed/merged PR heads remain reachable through `refs/pull/*` on GitHub.

## Pre-deletion recheck (the executor repeats it per row, immediately before deleting)
1. `git ls-remote origin <branch>` equals the `exact_head` column (a moved branch is skipped, never deleted).
2. No open PR uses the branch as head or base (`gh api repos/salem2020s/hasm/pulls?state=open`).
3. The branch is not named in `docs/COORDINATION.md` (r), a STATUS record, an active reservation, or any worktree.
4. Request B only: ancestor test against `origin/main` passes.

## Who deletes, and how
GitHub ref deletion through the agent proxy is refused (documented proxy policy denial, HTTP 403 NOT VERIFIED), and the agent never works around it. Deletion is therefore owner-side: GitHub UI, or owner credentials with one `gh api -X DELETE repos/salem2020s/hasm/git/refs/heads/<branch>` per row after the recheck above, in a batch of at most 50 rows per sitting. `delete_branch_on_merge` is already enabled, so new merged branches clean themselves. No protection or ruleset change is requested (only `main` is protected, ruleset ProtectMain 27403223).

## Authorization wanted (exact words welcome)
"Authorize deletion of requests A [and B after the batch PR merges as a merge commit] [and C], rows exactly as in the files with the hashes above." Anything not named stays untouched.

## Branch lifecycle policy proposal (routine, for confirmation)
Every new branch carries a purpose, owner and work item in COORDINATION; review branches (`claude/*-review`) are copied as record files and retired after the merge; worktree branches are retired after their PR or integration; no per-session archive branches (bundles instead).
