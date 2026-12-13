# Local PG runner: safe PostgreSQL integration testing for Claude Local (design + benchmark protocol)

Status: DESIGN AND PREPARATION (docs and one non-protected script). Nothing here activates anything. Protected edits are NOT applied: they are in `docs/owner-requests/LOCAL-PG-RUNNER-PROTECTED-CHANGES.patch` (ready to apply, section 7).

Rule labels used below: **[OWNER]** = owner-approved (owner decision of 2026-12-13 as relayed by the lead: the blanket prohibition on Claude Local running PostgreSQL integration tests is NOT authorized and is to be removed; safe local database testing becomes a standard requirement for applicable packages; LW-M3 may use its existing isolated PostgreSQL environment if technically safe), **[EXISTING]** = already binding policy/code on `main` (cited), **[PROPOSED]** = agent-proposed; every PROPOSED material restriction is collected in section 6 ("needs owner approval") and kept to the minimum needed for safety.

## 1. Current restriction and its exact sources

| Source | Text (shortened) |
|---|---|
| `CLAUDE.md:227` | "...PostgreSQL tests are written by Local and registered and run by Cloud." (the blanket prohibition; the one sentence the owner decision removes) |
| `CLAUDE.md:205` | Local SDK limits: PostgreSQL tests run only through the unprivileged-uid boundary (`docs/LOCAL-SDK-EXECUTION-DESIGN.md`) |
| `CLAUDE.md:206` | workers disabled until activation; "real PostgreSQL through the wrapper ... NOT VERIFIED today" |
| `docs/LOCAL-WORKER-ALLOCATION.md:10` | "PostgreSQL execution (PostgreSQL tests are WRITTEN by Local, REGISTERED and RUN by Cloud)" |
| `docs/LOCAL-WORKER-ALLOCATION.md:15` | reservation criterion: "testable without PostgreSQL execution by Local" |
| `docs/LOCAL-WORKER-SUPERVISED.md:20` and `:68` | supervised mode: "PostgreSQL work stays on the Cloud VM until LS-001 passes"; `pg-test` kind "out of scope in this release" |
| `docs/LOCAL-SDK-QUEUE.md:60` and `:66` | real PostgreSQL shard through the boundary NOT VERIFIED; LS-001 "AVAILABLE only after activation; until then Cloud runs the same validation itself" |
| `docs/CLOUD-PG-VALIDATION.md:38,68` | Cloud-VM-only entry point (`cloud-validate.sh`); Cloud and Local policies are distinct (not a Local prohibition) |
| `docs/CLOUD-PG-VALIDATION.md:116` (CPG-GAP-2) | the wrapper has no per-class option; the sanctioned granularity is a whole shard |

Technical state found in the code (not a policy text): `scripts/ops/local-sdk/pg-boundary/boundary.js:246` already implements the Local execution path (`local-sdk-task pg-run` -> broker admission -> root drain -> private namespace + disposable cluster -> unprivileged `dotnet test`, `HASM_REQUIRE_PG_TESTS=1`), but (a) it filters with `FullyQualifiedName~<shard>` (a substring: `CashAccountTests` also selects `CashAccountAccessTests`), (b) it does not compare executed counts with the registry or fail on skipped tests, (c) it needs an SDK reservation (activation gates of `docs/LOCAL-SDK-QUEUE.md` section 12 are NOT VERIFIED). The legacy harness (`scripts/test-pg/run-isolated.sh`, `run-pg-tests.sh`) already enforces zero failed/zero skipped from the TRX counters and, for a full run, the per-class registry check.

## 2. Design: reuse the existing environment, add only the minimum

Principle [OWNER]: enable the EXISTING isolated environment; no new infrastructure. The runner is the existing chain plus three small guards.

Execution chain (all [EXISTING] unless marked):

