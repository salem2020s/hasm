# Local PG runner: autonomous PostgreSQL integration testing for Claude Local (supervised mode)

Status: IMPLEMENTED in non-protected files (this branch); the contradictory policy texts are NOT yet changed: they are in `docs/owner-requests/LOCAL-PG-RUNNER-PROTECTED-CHANGES.patch` (exact-hash authorization, section 8). Windows/WSL execution of the new entry is NOT VERIFIED here (see section 7).

Rule labels: **[OWNER]** = OWNER-APPROVED in the owner's direct decision of 2026-12-13 (autonomous local PostgreSQL integration testing in SUPERVISED mode; strict rejection of unexpected skipped tests; exact-class filtering; accurate TRX validation; the owner never invokes the runner per test or retry; NOT approved: the first version of the protected patch; workers configurable, default 2, up to 3 evaluated from measured CPU/RAM, no other arbitrary restriction). **[EXISTING]** = already binding on `main` (cited). There are no PROPOSED restrictions in this document.

## 1. What changed (and what is reused)

Reused unchanged [EXISTING]: `scripts/test-pg/run-oneshot.sh` (unprivileged, non-root; one disposable cluster created by `new-test-cluster.sh`, 127.0.0.1:5433 only, never 5432, random credentials, restricted roles, marker database, own-run cleanup under INT/TERM/HUP, one run per machine, capacity tokens) and `run-pg-tests.sh` (`HASM_REQUIRE_PG_TESTS=1`, `HASM_REQUIRE_PG_ROLE_TESTS=1`: a closed gate fails instead of skipping). This is the path the owner measured in the real HASM-Worker environment: 53/53 PostgreSQL tests passed, 158 s test window, 285.038 s wall (owner-reported baseline, not reproduced here).

New (all outside protected paths):

| File | Purpose |
|---|---|
| `scripts/test-pg/local-pg-test.sh` | THE fixed entry. Refuses root. Validates arguments by regex, builds the class-exact filter, plans expectations, runs `run-oneshot.sh --build --filter ...`, finds the TRX, runs the strict gate, prints the analysis and one verdict line `LOCAL PG GATE: PASS/FAIL` (LOCAL EVIDENCE). No `dotnet`, `psql`, `pg_ctl` or cluster command is ever composed by the worker. |
| `scripts/test-pg/local-pg-gate.js` | `discover` (classes from source with registry count and source-derived count), `filter` (class-exact), `plan` (refuse before building), `check` (strict TRX verdict). |
| `scripts/ops/local-sdk/console/hasm_console_v07.py` | the supervised console auto-allows exactly `bash scripts/test-pg/local-pg-test.sh <validated args>` (and implements the `pg-test` command kind with the same fixed argv); the Bash timeout for that one command is 1800 s instead of 600 s. Everything else about `bash` stays refused. |
| `scripts/ops/local-worker/setup.sh` | `--pg-class <Class>` writes fixed `pg-test` entries into `commands.json` (for `/test pg-N`). |
| `scripts/test-pg/benchmark-run.sh` | new `--runner local-oneshot` (the unprivileged worker path); workers 1 to 3 for local runners. |

## 2. Autonomous capability in the existing supervised console [OWNER]

Local runs, analyses and reruns by itself; the owner does not invoke anything:

```
bash scripts/test-pg/local-pg-test.sh --list
bash scripts/test-pg/local-pg-test.sh --class CashAccountTests [--class Other] [--expect NewClass=12] [--workers 1|2|3|auto] [--no-build]
```

