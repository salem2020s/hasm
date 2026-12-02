# HASM — CI runner strategy (hosted by default, self-hosted fallback)

Purpose: use the free GitHub-hosted allowance first and never pay: the repository's Actions budget is $0 with "stop usage when the budget is reached", and nothing here changes billing. When the free allowance is not available, the same checks run on the self-hosted Windows runner `vm-test`. Owner-approved hybrid strategy (2026-11-16). This file is the operating and hardening guide.

## Runner mode (how the switch works)
The repository variable **`HASM_RUNNER_MODE`** selects where the mandatory checks run:

| Value | Where the mandatory checks run |
|---|---|
| unset or `hosted` (default) | GitHub-hosted runners: Linux (`ubuntu-latest` / `ubuntu-24.04`) for build, tests, PostgreSQL service container, Playwright/Chromium and all verification jobs; `windows-latest` only for the Tauri desktop build (billed at twice the Linux rate). |
| `self-hosted` | `vm-test` (`self-hosted, Windows, X64`): the same checks, same check names, with a disposable PostgreSQL 18 cluster created by the job. |

Mechanics: every workflow file `X.yml` holds the hosted jobs (`if: vars.HASM_RUNNER_MODE != 'self-hosted'`); `X-selfhosted.yml` holds jobs with the SAME job ids (= required check names, no job-level `name`) gated by `vars.HASM_RUNNER_MODE == 'self-hosted'` and by the same-repository condition. The job of the other mode is skipped. `tools/verify/verify-head.js` ignores a skipped run only when a run of that name really executed; a check that was skipped everywhere is refused, and a failed, cancelled or pending run still blocks. `.github/required-checks.json`, the PostgreSQL expected-count registry (single source in `backend.yml`) and the CI weakening guard are the same in both modes.

Switching is manual and explicit: `gh variable set HASM_RUNNER_MODE --body self-hosted` (or `hosted`), or Settings > Secrets and variables > Actions > Variables. **There is no automatic switch when the free minutes run out**: GitHub raises no such event and none has been implemented or demonstrated. With the $0 budget and "stop usage" enabled, hosted jobs stop running when the allowance is exhausted (they fail or stay queued); the owner or the agent then sets `self-hosted`, and the checks of the exact head SHA are re-run (push or "Re-run all jobs"). Until a check of the exact head SHA has really run and passed, the PR stays unmerged. If vm-test is offline in `self-hosted` mode, checks stay queued, never silently skipped.

## What runs where in each mode
| Check (job id) | `hosted` mode | `self-hosted` mode |
|---|---|---|
| `backend-build-test`, `postgres-integration` | ubuntu (PostgreSQL 16 service container) | vm-test (own PostgreSQL 18 cluster on port 5439) |
| `frontend-build-test`, `e2e-smoke` | ubuntu; Chromium installed by Playwright | vm-test; installed Google Chrome |
| `desktop-build` (Tauri 2) | `windows-latest` (billed 2x) | vm-test |
| `docs-traceability`, `ci-guard`, `secret-scan`, `dependency-scan`, `guard-selftest` | ubuntu | vm-test |
| `Linux verification` (`linux-*`) | skipped (the hosted jobs already are Linux); on demand only | after merges (build, tests), weekly (PostgreSQL, Chromium), on demand |

Cost: the hosted mode bills roughly 50 to 60 minutes per full pull-request run (about 25 of them for the Windows desktop build, which is path filtered). Keep `cancel-in-progress` (a push cancels the superseded run), avoid needless pushes, and run focused tests locally. In `self-hosted` mode pull requests bill nothing; the Linux verification bills about 4 minutes per merge plus about 22 per week.

The Playwright smoke tests run on hosted Linux by default. On vm-test they also pass in pull-request jobs since the git-info fix (see "Resolved" below); the tests are never skipped or weakened in either mode.

## Cost controls in the workflows
* `concurrency` with `cancel-in-progress` for pull requests only: a newer push cancels the superseded run; pushes to `main` are never cancelled.
* `paths` filters unchanged; documentation-only pull requests run only the always-on verification jobs.
* `timeout-minutes` on every job; npm and dotnet use the runner's persistent caches (setup-node cache).
* Run focused tests locally while developing; the complete regression runs in the pull request before merge.

