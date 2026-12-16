# HYG2 summary (REPOSITORY-HYGIENE-02, inventory of all remote branches)

Status: evidence only, nothing deleted, nothing approved. Prepared by the HYG2 agent (Sonnet) for session_01JFrf3ZBnAJiwKhccGDcYgQ. NOT independently reviewed.

## Before count
- 1030 remote branches (`git ls-remote --heads origin`, exact count, 2026-12-16T23:50:43Z), including `main`. Open PRs: 1 (#826). 811 PRs in total (REST, state=all, 811 rows, all with base `main`).
- Analysis base: `origin/main` e1da178973991a8bea7467e3de24829a9cf6ba94 and `origin/feature/batch-1-2-cloud` 0a88a8700831ef967e10768933f4ffc00dd2ebc0 (the integration branch and `local/cli-master-04` moved after the fetch; the other 1028 heads equal the rows). The integration branch only grows, so FULLY-MERGED rows stay valid; UNMERGED rows must be rechecked.

## Counts per classification (HYG2-INVENTORY.tsv, column `classification`)
| Classification | Count |
|---|---|
| FULLY-MERGED (not protected) | 617 |
| DUPLICATE (same head as a retained branch) | 4 |
| PROTECTED (name rule, open PR, worktree, COORDINATION/owner/local doc reference) | 128 |
| ACTIVE (tip on or after 2026-12-14 with unique unmerged content) | 93 |
| HISTORICAL-EVIDENCE (content only in PR 826 archive or holding unique review/QA docs) | 140 |
| UNMERGED-VALID-WORK | 12 |
| SUPERSEDED (diff review pending) | 14 |
| UNKNOWN | 22 |
| PARTIALLY-MERGED / ABANDONED-OBSOLETE | 0 (see limits; the partial cases are inside ACTIVE and UNMERGED-VALID-WORK, ABANDONED could not be proven by method) |
| Total | 1030 |

Of the FULLY-MERGED 617: 446 are plain ancestors of the integration branch (512 ancestors in all, protected ones included); 19 have all commits patch-equivalent (git cherry) to commits on it; 152 have unique commits whose every changed blob already exists in the integration tree (content-preserved, history not preserved).

## Method (all read-only plumbing)
1. `git for-each-ref` heads (fetched, verified against `git ls-remote`: 1028 of 1030 equal).
2. Ahead/behind: `rev-list --left-right --count` against main and the integration branch; unique = `rev-list --count ref ^main ^batch`.
3. Patch equivalence: `git cherry` against the integration branch (only for unique > 0).
4. Content preservation: `git diff --raw --no-abbrev batch...ref`; every non-deleted blob at the tip is looked up (a) in the integration tree blob set, (b) in the PR 826 ARCHIVE-MANIFEST blob set. A path whose blob differs is split into "open" (integration branch did not change the path since the merge base: real unique change) and "both" (changed on both sides: later supersession or real conflict).
5. PRs: `gh api repos/salem2020s/hasm/pulls?state=all&per_page=100&page=N`, mapped by head ref.
6. References: exact-name search in COORDINATION, INTEGRATION-STATUS, AUTONOMOUS-STATE/PROGRESS, OWNER-DECISIONS-2026-12-16, owner-requests/*, LOCAL-*/SESSION-* docs, `git worktree list` of the lead repo.
7. PR 826 classification reused as context column `pr826_category` (995 rows matched by name; 35 branches are newer than it; 4 heads moved since); the HYG2 class is recomputed from current heads, not copied.

## Limits (be careful)
- Blob-equality is a strong but not complete content test: a change that was reworked on the integration branch counts as "both" (not proven superseded). Renamed files appear as unique new files when the blob changed.
- "Unique code files" counts src/, packages/, scripts/, apps/, tests/ paths only; other paths (tools/, .github/, db/) are listed under protected_paths_in_unique.
- No branch is ABANDONED-OBSOLETE: that needs a human judgement (age is never a reason); the SUPERSEDED rows (14) and UNKNOWN rows (22) need a person to confirm.
- References are text matches; names mentioned only in historical tables are flagged (tier T1-B) rather than treated as active.
- Review comments, PR bodies and CI results were not read; GitHub-only data (PR conversations, check runs) is not in git and is NOT preserved by any branch bundle.
- Commits, not branches, are the unit of preservation; tag and release refs were not inventoried (ls-remote --heads only).

## UNKNOWN (22) and why
All are docs-only unique content (planned: handover/readiness/package/protected-diff notes, two ci/diag workflow branches, validation/merge-gate-red) that is neither review evidence under the preserved paths nor present on the integration branch; the method cannot tell whether it is superseded. Names: ci/diag-e2e, ci/diag-pr, claude/c1-generator-check-steps, claude/c7-merge-gate-patch, claude/ls-blocker-audit-a, claude/ls-blocker-audit-b, claude/ls-ls001-rehearsal, claude/protected-diffs-c3-c6, docs/3.13-readiness, docs/3.18-readiness, docs/handover-2026-12-13b, docs/local-worker-packages, docs/lw-m12-package, docs/lw-m6-package, docs/lw-next-packages, docs/lw-packages-2, docs/owner-auth-package, docs/protected-diffs-batch3, docs/review-protected-diffs, docs/ui-wave2-plan, feature/4.7-5x-local, validation/merge-gate-red.

## Projected counts (draft, nothing approved)
- Deletion register draft: 621 rows (T1 359, T1-B 28, T2-HOLD 230, T3-DUPLICATE 4). 
- Projected remaining after all 621: 409. After only T1+T1-B+T3: 1030-391 = 639. The 15-30 target is NOT reachable now: 128 protected, 93 active, 140 evidence branches (reducible after PR 826 merges, and after archive of the other unique review docs), 61 review/recovery/triage rows. Realistic floor after PR 826 merges and the 22+14 reviews: about 230 (protected 128 + active 93 + a few); it falls further as in-flight work merges.

## Recoverability and deliverable pointers
- 449 of the 621 candidates are reachable from main or the integration branch; 172 are not and are covered by a verified bundle (sha256 a25757ac6a37c166b9cd3ad8722a39746786cab85782dd8ef177c32d65dd90a1, 488,416 bytes): see HYG2-RECOVERABILITY.md. Other files: HYG2-INVENTORY.tsv, HYG2-DELETION-REGISTER-DRAFT.tsv, HYG2-RETAIN-LIST.tsv (409 retained rows), HYG2-RECOVERY-CANDIDATES.md, HYG2-PR826-NOTES.md.
