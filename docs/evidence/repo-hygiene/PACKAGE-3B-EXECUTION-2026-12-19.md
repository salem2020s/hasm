# Package 3b execution record (Agent 2, 2026-12-19)

Authorization: the exact 184 Branch/Commit pairs of Package 3b (script modelled on the 2026-12-18 run; D-678 safeguards). Backup: residual bundle `<backups>/hasm-residual-20261217T2213Z.bundle` sha256 5948974167256677edf18226d1e2de35b230ed1c41ff32a2077a70155790f98c (sha256 and `git bundle verify` re-run before this run: OK; restore of sample ref refs/hygbundle/claude/c11-review into an empty repository: OK, head ec7b8f19d). Other bundles re-verified: full acc09fd4..., integration fc5f6c9c..., hyg5 281bb554... Each deletion: expected-head lease (`git push --force-with-lease=refs/heads/B:SHA origin :refs/heads/B`, one push per branch), live head, open-PR, worktree, ancestry-or-bundle and 48h quiet checks immediately before. Extra guards in this run: never-delete list (chatgpt/*, codex/*, launch/*, local/review-*, named active branches) and register-mention report.

## Run 1 (2026-12-18): 53 deleted (log kept in the Local session scratch area)

## Run 2 (2026-12-19)

| Branch | Deleted head | Bundle | Bundle sha256 (first 12) |
|---|---|---|---|
| `claude/a7m1-review` | 751eddfd058e9e07b1fe033dcba59166b502ac49 | residual | 594897416725 |
| `claude/c11-delta-review` | c90fe58f76a958e1f3f5857da7429776bd845e28 | residual | 594897416725 |
| `claude/c11-review` | ec7b8f19d6d7c38e96d87d86447d2cb3270d5f69 | residual | 594897416725 |
| `claude/c16-confirm-review` | f6d0e5dd6d7dfcc8527045b791477930f2ad03d2 | residual | 594897416725 |
| `claude/c16-delta-review` | 40a2b36c57ac7bbd5434f82963eb4b2d52aa6bdb | residual | 594897416725 |
| `claude/c16-review` | c3018efad01a10a0be0447d6f46e286e3b35c1f5 | residual | 594897416725 |
| `claude/c17-confirm-review` | 1fdfb9c1c9c635e36f4816a9b1cb01916a19b37e | residual | 594897416725 |
| `claude/c17-delta-review` | d8827ec7b7cb4c291069d02ceceee75e8863f83b | residual | 594897416725 |
| `claude/c17-review` | d7988e1c02457195d1ed39253352917ebb68e2ab | residual | 594897416725 |
| `claude/c19-delta-review` | 9cbabcaf1ab859c2ee44945706120dc28f1e22ab | residual | 594897416725 |
| `claude/c19-review` | c979e410b883168d548946be2f042e4cc3fb7ad8 | residual | 594897416725 |
| `claude/c20-delta-review` | a02f21d6d67d7c3fa5cfee6452181de1b9ad8671 | residual | 594897416725 |
| `claude/c20-review` | 629a185cdfba50e7050718811fd2ed8d17a604d2 | residual | 594897416725 |
| `claude/c24-delta-review` | c1d126e7222dd1df80baab752f0d6787d1091842 | residual | 594897416725 |
| `claude/c24-review` | 8affd393deac734f26b3389df741ac4463cb54c5 | residual | 594897416725 |
| `claude/c27-confirm-review` | 60f332395cdeecd58661b336442b997435553801 | residual | 594897416725 |
| `claude/c27-delta-review` | 4d86aadabf7e5c3e8ce487d6771873c48673853d | residual | 594897416725 |

## Skipped in run 2 (not deleted)
- SKIP chatgpt/lb-master-01 (head moved or gone)
- SKIP claude/adoring-keller-0esvwk (head moved or gone)
- SKIP claude/c1-generator-check-steps (head moved or gone)

Branches already absent before run 2 (deleted in run 1) are reported by the script as 'head moved or gone'; their live heads are not covered by any authorization if changed.