## PostgreSQL on the runner (no Docker, no service container)
`postgres-integration` creates its OWN disposable cluster with the PostgreSQL 18 binaries installed on the runner: `initdb` into `%RUNNER_TEMP%\hasm-pg-ci`, loopback only, private port **5439**, per-run random passwords and fingerprint (masked in logs), the restricted roles `hasm_test_admin` and `hasm_test_roleadmin`, the identity marker database and the same inventory assertion as before; it is stopped and deleted at the end of the job (`if: always()`). It refuses to start when the port is in use and never uses 5432 (development) or 5433 (standing local test cluster).
The test safety gate (`PostgresClusterIdentity`) accepts this cluster only when ALL hold: the job is a GitHub Actions job on a `self-hosted` runner that exported `HASM_CI_PG_DIR`; the port is exactly 5439; loopback host and the disposable acknowledgement; the marker database carries the per-run fingerprint; and only built-in databases and `hasm_test_` databases exist. `SafetyGateTests` cover every refusal. The expected-count registry is verified by `tools/verify/pg-trx-check.js` (exact count per class, all Passed) from the single registry in `backend.yml`, which `ci-guard` protects against lowering.

## Sharded PostgreSQL suite on hosted runners: re-runs (D-315)

On hosted runners the required check `postgres-integration` aggregates four `pg-shard` jobs. Their result files are bound to the run id, the run ATTEMPT and the SHA, so only GitHub's "Re-run all jobs" can turn a failed run green. "Re-run failed jobs" (or re-running only the aggregator) keeps the attempt-1 result files of the shards that passed and the aggregator then refuses them: it fails closed, never green. The aggregator uses `always()` so that it fails red when a shard failed; on a cancelled, superseded pull-request run it therefore also starts and fails on the stale SHA, which has no effect on the exact-head gate. Push runs on `main` are never cancelled (cancel-in-progress applies to pull requests only). The self-hosted twin keeps the unsharded suite.

## PostgreSQL client tools (restore drill, Phase 4.3)
`BackupRestoreDrillTests` runs `pg_dump` and `pg_restore` from `PATH` against the disposable server. Their MAJOR version must equal the server's (a newer `pg_dump` refuses an older server, and a dump is not guaranteed to restore on an older one). Hosted mode: the ubuntu-24.04 runner image provides the PostgreSQL 16 tools and `backend.yml` asserts the match before the tests. Self-hosted mode (server 18): the runner must have the PostgreSQL 18 client tools on `PATH` (`HASM_CI_PG_DIR\bin`); nothing else in the workflow changes. The self-hosted twin (`backend-selfhosted.yml`) asserts the same match before the tests (added per owner decision D-084, 2026-11-21): it reads `server_version_num` from the disposable cluster and fails if `pg_dump` or `pg_restore` on `PATH` is missing or has another major version. The tools validate the server certificate with the configured root certificate, or (client major 16 or later only) the system trust store when none is configured; with an older client and no configured certificate the call is refused before the tool starts (`ssl_root_certificate_required`). Vendor installs that rely on `LD_LIBRARY_PATH` are not supported (the tool environment is cleared).

## Security model (self-hosted mode)
* The runner is a **repository-level** runner. The repository is **intentionally public for now** (owner decision 2026-12-02, D-336, `docs/OWNER-DECISIONS-2026-12-02.md` item 8, `CLAUDE.md`); earlier text of this file that assumed a private repository is superseded, see "Public repository: self-hosted runner risk" below. Every self-hosted job additionally carries `if: github.event_name != 'pull_request' || github.event.pull_request.head.repo.full_name == github.repository`, so an UNMODIFIED fork pull request or an accidental run is skipped there (a skipped job leaves its required check unsatisfied, which fails closed for merging). This guard is NOT a security boundary against a hostile fork: a fork pull request runs the workflow files of its own merge ref and can delete the `if:` or add the runner label; the real controls are GitHub-side (see "Public repository: self-hosted runner risk"). **`pull_request_target` is forbidden** (ci-guard refuses it; a test scans all workflows).
* Workflows run with `permissions: contents: read`, `persist-credentials: false` on every checkout, no repository secrets are used by any job, and nothing is deployed from CI.
* Jobs run as the Windows service account of the runner (verified: `NT AUTHORITY\NETWORK SERVICE`, not the developer account, not an administrator). It cannot read `C:\Users\salem`, `C:\HasmDev` or `C:\HasmTest\secrets` (owner-only ACLs, verified with `icacls`).
* One job at a time (a single runner), work folder `C:\ActionsRunner\actions-runner\_work`, temporary clusters under the job's `RUNNER_TEMP`.
* A change to `verification.yml`, any `*-selfhosted.yml`, `required-checks.json`, `secret-scan-allow.json`, `CODEOWNERS`, `tools/verify/**` or `CLAUDE.md` is a protected change: it needs the `ci-change-approved` label and an explicit owner instruction (CLAUDE.md, Autonomous merge policy).

