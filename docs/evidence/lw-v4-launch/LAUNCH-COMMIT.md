# LW-V4 launch commit construction

Mode: a metadata-only DIRECT CHILD of the base (precedent: `launch/lb-master-03-full` @ 9b9a8a9ba, two added files on an approved base). Here three paths change, no source file:
- `docs/local-worker/v4/V4-PHASE-MANIFEST.json`: mode (A) MODIFY. The base already carries the earlier manifest (P-REPORTING, P-OPERATIONS); it is replaced by the admitted P-M4-1, P-M4-2, P-M4-3. V09 reads the manifest only with `git show <BASE_SHA>:docs/local-worker/v4/V4-PHASE-MANIFEST.json` from the pinned base (`load_phase_manifest`), so the manifest must be inside the pinned commit itself: hence the launch commit IS the base the owner passes to setup.sh (`--base`). V09 also requires the base to be an ancestor of the worker HEAD (true) and refuses a changed manifest later.
- `docs/local-worker/v4/LW-V4-TASK.md` and `docs/local-worker/v4/LW-V4-ALLOWLIST.txt` (added): hash-bound copies of what the owner gives to setup.sh (`--brief`, `--allowed`). V09 does not read them from git; the clone's `.local-worker/TASK.md` and `allowed-paths.txt` and the kit copies come from setup.sh. They are under `docs/local-worker/**`, which the owner bridge treats as protected and the allowlist does not contain, so Local cannot write them or the manifest.

Construction (git plumbing, temporary index, nothing in the working tree):
```
export GIT_INDEX_FILE=<scratch>/idx; git read-tree acfacd2650f7b0d2533ecb79bde118992dfa2296
git update-index --add --cacheinfo 100644,<blob>,<path>   # three times
T=$(git write-tree); git commit-tree $T -p acfacd2650f7b0d2533ecb79bde118992dfa2296 -m <message>
```
Result: commit `dc476ca7553e110cb2f62d70f3d88d440832bc98`, tree `0a6530784efe327d26a7c77bc59445fa46e8a896`, single parent the base. Author and committer are `Claude <noreply@anthropic.com>` dated 2026-12-16T12:00:00Z (reproducible: the id depends on these; the lead may rebuild with another identity, then the SHA changes and every statement below applies to the new SHA).

## Checks executed (offline)
- `git diff-tree --raw -r acfacd265 dc476ca75`: exactly `A docs/local-worker/v4/LW-V4-ALLOWLIST.txt`, `A docs/local-worker/v4/LW-V4-TASK.md`, `M docs/local-worker/v4/V4-PHASE-MANIFEST.json`.
- V09 itself (`hasm_console_v09.py` copied by `git show origin/chatgpt/console-v08:...` into scratch): in a scratch clone prepared like setup.sh (branch `local/LW-V4` at the candidate, no-push remote, `.local-worker/{BASE_SHA,allowed-paths.txt,TASK.md,commands.json}`, kit scope copies, a scratch stand-in for the owner-installed `run-local-v4-e2e.sh` with its sha256 receipt) `python3 -I hasm_console_v09.py --supervised --phase-check --workdir <clone>` exited 0 and printed task `LW-V4`, base `dc476ca7553e110cb2f62d70f3d88d440832bc98`, `allowed_entries: 8` and the three phases with `capabilities: ["real-backend-e2e"]`. Real `parse_phase_manifest`, `load_phase_manifest` (git show from the pinned base, ancestor check) and `e2e_runner` ran.
- V09 `allowed_write` against the 8 globs: allowed for all 12 sample new paths (api-client/lw files, aggregation page and test, both catalogs, StatementImportPage and test, e2e-lwv3 specs, docs/evidence/lw-v4 files); denied for the manifest, TASK copy, screenRegistry.tsx, api-client index.ts, messages.ts, packages/ui, Lw16/kit, existing specs, support.ts, `.github/**` and `BankWorkbenchPages.tsx`. Output: `allowcheck.txt` in the scratchpad (reproduce with the V09 function; not committed).
- V09 `phase_state_decision` sanity: DONE, BLOCKED-PARTIAL with N-1, DONE rows -> `WAITING` (structural only).
- V09 offline suite (`python3 -m unittest test_hasm_console_v09` in a scratch copy of the file from `origin/chatgpt/console-v08` @ 23ab0bd9f): Ran 25 tests, OK (the owner reported 18 passing on the owner machine; the branch now holds 25: same module, so the count differs from the relayed figure, reported as observed).
- Allowlist lines also satisfy the bridge pattern `^[A-Za-z0-9_][A-Za-z0-9._/*-]*$` (8 of 8).

## Publication (lead)
This candidate is pushed ONLY as `claude/lw-v4-launch-candidate` (verified with `git ls-remote`). The lead publishes the launch reference by pushing the same commit id to the launch ref (for example `launch/lw-v4`); do not rebuild the commit. setup.sh clones the origin and needs the commit reachable from a ref.
