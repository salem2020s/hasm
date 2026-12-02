# CI efficiency assessment (read-only, 2026-12-02)

Measurement and options only. No workflow, required check, ruleset, `tools/verify/**` or setting was changed. Sources: `docs/CI-BASELINE.md`, `docs/CI-OPTIMIZATION-PROPOSAL.md`, `.github/workflows/*.yml` and `.github/required-checks.json` on `origin/main`, and GitHub REST (`repos/salem2020s/hasm`, `actions/runs`, `/runs/{id}/jobs`, `rulesets`, `pulls`) read 2026-12-02 about 21:45 UTC. V = verified from repository or API output; A = assumption or GitHub documentation not checked here.

## 1. Verified state

| Topic | Finding |
|---|---|
| Repo | V: public, owner type `User` (personal account, not an organization), admin/push permissions for the session token. |
| Protection | V: classic branch protection returns 404 (none). One active ruleset `ProtectMain` (id 27403223): deletion, non_fast_forward, pull_request (0 approvals), required_status_checks = `ci-guard`, `secret-scan`, `dependency-scan`, `docs-traceability`, `guard-selftest`, **`strict_required_status_checks_policy: false`**. No `merge_queue` rule, no bypass actors. Rulesets ARE readable via REST. |
| Required checks | V: the 5 always-on jobs are enforced by GitHub; `backend-build-test`, `postgres-integration`, frontend, desktop, Picomatch checks are enforced only by agent-run `verify-head.js` (`required-checks.json`), not by GitHub. |
| Merge | V: `allow_merge_commit` true, `allow_auto_merge` false. Agents merge by REST with `--match-head-commit`. |
| `merge_group` | V: no workflow contains `merge_group` (grep over `.github/workflows`). |
| Triggers | V: Backend/Frontend/Desktop/Picomatch: `pull_request` path-filtered, `push` to `main` NOT path-filtered; Verification runs on every PR/push. Concurrency: PR runs `cancel-in-progress: true`; `main` pushes queue (`cancel-in-progress: false`, one running plus one pending per group). |
| Caching | V: npm cache in `frontend.yml`, `e2e-fullstack.yml`, `linux-verification.yml`; none for NuGet (`setup-dotnet@v4` without `cache`), none for npm in desktop/picomatch/verification, none for cargo (`desktop.yml` uses `dtolnay/rust-toolchain`, no cache), none for Playwright browsers. |
| Sharding | V: `pg-shard` matrix 1..4 plus aggregator `postgres-integration`; A1 record-only reuse (`record-reuse.js`) is in `backend.yml`. |

## 2. Measured timings (REST, sample of Backend runs 2026-12-02; see the sample sizes stated per row)

Elapsed = run `created_at` to `updated_at`; runner minutes = sum of job durations. Samples: last 40 Backend runs (25 PR, 15 push) for elapsed; job detail for 7 full PR runs and 8 `main` runs.

| Metric | PR full run | `main` push |
|---|---|---|
| Elapsed, successful (median / min / max) | 19.6 / 13.2 / 23.5 min (n=11) | 20.9 / 12.6 / 34.4 min (n=14) |
| Runner minutes (mean) | about 58 | about 52 |
| Shard job duration | 9.8 to 18.2 min; mean of per-run slowest 16.1 min vs mean shard 13.3 min | 9.7 to 17.5 min |
| `backend-build-test` | 2.6 to 4.6 min (build 99 s, test 92 s, restore 22 s) | 2.4 to 3.6 min |
| Aggregator `postgres-integration` | 1.7 to 1.9 min (restore 19 s, build 61 s, discover) | 1.6 to 2.0 min |
| Shard setup (init 12 s + restore 13 s + build 103 s) | about 2.1 min x 4 | same |

Run 46969275978 (typical): shards 930/772/914/670 s, so critical path = slowest shard (15.5 min) + aggregator (1.7 min) which is serial after the shards.

Other workflows (median elapsed, successful, last ~30): Frontend 4.1 min PR / 3.6 min push; Desktop 3.9 / 3.7; Picomatch 5.3 / 5.3; E2E full-stack 7.9 (PR only); Verification 1.5 PR / 0.9 push. Backend is the only long pole.

