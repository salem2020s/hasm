# Consolidated owner request: all branch-retirement packages awaiting the owner (one pass)

Prepared by Local agent D (Q-H4), 2026-12-17. Agents never delete, force-update or dry-run a deletion on the real repository; every command below is owner-side, expected-head conditional (`git push --force-with-lease=refs/heads/<b>:<sha> origin :refs/heads/<b>`) with the same rechecks (live head, ancestry or bundle coverage, no open PR head or base, no worktree). Fresh `ls-remote` check of all 725 command rows just before this request: 0 moved or gone; the five packages are disjoint (725 unique rows). Run any package as one saved script with `bash retire.sh`, `DRY=1` first.

Placeholders: `<backups>` and `<downloads>` are the owner's folders. Backup files live there, not in the repository.

| # | Package | Authorization state | File (all under `docs/evidence/queue/hyg/`) | Rows | Mode | Backup bundle (sha256) |
|---|---|---|---|---|---|
| 1 | First group A1-A4, C1, E08, B1, B2, E03, A5-A7 | AUTHORIZED by the owner decision of 2026-12-17 (conditional on the rechecks) | `OWNER-RETIREMENT-COMMANDS.md` | 382 (3 more rows are SKIP: checked out detached) | main (A1-A4, C1), see file headers for the exact mode per group, int (B1, B2, E03, E08), hyg5 (A5-A7) | full `hasm-full-20261217T1327Z.bundle` acc09fd41e15cd006561c94209dea7e5ded50f70828fe2b8be6b737f6e974c42; integration `hasm-integration-20261217T1327Z.bundle` fc92eef35b04c16e351c50f9d6b9fe64cd5f5a71f323b28152f137de06df951b; HYG5 `hyg5-unreachable-heads.bundle` 281bb55475a3ef137d01f709eac7f596f5f5dc795afa2edf091d1d6d6057b40f |
| 2 | N1: merged `local/*` branches | NOT authorized (new request) | `h4/OWNER-RETIREMENT-COMMANDS-N1.md` | 17 | int | integration `hasm-integration-20261217T1839Z.bundle` 558f8f22d1d0a820c83cfae7b19c601e974eb6fecf451b27c21d93308df3bc6c |
| 3 | N2: further merged `local/*` branches (after worktree removal) | NOT authorized (new request) | `h4/OWNER-RETIREMENT-COMMANDS-N2.md` | 37 | int | integration `hasm-integration-20261217T1908Z.bundle` d46914c0f658b76eacaf77e38c22f9fd3994951025a11ba350c77a36784120e8 |
| 4 | Held rows H1/H2: release after backup | NOT authorized (new request) | `h4/HELD-OWNER-REQUEST.md` | 68 | int | same as package 2 (bundle 20261217T1839Z) |
| 5 | Extra 231 rows, READY part (D1, D2, D3, E01, E10-E12, F01, F02) | UNAUTHORIZED until the owner decides | `h4/EXTRA-231-OWNER-REQUEST.md` | 221 | hyg5 against the extra bundle | extra `hasm-extra-20261217T1327Z.bundle` c8d0f015eaf5023a1c9bf5e05adce8a1dc5239802789b6b713b3794efa89c9bc |
| 6 | OWNER-CONFIRM rows: quoted SHA or name only in non-authority documents | decision needed per row | extra: 10 rows in `h4/DRYRUN-EXTRA-231.tsv` (verdict OWNER-CONFIRM-QUOTED); held: 12 rows in `h4/HELD-RECHECK.tsv` (verdict OWNER-CONFIRM); `local/LW-BATCH1-pre-refresh` in `h4/LOCAL-BRANCH-REVIEW-2.tsv` | 23 | no commands prepared | not applicable until confirmed |

Totals: 725 command rows (382 authorized, 343 awaiting your decision) and 23 rows needing a per-row confirmation.

## Not requested (stay)
KEEP: 140 held rows with an open PR, worktree, protected name or authority-document quote; 46 held rows still inside the 48-hour quiet window (re-checked later, exact eligibility times in `h4/HELD-RECHECK.tsv`); B3-HOLD (`validation/tail-chq-run` to `run6`, only copy of the reverted tail stack, owner migration matter D-214 / Q-C4); 16 `local/*` branches (active, excluded or not in integration; `h4/LOCAL-BRANCH-REVIEW-2.tsv`); Codex: `codex/privileged-approval-read-design` KEPT, four ancestor branches kept as history; `codex/file-import-visual-fixture` and `codex/ui-f1-f6-design-review` are redundant candidates for a later group (`h4/CODEX-BRANCH-REVIEW.tsv`, not part of this request).

## What a decision means
Approving a package lets you run its commands; nothing runs automatically. Every branch stays recoverable from the named bundle (`git fetch <bundle> 'refs/remotes/origin/<b>:refs/heads/<b>'` then push) and, for modes main and int, from the integration or main history itself. Open PRs: only #826 (not in any list).
