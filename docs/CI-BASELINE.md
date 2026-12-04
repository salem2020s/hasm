# CI baseline (measurement only, 2026-11-29)

Step 2 of the owner-adopted CI/CD optimization strategy: a baseline measured BEFORE any CI change. This document changes no workflow, branch, PR or setting. Everything below comes from the GitHub REST data (PR list, workflow runs, job metadata with step timings) and from the workflow YAML on `main` at `3a0b5a3`. Where the API does not expose a value it is listed under "Not measured". Prices and runner multipliers are assumptions, not facts.

## 1. Method and samples

| Item | Method | Sample |
|---|---|---|
| Create-to-merge | `merged_at - created_at` of closed PRs with `merged_at` set, newest-updated first | 60 merged PRs: 48, 182, 188, 201, 204, 206, 208-260 (all numbers in that range present in the list), 262 (2026-11-22 to 2026-11-29; #48, #182, #188 are older, long-lived) |
| PR class | Heuristic from branch prefix and title (the list endpoint returns no changed-file list): `docs/` branch or "documentation only" = docs-only (19); `(ui)`/tabs = frontend-only (3); title/branch naming a migration = migration-bearing (14); rest = other code (24) | same 60 |
| Run duration | `updated_at - run_started_at` of completed runs (wall-clock of the whole workflow run; on a `main` push it includes waiting in the concurrency group) | Backend PR runs 100 (22 branches, 2026-11-23 to 11-29); Frontend, Desktop, Verification 100 each; Picomatch 60; E2E full-stack 14 (all that exist); Desktop preview package 5 (all); Backend `main` push 24 completed (2026-11-23 19:20 to 11-29); Frontend/Desktop/Verification/Picomatch `main` push 63/63/21/35 |
| Job durations | `list_workflow_jobs` step timings of selected runs | Backend: 1 PR run (#258 head 73ffb3b) and 1 `main` push (#258 merge); other workflows: 1 PR run each (heads 9bc7c64, b56c0c0, ae4189f). These are single samples, not distributions |
| Reruns, cancels, failures | `run_attempt`, `conclusion`, head SHA and head commit subject of each run | as above |
| Self-hosted twins | conclusions of the `*-selfhosted.yml` and `linux-verification.yml` runs | 100 runs each (spot-checked inline for the rest) |

## 2. Headline numbers

| Metric | Value |
|---|---|
| Create-to-merge, all 60 PRs | median 2.07 h, mean 11.67 h (max 143 h; 5 PRs were open longer than 24 h); the 55 PRs under 24 h: median 1.83 h, mean 2.72 h |
| Backend PR CI (successful runs, n=56) | median 28.0 min, mean 30.4, max 44.9 |
| `postgres-integration` share of that wall-clock | about 96% to 99%: job 27.0 min of a 27.4 min run (PR sample); its test step alone is 25.3 min |
| Backend `main` push, successful runs (n=21) | median 40.5 min, mean 40.4, min 23.2, max 69.7 wall-clock; the jobs themselves take about 30 min (sample: 29.8 + 2.0), the rest is waiting in the `main` concurrency group (sample: 9.1 min) |
| Failed push runs on `main` in the sample | Backend 0 of 24 completed (21 success, 3 cancelled); Frontend 2 of 63; Picomatch 1 of 35; Desktop 0 of 63; Verification 0 of 21 |
| Reruns (`run_attempt` above 1) | 1 of 100 Backend PR runs (success on attempt 2, head 6fe27b2, PR #232); 0 in all other workflows |
| Cancelled PR runs | Backend 35 of 99 completed (360 wall-minutes); Frontend 4 of 35; Desktop 5 of 35; Picomatch 5 of 23; Verification 1 of 78 |

## 3. Create-to-merge by class (hours)

| Class | n | Median | Mean | Max |
|---|---|---|---|---|
| docs-only | 19 | 0.47 | 1.01 | 5.48 |
| frontend-only | 3 | 0.49 | 0.49 | 0.74 |
| other code (backend, tests, tooling) | 24 | 2.32 | 3.85 | 15.85 |
| migration-bearing | 14 | 6.88 | 41.93 | 143.01 |
| all | 60 | 2.07 | 11.67 | 143.01 |

The migration-bearing mean is dominated by stacked or long-lived PRs (#48, #234, #238, #247). Docs-only PRs do not run Backend on the PR (path filter) but do run it on the `main` push (section 6). Time spent waiting for an agent or a human is inside these numbers but cannot be separated.

## 4. PR CI per workflow (successful runs; wall-clock minutes)

| Workflow (required check names) | n | Median | Mean | Max | Notes |
|---|---|---|---|---|---|
| Backend (`backend-build-test`, `postgres-integration`) | 56 | 28.0 | 30.4 | 44.9 | 8 failures (22 to 37 min each), 35 cancelled |
| Frontend (`frontend-build-test`, `e2e-smoke`) | 30 | 1.6 | 2.3 | 8.6 | |
| Desktop (`desktop-build`, Windows) | 30 | 3.4 | 3.3 | 3.9 | |
| Verification (5 jobs) | 75 | 0.8 | 0.8 | 1.2 | 2 failures on the first commits of PR #259 |
| Picomatch (2 jobs, one Windows) | 18 | 4.9 | 4.8 | 5.8 | |
| E2E full-stack (not in `required-checks.json`) | 11 | 3.6 | 4.6 | 6.9 | |
| Desktop preview package (Windows, not required) | 3 | 5.5 | 5.6 | 5.9 | |

Per-job single samples (minutes): `postgres-integration` 27.0 (checkout 4 s, container init 13 s, restore 16 s, build 61 s, test 25.3 min); `backend-build-test` 2.2 (restore 12 s, build 60 s, unit tests 48 s, generator checks about 3 s); `frontend-build-test` 1.6 (`npm test` 79 s); `e2e-smoke` 1.3 (Playwright browser install 22 s); `desktop-build` 2.8 (Tauri build 122 s); Picomatch Linux 1.8 (`npm test` 88 s); Picomatch Windows 3.4 (release installer build 163 s); Verification jobs 0.1 to 0.7 each (`dependency-scan` 44 s, NuGet audit 33 s); `e2e-fullstack` 6.9; `desktop-preview-package` 5.2 plus `verify-artifact` 0.2.

## 5. Reruns, cancellations, record-only commits, flaky tests

* Backend PR runs: 100 runs over 22 branches, 1 to 8 runs per branch (median 5). Outcome: 56 success, 35 cancelled, 8 failure, 1 not finished. PR concurrency already has `cancel-in-progress` for pull requests; cancelled runs were superseded by a newer push (median 8.8 min wasted each, 360 wall-minutes in total). Failed runs cost 213 wall-minutes.
* Record-only commits: 37 of the 100 Backend PR runs (23 success, 13 cancelled, 1 running) were triggered by a head commit whose subject starts with `docs(review)`. They cost 834 of 2277 Backend PR wall-minutes (36.6%). Path filters on `pull_request` look at the whole PR diff, not the new commit, so a review-record-only push re-runs every workflow the PR already matches (Backend, E2E full-stack, Frontend, Desktop, Picomatch) plus Verification and the skipped twins. Classification is by commit subject; trees were not diffed.
* Possible flaky tests: only one rerun-to-green exists (PR #232, attempt 2). PR #241 is itself a flake fix (autovacuum worker blocking a forced database drop) and the review record of PR 261 names a flaky lock-order test. The other 7 Backend failures were followed by a success on a different SHA, so flakiness cannot be shown from run metadata; 3 of the failing heads are merge-of-main commits whose subject mentions a registry count or renumbering (a conflict hypothesis, logs were not read). Frontend/Picomatch `main` push failures (3 runs: merges of #225, #227, #243; #225 was docs-only) are unexplained here.
* `main` push cancellations (Backend 3 of 24, the pushes of #251, #253 and #259): a pending run replaced by a newer push. Their cost is near zero (0.5 to 7.4 min, spent waiting).

## 6. Duplicated work and trigger cost

* Same suites on PR head and on `main` push: Backend, Frontend, Desktop, Verification, Picomatch all trigger on `push` to `main` without a path filter. 8 of the last 24 Backend `main` pushes were docs-only merges (#240, #242, #246, #248, #249, #253, #254, #255) that re-ran the identical 30-minute PostgreSQL suite although the PR itself did not run Backend.
* Merge-ref evidence: PR workflows use the `pull_request` event, whose checkout is the merge of the head into the base as of the run start. They are not re-run when `main` moves. Example: PR #258 ran at 11:33 on a base without #259; #259 merged at 11:53 and #258 at 12:00, so the final combination was first tested by the `main` push (success). Whether the PR branch must be up to date before merge is NOT VERIFIED (no branch protection or ruleset read access); `tools/verify/verify-head.js` checks check runs on the exact head SHA only. The repository has no `merge_group` trigger in any workflow.
* Repeated setup: `backend-build-test` and `postgres-integration` each do checkout, `setup-dotnet`, `dotnet restore` and `dotnet build` of `Hasm.slnx` (about 75 s each). `npm ci`, typecheck, `npm test` and build run in Frontend and again in Picomatch Linux (about 2 min). Three Windows builds of the shared frontend exist (Desktop 2.0 min, Picomatch installer 2.7 min, preview package about 4 min when touched).
* Caching: none for NuGet (restore 12 to 21 s); npm cache only in `frontend.yml`, `e2e-fullstack.yml`, `linux-verification.yml`; none in `desktop.yml`, `desktop-package.yml`, `picomatch-validation.yml`, `verification.yml`; no Playwright browser cache (install 22 to 24 s in `e2e-smoke` and `e2e-fullstack`).
* Skipped twins: `backend-selfhosted`, `frontend-selfhosted`, `desktop-selfhosted`, `verification-selfhosted` (all `HASM_RUNNER_MODE == 'self-hosted'`, so skipped every time: 71 and 29 skipped runs in the Backend twin sample, every inspected run of the others) and `linux-verification` (98 of 98 push runs skipped). Each PR commit creates 4 skipped runs and each `main` push 5. Runner cost is zero; they add run-list noise and API calls only.
* Always-on jobs (path `**` in `.github/required-checks.json`): `docs-traceability`, `ci-guard`, `secret-scan`, `dependency-scan`, `guard-selftest`. Path-filtered: backend jobs (`src/backend/**`, `tests/**`), frontend jobs, `desktop-build`, both Picomatch jobs. A skipped job never satisfies a requirement in `verify-head.js` (it does count as passing for a GitHub ruleset, which is why the ruleset relies on the `merge-gate` job, docs/CI-GATE-HARDENING.md); it is only required when the PR touches the manifest paths, so a path-filtered job that does not run is not pending. The two Picomatch jobs are required when `tools/verify/**` or the manifest changes.

## 7. Compute estimate (runner-minutes, from single job samples)

Assumptions: Linux standard runner multiplier 1, Windows 2 (GitHub's published standard-runner multipliers; an assumption here). The run usage API reports 0 billable ms for this repository, so billing cannot be measured.

| Event | Ubuntu min | Windows min | Weighted (Windows x2) |
|---|---|---|---|
| PR head touching backend and frontend (Backend 29.5, Frontend 2.9, Picomatch 1.8, Verification 1.4, E2E 4.6; Desktop 2.8, Picomatch 3.4) | about 40 | about 6 | about 52 |
| PR head, docs-only or review-record-only (Verification only, when no path matches) | about 1.4 | 0 | about 1.4 |
| `main` push (any content): Backend 31.8 (PostgreSQL 29.8, build 2.0), Frontend 2.9, Picomatch 1.8, Verification 1.4; Desktop 2.8, Picomatch 3.4 | about 38 | about 6 | about 50 |
| Backend alone per branch with Backend runs (22 branches) | about 103 wall-min per branch (2277 / 22) | | |

## 8. Bottlenecks

1. `postgres-integration` test step: 25 to 28 min, single job, about 96% to 99% of PR wall-clock and of a `main` push; run again for every head commit.
2. Repeated heads: median 5 Backend runs per branch; 36.6% of Backend PR wall-minutes come from `docs(review)` head commits, 15.8% (cancelled) are superseded runs and 9.4% are failures.
3. `main` push: runs the full suites on every merge including docs-only merges (8 of 24), and serializes in the concurrency group (up to about 40 min of waiting inside a 70 min run).

## 9. Ranked candidates (benefit, risk) and protection status

"Protected" follows `CLAUDE.md`: `.github/workflows/verification.yml`, `.github/required-checks.json`, `.github/secret-scan-allow.json`, `.github/CODEOWNERS`, `tools/verify/**` and `CLAUDE.md` need explicit owner approval. Any change that removes, renames, skips or weakens a workflow job or test is also on the never-self-merged list. NOT protected below means only that the files are outside the protected list. Note (review PR 265 M1): `tools/verify/ci-guard.js` (line 142) also guards EVERY `*-selfhosted.yml` workflow, not only the verification twin, so any change to a self-hosted twin is a guarded change that needs the owner's explicit approval; the 'not protected' tags below do not apply to those files.

| Rank | Candidate | Benefit | Risk | Status |
|---|---|---|---|---|
| 1 | Do not re-run the full suites for a review-record-only head: either record the independent review outside the PR branch, or make `verify-head.js` accept checks on the previous SHA when the delta touches only `docs/review-records/**` | up to about 37% of Backend PR minutes and the E2E/Frontend/Desktop reruns that go with them | Medium (changes the exact-head gate) | PROTECTED (needs explicit owner approval: `tools/verify/**`, and `CLAUDE.md` if the record location changes) |
| 2 | Shard the PostgreSQL suite by test class in `backend.yml` (2 to 4 jobs, each with its own service container); keep a final aggregator job named `postgres-integration` so `required-checks.json` is unchanged | wall-clock 28 min to roughly 10 to 14 min; runner minutes about equal or higher (each shard repeats about 2 min of setup) | Medium: exact count must hold per shard AND for the union (the `EXPECTED` per-class map and the step title count are parsed by `ci-guard`, which allows raising but never lowering); isolation of disposable databases per shard; parallel pass/fail aggregation | `backend.yml` not protected, but `ci-guard` and `tools/verify/tests` reference the step, so a green `ci-guard` is required and the owner should confirm (restructures a required job) |
| 3 | NuGet cache (`setup-dotnet` cache with `packages.lock.json`) and npm cache in desktop/picomatch/preview-package jobs; Playwright browser cache | about 10 to 30 s per job | Low | not protected (workflows other than `verification.yml`); `dependency-scan` lives in protected `verification.yml` |
| 4 | Reuse the build between `backend-build-test` and `postgres-integration` (upload `bin`/`obj` artifact or one build job with `needs`) | about 1 to 1.5 min per run | Low to medium (adds a `needs` edge; changes timing of the quick job) | not protected |
| 5 | Path filter on the `main` push of Backend/Frontend/Desktop (same paths as the PR filters) so docs-only merges skip the suites | about 33% of `main` push Backend runs (8 of 24) | Medium: only after the equivalence evidence below; a skipped run on `main` could be mistaken for a missing check | needs owner (skips jobs; never-self-merged class) even though `backend.yml` is not protected |
| 6 | Remove the duplicated frontend test run in Picomatch Linux or the third Windows installer build | about 2 min Linux or 3.4 Windows min per frontend PR and per push | Medium (Picomatch jobs are required checks and cover dependency-audit policy) | `picomatch-validation.yml` is outside the protected list, but removing a job or test is on the never-self-merged list (CLAUDE.md) and the job names are in protected `required-checks.json`: needs the owner's explicit approval |
| 7 | Merge the self-hosted twins into the hosted workflows with a runner-mode matrix | removes 4 to 5 skipped runs per commit/push | Medium (names and `required-checks.json` semantics) | PROTECTED: every `*-selfhosted.yml` twin is guarded by ci-guard (not only the verification twin) and the change touches `required-checks.json` semantics: needs the owner's explicit approval; low benefit |
| 8 | Merge queue | would test the real merge result before merge | CORRECTED 2026-12-04: rulesets and branch protection CAN be read with the repository login (`gh api repos/<owner>/<repo>/rulesets`, `rules/branches/main`, `branches/main/protection`): one active ruleset `ProtectMain`, no merge queue rule, see docs/CI-GATE-HARDENING.md; merge queue availability itself is still NOT VERIFIED and also needs a `merge_group` trigger in every required workflow, including protected `verification.yml` | PROTECTED (workflow and gate changes) |

Concurrency `cancel-in-progress` for pull requests already exists in every PR workflow (`concurrency.cancel-in-progress: github.event_name == 'pull_request'`); there is nothing to add for PRs. On `main` it is false by design (serializes, never cancels a running run).

## 10. Post-merge `main` CI reduction: equivalence evidence today

Reducing the `main` push suites is a later step and only with demonstrated equivalence to the PR merge-ref validation. Evidence available now: (a) PR runs check out the merge ref of the head with `main` as of the run start; (b) no workflow re-runs a PR when `main` moves; (c) the up-to-date-before-merge rule IS readable and was NOT enforced (`strict_required_status_checks_policy: false`, audit 2026-12-04); the hardening adds verify-head containment and a prepared strict ruleset (docs/CI-GATE-HARDENING.md); (d) `verify-head.js` proves green checks on the head SHA, not on the merge result; (e) observed interactions exist (PR #258/#259 merged back to back; registry count conflicts in the failing merge commits above). Sufficient evidence would be either a verified "require branches to be up to date" rule or a merge queue, plus a run of the same required checks on the merge result before merge. Until then the `main` push is the only validation of the final merged tree.

## 11. Not measured

* Agent and human waiting time (review turnaround, agent sessions); only PR timestamps are known.
* Billable minutes (the API returns 0 for this repository) and real queue latency of hosted runners (job created-to-started was 2 to 3 s in the samples, but the run-level wait on `main` is the concurrency group).
* Job-level distributions for anything except Backend (2 runs) and one sample each for the other workflows; failure causes (job logs were not read); test-level parallelism inside the PostgreSQL job.
* Classification by changed files (heuristic from branch and title); Backend PR runs of PRs whose runs predate 2026-11-23 (outside the 100-run window).
* Repository plan, owner type, merge queue availability. (Rulesets, branch protection, required-status settings and the up-to-date rule were listed here as unreadable; that was wrong: they are readable with the repository login and were read on 2026-12-04, docs/review-records/CI-GATE-AUDIT-2026-12-04.md section 5.)

## 12. B2 (four PostgreSQL shards), A1 (record-only reuse) and measurement record (2026-12-01, D-315)

Metrics use the definitions of section 1: (1) elapsed time, PR push to the last required Backend check green and workflow wall-clock; (2) runner minutes, the sum of all job durations of all runs the push starts.

### 12.1 Before (from sections 2, 4, 7, single job samples; main at `3a0b5a3`)

| Metric | Before |
|---|---|
| Backend PR run wall-clock, median of 56 successes | 28.0 min |
| `postgres-integration` job | 27.0 min (test step 25.3 min; setup about 1.7 min) |
| Runner minutes of Backend per head (`backend-build-test` 2.2 + `postgres-integration` 27.0) | about 29.5 |
| Record-only head (37 of 100 Backend PR runs) | the full Backend run again, about 29.5 runner minutes and about 28 min before the exact-head gate can pass |

### 12.2 After B2: MEASURED hosted runs (B2 merged as `a26dc3b4`, PR 345)

All values come from `gh api repos/salem2020s/hasm/actions/runs/<id>/jobs` and the lead's notes. "Before" is the baseline of sections 2 and 4: Backend PR run median about 28 min (median of 56 successful runs) and about 29.5 runner minutes (single job sample), at 1968 tests. After: 2155 to 2159 tests.

| Run (head) | Split | Shard jobs (min:s) | Spread | `backend-build-test` | Aggregator | Backend wall-clock | Runner minutes |
|---|---|---|---|---|---|---|---|
| `f811961b` (first sharded run, red at `check-shard`, fixed) | count-based, 595/539/539/538 tests | 11.1, 8.5, 18.8, 15.7 min (tests 9:12, 6:33, 16:19, 13:24) | 2.5x | 3.2 min | n/a | about 19.0 min | about 57 |
| `6aedd296` | local duration weights | 15:43, 10:25, 10:08, 14:51 | 1.55x | 3:46 | 1:35 | about 18.3 min | about 57 |
| `dd273e09` (PR 345 final) | same weights, two new classes unweighted | 16:01, 9:39, 12:38, 9:33 | 1.7x | n/a | n/a | not recorded | not recorded |

Plain reading: B2 trades about 2x the runner minutes (about 57 against about 29.5) for about 35% less wall-clock (about 18 min against about 28 min), and the shards are still unbalanced. The aggregator costs about 1.6 min (it builds the integration assembly for the discovery). B2 does NOT reduce minutes. Minutes are reduced by A1 (record-only heads reuse the heavy result; see D-315), which is not merged yet: A1 after-values are NOT MEASURED.

Balance: the local per-class durations did not predict the hosted times (equal local sums of 1734 s ran 828 s and 510 s on hosted, and the classes of a shard do not scale alike). `tools/verify/pg-shard-weights.json` was therefore recalibrated against the hosted shard times of runs `6aedd296` and `dd273e09` (class weight times the geometric mean of the per-shard correction factors; the two new classes get the factor of their shard). That is a heuristic from four shard totals per run: the next hosted run decides, NOT MEASURED. The per-class hosted TRX files exist as artifacts `shardres-N-attempt-A` (`shard-N.trx`); they could not be downloaded from the agent environment (blob host not reachable). A refresh from them gives real per-class seconds and should replace the heuristic; the target is a spread within 1.3x.

### 12.3 Unchanged controls

Required check names (`postgres-integration`, `backend-build-test`) and `required-checks.json`; the exact-count registry (aggregated over the four shards: every class exactly once with its registered count, all Passed, summed total equal to the registry, whole-assembly discovery); the 5433/5432 database safety rules (each shard has its own disposable service container); exact-head `verify-head` for every change that is not eligible for reuse.

### 12.4 Temporary-directory leaks of the other verification tests

See `docs/DECISIONS.md` D-315 and the branch `fix/verify-tests-tmp-leaks`.

### 12.5 A1 (record-only reuse): MEASURED on a throwaway pull request (2026-12-01)

Method: draft PR 352 (`measure/a1-record-only`, never merged, closed after the measurement) with one trivial file under `tests/` so that Backend runs, up to date with `main` `ec3841fb`, one pull request ever on the branch. A full run first, then three commits that touch only `docs/review-records/PR-352-measure-N.md`. Values from `gh api repos/salem2020s/hasm/actions/runs/<id>/jobs` (job durations, step conclusions). The `record-reuse: reuse=...` log lines could not be read from the agent environment (log download is blocked); the evidence is the step conclusions: on the full run all 17 steps of every shard and 15 of the aggregator succeeded, on each record-only head 9 of the 16 shard steps and 8 of the 14 aggregator steps are `skipped` (the steps after the reuse step), i.e. `reuse=true`.

| Head | Run | Backend wall-clock (run created to updated) | Shard jobs (s), in shard order 1, 2, 3, 4 | Aggregator (s) | `backend-build-test` (s) | Runner seconds, all jobs |
|---|---|---|---|---|---|---|
| full run (`31dd03bc`, reuse not possible) | 46654234505 | 18.0 min | 563, 951, 561, 858 | 101 | 174 | 3208 (53.5 min) |
| record-only 1 (`23dacc48`) | 46657502375 | 2.65 min | 27, 31, 33, 36 | 10 | 154 | 291 (4.9 min) |
| record-only 2 (`7b350af0`) | 46658038265 | 3.0 min | 27, 26, 24, 34 | 7 | 176 | 294 (4.9 min) |
| record-only 3 (`257ae689`) | 46658632077 | 2.8 min | 33, 31, 26, 34 | 11 | 164 | 299 (5.0 min) |

Method note: "Backend wall-clock" is the run's `created_at` to `updated_at`; the maximum job completion minus the minimum job start differs by at most 0.1 minute (17.93, 2.57, 2.93, 2.73 min). Runner seconds are the sum of the durations of all jobs of the run.

Additional real-pull-request evidence (not part of the throwaway sample): the Backend run 46674689650 of PR 350 at head `017cd6d0` (a docs-only review-record commit on a branch whose base was already tested) also reused: shards 26, 36, 24, 25 s (shard order 1 to 4; 9 of 16 steps skipped each), aggregator 19 s (8 of 14 skipped), `backend-build-test` 210 s, about 3.5 minutes wall-clock (jobs) and 340 s = 5.7 runner minutes. No reuse run was found for PR 347 or PR 355 (their Backend runs were full, the heads being code commits). The first in-daily-work sample therefore agrees with the throwaway measurement.

Owner-facing before/after (Backend workflow, one pull request head):

| | Before sharding (baseline, 1968 tests; elapsed is the median of 56 successful runs, section 12.1; the runner minutes and the shard line are one sample) | After B2 (full run, 2159 tests) | After B2 + A1, record-only head |
|---|---|---|---|
| Elapsed (push to Backend done) | about 28 min | 18.0 min | about 2.8 min (median of 3) |
| Runner minutes | about 29.5 | 53.5 | about 4.9 (median of 3) |
| Shard times | one job, 27 min | 9.4 to 15.9 min (spread 1.7x) | 24 to 36 s |

Reading: B2 cut the elapsed time of a full run by about 36% and costs about 1.8x the runner minutes; A1 makes a record-only head about 6 times faster than a full run and about 11 times cheaper in runner minutes (4.9 against 53.5). Since about 37% of Backend PR heads were record-only commits (section 5), the expected saving is large, but this is a 3-head sample on one throwaway PR: the share of heads that really reuse in daily work (a moved base, a second pull request from the branch, or a head that does not contain the base tip forces a full run) is NOT MEASURED. What remains on a record-only head is `backend-build-test` (about 2.7 min, not covered by A1) and the always-on Verification jobs. Not yet covered by A1: Frontend, Desktop, E2E and Picomatch re-runs of a record-only head.

### 12.6 Guard residual limits (A1 hardening, PR 351)

The golden template and the other rules of `tools/verify/ci-guard.js` are defence in depth, not the sole control. Residual limits: the golden file is read from the pull request tree and is protected only by the owner label on `tools/verify/**` (the label is not bound to a commit); GitHub Actions' own YAML parser was not exercised against adversarial forms; the jobs run PR-controlled `dotnet build` before the gates. Every pull request that touches `backend.yml` or any `.github/workflows/**` file therefore needs an independent review with this checklist: the guarded jobs against the golden, the `on:` block, `permissions`, `concurrency`, other workflows that define a required check name, non-ASCII or control characters, the registry block lines. The required checks are bound to their workflow files in `.github/required-checks.json` (`workflows`) and `verify-head.js` counts a check run only when the path of its workflow run is one of them, so the checklist also asks: does the manifest still bind every check to the right file, and is a required check name produced anywhere else? A check run counts only when `verify-head.js` proves that it is a job of a real run for this head and repository (job id, run id, name, head, status and conclusion cross-checked over REST). Limit of a text guard: the job-level `env` and the free generator-check steps of `backend-build-test` can still change the environment of that job's tests; the review checklist covers them. Fail-closed limits of `verify-head.js`: the paginated REST lists are not checked against `total_count`, a GitHub Actions run of a required name on the head that cannot be proven (also a failed attempt left over from a job re-run, or a run that completes between the two reads) is refused, so a retry of the verification can be needed. The token that `actions/checkout` stores in `.git/config` stays readable by the later PR-controlled build and test steps (contents: read, actions: read only); it cannot be removed because the reuse step fetches commits with it.

## 13. CI gate hardening (2026-12-04, OWNER-2026-12-04-CI-GATE-HARDENING, D-409)

The always-on `merge-gate` job (`.github/workflows/merge-gate.yml`) adds one light hosted job per pull request event (about 1 runner minute of work plus up to 45 minutes of polling in the worst case; typical: it ends a minute or two after the slowest required check, about 5 to 10 minutes for a frontend change, 12 to 15 for a backend change with the sharded PostgreSQL suite). `e2e-fullstack` (about 7 minutes) now also runs on every push to `main`. No other job, shard, reuse rule or cache is changed; PostgreSQL sharding and record-only reuse are untouched. The baseline of sections 1 to 12 is NOT re-measured here: measure the gate's real cost after the first merged PRs and record it in this section.

Cancelled push runs on `main` (2026-12-04 finding): 96 since 2026-11-20 (Backend 89, Picomatch 5, Desktop 2), root cause GitHub replacing the PENDING run of a shared concurrency group (`<wf>-${{ github.ref }}`) when a newer push arrives, zero jobs executed; evidence table, what is proven versus hypothesis, the fix (group per run id for non-PR events) and the regression guard are in `docs/CI-GATE-HARDENING.md` section 11. Effect on the numbers above: the "Cancelled PR runs" and `main` push wall-clock figures of sections 2 and 4 (which include time spent waiting in the `main` concurrency group) no longer apply after the fix, because pushes run in parallel; re-measure after the first merges.

Gate scope (review H-1): `merge-gate` and the ruleset protect against accidental and premature merges, not against a deliberate edit of the workflow files in a pull request by an account with write access; see `docs/CI-GATE-HARDENING.md` section 2 ("What is and is NOT protected") and owner question Q5. Organization-level required workflows are not available for this User-owned repository.

Permissions and pinning (owner facts 2026-12-04): the Claude App has Administration READ-only and Workflows/Checks/Actions/Code write; the live ruleset's five contexts are unpinned (forgeable by a Checks-write app) until the prepared ruleset pins them to GitHub Actions (15368). Details, residual surface and the owner procedure: `docs/CI-GATE-HARDENING.md` section 12. The `pull_request` triggers of the required workflows are now limited to `branches: [main]`, so a PR into another branch no longer produces required-named runs (no CI cost change for PRs into `main`).
