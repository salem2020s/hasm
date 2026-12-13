# LS-000: minimum-risk first productive Local SDK task (PROPOSAL, prepared by Cloud, not started)

Status: PREPARED. Nothing here activates workers: `local_workers_enabled` stays `false`, `docs/LOCAL-SDK-QUEUE.md` section 12 is unchanged, and `claim`/`admit` still refuse with exit 19 `WORKERS_DISABLED` until the owner runs the activation command. The staged activation in section 4 is a PROPOSAL that needs the owner's decision.

## 1. The task
Add the missing pure unit test for the existing read-only script `scripts/ops/classify-changes.sh` (deterministic change classifier, 48 lines, no test today): new file `tests/ops/classify-changes.test.js`, a Node `node:test` file that builds temporary git repositories under the OS temp directory (docs-only change -> `comprehensive_checks:false`; code change -> true; rename counted under both paths; sensitive paths listed; empty diff -> true; bad ref/base -> exit 2). It needs only `node`, `git`, `python3` (already required by the script). No PostgreSQL, no network, no NuGet, no heavy build slot, no npm install.

Why it cannot touch anything that matters:
- The only product-adjacent file it reads is the script under test, which is forbidden to write (`scripts/ops/**` is a built-in forbidden glob of the verifier; the worker could not edit it even if asked).
- Allowed paths (exactly the reservation `allowed_files`): `tests/ops/classify-changes.test.js` and `docs/evidence/ls-000/**` (RESULT.md with the command, exit code, head SHA). Both are new files: no existing file is modified, no deletion is allowed.
- Forbidden (built-in list in `scripts/ops/local-sdk/lib.js`, enforced by `check-diff`): `.github/**`, `tools/verify/**`, `CLAUDE.md`, `.claude/**`, `scripts/ops/**`, `scripts/session/**`, `scripts/test-pg/**`, `docs/LOCAL-SDK*`, `docs/local-sdk/**`, governance and coordination documents, every `**/Migrations/**`, `**/*.sql`, `package.json`, lockfiles, `**/.git*`. Everything under `src/**` (backend, accounting, inventory, frontend) is outside the allow-list, therefore refused as `FILE_NOT_ALLOWED`.
- The test is not wired into CI or `local-ci.sh` (both protected or forbidden). Wiring is a separate Cloud follow-up needing the owner's CI-change instruction; until then it runs by hand: `node --test tests/ops/classify-changes.test.js`. A test that is not wired cannot affect any gate.
- Accounting logic: none is read, written or executed.

Reservation template: `docs/local-sdk/examples/LS-000.reservation.json` (same placeholders as LS-001: `@ISSUED_AT_COMPACT@`, `@4HEX@`, `@CLOUD_SESSION@`, `@BASE_SHA_40_HEX@`, `@ISSUED_AT@`, `@CLAIM_DEADLINE@`, `@EXPIRES_AT@`; `lock_seq` and `fencing_token` are examples, use the live values). Branch `local/LS-000-classify-tests`, worktree `/var/lib/hasm-sdk/workers/ls-000`, `pg_workers: 0`, `heavy_build_slot: false`, 1 CPU share, 2 GiB RAM. A FAKE filled example (`LS-000.reservation.filled-example.json`, fake SHA, dated 2026-12-12) validates with `node scripts/ops/local-sdk-verify.js validate --reservation <file> --now 2026-12-12T10:05:00Z --authoring`; both are covered by `scripts/ops/local-sdk/tests/examples.test.js`.

