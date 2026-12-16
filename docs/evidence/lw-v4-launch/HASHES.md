# LW-V4 launch package hashes (SHA-256 of the final bytes)

| Artifact | Path in the prep branch | Path in the launch commit | SHA-256 | git blob |
|---|---|---|---|---|
| Phase manifest | `docs/evidence/lw-v4-launch/V4-PHASE-MANIFEST.json` | `docs/local-worker/v4/V4-PHASE-MANIFEST.json` (mode M) | `d3f5cb283a383d11b51e599239ef5d4d0bf42f8e3624447f786c817315c582d8` | `a92ec01a86d2f6b3f0d91f80f9fd946b809faba8` |
| Assignment | `docs/evidence/lw-v4-launch/TASK.md` | `docs/local-worker/v4/LW-V4-TASK.md` (mode A) | `f02ed2149fd474f54ea2728c794539511f80b81b76842ebfbad1e9855279bd3d` | `096e467eef92304bddd2b7fcdc79d72f2558fe5f` |
| Allowlist (8 lines) | `docs/evidence/lw-v4-launch/ALLOWLIST.txt` | `docs/local-worker/v4/LW-V4-ALLOWLIST.txt` (mode A) | `80eae73ab59bee62a3798e6d1a9df3876a2dc773ac7c2963ff264a676e0f57d8` | `f7bfdc04bd34b027caff6a32e78ec0633f0081d2` |

| Object | Value |
|---|---|
| Source base (parent) | `acfacd2650f7b0d2533ecb79bde118992dfa2296` |
| Candidate launch commit | `dc476ca7553e110cb2f62d70f3d88d440832bc98` (branch `claude/lw-v4-launch-candidate`) |
| Candidate tree | `0a6530784efe327d26a7c77bc59445fa46e8a896` |

Verify: `git show dc476ca75:docs/local-worker/v4/V4-PHASE-MANIFEST.json | sha256sum` (and the two other paths) must print the values above; `git diff-tree --raw -r acfacd265 dc476ca75` must list exactly the three paths. The setup `--allowed` globs, the allowlist file given to the bridge `-ApprovedScopeFile` and `.local-worker/allowed-paths.txt` must all equal the allowlist bytes above. Any change to a byte changes the commit id: the launch reference is only the commit id after the lead publishes it.
