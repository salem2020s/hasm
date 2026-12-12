# Cloud PostgreSQL validation (sharded, at most two isolated workers)

Status: the single authoritative technical reference of the Cloud PostgreSQL execution policy (owner 2026-12-12; the mandatory references in `CLAUDE.md`, `docs/CLAUDE-OPERATIONS-REFERENCE.md` section 8, `docs/SESSION-ROTATION.md` section 14, the agent and skill files and `docs/LOCAL-CI-PARITY.md` only point here). Operational procedure for the Cloud VM (4 vCPU, 16 GB, no swap). Uses only the existing harness: `scripts/test-pg/run-isolated.sh` (private network namespace and private cluster per run, `--build` never used), `tools/verify/pg-shard.js` (`filter`, `check-shard`, `verify`) and `tools/verify/pg-shard-weights.json`. No protected file is changed. Wrapper: `scripts/test-pg/cloud-validate.sh`; tests: `scripts/test-pg/test-cloud-validate.sh`.

## The command

```
scripts/test-pg/cloud-validate.sh --sha <FULL-40-HEX-COMMIT> [--shards 8] [--workers 2] [--run-id POSITIVE-INTEGER] [--attempt 1]
```

Run it as root from any checkout of this repository that contains the commit (fetch first). It prints exactly one verdict line:

* `FULL SUITE PASS (N/N shards, check-shard and aggregate verify)`: every shard ran, each shard passed `check-shard` (exact per-class counts, `SafetyGateTests` in shard 1, zero failed or skipped), and `verify` re-derived the whole suite from the raw `shard-N.trx` files. Only this line may be reported as a full-suite pass.
* `SUBSET PASS (shards ...; NOT a full-suite result)`: printed when `--only-shards` was used. Never report it as a full-suite pass.
* `FAIL: ...`: anything else (also exit code 1). Exit 3 means admission refused ("not quiet"), 2 means a refused argument.

Evidence is kept under `/root/hasm-cloud-validate/<run-id> (default: epoch seconds)/`: `results/shard-N.trx` and `shard-N.json` (feed to `verify`), `raw/shard-N/<run>/run.log|postgres.log|pg-integration.trx`, `build<N>.log`, `check-N.out`, `verify.out`, `isolation.tsv`. A run directory is never reused (new `--run-id` or attempt); artifacts of different commits, builds or attempts are never mixed.

## Policy summary (binding for every agent on the Cloud VM)

* Mandatory entry point: `scripts/test-pg/cloud-validate.sh`. Agents never run `run-isolated.sh`, `run-pg-tests.sh` or `dotnet test` against PostgreSQL directly, never start a cluster by hand and never bypass admission or the limits. The Cloud VM is this repository's 4 vCPU, 16 GB, no-swap machine.
* Worker capacity (`MAX_WORKERS` in the script): default 2 workers; 1 worker when CPU utilisation is between 65 and 85 percent (no scale-out); zero new workers above 85 percent or under PSI/memory/disk pressure (the run waits, then exits 3 "not quiet"); a third worker is never a default (the harness maximum of 3 is not used on 4 vCPU; it was not measured as useful).
* Admission is automatic and atomic (one `flock` check-and-reserve), builds are serialised by ONE heavy-build lock (`/tmp/hasm-cloud-heavy-build.lock`), every run uses isolated detached worktrees of the exact pinned SHA, a private network namespace and a disposable cluster (zero idle clusters), and the result is accepted only through `check-shard` per shard and `verify` over all shards. Only `FULL SUITE PASS` is a full-suite result; `SUBSET PASS` never is.
* Hosted CI stays authoritative and unchanged: this procedure is a local pre-merge validation aid and never replaces a required hosted check.

## Scalability principle

1. PostgreSQL worker capacity is a RESOURCE-DRIVEN policy parameter. It is not tied to the number of Claude agents: more agents queue for the same capacity (admission and the shared capacity tokens serialise them), and adding agents never raises the number of workers.
2. Current approved values for the measured 4 vCPU / 16 GB Cloud VM: default 2 workers, maximum 2; admission thresholds 65 and 85 percent CPU, 4 GiB MemAvailable, 20 GiB free disk. They are the CURRENT values of named constants (`MAX_WORKERS`, `CPU_ADMIT_PCT`, `CPU_STOP_PCT`, `MEM_MIN_MB`, `DISK_MIN_GB`, `PSI_MAX`) kept in ONE place at the top of `cloud-validate.sh`; they are not architectural limits. The queue, the admission arithmetic, worktree creation, builds and cleanup are written for N workers (all loop over the admitted count).
3. Reassessment: when Cloud resources or the approved agent count change (new VM size, an owner-approved higher agent cap), or on sustained admission refusals or measured queueing, run a controlled, bounded benchmark with the documented method (identical pinned SHA, serial builds under the lock, 1, 2 and N workers on an identical workload; record wall time, CPU time, PSI, memory, I/O wait, impact on other agents and the isolation proof) and record the results in the repository. An increase needs EXPLICIT owner approval recorded first, then a small reviewed change of the constant(s) and of this document. An agent never raises capacity on its own and never infers it from a benchmark alone.
4. Invariants at any capacity: clusters are created dynamically per admitted job and never kept idle; atomic admission, independent worktrees, private network namespaces, strict TRX and registry verification (`check-shard`, `verify`), own-run cleanup and ONE serialised heavy-build lock.
5. Cloud and Local SDK capacities stay distinct: the Local SDK capacity is the owner policy of `docs/LOCAL-SDK-QUEUE.md` (default 2, hard maximum 3) and is neither evidence for nor a limit of the Cloud value.

