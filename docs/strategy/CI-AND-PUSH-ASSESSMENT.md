# CI and push assessment: can intermediate pushes avoid hosted CI under the CURRENT configuration?

Status: documentation only, read-only inspection. I changed no workflow, ruleset, manifest or tool; protected files were only read. Basis `origin/main` `bdaf9a99`; GitHub REST read 2026-12-14. Labels: VERIFIED(source) = read from a file or REST response today; ESTIMATE; PROPOSED; UNVERIFIED. Two REST paths were refused by the agent proxy (`actions/permissions`, `actions/variables`: HTTP 403 "not permitted through this proxy"), so repository Actions settings and the variable `HASM_RUNNER_MODE` could not be read (UNVERIFIED; the owner's documented posture is hosted runners, `docs/CI-RUNNER.md`).

## 1. Verdict (3 lines)

1. YES: under the current configuration a push to any branch other than `main` (`claude/*`, `local/*`, `feature/*`, `docs/*`, `batch/*`, `codex/*`) triggers NO hosted CI as long as no pull request from it targets `main`: every workflow that runs on code listens to `push` on `main` only, or to `pull_request` with base `main`. VERIFIED(source) by the `on:` blocks of all 18 workflows and by the run lists of 11 such branches (0 runs each).
2. The owner's policy (no hosted CI for intermediate pushes; one comprehensive CI run after both batches are integrated; then the existing merge requirements) is therefore supported by simply NOT opening a PR until the final integrated head exists; the existing gates (`merge-gate` with `verify-head`, strict up-to-date rule, exact-head checks) then apply unchanged to that one PR.
3. No configuration change is required for the policy itself. Three risks of a very large final PR need measurement before it is opened; the minimal owner-approved change would be needed ONLY if a measured threshold is exceeded (section 8): the 3000-file cap of `verify-head` (a REST limit, solved by process, not config), the four-shard PostgreSQL job timeout (45 minutes), and the merge gate's 45-minute wait.

## 2. What triggers hosted CI (all `on:` blocks, VERIFIED(source) from `.github/workflows/*.yml` on main)

| Workflow (file) | Triggers | Path filter on pull_request | Notes |
|---|---|---|---|
| Backend (`backend.yml`) and Backend self-hosted | `push` to `main`; `pull_request` base `main` | `src/backend/**`, `tests/**`, the two backend workflow files | jobs: `backend-build-test` (timeout 30 min), four-shard `pg-shard` (timeout 45 min each, `--of 4` hard-coded), aggregator `postgres-integration` (timeout 20 min); concurrency group per PR ref, `cancel-in-progress` true for PR runs only |
| Frontend / Frontend self-hosted | same | `src/frontend/**`, `assets/branding/**`, workflow files | `frontend-build-test`, `e2e-smoke` |
| UI geometry | same | `src/frontend/**`, `assets/branding/**`, workflow | required check `ui-geometry` |
| E2E full-stack | `workflow_dispatch`; `push` main; `pull_request` base `main` | `src/frontend/**`, `src/backend/**`, `scripts/e2e-fullstack/**`, workflow | `e2e-fullstack` |
| Desktop / Desktop self-hosted | `push` main; `pull_request` base `main` | `src/desktop/**`, `src/frontend/**`, `assets/branding/**`, workflow files | `desktop-build` (Windows hosted runner) |
| Error-code parity | `push` main; `pull_request` base `main` | `src/backend/**`, workflow | `errorcodes-parity` |
| Verification / Verification self-hosted | `push` main; `pull_request` base `main`, types opened, synchronize, reopened, labeled, unlabeled, edited | none (always on) | `docs-traceability`, `ci-guard`, `secret-scan`, `dependency-scan`, `guard-selftest` |
| Merge gate (`merge-gate.yml`) | `pull_request` base `main`, types opened, synchronize, reopened, ready_for_review, labeled, unlabeled, edited | none; no draft condition | job `merge-gate` (timeout 55 min): `verify-head.js --wait 2700 --grace 300 --require-trusted-checkout`; checks out the BASE branch only |
| Picomatch validation | `push` main; `pull_request` base `main` | `tools/verify/**`, manifest, workflow files, `src/frontend/**`, `src/desktop/**`, `assets/branding/**` | two required checks when touched |
| Linux verification | `push` main; weekly `schedule` (Sunday 03:17 UTC); `workflow_dispatch` | none | recent scheduled runs: skipped, one startup_failure (VERIFIED run list) |
| Desktop package, Windows test package, Windows test smoke, Windows upgrade rehearsal | `workflow_dispatch` only (desktop-package also `pull_request` on its own two paths) | n/a | manual evidence workflows, never a merge gate |

No workflow has a `push` trigger for any branch other than `main`, no `branches-ignore` pattern, no tag trigger, no `pull_request_target`.

## 3. Evidence that pushes without a PR run no CI (VERIFIED(source): `gh api repos/salem2020s/hasm/actions/runs?branch=<name>`, total_count)

| Branch | Hosted runs | Branch | Hosted runs |
|---|---|---|---|
| `claude/pkg-lic` | 0 | `claude/lw-m12-installer` | 0 |
| `claude/pkg-m2b` | 0 | `docs/strategy-batches` (this work) | 0 |
| `claude/pkg-backup` | 0 | `docs/lw-m15-package` | 0 |
| `claude/pkg-purch` | 0 | `codex/rm8-frontend` | 0 |
| `local/LW-M13` | 0 | `local/LW-M14` | 0 |

Contrast, same repository the same day: `claude/batch-int-1` (PR #816) 27 runs and `claude/batch-int-2` (PR #817) 43 runs, all `pull_request` events (Backend, Frontend, Desktop, UI geometry, E2E, Verification, Merge gate, Error-code parity, Picomatch and their self-hosted skips). Of the last 100 `push` runs listed by the API all 100 are on `main`. VERIFIED(source).

## 4. What happens when a PR to `main` is opened, updated or touched

1. Opening (draft or ready): the full set above runs on the PR head for every path the diff touches (path filters), plus the always-on verification jobs and `merge-gate`. A draft PR is not exempt: no workflow has a draft condition (the merge-gate comment states it explicitly). Measured on PR #817 (3 pushes): Backend 1,454 s (cancelled by the next push), 1,382 s (failure), 1,813 s (success); E2E full-stack 1,087 to 1,280 s; Frontend about 280 s; Desktop 160 to 230 s; UI geometry about 150 s; Merge gate 1,444 s cancelled, 1,402 s failed (waited for the failing Backend), then 52 s success when everything was already green (VERIFIED run list). Worst PostgreSQL shard on the passing run: 1,646 s (shards 1,138, 1,012, 1,297 s).
2. Every push to the PR head (`synchronize`), every `update-branch` (it creates a merge commit on the head, a new SHA), every label change or description edit (`labeled`, `unlabeled`, `edited` on Verification and Merge gate) starts new runs. Superseded PR runs of Backend are cancelled by the concurrency group, but every head still consumes runner time until cancelled.
3. A PR whose base is NOT `main` triggers nothing (all `pull_request` blocks say `branches: [main]`, with one exception: `desktop-package.yml` has a `pull_request` trigger without a base filter, but only for changes under `.github/workflows/desktop-package.yml` or `scripts/windows-preview/**`); this is an alternative for a review-only PR into an integration branch, but it also bypasses the merge gate, so it must not be used as a substitute for the final PR.
4. After the merge to `main`, the `push` runs repeat everything on the merge commit (Backend 25 to 41 minutes with queue, audit section 2.4); a failure there suspends further merging (`CLAUDE.md`), and `verify-head.js --main-push <sha>` reports unfinished runs.

## 5. Branch protection facts (VERIFIED(source) REST)

- Classic branch protection: `GET branches/main/protection` returns 404 "Branch not protected".
- Ruleset `ProtectMain` (id 27403223, active, target default branch, no bypass actors): deletion forbidden; non-fast-forward forbidden; pull request required (0 required approvals, `require_extra_approval_for_unattributed_changes` true, merge methods merge/squash/rebase allowed); required status checks (strict policy TRUE, i.e. the head must be up to date with `main`): `ci-guard`, `secret-scan`, `dependency-scan`, `docs-traceability`, `guard-selftest`, `merge-gate` (integration id 15368 = GitHub Actions).
- `.github/required-checks.json`: 15 manifest entries (backend-build-test, postgres-integration, frontend-build-test, e2e-smoke, ui-geometry, errorcodes-parity, e2e-fullstack, desktop-build, docs-traceability, ci-guard, secret-scan, dependency-scan, guard-selftest, picomatch-policy-validation, picomatch-artifact-inspection); `verify-head.js`, run by `merge-gate` from the base branch, makes every manifest check whose paths the PR touches mandatory on the exact head SHA, requires the head to contain the base tip and refuses a PR listing 3000 or more files.

## 6. Mapping of the owner's policy onto the current configuration

| Owner policy element | Current configuration | Supported without change? |
|---|---|---|
| Frequent progress pushes to `claude/*`, `local/*`, feature branches cost no hosted CI | no push trigger outside `main` (section 2) | YES, evidence section 3 |
| One comprehensive hosted CI run only after BOTH batches are complete and integrated | the first PR opened runs everything; so open it only for the final integrated head | YES, by process: no PR (not even Draft) before then |
| Then the existing merge requirements | ruleset + `merge-gate` + `verify-head --expect-sha`, independent full-diff review, mergeable, `--match-head-commit` | YES, unchanged |
| Final integration branch | one branch `integration/...` (any name outside `main`) merging both batch branches; pushes to it are CI-free until the PR exists | YES |

Implications for the final PR: (a) it touches everything, so EVERY manifest check is mandatory (backend, PostgreSQL, frontend, e2e-smoke, ui-geometry, errorcodes-parity, e2e-fullstack, desktop-build, the five always-on, and picomatch if tools or manifest are touched); (b) the head must contain the current `main` tip at the moment `merge-gate` and the ruleset evaluate: any other merge to `main` during the run (for example PR #818) makes the PR "behind", forces `update-branch` or a merge of `main`, creates a new head and repeats the whole run, so `main` must be frozen for the window (PROPOSED: no other merge to `main` from the moment the final PR is opened until it is merged); (c) exact-head verification (`node tools/verify/verify-head.js --pr <n> --expect-sha <sha>` run from `main`'s copy) and `gh pr merge --merge --match-head-commit <sha>` apply to that one head; (d) a protected-file change inside the integrated branch (installer exemption patch, protected diffs, licensing CI patches) needs the owner's recorded exact-hash instruction and the label `ci-change-approved` applied by the owner, so BATCH-2's protected items should be applied only in the integration branch after the owner's sitting D, never earlier; (e) independent reviews run on the same exact head in parallel with CI (`docs/PRE-MERGE-TARGET-VALIDATION.md`), so the review of a very large diff must be planned by milestone (each milestone head reviewed while the batch is still being built) and the final full-diff review is a delta-confirmation plus a full-diff pass by an independent session.

## 7. Risks of one very large final PR (with numbers)

| # | Risk | Evidence / estimate | Mitigation |
|---|---|---|---|
| R1 | `verify-head` refuses a PR with 3000 or more files (`FILE_CAP = 3000`, REST `pulls/<n>/files` limit) | VERIFIED(source) constant in `tools/verify/verify-head.js`. Size history: PR #816 188 files, PR #817 166, the 12 merges of 2026-12-14 about 488 files. ESTIMATE for the whole remaining program: 1,500 to 4,500 files (about one file per 0.5 to 1 agent-hour of the inventory total of 2,267 h) | measure the number of lines of `git diff --name-only origin/main...HEAD` on the integration branch continuously; if above about 2,500, do NOT open one PR: split by head, see section 8 (process, no config change) |
| R2 | PostgreSQL shard time vs 45-minute job timeout: registry header 3,634 tests today, worst shard 1,646 s (27.4 min) on 3,580 tests | ESTIMATE: fixed part about 6 min, test part about 21 min for the worst shard; +40 percent tests gives about 35 min, +68 percent about 42 min, beyond about +75 percent (about 6,350 tests) the timeout is exceeded; the remaining program adds an estimated 800 to 1,800 PostgreSQL facts (LW-M14 alone added 53, LW-M13 29) | recompute the registry once; project the worst-shard time from the integrated count before opening; if projected above about 38 min the shard count must rise (protected workflow, section 8) |
| R3 | Merge gate waits at most 2,700 s plus a 300 s grace; if Backend takes longer the gate fails closed | Backend passing run 1,813 s today; at +40 percent about 2,500 s (inside), at +68 percent about 2,900 s (outside) | re-run the failed `merge-gate` job after Backend finishes (allowed: the job is read-only); if every run exceeds, raise `--wait` (maximum 7,200 in the tool; protected workflow change) |
| R4 | `main` moves while the PR runs (strict policy) | VERIFIED(source) ruleset strict true and `verify-head` base-tip containment; PR #818 is open now and may merge | freeze `main` for the window; merge #818 before the final PR is opened |
| R5 | Registry conflicts: same-line edits of the header in `backend.yml` from several branches | VERIFIED(source) audit sections 9.4 and 20.9 | registry bookkeeping only in the integration branch, once, raise-only (DP-02) |
| R6 | Runner and queue capacity: the PR starts about 25 jobs at once (Backend 4 shards, E2E, Desktop on Windows, UI geometry, ...) | Backend queued 27 minutes on a push run on 2026-12-14 (audit section 2.1); repository Actions budget is $0 with stop-at-limit (`docs/CI-RUNNER.md`; public repository, GitHub-hosted runners: UNVERIFIED that no cap applies, the settings API was proxy-blocked) | schedule the final run outside other CI activity; no other PR open |
| R7 | One failure costs one full cycle (about 30 to 50 minutes) and a new head | MEASURED PR #817: 3 heads, 1 failed Backend | run `scripts/ops/local-ci.sh` completely and `scripts/test-pg/cloud-validate.sh` for every PostgreSQL class on the final head BEFORE opening; independent review done; the first hosted cycle then confirms |
| R8 | Required-check pending on a very large PR (Windows hosted `desktop-build`, e2e) | VERIFIED durations: Desktop 160 to 230 s, E2E up to 1,280 s | none beyond waiting; merge-gate polls every 30 s |
| R9 | Rate limits | `verify-head` polls REST every 30 s with the workflow token; one PR at a time uses a few hundred calls (ESTIMATE); repository-wide Actions concurrency limits are plan-dependent and UNVERIFIED | none needed for a single PR |
| R10 | A reviewer cannot hold a 150,000-line diff in one pass | audit section 13 notes Opus full-diff reviews of 140-file batches were completed | per-milestone independent reviews with recorded heads; final full-diff review by milestone slices that sum to the whole diff |

## 8. If a change is needed: the MINIMUM, for explicit Product Owner approval (nothing below is applied or prepared as a patch by me; all are protected files)

A. Nothing is needed for the policy itself (verdict 2).
B. If R1 is hit (3000 or more files): NO configuration change helps (the cap is the GitHub REST limit that the tool deliberately honours; weakening it is out of the question). Process alternative inside the current rules: two sequential PRs from the same integration branch, the second head containing the first: PR-1 head = the first half of the integration (BATCH-1 milestone commits) merged with its own full CI; PR-2 head = final integration, its diff against the new `main` is the remainder. This gives two comprehensive CI runs instead of one and is still entirely free of intermediate CI. Reason: GitHub's per-PR file listing is capped at 3000.
C. If R2 is hit (projected worst shard above about 38 minutes): raise the shard count from 4 to 6 in `.github/workflows/backend.yml` (matrix `shard: [1, 2, 3, 4]` and the two `--of 4` occurrences plus the shard registry arithmetic of `tools/verify/pg-shard.js` which takes `--of`), a protected workflow change needing the owner's explicit instruction and the label `ci-change-approved`. Reason: only the number of parallel shards reduces the worst-shard wall time; the timeout itself (45 min) should not be raised.
D. If R3 is hit repeatedly (Backend above 45 minutes): raise the `--wait` argument of the merge gate (`merge-gate.yml`, tool maximum 7,200 s) while keeping the job timeout above it; protected. Prefer fixing R2 first, since it is the cause.
E. Not recommended and not needed: any `branches-ignore`, `paths-ignore` or label-gated skipping of required checks (it would weaken the exact-head rule).
F. Preconditions that are process, not configuration: no PR, not even a Draft, from an integration branch until the final head; never name a branch the same as a branch that has an open PR; apply protected diffs in the integration branch only after the owner's exact-hash authorization.

## 9. Uncertainties

1. `actions/permissions` and `actions/variables` were not readable (proxy 403): a repository setting that disables or restricts workflows for some branches, and the value of `HASM_RUNNER_MODE`, are UNVERIFIED; the run lists of section 3 show the actual behaviour for the tested branches.
2. Hosted-runner capacity and cost behaviour for an unusually large run is not measurable here (R6, R9).
3. The file-count and PostgreSQL-count projections (R1, R2) are linear extrapolations from small samples; they must be re-measured on the integration branch.
4. `linux-verification.yml` scheduled runs show `skipped` or `startup_failure`; I did not investigate it (it is not a required check).

## Re-verification before implementation (2026-12-14, Batch 0 consolidation session)

Method: the `on:` block of every file in `.github/workflows/` on `origin/main` `edfe3889` was parsed (YAML) and read. Result (VERIFIED):

- 13 of 16 workflows trigger on `push` only for `branches: [main]`; none triggers on a push to `claude/*`, `local/*`, `feature/*`, `docs/*`, `batch/*` or `codex/*`.
- Every `pull_request` trigger targets `main` (merge-gate and verification workflows on all PRs to `main`; the others path-filtered). `desktop-package.yml` lists `pull_request` paths without a branch filter: it still fires only for a PR event. No `pull_request_target`, no `create`/`delete`, no `workflow_run` chain on branch pushes.
- `windows-test-*`, `windows-upgrade-rehearsal` and `desktop-package` are `workflow_dispatch` (manual); `linux-verification` has a weekly schedule on the default branch and a `main` push trigger.
- Therefore the deferred-hosted-CI policy of the master directive (no hosted CI for intermediate pushes, no intermediate or draft PRs) holds with the current configuration; NO protected CI change is needed. The `CLAUDE.md` sentences that call for a Draft PR per phase and per-push CI monitoring are superseded for Batch 1/2 by the Local-First workflow section (no PR and no hosted CI per small task); no conflict needing owner resolution was found.
- Unchanged: opening the single batch PR to `main` starts every required check; exact-head `verify-head`, independent full-diff review and the pre-merge target-platform validation apply as before. Post-merge `main` runs continue. Not verified here: that GitHub ruleset or repository settings add other triggers (the settings are not readable from the repository).