## Residual risks and manual hardening (owner actions; the agent does not change machine-wide settings)
1. **`C:\Projects` and `C:\HasmTest` (except `secrets`) are writable by `Authenticated Users`**, which includes `NETWORK SERVICE`. A malicious workflow change that is merged, or one run before it is reviewed, could modify or read the working copies and the standing test cluster's files. Recommended: remove `Authenticated Users` from the ACL of `C:\Projects` and `C:\HasmTest` (keep `salem`, Administrators, SYSTEM), e.g. `icacls C:\Projects /inheritance:r /grant:r "vm-test\salem:(OI)(CI)F" "BUILTIN\Administrators:(OI)(CI)F" "NT AUTHORITY\SYSTEM:(OI)(CI)F"` (run as administrator; review first).
2. The runner shares the VM with development: a heavy job slows interactive work, and a job could in principle start processes as NETWORK SERVICE. Recommended: keep the runner service on its non-interactive account, do not add it to any group, and leave Remote Desktop and file shares closed to it.
3. Pull requests are trusted only because collaborators are trusted. The repository is public (D-336), so this reasoning does not cover fork pull requests; see "Public repository: self-hosted runner risk" below. Require review of workflow changes (CODEOWNERS covers `.github/`).
4. Jobs that download tools (setup-node, dtolnay/rust-toolchain, npm, NuGet, rustup) trust those sources; versions of the third-party actions are tags, not commit SHAs (same as before the migration). Pinning them to SHAs is a recommended later hardening.
5. Google Chrome (installed machine-wide) is used by the browser smoke tests; the Playwright-downloaded Chromium is not used on the runner.
6. When the runner is offline, merges wait. When more capacity or stronger isolation is needed, use a dedicated VM (or a second runner account) for CI and move the label set accordingly.

## Public repository: self-hosted runner risk (owner-visible item, 2026-12-02)
Status: the repository is intentionally public for now (D-336). GitHub's guidance is that a self-hosted runner on a public repository can be made to run untrusted code from fork pull requests, because anyone can open one; the runner machine (`vm-test`) would then execute that code. The repository files cannot prevent this: for `pull_request` events GitHub runs the workflow files from the pull request merge ref, which contain the fork author's own edits, so a fork author can remove the `if:` guard or add `runs-on: [self-hosted, Windows, X64]` to any workflow. The `HASM_RUNNER_MODE` variable gates only the repository's own job definitions and does not stop such an edited workflow either. A registered, online runner is reachable regardless of the mode. In the default `hosted` mode the repository's own jobs do not use `vm-test`, but that alone does not protect it.

**Verified by the agent from the repository files (2026-12-02, `main` = `ec5b5a2`):**
* Every job of the four `*-selfhosted.yml` files (`backend`, `desktop`, `frontend`, `verification`: 11 jobs) is gated by `vars.HASM_RUNNER_MODE == 'self-hosted' && (github.event_name != 'pull_request' || github.event.pull_request.head.repo.full_name == github.repository)`, so an unmodified pull request from a fork is skipped on the self-hosted runner (it does not stop a fork pull request that edits the workflow, see above). A test in `tools/verify/tests/ci-migration.test.js` asserts this exact condition on every job of every `*-selfhosted.yml`.
* No workflow uses `pull_request_target`: `tools/verify/ci-guard.js` refuses it and the same test scans all workflows. No `*-selfhosted.yml` job reads `secrets.*` (the `secret-scan` job only runs `node tools/verify/scan-secrets.js`); each such file sets `permissions: contents: read`; every checkout in them uses `persist-credentials: false`.
* `.github/CODEOWNERS` lists `/.github/`, `/tools/verify/` and `/CLAUDE.md` for the owner. Whether it is enforced depends on a ruleset requiring code-owner review (the file itself says "effective once a ruleset enforces code-owner review"); that is a GitHub setting and is not verified here.
* The guard is a line in the workflow file of the pull request head. A fork pull request head is just as attacker-controlled as a same-repository branch, so the guard stops only unmodified fork pull requests and accidental runs; it does not stop a fork or collaborator pull request that edits workflows, nor a merged malicious workflow change. `ci-guard` and the `ci-migration` tests are checks that report after jobs have started, so they cannot prevent it either (see residual risk 1 and the protected-change rule above).

