# Q-H3 summary: backups, dry run and remaining holds (2026-12-17; placeholders only; nothing deleted)

## Backups (owner-accessible, outside the repository; `<backups>` = the owner backup folder)
| File | Content | sha256 | Verification |
|---|---|---|---|
| `<backups>/hasm-full-20261217T1327Z.bundle` | all refs of a fresh read-only mirror (1,134 heads, 1,946 refs), mirror heads equal `ls-remote` | acc09fd41e15cd006561c94209dea7e5ded50f70828fe2b8be6b737f6e974c42 | `git bundle verify` OK; recovery clone: 1,134 heads identical to `ls-remote`, 1,946 refs, `fsck --connectivity-only` exit 0 |
| `<backups>/hasm-integration-20261217T1327Z.bundle` | `feature/batch-1-2-cloud` ad5feaf051d0b437abc05bcc60139da1170c38da and `main` e1da178973991a8bea7467e3de24829a9cf6ba94, self-contained | fc92eef35b04c16e351c50f9d6b9fe64cd5f5a71f323b28152f137de06df951b | verify OK; recovery clone: both heads, fsck exit 0; B1 19/19, B2 6/6, E03 32/32 group heads are ancestors of the bundled integration head |
| `<backups>/hasm-extra-20261217T1327Z.bundle` | the 231 heads of D1, D2, D3, E01, E10-E12, F01, F02 under `refs/remotes/origin/<branch>`, self-contained | c8d0f015eaf5023a1c9bf5e05adce8a1dc5239802789b6b713b3794efa89c9bc | verify OK; `list-heads` 231; recovery fetch: 231 refs identical; fsck exit 0 |
| `<downloads>/hyg5-unreachable-heads.bundle` | HYG5 183 heads under `refs/remotes/origin/<branch>` | 281bb55475a3ef137d01f709eac7f596f5f5dc795afa2edf091d1d6d6057b40f | sha256 matches, `git bundle verify` OK; every A5-A7 row (120) is listed with its exact head under `refs/remotes/origin/<branch>` (REFPFX `refs/remotes/origin/`) |

Backups were created from a fresh `git clone --mirror` of the public repository (read-only, no credentials) in an agent scratch directory; the bundles were written to the owner's backup folder on the Windows side.

## Dry run (read-only: ls-remote, merge-base, bundle list-heads, worktree lists of every repository under the home hasm* folders, GitHub public API without credentials for open PRs checking head and base refs; the only open PR is #826 on `claude/repo-hygiene-01-archive`, not in any group)
| Group | Rows | PASS | SKIP |
|---|---|---|---|
| A1 | 46 | 46 | 0 |
| A2 | 46 | 46 | 0 |
| A3 | 46 | 46 | 0 |
| A4 | 45 | 45 | 0 |
| A5 | 40 | 40 | 0 |
| A6 | 40 | 40 | 0 |
| A7 | 40 | 40 | 0 |
| B1 | 19 | 19 | 0 |
| B2 | 6 | 4 | 2 |
| C1 | 23 | 23 | 0 |
| E03 | 32 | 31 | 1 |
| E08 | 2 | 2 | 0 |
| **Total** | 385 | 382 | 3 |

The 3 SKIPs are rows whose exact head is checked out detached in a worktree on this machine: `docs/lw-batch1-master` (the main repository checkout), `validation/r7-run-b` (two validation worktrees), `launch/lb-master-01` (one validation worktree); their paths are in `DRYRUN-B2.tsv` / `DRYRUN-E03.tsv`. The `claude/cloud-pg-lows` and `claude/local-sdk-lows2` mentions are the historical duplicate-check list of the delivered item Q-L7 (PASS, noted). Per-row files: `DRYRUN-<group>.tsv`; commands for PASS rows: `OWNER-RETIREMENT-COMMANDS.md`. The command function was tested against a throwaway local remote (dry run keeps the branch, the real run deletes it, a moved branch is refused by the lease, an open-PR ref and a non-ancestor are skipped). No deletion or deletion dry run was performed against the real repository or through the agent proxy.

## Groups D1, D2, D3, E01, E10-E12, F01, F02 (231 rows): UNAUTHORIZED
Extra bundle created and verified as above (sha256 c8d0f015eaf5023a1c9bf5e05adce8a1dc5239802789b6b713b3794efa89c9bc). The groups stay unauthorized until the owner decides; their commands in `OWNER-DELETION-REQUEST.md` enforce the bundle (set `EXTRA` to this file and `EXTRA_SHA256` to its sha256; `REFPFX=refs/remotes/origin/`).

## The 266 held rows (E02, E04-E07, E09, E13) and B3-HOLD (`HELD-REVIEW-266.tsv`)
| Proposal | Rows | Meaning |
|---|---|---|
| KEEP | 140 | open-PR/worktree/protected-name, exact head quoted in owner documents, OR the branch name or SHA is quoted in an authority-type document (owner, authorization, migration, decision, status, coordination, review-record, local-worker, roadmap files; exact file:line in the `reason` column; includes `claude/local-v2-integrate`, `claude/sql-drafts2`, `claude/pkg-purch`, `claude/lic-001`, `claude/perm-prereqs`, `claude/pkg-m2b`); deliberately over-inclusive (fails closed) |
| DEFER-48H | 81 | last commit under 48 h ago (re-checked 2026-12-17 after review: the earlier 24 h window had lapsed for many rows); re-evaluate when quiet over 48 h |
| OWNER-CONFIRM | 11 | quoted only in non-authority documents (first hits in `reason`, e.g. `claude/lw-m14-integration`); release only if the lead confirms the quote is historical |
| RELEASE-AFTER-BACKUP | 34 | no full-SHA, 12-hex or exact-branch-name quote in the current tree (two rows are quoted by an 8-hex prefix in evidence documents only; reason says so), no PR, worktree, reservation; age over 48 h; content in main, integration or the verified bundles |

B3-HOLD (6 `validation/tail-chq-run*`): KEEP: they hold the only copy of the reverted tail stack (company 0083-0085, system 0049), an owner-authorized migration matter (D-214 / Q-C4); never re-applied or retired by Local.