## Security boundaries

* The legacy harness executes the worktree's scripts and test code AS ROOT. Therefore ONLY a pinned, reviewed 40-hex commit that is contained in a remote-tracking branch of this repository is accepted; never an arbitrary agent branch, a worktree path or a path or filter supplied from outside; children run under `env -i` with no tokens or inherited `PG*`/`HASM_*`.
* A network namespace isolates TCP only; it is not a privilege sandbox. The privilege-separated execution boundary of the Local SDK is a separate mechanism and is not implied here.
* Cleanup rules: only the run's own worktrees, reservation and processes are ever removed or signalled (by PID). Forbidden: global cleanup, `pkill`/`killall` by name, `rm -rf /tmp`, `git worktree prune`, `git worktree remove --force`, `run-isolated.sh --recover` against uncertain active state, PostgreSQL service restarts, docker prune. Running tests are never killed because of pressure. The 5432 development cluster and every destructive-test rule of `CLAUDE.md` (isolated 5433 clusters only) are unchanged.

## Sequential fallback

When admission refuses for the whole wait, parallel is measured slower, pressure appears, or the wrapper cannot admit two workers: run the SAME wrapper with `--workers 1` (same builds, same checks, same verdict labels). Do not fall back to running the harness by hand. If the wrapper itself is unavailable, report the blocker; hosted CI still decides.

## Receiving the policy as a subagent

The lead puts this line in every brief that involves PostgreSQL work, and the agent definitions (`.claude/agents/hasm-implementer.md`, `hasm-reviewer.md`) and the skills `hasm-session-resume` and `hasm-next-task` carry it: "PostgreSQL validation: only via scripts/test-pg/cloud-validate.sh per docs/CLOUD-PG-VALIDATION.md; never run run-isolated.sh/dotnet test against PostgreSQL directly; never bypass admission/limits." Every session reads this document before any PostgreSQL work, and the handover records any PostgreSQL job still running.

## Cloud and Local SDK policies are DISTINCT

Cloud policy (this document): this VM, `scripts/test-pg/cloud-validate.sh`, 4 vCPU, `flock` admission and build lock under `/tmp`. Local SDK policy: the owner's WSL machine, broker and mutex, `docs/LOCAL-SDK-QUEUE.md` (default 2 workers and a 3-worker maximum there come from that machine's own measurements). Neither policy is evidence for the other and neither relaxes the other.

## What it does

1. Trust check: the 40-hex commit must be contained in a remote-tracking branch of this repository. The harness runs the worktree's scripts and test code as root, so unreviewed or agent-writable code is refused. A network namespace is not a privilege sandbox. Children run under `env -i` (no tokens, no inherited `PG*`/`HASM_*`), only `HASM_PG_BIN`, `HASM_ISO_WORKERS`, `HASM_REQUIRE_PG_TESTS=1`, `HASM_REQUIRE_PG_ROLE_TESTS=1`, `HASM_ISO_RESULTS` are passed.
2. Atomic admission: one `flock`-protected check-and-reserve (`/tmp/hasm-cloud-admission.lock`). Admit only with CPU utilisation at most 65 percent (65 to 85 percent: one worker, no scale-out; above 85 percent: wait), no PSI `some avg10` of cpu, memory or io of 10 or more, `MemAvailable` of 4 GiB or more (plus 1 GiB per worker reserved by another run), 20 GiB or more free disk, and at most two workers reserved machine-wide. Waits up to `--admission-wait` seconds (default 900), then exits 3 "not quiet". Admission is re-checked before every shard dispatch. Running tests are never killed because of pressure.
3. One detached worktree of the exact commit per worker (never shared writable `bin/obj`), built serially with `flock /tmp/hasm-cloud-heavy-build.lock dotnet build .../src/backend/Hasm.slnx -c Release --nologo -v q --disable-build-servers`. One heavy build at a time, machine-wide. `run-isolated.sh` is always called WITHOUT `--build`.
4. A queue runs the shards, at most the admitted number at once, each through `run-isolated.sh` (its own cluster, `/tmp/hasm-iso-capacity` tokens; a cluster exists only inside a run, so there are no idle clusters). Each shard's filter comes from its own checked step and an empty or foreign filter is refused. After each shard: exactly one fresh TRX is required (missing, stale or duplicate is a failure), the worker's `run.log` must prove a private namespace different from the host's with loopback up and no listener before cluster creation, then `check-shard` runs. A failed shard stops the dispatch of new shards (running ones finish) and the run fails. Concurrent shards must have had different namespaces.
5. Without `--only-shards`: `verify --dir results --of N` over all raw TRX, then the verdict.
6. Cleanup removes only what the run created: its own worktrees (`git worktree remove`, never forced; a dirty one is left and reported) and its admission reservation. Nothing is pruned or killed by name; on INT/TERM only its own child processes are signalled and `run-isolated.sh` cleans its own cluster.