Fixed entry guarantees [EXISTING mechanisms, now reachable by Local]: no root (the entry refuses uid 0 and `run-oneshot.sh` runs as the worker user), no unrestricted shell (the console accepts only this argument grammar: `--list`, or `--class`, `--expect`, `--workers`, `--no-build`; anything else, including `--filter`, `--keep-results`, paths, `;`, `&&`, variable prefixes and other `bash` scripts, is refused), no 5432, loopback only, no network from this entry (the wrapper builds itself with `dotnet build --no-restore` and calls `run-oneshot.sh` without `--build`; when the NuGet packages are not restored it refuses with a message that the owner's existing NuGet prefetch or `/run dotnet restore` is required, and never restores online; review M1), results directory created `0700` and removed after the gate. A failing run prints, per failed test, the test name and the first message lines, so Local can fix the code and run the same command again. The real supervised path is exercised by the console tests (`bash_decision`, `supervised_guard_async` timeout rewrite, `approved_argv` for `pg-test`) and by the wrapper tests with a stub harness; it does not depend on SDK activation or on `local_workers_enabled`.

## 3. Newly authored tests (not yet in the Cloud registry) [OWNER]

`local-pg-gate.js discover` reads the `*.cs` files of `tests/integration/Hasm.Database.IntegrationTests/` RECURSIVELY (subdirectories such as `Lw13/`; sorted, `bin`/`obj`/`node_modules` skipped; any symlink, nesting deeper than 8, more than 2000 directories or 5000 files, the same class name in two different directories when both declarations contain tests, and any test class whose namespace is not exactly `Hasm.Database.IntegrationTests` (file-scoped and block-scoped namespaces are parsed; a folder-derived one such as `...IntegrationTests.Lw13` is refused early because the class-exact filter and the TRX attribution need the flat namespace) are refused, exit 2, before any build or cluster; same-named helper classes without tests never block): per top-level test class it counts `[PostgresFact]`, `[PostgresRoleFact]`, `[Fact]` as one case and `[PostgresTheory]`/`[Theory]` as the number of `[InlineData]` rows (several per line counted); a theory with `MemberData`/`ClassData` is not derivable. Measured against the real source: the derived count equals the registry count for 552 of the 554 comparable classes; the other two are `ApprovalFrameworkTests` (MemberData, registry 41) and `SafetyGateTests` (not in the registry by design). Expected count per selected class: the registry count when registered (Cloud's number; a contradicting `--expect` is refused), else `--expect Class=N` (explicit local evidence, must equal the source-derived count when derivable), else the source-derived count, else refuse BEFORE building. Cloud still registers the new class in `.github/workflows/backend.yml` (DP-02 bookkeeping) and runs the final validation; `dotnet test --list-tests` remains the Cloud-side discovery (`pg-shard.js discover`), because listing needs a built assembly and the worker's own list would be circular.

## 4. Exact-class filtering and the strict TRX gate [OWNER]

Filter: `FullyQualifiedName~Hasm.Database.IntegrationTests.<Class>.` joined with `|` (trailing dot, class-exact: `CashAccountTests` never selects `CashAccountAccessTests`), replacing the substring `FullyQualifiedName~<shard>` of `pg-boundary/boundary.js:246`. The gate FAILS (exit 1) when: the TRX is missing or empty; any result is not `Passed` (Failed, NotExecuted, skipped, inconclusive, aborted, timeout, error); a selected class executed a different number of cases than expected; a result belongs to a class outside the selection; the `Counters` element is missing or not clean (`total == executed == passed`, all others 0) or its total differs from the number of results. Failed tests are listed with name and message. Verified on a REAL TRX of the Cloud VM (shard 2 of 32, 14 classes, 48 results): PASS with the 14 classes selected, FAIL when only one class is selected (foreign results). The boundary.js filter fix itself (SDK path) is a separate small change to the Cloud-owned SDK; supervised mode does not use it.

## 5. Workers [OWNER]

Configurable `--workers 1|2|3|auto`, default 2 (the owner's policy values `CLAUDE.md` "Local resources": zero idle, two default, three at most; no new job below 4 GiB free RAM, enforced by the entry; active tests are never terminated). `auto` = `min(3, max(1, cpus/2))`, a heuristic that has NOT been validated by measurement; the previously proposed per-worker 1536 MiB allowance and the `(cpus-1)/2` formula are removed. Honest note: the worker count sets `HASM_ISO_WORKERS`, the machine-wide number of capacity tokens shared with `run-isolated.sh`; `run-oneshot.sh` itself keeps ONE cluster on 127.0.0.1:5433 at a time (no private namespace in the unprivileged path), so concurrent oneshot runs queue for the single cluster. Whether a third worker pays off is to be decided from `benchmark-run.sh --runner local-oneshot --workers 3` measurements on the owner machine (NOT measured).

## 6. What stays with Cloud [OWNER, unchanged]

Independent review (Opus for accounting/security/architecture), final PostgreSQL validation through `cloud-validate.sh`, hosted CI, the expected-count registry, approval and merging; migrations and their exact-hash owner authorization (Local writes migration REQUESTS only, never edits `Migrations` or `tools/schema/**`); protected files and gates. Local never merges, approves or runs as root. Every Local PostgreSQL result is LOCAL EVIDENCE and never replaces hosted CI, Cloud validation or an independent review. On the Cloud VM nothing changes: only `cloud-validate.sh` (CPG-GAP-2, no per-class option, stays open and is not needed by this design).

## 7. Verification status (honest)

| Item | Status |
|---|---|
| Gate, discovery, filter, wrapper (stub harness, non-root), console grammar and timeout, `setup.sh --pg-class`, benchmark script syntax | EXECUTED here: `node --test scripts/ops/tests/local-pg-gate.test.js scripts/ops/tests/local-worker.test.js` (27 tests) and `python3 -m pytest scripts/ops/local-sdk/tests/console` (89 tests) pass |
| Gate against a REAL TRX (Cloud shard-2 run) | EXECUTED: PASS 48/48 over 14 classes; FAIL when the selection is a subset |
| `local-pg-test.sh` driving the REAL `run-oneshot.sh` and a real cluster | NOT executed on the Cloud VM (policy: only `cloud-validate.sh` runs PostgreSQL there; the entry refuses root). The underlying path is the owner-measured HASM-Worker run (53/53, 158 s, 285.038 s) |
| Windows/WSL, the real SDK honouring `updatedInput` and the 1800 s timeout (the console sets `BASH_MAX_TIMEOUT_MS=1800000` in the SDK options environment and applies 1800 s only to the exact single-segment command; the SDK honouring both is not verified; fallback if it does not: run with `--class` subsets that finish within 600 s), HASM-Worker distro end to end | NOT VERIFIED |
| `benchmark-run.sh --runner local-oneshot` | syntax and argument checks only; first real measurement is for the owner machine |

## 8. Protected changes (NOT applied)

`docs/owner-requests/LOCAL-PG-RUNNER-PROTECTED-CHANGES.patch` (rewritten; `git apply --check` clean against `origin/main` 65bcf3e6) changes only text: `CLAUDE.md` (the three PostgreSQL sentences: "Local resources" clause, the "Activation" clarification, the last bullet of the Local allocation section), `docs/LOCAL-WORKER-ALLOCATION.md` (item 5 and the reservation criterion), `docs/LOCAL-WORKER-SUPERVISED.md` (three sentences), `docs/LOCAL-SDK-QUEUE.md` (LS-001 status sentence and a NEW section 15; the first patch created a second section 14), `docs/protected-diffs/local-worker-allocation-claude-md.md` (supersession note). Each inserted rule is labelled OWNER-APPROVED (this decision) or EXISTING; none is PROPOSED. It keeps: independent review, no Local root, no Local merge or approval authority, no migration authoring, no protected-file changes by Local. No `.github/**` or `tools/verify/**` change is needed. The exact sha256 is recorded in the PR or handoff that carries the request. Other documents with duplicate section numbers (`IDENTITY-INTEGRITY-PLAN`, `OWNER-DECISIONS-FINAL-2026-12-10`, `PHASE-3.23`, `PHASE-4.1`, `PHASES-3.16-3.27-EXECUTION-PLAN`) are unrelated to Local and were not touched.

## 9. Benchmark protocol and script

`scripts/test-pg/benchmark-run.sh --sha <40-hex> --shards N --only-shards I --workers 1|2|3 --runner cloud|local-isolated|local-oneshot [--label T] [--out F.json]` records, for one exact commit and one class-exact shard filter: wall clock, CPU time, peak RSS (largest process), machine-wide minimum MemAvailable and disk, peak PSI and load, test counts, setup overhead split, the strict gate verdict. `local-oneshot` is the actual unprivileged path (run as the worker user, never root): compare it with the owner's baseline (53/53, 158 s test, 285.038 s wall). Protocol: pin the SHA, same shard and workers for every run, repeat three times serially, note machine load, report every run, never extrapolate. `--runner cloud` and `local-isolated` are unchanged (`local-isolated` is the root/namespace harness, refused on the Cloud VM).

```
# worker machine (HASM-Worker, non-root), clean checkout at the commit
for k in 1 2 3; do scripts/test-pg/benchmark-run.sh --runner local-oneshot --sha <sha> --shards 32 --only-shards 2 --workers 2 --label "worker w2 run$k" --out bench-$k.json; done
```

## 10. Measurements (Cloud VM, benchmark script)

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
| Owner's Local machine (WSL) | NOT VERIFIED: Cloud cannot measure it; run the commands of section 9 |
| GitHub-hosted CI | NOT the same workload. Existing data only (`gh api repos/salem2020s/hasm/actions/runs/<id>/jobs`, workflow Backend): the whole `pg-shard` job (checkout, build, service container, one of 4 shards of the FULL suite) lasted, for `main` run 49154357536 (commit 0ac1236a, the same commit) 1217 s (shard 1), 1605 s (2), 1460 s (3), 1271 s (4); run 49149471894: 1321, 1103, 1359, 1370 s. A like-for-like hosted number for shard 2 of 32 does NOT exist and is NOT VERIFIED; the figures show only the size of the hosted jobs. |

Not measured: three workers; CPU/RAM formula validation (the earlier 1536 MiB allowance was removed); the SDK boundary path; Windows. Open limitation: `benchmark-run.sh` peak RSS is a single-process maximum, not the tree sum.
