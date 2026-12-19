# HYG8: HYG5 backup bundle verification (done by the Local lead, recorded by Q-H1, 2026-12-17)

Executed in WSL with ordinary git only; the owner copies were placed in a disposable scratch directory (paths omitted).

| Check | Result |
|---|---|
| `hyg5-unreachable-heads.bundle` size and sha256 | 479522 bytes; 281bb55475a3ef137d01f709eac7f596f5f5dc795afa2edf091d1d6d6057b40f (matches HYG7) |
| `refs.txt` | 7555 bytes, 183 lines; names identical to the bundle's head names |
| `git bundle list-heads` | 183 heads (bundle v2, sha1); names and SHAs identical to `HYG5-BUNDLE-HEADS.txt` on `origin/claude/hygiene-05-register` (183 non-comment rows, exact diff empty) |
| `git bundle verify` in a disposable bare clone | exit 0, "is okay" |
| Recovery test | fresh bare repository seeded ONLY with `origin/main` and `origin/feature/batch-1-2-cloud` (8778874d); `git fetch <bundle> '+refs/remotes/origin/*:refs/recovered/*'` exit 0, 183 refs, every recovered head equals its HYG5 SHA (183 ok, 0 mismatch); `git fsck --connectivity-only` exit 0 |
| Prerequisites | the bundle's 131 prerequisite commits are all ancestors of main or the integration branch (0 outside): the 183 heads are restorable from main + integration + this bundle, as long as those two survive |

Not covered: the full all-heads bundle (`hyg5-all-heads.bundle`) on the Cloud VM is not available locally (regenerable with a mirror clone). This verification authorizes no deletion: Cloud review, owner authorization and the exact-head recheck remain required.