## Shard count and workers

Default 8 shards (the weights file sums to about 2490 s for the whole suite, about 310 s per shard). The weights are only a balancing hint and under-estimate real time here: shards 28 and 29 of 32 (weight about 40 s each) ran 89 and 107 tests in 2 m 33 s and 2 m 32 s concurrently, so the real wall time of a full run must be measured, not computed. More shards balance a queue better and cost one cluster start each (a few seconds); 4 also works (`--shards 4`). `--workers 1` is the conservative setting; the default 2 is limited by admission.

## Measured on the Cloud VM (commit 865a7f4d5bf27e404287d19dc53b9df6436c5b84, harness identical to `main`)

Workload: classes of `AccessMigrationTests` (4 tests) and the 26-test pair groups of the owner's WSL benchmark (13 plus 13), all passed, zero failed or skipped. Same machine quiet before each run (load below 2, CPU PSI avg10 below 10).

| Workload | One worker, sequential | Two workers, concurrent | Speedup |
|---|---|---|---|
| 2 x AccessMigrationTests (8 executions) | 14.3 s | 7.8 s | 1.83x |
| 26 tests (Membership+Role / AssignmentAndScope+AccessRevocation) | 26.6 s | 16.6 s | 1.60x |

Two workers: user+sys CPU about the same (25.4 s sequential vs 24.8 s concurrent, as expected for the same work), peak RSS of one process 273 MB, minimum MemAvailable 14.7 GB, peak CPU PSI avg10 29.75 percent (26 tests) with load 2.3, IO PSI below 1 percent, context switches equal (649k sequential vs 640k concurrent). Build is 73 to 78 s per worktree (serial). Cluster start and teardown per run is about 5 s. Earlier on the same commit one worker ran 111 tests (shard 1 and 2 of 32 together) in 364 s wall, 279 s CPU. Isolation: the two concurrent runs had different network namespaces, each both on `127.0.0.1:5433` inside its own namespace, different cluster fingerprints; the host had no listener on 5432 or 5433 before or after; no `/tmp/hasm-pgw-*` directory was left.

Extrapolation (not measured): two workers divide the test time of a balanced queue by roughly 1.6x to 1.8x (the two measured ratios) at the cost of one additional serial build of 73 to 78 s; the absolute full-suite time is not known (the weights under-estimate, see above) and was deliberately not benchmarked. Not benchmarked: three workers (the CPU PSI at two workers already reached 30 percent on 4 vCPU, so a third is not expected to help) and the full suite itself.

## Tests

`scripts/test-pg/test-cloud-validate.sh` (no PostgreSQL; fake `/proc`, fake harness in a temporary git repository): admission thresholds, atomic reservation and dead-PID pruning, empty or foreign filter refusal, missing, stale and duplicate TRX, namespace identity and overlap, verdict labelling (SUBSET never a full pass), cleanup ownership (never removes a worktree it did not create, never forces), failed-worker handling (no new shard after a failure), refusal of unpushed or short commits, and no reuse of a result directory.

## Real-harness validation of the wrapper

On `origin/main` 81ce2f66 (same harness): `--shards 32 --only-shards 28,29` on two workers ran 89 + 107 tests, all passed; a first attempt exposed that `check-shard` requires a positive-integer `--run-id` (now enforced, default epoch seconds); then `--only-shards 28 --workers 1 --run-id 8002` printed `SUBSET PASS (shards 28 of 32; NOT a full-suite result ...)` with `check-shard` passing on the real TRX. Worktrees were removed by the run; no cluster directory was left.