**Owner/GitHub-settings checklist, NOT VERIFIED by the agent (cannot be read from the repository). These GitHub-side controls are the primary defence:**
* Settings > Actions > General > "Fork pull request workflows from outside collaborators" is "Require approval for all outside collaborators" (the strictest option).
* Fork pull request workflows have no secrets and a read-only token (the GitHub default; no job here uses secrets).
* Whether the runner is registered at repository level or, if available, in a runner group restricted to this repository and to specific workflows (runner groups are an organization/enterprise feature and may not exist for a personal account).
* Whether the runner is currently online and registered at all (an online runner is reachable by a workflow edited in a fork pull request).
* Whether a ruleset or branch protection on `main` requires pull requests, the code-owner review and the required checks.

**Recommendation (one item for the owner; the agent decides nothing and changes no workflow, setting or visibility):** confirm the checklist above, first of all the fork pull request approval policy and that the maintainer never approves a fork run that touches workflows. While the repository is public and self-hosted mode is not in use, consider deregistering the runner or stopping its service (a registered online runner is reachable regardless of `HASM_RUNNER_MODE`; staying in `hosted` mode alone is not a protection). Further options: (b) restrict self-hosted jobs to `push` events on trusted branches (for example `main`), or (c) move to GitHub-hosted runners only. Options (b) and (c) change protected files (`*-selfhosted.yml`, `.github/**`) and need the owner's explicit instruction. Until decided, behavior is unchanged: the merge gate fails closed (a skipped required check stays unsatisfied), but the repository does not prevent code from running on the runner.

## Resolved: Playwright smoke tests hung in pull-request jobs on vm-test
Status (2026-11-16): **root cause identified (strongly supported by the A/B runs below; the stalled git process itself was not captured) and fixed** (PR #39); the tests are never skipped or weakened in either mode.

Root cause: in `pull_request` jobs Playwright's git-info plugin (`playwright/lib/plugins/gitCommitInfoPlugin.js`) reads `GITHUB_EVENT_PATH`, learns the PR base sha and runs `git fetch origin <base sha>` plus `git diff` to attach the PR diff to the report. The checkout uses `persist-credentials: false`, so on the Windows runner the fetch waits for a credential that never comes and the run never starts (the repository was private when this was diagnosed on 2026-11-16; whether the fetch would still wait now that it is public was not re-tested, and the fix is kept regardless) (no web server, no browser, no output). A push event has no PR base sha, so the fetch is skipped and the same command passed in 6.5 s.

Evidence (diagnostic pull request #38, closed, branch `ci/diag-pr`): the unmodified control run hung for the full 60 s with only a `conhost.exe` as descendant; with only `GITHUB_EVENT_PATH` removed the same command finished in 6.8 s; with all `GITHUB_*` variables removed it finished in 6.5 s. After the fix (`captureGitInfo: { commit: false, diff: false }` in `src/frontend/playwright.config.ts`, report metadata only) `e2e-smoke` passed in a pull-request job on vm-test in 1 m 5 s (PR #39). The earlier hypotheses (merge ref checkout, leftover process, antivirus) are not needed to explain it (antivirus was never tested directly).

Kept: the hang detector, the `playwright-diagnostics` artifact, trace and screenshot configuration.

## Verified on this migration
See the pull request description and `docs/review-records/PR-36-ci-runner.md` for the exact runs (job names, durations, head SHA).
