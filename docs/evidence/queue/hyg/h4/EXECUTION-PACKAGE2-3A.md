# Execution record: Package 1 retries, Package 2 (251 rows) and Package 3a (16 rows), 2026-12-18 (D-678)

These were executed by the Local lead (Agent 1) from the shared clone with the existing authorized Git access. Each part ran as its own reviewed script. Every part did a dry run first (`DRY=1`); the real run (`DRY=0`) went ahead only when that dry run raised no preflight stop. Every row had a live-head recheck, an open-PR check, a worktree check, its mode check (ancestry or bundle membership) and an expected-head lease.

The scripts are byte-identical to the independently reviewed packages, apart from the two placeholder lines: `<backups>` and `<shared-clone>` (or `<downloads>`). They are `retire-package1-345.sh` (the rows the first run skipped), the four parts of `OWNER-CLEANUP-PACKAGE-FINAL.md`, and `retire-package3a-int.sh`. All the pinned bundle sha256 values verified (`OK`) before each run.

| Run | Rows | Deleted | Notes |
|---|---|---|---|
| Package 1, the 6 rows skipped in the first run | 6 | 6 | |
| Package 2 part 1 (N1, int) | 17 | 17 | Two runs stopped in the preflight before any deletion (the GitHub API connection timed out: fail-closed). The third run succeeded |
| Package 2 part 2 (N2, int) | 35 | 35 | |
| Package 2 part 3 (held rows, int) | 69 | 69 | 1 SKIP and 1 push failure on connection timeouts in the first run; both completed on retry |
| Package 2 part 4 (hyg5) | 130 | 128 | 3 SKIPs and 2 push failures on connection timeouts; the 3 SKIPs completed on retry. **2 rows remain: `docs/review-3.20-0074-rev2` and `docs/review-tooling-batch-2`.** Their retry stopped at the API preflight before any deletion; they are still present at their expected heads and need a later rerun of the same script rows |
| Package 3a (int) | 16 | 16 | |
| **Total** | **273** | **271** | |

**Verification.** A checked `ls-remote` listing (exit status 0) went from 885 heads before these runs to 614 after them: 271 heads gone and 0 heads created. Every vanished name is one of the package rows (0 unintended). The 2 remaining rows are present. `main` and `feature/batch-1-2-cloud` are untouched.

**Checkpoint metrics.** Total remote branches: 614 (from 1,223 at the start of the cleanup; Package 1 had removed 339). Created: 0. Deleted this checkpoint: 271. Net change: -271. Open: the 2 rows above; Package 3b (191 rows) and the tooling rejection, which wait for the owner (`OWNER-REQUEST-PACKAGE-3B.md`); 55 DEFER-48H rows, which become eligible on 2026-12-18 and 2026-12-19.

## Package 3c (2026-12-18, after CONS-5 approve)

- Executed 7 of the 8 rows (`int` mode; dry run, then real run): 7 deleted, 0 SKIP. The checked listing went 614 -> 607.
- **`claude/tail1-review` was NOT executed and is retained.** CONS-5 L1: the branch carries the TAIL-1 owner-authorization request and the 0083/0084 candidate artifacts, not only a review record. All 14 of its files are byte-identical in integration, but an earlier hygiene list retained it because a worktree, possibly in a clone outside the shared one, had it checked out. With doubt remaining, it is retained. This branch is NOT covered by section 2 item 2 of the Package 3b owner request; it is a separate retained row.
- **`launch/lb-master-01` is retained** (CONS-5 L2, reason recorded here). Earlier execution records describe it as the launch branch of the owner-machine LB-MASTER-01 run (owner-machine detached rows, like `docs/lw-batch1-master` and `validation/r7-run-b`). Whether a clone on the owner machine still uses it cannot be verified from here, so it stays until the owner confirms.
- **15 DEFER-48H non-ancestors:** 9 have every changed file identical in integration and 6 differ. All need the owner's separate approval (D-678) and are carried forward to the next owner request.

## Consolidation regression on the integration tree

The full Playwright smoke suite ran on `ad29070a`: 344 of 344 passed, in 4.2 min.

## Leftover Package 2 rows completed (2026-12-18)

`docs/review-3.20-0074-rev2` and `docs/review-tooling-batch-2` were retired on a rerun of their part 4 script rows (dry run, then real run: 2 deleted, 0 SKIP). The checked listing went 607 -> 605; only those two names disappeared. Package 2 is now complete: 251 of 251.