1. Entry. A fixed wrapper entry, no shell, no free arguments: on a Local machine `scripts/test-pg/benchmark-run.sh --runner local-isolated` is the measuring form, and the plain form is `scripts/test-pg/run-isolated.sh <worktree> --build --filter <class-exact filter>` (legacy harness, WSL/Linux) or `local-sdk-task pg-run --shard <name>` where the SDK is activated. A Local agent never composes `dotnet test`, `psql`, `pg_ctl` or cluster commands itself; the filter comes from `tools/verify/pg-shard.js filter|classes` (class-exact, trailing dot) instead of a substring [PROPOSED fix of boundary.js:246, section 6 item 1].
2. Disposable cluster, never 5432. `run-isolated.sh` creates a fresh cluster per run (random passwords, fingerprint in a marker database) inside `unshare --net` (a private loopback: the cluster listens on 127.0.0.1:5433 of that namespace only); `PostgresClusterIdentity` refuses any other port/cluster; `unix_socket_directories=''`; destroy runs on success, failure, INT/TERM/HUP [EXISTING: header of `run-isolated.sh`]. Zero idle clusters. Never 5432, never the shared `/tmp/hasm-test` cluster (`CLAUDE.md` database safety [EXISTING]).
3. Restricted role. The cluster superuser exists only inside the disposable cluster; the tests use the harness's restricted roles (the `PostgresRole` facts exercise runtime roles, no superuser outside the cluster); no production DB, credential or connection string is ever reachable (private namespace, test credentials generated per run and never printed) [EXISTING]. On the SDK path the test step additionally runs as the dedicated unprivileged uid under `setpriv`, `prlimit`, seccomp and the minimal-root sandbox (`LOCAL-SDK-EXECUTION-DESIGN.md` sections 5 and 5e) [EXISTING design, not verified on the owner machine].
4. No migration authoring [OWNER, `CLAUDE.md:227` and `LOCAL-WORKER-ALLOCATION.md` item 5, unchanged]. The runner only applies migrations already in the tested commit through the existing loader (the tests' own bootstrap); Local still writes migration REQUESTS and never edits `Migrations` directories or `tools/schema/**`. Enforced by the existing Local guard (path allow-list), not by the runner.
5. Network. Loopback only: the harness namespace has no route out; the build step needs NuGet, so restore happens before (offline restore or the Local SDK `prefetch`), then `dotnet build/test --no-restore`; on the legacy harness `--build` runs outside the namespace and is the only network use (package restore from the already prepared cache); tests never have network [EXISTING; "no unrestricted network" holds for the test step].
6. Deterministic cleanup of the run's OWN artefacts only: its worktree/results directory, its capacity token, its namespace processes (by held namespace descriptor, never by name). Forbidden for Local as for Cloud: `pkill` by name, `--recover` against uncertain state, prune, forced removal, global cleanup [EXISTING + `CLOUD-PG-VALIDATION.md` cleanup rules].
7. Mandatory failure on unexpected skips [EXISTING in the legacy harness, PROPOSED for the SDK boundary]. The rule: after the run, parse the TRX; any of `NotExecuted`, `executed != total`, `failed > 0`, `passed != total`, a missing TRX, or `executed` different from the registry sum of the selected classes (shard 1 additionally runs `SafetyGateTests`, which are not in the registry) is a FAILURE with exit code 1. `HASM_REQUIRE_PG_TESTS=1` and `HASM_REQUIRE_PG_ROLE_TESTS=1` make a closed gate fail instead of skip, so a skipped `PostgresRole` fact appears as `NotExecuted` and fails the run (skipped > 0 for PostgresRole facts = fail). `scripts/test-pg/benchmark-run.sh` implements this comparison as `strict_gate` and was run against real data (section 9); `tools/verify/pg-shard.js check-shard|verify` stays the grading tool (from `origin/main`).
8. Workers from CPU and RAM [OWNER values 2 default / 3 maximum / 4 GiB RAM from `CLAUDE.md:205`, formula PROPOSED]. `workers = max(0, min(3, requested, floor((cpus - 1) / 2), floor((MemAvailable_MiB - 4096) / 1536)))`, where 1536 MiB is the per-worker allowance (measured peak RSS of one test process 273 MB plus its cluster and build; the allowance is a conservative proposal, not a measurement), requested defaults to 2, and `workers = 0` (refuse, NOT VERIFIED) when MemAvailable is below 4096 MiB or sustained CPU is at/above the admission threshold (65 percent admit, 85 percent hard stop, `LOCAL-SDK-QUEUE.md` section 8/CLAUDE.md). Examples: 4 CPUs, 16 GB free -> min(3, 2, 1, 8) = 1 under `floor((cpus-1)/2)`, so a 4-CPU machine runs ONE worker unless the owner approves `cpus/2` (section 6 item 3); 8 CPUs, 16 GB -> 2; 12 CPUs -> 3 only when explicitly requested. Active tests are never killed because of pressure (the next dispatch waits).
9. One heavy-build mutex. Builds are serialized under one lock: `Global\HASM-BuildLock-v1` on the Windows/WSL owner machine [OWNER], `/run/hasm-cloud-pg/heavy-build.lock` on the Cloud VM [EXISTING]. The legacy harness takes the shared capacity tokens (`/tmp/hasm-iso-capacity`, `HASM_ISO_WORKERS`, hard maximum 3).
10. Invocation by the Local worker. Fixed entry, argv array, no shell: `local-sdk-task pg-run --shard <name>` (SDK) or the single wrapper above; arguments validated by regex (`SHARD_RE`, 40-hex sha, integer shard numbers); no `--trusted-ref`, no `--recover`, no environment overrides. In supervised mode (no uid separation yet) the owner starts the same wrapper; the worker only reads the JSON result.

## 3. What stays with Cloud [OWNER, unchanged]

Independent review (Opus for accounting/security/architecture), final validation, hosted CI, approval and merging; the expected-count registry in `.github/workflows/backend.yml` (bookkeeping per `CLAUDE.md` DP-02); migrations and their owner authorization; `FULL SUITE PASS` on the Cloud VM through `cloud-validate.sh`. Local PostgreSQL results are labelled **LOCAL EVIDENCE** in every report (`scripts/test-pg/benchmark-run.sh` records `runner`, `host_id`, `strict_gate` and the runner-script sha256) and never replace hosted CI, Cloud validation or an independent review; a Local run of a commit that is not on `origin/main` produced its own harness evidence (same caveat as `--trusted-ref`).

## 4. Role of the existing Cloud wrapper

On the Cloud VM nothing changes: Local-origin commits are validated there only through `cloud-validate.sh` (`--trusted-ref` by the lead, LOCAL EVIDENCE). CPG-GAP-2 (no per-class run) stays open: a class-level option would need its own reviewed change; this design needs it only for convenience, because the runner on the Local machine can use the class-exact filter directly.

## 5. Labelled summary

| Rule | Label |
|---|---|
| Local may run PostgreSQL integration tests; blanket prohibition removed; standard requirement for applicable packages | OWNER |
| Use the existing isolated environment (`scripts/test-pg/*`, private namespace, 5433 cluster, never 5432) | OWNER + EXISTING |
| No migration authoring, no protected files, no credentials, no production access | OWNER + EXISTING |
| Workers 2 default, 3 maximum, no new job below 4 GiB, one heavy-build mutex, cleanup of own run only | OWNER (`CLAUDE.md:205`) + EXISTING |
| Independent review, final validation, merge stay with Cloud; results are not a substitute | OWNER |
| Skipped/not executed test = failure (legacy harness) | EXISTING |
| Same strict gate plus executed-vs-registry comparison on the SDK boundary and a class-exact filter there | PROPOSED (section 6) |
| Worker formula by CPU and RAM and the 1536 MiB per-worker allowance | PROPOSED |
| `benchmark-run.sh` as the measuring entry | PROPOSED (non-protected script) |

## 6. Needs owner approval (agent-proposed, minimum for safety)

1. Change `scripts/ops/local-sdk/pg-boundary/boundary.js` filter from `FullyQualifiedName~<shard>` to the class-exact `pg-shard.js` filter and add the strict TRX gate (item 7) to the root-side result step. Not applied here (the Local SDK is Cloud-owned and its tests are many); it is a safety fix, small, and needs its own reviewed PR.
2. Treat "PostgreSQL tests skipped unexpectedly" as FAILURE also in Local reports (a Local report without `strict_gate: ok` is not accepted as evidence).
3. Worker formula: `floor((cpus-1)/2)` (conservative) versus `floor(cpus/2)` (2 workers on 4 CPUs). The Cloud VM measurement (section 9) justifies the owner's 2-default only when CPU is quiet; the choice stays with the owner.
4. Whether supervised mode (no uid separation, `LOCAL-WORKER-SUPERVISED.md`) may run the legacy harness for LW-type packages before SDK activation. The owner has already told LW-M3 to use its existing isolated environment "if technically safe"; this design records the conditions (section 2) but the safety judgement for that machine is the owner's.
No other restriction is proposed.

## 7. Protected changes needed (NOT applied)

`docs/owner-requests/LOCAL-PG-RUNNER-PROTECTED-CHANGES.patch` (checked with `git apply --check` against `origin/main` 0ac1236a) changes exactly: `CLAUDE.md` (the sentence of line 227 and the PostgreSQL clause of line 205), `docs/LOCAL-WORKER-ALLOCATION.md` (items 5 and the reservation criterion), `docs/LOCAL-WORKER-SUPERVISED.md` (two sentences), `docs/LOCAL-SDK-QUEUE.md` (new section 14). It cites the owner decision of 2026-12-13. No `.github/**`, `tools/verify/**`, `required-checks.json`, CODEOWNERS or `SESSION-ROTATION.md` change is needed. If item 1 of section 6 is approved, its code change is a separate PR (the PostgreSQL test registration of any new test stays Cloud bookkeeping). Apply with `git apply docs/owner-requests/LOCAL-PG-RUNNER-PROTECTED-CHANGES.patch` in a PR carrying the owner's recorded instruction.

## 8. Benchmark protocol and script

`scripts/test-pg/benchmark-run.sh --sha <40-hex> --shards N --only-shards I[,J] --workers 1|2 --label TEXT --out FILE.json [--runner cloud|local-isolated]` records, as JSON, for one exact commit and one class-exact shard filter: wall clock; CPU user+sys of all waited descendants; peak RSS of the largest single process; machine-wide minimum MemAvailable, minimum free disk, maximum CPU/memory PSI avg10 and load (this includes other agents); evidence-directory size; test counts (expected from the registry, total, executed, passed, failed, not executed); setup overhead (`pre_harness_s` = admission + worktree + build, `harness_outside_test_window_s` = cluster start/teardown, `setup_overhead_s` = wall minus the TRX test window); the `strict_gate` verdict; the verdict line of the wrapper. Unreadable values are `null`. The class filter on the Cloud VM is a whole shard (`--shards 32 --only-shards 2` = 14 classes, 48 tests), because `cloud-validate.sh` has no per-class option (CPG-GAP-2). `--runner cloud` uses `origin/main`'s copy of the wrapper and `tools/verify` and is refused outside the Cloud VM; `--runner local-isolated` uses `run-isolated.sh --build` and is refused on the Cloud VM. Protocol: pin the SHA; same shard and workers for every run; repeat 3 times, serial; note machine load before (the numbers are only comparable when the machine was similarly quiet); report all runs, not the best; never extrapolate.

Commands for the owner or Local (same script, same commit):

```
# Local machine (WSL, clean checkout at the commit, PostgreSQL 16 installed, run as root)
git fetch origin && git checkout --detach 0ac1236ad09cd0ea344667505966caad0cf6cfe7
for k in 1 2 3; do scripts/test-pg/benchmark-run.sh --runner local-isolated --sha 0ac1236ad09cd0ea344667505966caad0cf6cfe7 \
  --shards 32 --only-shards 2 --workers 1 --label "local wsl w1 run$k" --out bench-local-$k.json; done
# repeat with --workers 2 and --only-shards 2 after a second worktree is not needed: one shard per run; for 2 workers measure two concurrent runs by hand and sum
```

## 9. Measurements

All numbers below are REAL and were measured on the Cloud VM (4 vCPU, 16 GB, shared with other agents) through `scripts/test-pg/benchmark-run.sh` -> `cloud-validate.sh` (origin/main's copy), commit `0ac1236ad09cd0ea344667505966caad0cf6cfe7` (origin/main), `--shards 32 --only-shards 2 --workers 1` (14 classes, 48 registry tests), three identical serial runs; raw JSON in `docs/evidence/local-pg-benchmark/`. Verdict of every run: `SUBSET PASS (shards 2 of 32; NOT a full-suite result)`, strict gate ok, 48 expected = 48 executed = 48 passed, 0 failed, 0 skipped. Admission admitted every run (it waited while other agents loaded the CPU: the dispatch gate printed `WAIT cpu 97% above 85%` in run 1).

| Run | Wall s | CPU user+sys s | Test window s | Pre-harness s (admission+worktree+build) | Cluster start/teardown outside window s | Peak RSS (largest process) MB | Min MemAvailable MB | Peak CPU PSI avg10 / load1 (machine-wide) | Evidence dir |
|---|---|---|---|---|---|---|---|---|---|
| 1 | 506.0 | 254.0 | 316.9 | 183.0 | 2.1 | 1302 | 10574 | 87.6 / 13.0 | 4.1 MB |
| 2 | 993.1 | 221.8 | 340.3 | 645.8 | 2.8 | 734 | 12169 | 84.2 / 19.3 | 4.1 MB |
| 3 | 349.9 | 288.5 | 271.7 | 73.2 | 1.3 | 1660 | 12993 | 52.4 / 6.0 | 4.1 MB |

Reading (measured facts only): the most quiet run (3, peak PSI 52) took 349.9 s wall of which the build/admission part was 73.2 s and the test window 271.7 s; the other runs were slowed by other agents (PSI 84 to 88, load up to 19; run 2 waited about 10 minutes for the serial heavy-build lock and CPU). Wall time is therefore dominated by machine contention and the serial build, not by the tests; CPU time (222 to 289 s) varies less than wall time. Peak RSS of the largest process varied 734 to 1660 MB between identical runs (not explained; the build tooling is likely the largest process, NOT VERIFIED). Cluster start/teardown outside the test window is 1 to 3 s. Two- and three-worker runs were NOT measured here (the earlier measurements in `docs/CLOUD-PG-VALIDATION.md`, 1.60x to 1.83x for 2 workers, were made on another commit with the direct harness; they are not repeated or extended).

| Environment | Status |
|---|---|
| Cloud VM (above) | MEASURED, 3 runs, one commit |
| Owner's Local machine (WSL) | NOT VERIFIED: Cloud cannot measure it; run the commands of section 8 |
| GitHub-hosted CI | NOT the same workload. Existing data only (`gh api repos/salem2020s/hasm/actions/runs/<id>/jobs`, workflow Backend): the whole `pg-shard` job (checkout, build, service container, one of 4 shards of the FULL suite) lasted, for `main` run 49154357536 (commit 0ac1236a, the same commit) 1217 s (shard 1), 1605 s (2), 1460 s (3), 1271 s (4); run 49149471894: 1321, 1103, 1359, 1370 s. A like-for-like hosted number for shard 2 of 32 does NOT exist and is NOT VERIFIED; the figures show only the size of the hosted jobs. |

Not measured: three workers; CPU/RAM formula validation (the 1536 MiB allowance is a proposal); the SDK boundary path; Windows. Open limitation: `benchmark-run.sh` peak RSS is a single-process maximum, not the tree sum.