Queueing on `main`: V, run 46969209508 (push of #409, docs-only) was created 20:58:19 and its jobs started 21:12:54, 14.6 min waiting behind the push of #399, then ran 17 min; its total elapsed 31.6 min for a documentation merge. A cancelled pending push also exists (46952606760).

## 3. Questions 1 to 5

### (1) Merge Queue
- V: owner is a `User`, ruleset has no `merge_queue` rule, no `merge_group` trigger anywhere.
- A (GitHub documentation, not verifiable through REST here): merge queue is offered for repositories owned by an organization (public repos on any org plan; private needs Enterprise Cloud). A personal-account repository does not get it, so it is probably unavailable today. Check: owner can look for "Require merge queue" in the ruleset UI; `gh api` cannot prove absence.
- If unavailable, the only route is owner action: transfer the repo to an organization (affects remote URLs, identity, D-336 public-repo posture, CODEOWNERS and tokens), then add `merge_group` to every required workflow including protected `verification.yml` (owner instruction), and make agents enqueue via REST/GraphQL (GraphQL is blocked here; A: enqueueing is a GraphQL mutation (no REST enqueue endpoint known to me), and auto-merge is disabled and forbidden by CLAUDE.md). Net: not feasible for this agent setup without several owner decisions. Recommendation: do not pursue now.

### (2) Compatible PR batching
- Without a queue, "batching" means fewer merges to `main`, not combined CI. V: 9 of the PRs merged today (the reviewer counted 40 merged via REST; the original count of 27 is superseded) (#379, #391, #392, #400, #403, #404, #405, #407, #409) were documentation-only; each triggered a full push CI (about 52 runner min) and moved `main` under every open branch.
- Safe form: fold doc/record/handover edits into the next code PR of the same session (already allowed by CLAUDE.md for progress records) and hold docs-only PRs until a code PR or end of session; code PRs with disjoint paths can be merged back to back without waiting for each other's post-merge CI (CLAUDE.md already says continue). A shared "integration branch PR" that merges several unreviewed PRs would break the per-PR independent full-diff review and exact-head gates, so it is not recommended.

### (3) Strict up-to-date
- V: GitHub setting off (`strict_required_status_checks_policy: false`), so GitHub never forces a branch update. CLAUDE.md (efficiency section) demands the opposite in practice: when `main` moved after the checks ran, merge `main` into the PR and repeat all exact-head gates (new SHA, new full CI). So the repo gets the cost of strict mode without GitHub enforcing it. Turning the GitHub setting on would add no new protection to agent flow but would block REST merges of stale branches (owner ruleset action). The cost driver is the policy, not the setting.

### (4) Revalidation from docs-only merges
- V, Backend PR runs in the sample: 15 of 25 had a "Merge main" head commit, 6 of the 14 cancelled PR runs were such heads (84 of 182 elapsed minutes cancelled; runner minutes were higher because 4 shards run in parallel).
- V per PR (heads from `actions/runs`): #399 6 Backend runs, 3 main-merge heads, 3 cancelled; #401 (S4d-5a branch) 6 runs, 4 main-merge heads (3 of the 6 cancelled); #406 4 runs, 4 main-merge heads, 2 cancelled; #409 and #410 docs-only: only Verification (about 1.5 min) re-ran, no Backend (no code path), so cheap.
- Today's docs-only merges moved `main` at 12:43, 12:56, 06:51 (not all in the sample), 18:18, 18:40, 19:11, 19:30, 19:44, 20:58 UTC. A: the invalidation of #399/#401/#406 is partly due to these docs merges and partly due to code merges (#402, #408); the REST data does not give the changed files of each main-merge head, so the exact split is NOT MEASURED.
- Mitigation inside the rules: re-merge `main` only just before the final exact-head merge attempt, not after each docs merge (a stale head is acceptable until the merge decision; Verification and the gates are re-run once). Estimated saving: each skipped intermediate merge-of-main saves one full Backend run, about 58 runner min and 20 min of waiting; with about 8 main-merge heads per PR-day this is up to about 460 runner min per day if half were avoidable. Risk: low (still one exact-head full run before merge). Needs no protected file.

### (5) Redundancy local / PR / main
- V: the same Backend suite runs on PR head (merge ref) and again on `main` push. Backend `push` has no path filter, so docs-only merges run the full 30-min-class suite (V: #409 push, 17 min, 52 min runner; shards 746/593/594/920 s). 5 of the 14 `main` push runs in the sample were docs-only merges (#400, #403, #404, #407, #409; #405 was cancelled).
- V: PR `cancel-in-progress` already supersedes older pushes; push runs queue rather than cancel, producing 14.6 min waits. Frontend, Desktop, Picomatch push runs are unfiltered too but cost only 4 to 5 min each.
- Local runs are targeted per CLAUDE.md; no duplication found in local-vs-CI beyond the intentional PR + `main` pair.
- Rule limit: CLAUDE.md forbids reducing post-merge `main` CI until equivalence with the merge result is demonstrated and recorded; CI-BASELINE s10 says that evidence does not exist (no strict mode, no queue). So path-filtering `push` needs the owner's recorded decision first.

## 4. Questions 6 to 10

### (6) Sharding state
4 shards run. Per run the slowest shard exceeds the mean by about 21% (16.1 vs 13.3 min), and the slowest shard rotates (shard 1 in 3 runs, 3 in 2, 4 in 3): the weights still do not predict hosted times. Fixed costs per run: 4 x 2.1 min shard setup + 2.6 to 4.6 min `backend-build-test` + 1.7 min aggregator = about 14 of 58 runner minutes (24%) is repeated restore/build, and the aggregator adds about 1.7 min serially after the slowest shard. Elapsed (median 19.6) is roughly slowest shard 16.1 + aggregator 1.7 + queue/start 1.5.

### (7) Dependency caching
NuGet restore is 13 to 22 s per job and runs in 6 jobs per Backend run; a cache (`setup-dotnet` `cache: true` with a lock file, or `actions/cache` on `~/.nuget/packages`) saves about 1 to 1.5 runner min per run, wall-clock about 10 s. Larger: `dotnet build` (61 to 103 s, repeated 6 times, about 9 runner min) could be built once and shared as an artifact; A: saves about 5 runner min and 1 to 1.5 min wall, risk medium (artifact integrity must stay bound to the run/SHA, and `ci-guard` golden judges those jobs). Cargo/Tauri cache in `desktop.yml` and Playwright browser cache (22 to 24 s) are small, Desktop and E2E run in parallel with Backend and are not on the critical path.

### (8) Test timing bottlenecks
Critical path is the longest `pg-shard` test step (about 10 to 16 min). Levers: (a) re-balance with real per-class timings (TRX artifacts exist but could not be downloaded here); aim spread 1.3x as the baseline set, saving about 2.5 to 3 min wall (mean slowest 16.1 to about 13.5) at equal runner minutes; (b) 5 or 6 shards: each added shard costs about 2.1 min runner and cuts roughly 2 min wall, diminishing returns because of the 2.1 min fixed setup; (c) start the aggregator build in parallel (it only needs discovery, not shard results): saves about 1.3 min wall (build 61 s + restore 19 s), but the aggregator is a ci-guard-guarded job.

### (9) Safe change-aware CI (CLAUDE.md allows only with dependency analysis, never for accounting/posting, costing, migrations, auth/RBAC/licensing, backup/restore, installer)
- Allowed and already used: path-filtered PR jobs, record-only reuse (A1). Docs-only main pushes: the code on `main` is bit-identical for the tested paths, but without strict/queue the push is also the only validation of the merged combination (CI-BASELINE s10), so the skip must still run on any push whose merge touched code. A safe implementation is a first job that diffs `github.event.before..sha` on `main` and skips the heavy jobs only when every changed file is under `docs/**` (or other non-code paths), keeping required statuses and exact-count verification for everything else. Value: about 17 runner min per average merge, about 33% of today's merges; queue wait for the next push disappears for docs merges.
- Not allowed to do silently: skipping PostgreSQL tests for any change outside demonstrated-unrelated paths.

### (10) Event-driven continuation vs polling
V: this session has `subscribe_pr_activity` (PR events delivered as wake-ups) and a Monitor tool; the merge flow polls `verify-head` after about 17 to 20 min runs. A: subscribing to each open PR and starting independent work meanwhile avoids idle polling; Monitor with an until-loop on `gh api .../check-runs` (sparse, 60 to 120 s) is the fallback. No protected file; saves agent tokens and idle time, not CI minutes. Whether check-run events from agent-owned workflow runs reach the subscription is NOT VERIFIED here.

## 5. Options ranked

| # | Option | Saving (from measurements) | Risk | Needs |
|---|---|---|---|---|
| 1 | Fewer merge-of-main heads: re-merge `main` only before the final merge decision; batch docs/record edits into code PRs | up to about 230 runner min/day (corrected after review: half of the 460 upper bound) and 20 min wait per avoided head (estimate) | Low | nothing protected; process rule only |
| 2 | Skip Backend (and optionally Frontend/Desktop/Picomatch) on `main` pushes whose changed files are all docs | about 17 runner min per average merge; removes up to 14.6 min queue wait for docs merges | Medium (reduces post-merge main CI; CLAUDE.md demands recorded equivalence) | owner decision recorded; `backend.yml` edit judged by ci-guard (protected tools probably need an update); no branch-protection change |
| 3 | Rebalance shard weights from real TRX durations; build assembly once and share; NuGet cache | wall about 2.5 to 3 min (13%) from weights; about 5 to 6 runner min (10%) from build-once and cache | Low (weights) to Medium (build-once) | weights file is under `tools/verify/**` (owner instruction); `backend.yml` guarded by ci-guard golden |
| 4 | Parallel aggregator build | about 1.3 min wall | Medium | ci-guard golden change (protected) |
| 5 | Merge queue | not estimated: unavailable on a personal repo (A) and the REST-only agent cannot enqueue | High effort | owner: repo transfer to an organization, ruleset change, `merge_group` in protected `verification.yml` |
| 6 | Strict up-to-date setting | none (policy already requires the update); blocks stale REST merges | Low | owner ruleset action |
| 7 | Event-driven wakeups (subscribe, Monitor) | agent idle and token cost only | Low | none |

## 6. Not measured
Per-class hosted durations (artifact download blocked); changed-file lists of each main-merge head; Frontend/Desktop job-level step times; GitHub plan; whether personal accounts can enable merge queue today (documentation-based).