## 2. End-to-end sequence (gate = item of LS-QUEUE section 12 or the install "Validate" gate it exercises)
| # | Who | Step | Skipped vs LS-001 | Gate exercised |
|---|---|---|---|---|
| 1 | Cloud | Fill the template (live `lock_seq`/token, base = current `origin/main`), commit it to `local-sdk-coordination`, write the trusted lock facts (`docs/local-sdk/make-facts.js`), tell the owner the id | no | reservation contract (sec. 11), issuer attestation |
| 2 | Owner | Create worktree `/var/lib/hasm-sdk/workers/ls-000` at `base_sha` on `local/LS-000-classify-tests`, owned by the worker uid | same, no PG data dir | worker/uid separation |
| 3 | Owner | `local-sdk-task fetch`, install the facts, `reserve` as the broker user | same | 12a Validate PASS, broker state |
| 4 | Owner | Run the activation command (Stage 1, section 4); `Start-HasmLocalSdk.ps1` | same | 12e activation, 12b self-check |
| 5 | Owner | **No `prefetch`, no `prepare-base`, no PG boundary** | SKIPPED | (12c is PG/NuGet only) |
| 6 | Worker | Console `claim`, then edits only the two allowed paths with the file tools, runs `node --test tests/ops/classify-changes.test.js` through the sandboxed runner, commits through `local-sdk-task commit` (fence trailer), checkpoints every 30 min | PG run replaced by one node run | tool allow-list/hook, allowed-file enforcement, fencing, containment |
| 7 | Owner/WSL | `export-bundle.js` (as root, outside the sandbox); write the printed sha256 down | same | broker/bundle path (F-04) |
| 8 | Owner | `Import-HasmLocalSdkBundle.ps1 -ExpectedSha256 ...`, review `git diff origin/main...local/LS-000-classify-tests` yourself | same | bundle verification |
| 9 | Owner | `git push --dry-run` then `git push origin local/LS-000-classify-tests` (own credentials, never main, never force) | same | manual-push decision F-04 |
| 10 | Cloud | `git fetch`, `check-diff`, `verify-push` (`docs/LOCAL-SDK-LS001-MANUAL-PUSH.md` section 3); any violation = QUARANTINE | same | verifier intake |
| 11 | Cloud | Normal PR from the branch, independent full-diff review, exact-head hosted CI, merge under the Autonomous merge policy | same | merge gates unchanged |
| 12 | Cloud | If the branch was refreshed with main after review: `node scripts/ops/merge-only-check.js` (section 5) | n/a | review economy |

## 3. What stays NOT VERIFIED after LS-000 (stated honestly)
- Windows PowerShell 5.1 behaviour of the install, import and start scripts on real `C:\HASM\...` paths; Git Credential Manager; drvfs ownership/ACL of the transfer directory.
- That the real Claude Agent SDK honours the tool allow-list and hook (LS-000 is the first real exercise; the self-check in the staged proposal must pass BEFORE it).
- WSL2 containment of the worker uid beyond the negative control; real GitHub-side enforcement (no ruleset on `local/*`: unauthorized pushes are detected and quarantined, not prevented).
- Real PostgreSQL shards through the boundary and a real NuGet prefetch: NOT exercised at all by LS-000; they stay gates for LS-001 only.
- The unwired test: LS-000 proves the pipeline, not CI integration of the new test.

## 4. PROPOSED staged activation (OWNER DECISION; not applied; `docs/LOCAL-SDK-QUEUE.md` section 12 untouched)
Stage 1, non-PostgreSQL tasks only (LS-000 and similar doc/test-only reservations with `pg_workers: 0`), requires, recorded by the owner:
1. `Install` and `Test-HasmLocalSdkWindows.ps1` PASS on the owner machine, then `Validate-HasmLocalSdk.ps1` (windows-wsl-kit) with EVERY non-PG gate PASS (a skipped gate is NOT_VERIFIED and blocks);
2. the WSL containment negative control PASS;
3. the real-SDK check that the tool allow-list and the hook are honoured (worker has no shell and no git);
4. the LS-000 dry run: the existing `e2e_dry_run` gate (fake reservation), plus one LS-000 reservation validated with `--authoring` by the owner;
5. the activation command with the broker configured so that ONLY reservations with `pg_workers: 0` and `heavy_build_slot: false` are admitted (the broker/verifier enforcement of this restriction must exist and be tested before Stage 1; if it does not, Stage 1 is not safe and Cloud implements it first).
The PostgreSQL boundary check, the real PG shard and the real NuGet prefetch (12c) remain REQUIRED, and Stage 2 (LS-001 and any PG task) is not opened until the owner records them. Rollback: `Deactivate-HasmLocalSdk.ps1`. Cloud never waits for the Local SDK.

## 5. Helper: `scripts/ops/merge-only-check.js` (registered here only; no CI or protected file change)
Mechanical proof of the "merge-only refresh" property used by reviewers. `node scripts/ops/merge-only-check.js --prior <approved head> --new <new head> [--main origin/main] [--old-main <sha>] [--repo <dir>]` prints one JSON line (verdict, reasons, evidence: parents, old/new main, sha256 of each compared diff) and a PASS/FAIL line. PASS needs: (P) `new` has exactly the parents `[prior, M]`, M reachable from main; (D) `git diff prior..new` equals `git diff oldmain..M` byte for byte; (S) the PR's own diff (`oldmain...prior` versus `M...new`) is unchanged. Exit 0 PASS, 1 FAIL, 2 usage/git error. Conservative: a file touched on both sides can FAIL and then needs the manual check. Tests: `scripts/ops/tests/merge-only-check.test.js` (temporary repos; negative cases: smuggled file, edited PR file, altered main content, wrong parent order, non-merge commit, non-main second parent). It supports, and does not replace, the reviewer's own check and every merge gate.
