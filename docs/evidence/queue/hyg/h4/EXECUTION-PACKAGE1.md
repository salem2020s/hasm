# Execution record: package 1 (345 rows) under delegated cleanup authority D-678

Executed by the Local hygiene agent with the existing authorized Git access of this environment (credential helper configured through the process environment, no new credentials, no proxy or permission bypass), from the shared Local clone, so the worktree guard saw every agent worktree. No file or branch of that checkout was changed.

* Script: `retire-package1-345.sh` from integration (sha256 `37e5d8de7e56c4ad4ae84f746d33930cdc3af499d4b55c14c17d436a187a2aa1`), only the placeholder line replaced by the real backup and Downloads folders; 345 `retire` rows before and after the edit.
* Bundles verified by the preflight (sha256 pinned in the script, `git bundle verify` OK): full `hasm-full-20261217T1327Z.bundle` acc09fd41e15cd006561c94209dea7e5ded50f70828fe2b8be6b737f6e974c42; integration `hasm-integration-20261217T1327Z.bundle` fc92eef35b04c16e351c50f9d6b9fe64cd5f5a71f323b28152f137de06df951b; HYG5 `hyg5-unreachable-heads.bundle` 281bb55475a3ef137d01f709eac7f596f5f5dc795afa2edf091d1d6d6057b40f.
* Open PR check: 1 open PR (head and base refs: 2), unrelated to every row.
* Dry run (`DRY=1`): the first run was cut off by its own timeout after 259 rows; the remaining rows were dry-run in a second pass and the 3 rows whose dry-run push had a connection failure in a third pass, so every one of the 345 rows has a completed dry run (`[deleted]` dry output) and 0 SKIP.
* Real run (`DRY=0`, per-row live-head recheck, ancestry or bundle check and `--force-with-lease=<ref>:<sha>`): **339 deleted**, **6 not deleted**, 0 rejected, 0 lease failures.

## Not deleted (connection failure, nothing changed)
The live-head lookup of each row failed with `Failed to connect to github.com port 443 after ~140000 ms`, which the script treats as "head moved or gone" and skips. All six branches are still present on the remote at their listed heads (verified in the final listing) and can be rerun with the same script rows:

| Branch | Reason |
|---|---|
| `docs/review-pr676` | SKIP after connection failure |
| `docs/agent-limit-eight` | SKIP after connection failure |
| `docs/review-lwm12-integration` | SKIP after connection failure |
| `docs/review-pr627-r2` | SKIP after connection failure |
| `docs/review-pr697-695` | SKIP after connection failure |
| `docs/review-pr739` | SKIP after connection failure |

## Remote count (checked `git ls-remote --heads origin`, exit status 0 both times)
* Before: 1,223 heads.
* After: 885 heads. 1,223 - 339 deleted + 1 branch created by others during the run = 885.
* Per-name verification: all 339 deleted names are absent from the final listing; all 6 skipped names are present; no branch outside the 345 rows disappeared (0 removed names outside the deleted list); `main` and the integration branch untouched.

Recovery of any deleted branch: `git fetch <bundle> 'refs/remotes/origin/<branch>:refs/heads/<branch>'`, then push it back (main and int mode branches are also reachable from main or integration).
