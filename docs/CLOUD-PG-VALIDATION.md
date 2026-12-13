# Cloud PostgreSQL validation (sharded, at most two isolated workers)

Status: the single authoritative technical reference of the Cloud PostgreSQL execution policy (owner 2026-12-12; the mandatory references in `CLAUDE.md`, `docs/CLAUDE-OPERATIONS-REFERENCE.md` section 8, `docs/SESSION-ROTATION.md` section 14, the agent and skill files and `docs/LOCAL-CI-PARITY.md` only point here). Operational procedure for the Cloud VM (4 vCPU, 16 GB, no swap). Uses only the existing harness: `scripts/test-pg/run-isolated.sh` (private network namespace and private cluster per run, `--build` never used), `tools/verify/pg-shard.js` (`filter`, `check-shard`, `verify`) and `tools/verify/pg-shard-weights.json`. No protected file is changed. Wrapper: `scripts/test-pg/cloud-validate.sh`; tests: `scripts/test-pg/test-cloud-validate.sh`.

## The command

```
scripts/test-pg/cloud-validate.sh --sha <FULL-40-HEX-COMMIT> [--shards 8] [--workers 2] [--run-id POSITIVE-INTEGER] [--attempt 1]
scripts/test-pg/cloud-validate.sh --help           # flags and capacity numbers, printed from the script's constants
scripts/test-pg/cloud-validate.sh --cleanup-run <run-id>   # after a SIGKILL or crash, see "Recovery"
```

Run it as root from a checkout of this repository. The wrapper fetches `origin/main` itself. `--trusted-ref <remote-branch>` is for the LEAD only (a PR head that has an independent review record bound to that exact SHA, or the lead's own integration commit); subagents never choose it. It prints exactly one verdict line:

* `FULL SUITE PASS (N/N shards, check-shard and aggregate verify)`: every shard ran (also when `--only-shards` names all of them), each shard passed `check-shard` (exact per-class counts, `SafetyGateTests` in shard 1, zero failed or skipped), and `verify` re-derived the whole suite from the raw `shard-N.trx` files. Only this line may be reported as a full-suite pass.
* `SUBSET PASS (shards ...; NOT a full-suite result)`: printed when `--only-shards` named fewer shards than the total. Never report it as a full-suite pass.
* `FAIL: ...`: anything else (also exit code 1). Exit 3 means admission refused ("not quiet"), 2 means a refused argument or refused commit.

Evidence is kept under `/root/hasm-cloud-validate/<run-id>/` (run id default: epoch seconds; a run directory is never reused): `results/shard-N.trx` and `shard-N.json` (fed to `verify`), `raw/shard-N/<run>/run.log|postgres.log|pg-integration.trx`, `build<N>.log`, `check-N.out`, `verify.out`, `isolation.tsv`. Artifacts of different commits, builds or attempts are never mixed. The tested commit and its tree hash are printed at the start and in the evidence line.

## Trust model (honest)

Every agent on the Cloud VM already runs as root and can read `/root` (SSH keys, proxy and cloud credentials). The legacy harness executes the tested worktree's scripts and test code as root. The VM is therefore ONE trust domain, and neither the commit rules below nor `env -i` is a security boundary against a malicious agent or malicious test code. They exist to prevent accidents: running externally supplied paths, unreviewed accidental branches, stale or locally forged refs, and git tricks that would make the evidence name one commit while another tree ran. Isolation of genuinely untrusted code is the privilege-separated boundary of the Local SDK (`docs/LOCAL-SDK-QUEUE.md`, branch `feature/local-sdk-kit`), not this procedure.

What the wrapper enforces:

* The commit must be equal to or an ancestor of a FRESHLY fetched `origin/main` (explicit refspec into the private namespace `refs/hasm-cloud/`), or of the branch named by the lead's `--trusted-ref`. Local branches and local `refs/remotes/*` are not believed (a forged remote-tracking ref is ignored).
* `git replace`, grafts, object alternates and `refs/replace/*` are refused (a shallow clone, which this VM has, is accepted: a shallow file can only hide parents and so can only shrink what counts as an ancestor of `origin/main`, never add trust), and every git call runs with `GIT_NO_REPLACE_OBJECTS=1`, `core.useReplaceRefs=false`, `GIT_GRAFT_FILE=/dev/null`. The origin URL must be the HASM repository on GitHub.
* The worktree must be exactly the commit and its tree (the tree hash is printed). The registry used is the `backend.yml` of the tested commit.
* `pg-shard.js` (`filter`, `classes`, `check-shard`, `verify`) runs from a TRUSTED checkout (fresh `origin/main`, or the trusted ref's tip when the commit is not on main) and reads the tested commit's registry, so a tested commit cannot grade itself. `run-isolated.sh` must come from the tested worktree (harness constraint), so it is the one tested-commit script that executes before verification.
* Build: `env -i` whitelist with a clean per-run `HOME`, `PATH`, `DOTNET_*`, `NUGET_PACKAGES` and proxy settings for restore only; no tokens. Tests: `env -i` with `HOME=/root`, `HASM_PG_BIN`, `HASM_ISO_WORKERS`, `HASM_REQUIRE_PG_TESTS=1`, `HASM_REQUIRE_PG_ROLE_TESTS=1`, `HASM_ISO_RESULTS`. `CLOUD_PG_*` overrides are test-only and refused unless `CLOUD_PG_TEST_MODE=1`.

## Policy summary (binding for every agent on the Cloud VM)

* Mandatory entry point: `scripts/test-pg/cloud-validate.sh`. Agents never run `run-isolated.sh`, `run-pg-tests.sh` or `dotnet test` against PostgreSQL directly, never start a cluster by hand and never bypass admission or the limits. The Cloud VM is this repository's 4 vCPU, 16 GB, no-swap machine.
* Worker capacity (`MAX_WORKERS` in the script): default 2 workers; 1 worker when CPU utilisation is between 65 and 85 percent (no scale-out); zero new workers above 85 percent or under PSI/memory/disk pressure (the run waits, then exits 3 "not quiet"); a third worker is never a default (the harness maximum of 3 is not used on 4 vCPU; it was not measured as useful).
* Admission is automatic and atomic (one `flock` check-and-reserve), builds are serialised by ONE heavy-build lock (`/run/hasm-cloud-pg/heavy-build.lock`, in a root-owned 0700 directory), every run uses isolated detached worktrees of the exact commit, a private network namespace and a disposable cluster (zero idle clusters), and the result is accepted only through `check-shard` per shard and `verify` over all shards. Only `FULL SUITE PASS` is a full-suite result; `SUBSET PASS` never is.
* Hosted CI stays authoritative and unchanged: this procedure is a local pre-merge validation aid and never replaces a required hosted check.

## Scalability principle

1. PostgreSQL worker capacity is a RESOURCE-DRIVEN policy parameter. It is not tied to the number of Claude agents: more agents queue for the same capacity (admission and the shared capacity tokens serialise them), and adding agents never raises the number of workers.
2. Current approved values for the measured 4 vCPU / 16 GB Cloud VM: default 2 workers, maximum 2; admission thresholds 65 and 85 percent CPU, 4 GiB MemAvailable, 20 GiB free disk. They are the CURRENT values of named constants (`MAX_WORKERS`, `CPU_ADMIT_PCT`, `CPU_STOP_PCT`, `MEM_MIN_MB`, `DISK_MIN_GB`, `PSI_MAX`) kept in ONE place at the top of `cloud-validate.sh`; they are not architectural limits. The queue, the admission arithmetic, worktree creation, builds and cleanup are written for N workers (all loop over the admitted count).
3. Reassessment: when Cloud resources or the approved agent count change (new VM size, an owner-approved higher agent cap), or on sustained admission refusals or measured queueing, run a controlled, bounded benchmark with the documented method (identical pinned SHA, serial builds under the lock, 1, 2 and N workers on an identical workload; record wall time, CPU time, PSI, memory, I/O wait, impact on other agents and the isolation proof) and record the results in the repository. An increase needs EXPLICIT owner approval recorded first, then a small reviewed change of the constant(s) and of this document. An agent never raises capacity on its own and never infers it from a benchmark alone.
4. Invariants at any capacity: clusters are created dynamically per admitted job and never kept idle; atomic admission, independent worktrees, private network namespaces, strict TRX and registry verification (`check-shard`, `verify`), own-run cleanup and ONE serialised heavy-build lock.
5. Cloud and Local SDK capacities stay distinct: the Local SDK capacity is the owner policy of `docs/LOCAL-SDK-QUEUE.md` (default 2, hard maximum 3) and is neither evidence for nor a limit of the Cloud value.

## Security boundaries

* The legacy harness executes the worktree's scripts and test code AS ROOT, and every agent on the VM is already root: the Cloud VM is ONE trust domain. See "Trust model (honest)" above: the commit rules (freshly fetched `origin/main`, or the lead-only `--trusted-ref`; replace, graft and alternates refused; trusted verifier checkout; `env -i` children) prevent accidents and evidence forgery, they are not a security boundary against malicious agents and do not protect secrets under `/root`. Only the lead passes `--trusted-ref`, for a PR head with an independent review record bound to that exact SHA or for the lead's own integration commits; subagents never choose it, never pass externally supplied paths, and never run arbitrary agent branches.
* A network namespace isolates TCP only; it is not a privilege sandbox. The privilege-separated execution boundary of the Local SDK is a separate mechanism and is not implied here.
* Cleanup rules: only the run's own worktrees, reservation and processes are ever removed or signalled (by PID). Forbidden: global cleanup, `pkill`/`killall` by name, `rm -rf /tmp`, `git worktree prune`, `git worktree remove --force`, `run-isolated.sh --recover` against uncertain active state, PostgreSQL service restarts, docker prune. Running tests are never killed because of pressure. The 5432 development cluster and every destructive-test rule of `CLAUDE.md` (isolated 5433 clusters only) are unchanged.

## Sequential fallback

When admission refuses for the whole wait, parallel is measured slower, pressure appears, or the wrapper cannot admit two workers: run the SAME wrapper with `--workers 1` (same builds, same checks, same verdict labels). Do not fall back to running the harness by hand. If the wrapper itself is unavailable, report the blocker; hosted CI still decides.

## Receiving the policy as a subagent

The lead puts this line in every brief that involves PostgreSQL work, and the agent definitions (`.claude/agents/hasm-implementer.md`, `hasm-reviewer.md`) and the skills `hasm-session-resume` and `hasm-next-task` carry it: "PostgreSQL validation: only via scripts/test-pg/cloud-validate.sh per docs/CLOUD-PG-VALIDATION.md; never run run-isolated.sh/dotnet test against PostgreSQL directly; never bypass admission/limits." Every session reads this document before any PostgreSQL work, and the handover records any PostgreSQL job still running.

## Cloud and Local SDK policies are DISTINCT

Cloud policy (this document): this VM, `scripts/test-pg/cloud-validate.sh`, 4 vCPU, `flock` admission and build lock under `/tmp`. Local SDK policy: the owner's WSL machine, broker and mutex, `docs/LOCAL-SDK-QUEUE.md` (default 2 workers and a 3-worker maximum there come from that machine's own measurements). Neither policy is evidence for the other and neither relaxes the other.

## What it does

1. Fresh fetch and commit checks (above).
2. Atomic admission: one `flock`-protected check-and-reserve in a root-owned `0700` directory (`/run/hasm-cloud-pg`; created with `mkdir`, symlinks and foreign owners refused). Reservations are identified by PID plus process start time, so a reused PID neither keeps nor steals a slot. Admit only when CPU utilisation stays at most 65 percent over at least 3 consecutive intervals of 2 s (65 to 85 percent: one worker, no scale-out; above 85 percent: wait), no PSI `some avg10` of cpu, memory or io of 10 or more (a missing or unparsable pressure file REFUSES), `MemAvailable` of 4096 MiB or more (plus 1 GiB per worker reserved by another run), 20 GiB or more free disk, and at most the approved maximum of workers reserved machine-wide. Waits up to `--admission-wait` seconds (default 900), then exits 3 "not quiet". Running tests are never killed because of pressure.
3. A trusted tools checkout and one detached worktree of the exact commit per worker (never shared writable `bin/obj`), built serially with `flock <state dir>/heavy-build.lock dotnet build .../src/backend/Hasm.slnx -c Release --nologo -v q --disable-build-servers`. One heavy build at a time, machine-wide. `run-isolated.sh` is always called WITHOUT `--build`.
4. A queue runs the shards, at most the admitted number at once, each through `run-isolated.sh` (its own cluster, `/tmp/hasm-iso-capacity` tokens; a cluster exists only inside a run, so there are no idle clusters). Before every shard after the first, the whole admission observation (sustained CPU, PSI, memory, disk) is repeated and dispatch waits until it is acceptable. The filter must equal EXACTLY what `pg-shard.js` emits for the shard (its class list plus `SafetyGateTests` in shard 1); an empty, compound or foreign filter is refused. After each shard: exactly one fresh TRX (missing, stale or duplicate is a failure), a `run.log` proving a private namespace different from the host's with loopback up and no listener before cluster creation, then `check-shard`. A failed shard stops the dispatch of new shards (running ones finish) and the run fails. Concurrent shards must have had different namespaces.
5. When every shard was run (default, or `--only-shards` naming all of them): `verify --dir results --of N` over all raw TRX, then the verdict.
6. Signals: on INT, TERM or HUP the wrapper forwards TERM to each harness process group (each `run-isolated.sh` runs in its own session and cleans its own cluster), waits for them (bounded, 240 s), and only then releases its admission reservation and removes its worktrees. If a harness is still alive after the bound, nothing is removed and the reservation is handed to the harness PIDs. A worktree is never removed under a live harness.
7. Cleanup removes only what the run created: its own worktrees (`git worktree remove`, never forced; a dirty one is left and reported) and its admission reservation.

## Recovery after SIGKILL or a crash

`scripts/test-pg/cloud-validate.sh --cleanup-run <run-id>` works only on the wrapper's own run directory `/root/hasm-cloud-validate/<run-id>` (PID plus start time ownership recorded in `runner` and `status/shard-N.hpid`). It refuses while the wrapper or any harness of that run is alive (it never kills anything; send TERM to the named PID yourself and retry), and then removes that run's own worktrees (never forced) and its reservation. Never run `run-isolated.sh --recover` against uncertain state and never use broad kills.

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

`scripts/test-pg/test-cloud-validate.sh` (no PostgreSQL; fake `/proc`, fake harness and fake `pg-shard.js` in a temporary git repository; 95 checks): admission thresholds and fail-closed data handling, sustained CPU sampling, PID plus start-time reservations, state-directory refusal, a REAL 8-way concurrent admission race (exactly 2 grants), exact filter validation, missing, stale and duplicate TRX, namespace identity and numeric overlap check, verdict labelling (FULL needs the aggregate verify), cleanup ownership, refusal of grafts, alternates and `refs/replace` (and acceptance of a shallow file), end to end runs (full, subset, all-shards, failed worker, empty and compound filters, no reuse, maximum workers, foreign origin), both reviewer bypasses (forged `refs/remotes` ref, `git replace`), `--trusted-ref`, SIGTERM forwarding with harness-first cleanup, `--cleanup-run`, and the dispatch-time re-admission gate. A mutation part rewrites the script (flock removed, dispatch re-check removed, FULL label without verify, trust check removed, replace refusal removed, SIGTERM forwarding removed) and requires the same scenarios to FAIL.

## Real-harness validation of the wrapper

Earlier version of the wrapper, on `origin/main` 81ce2f66 (same harness): `--shards 32 --only-shards 28,29` on two workers ran 89 + 107 tests, all passed; a first attempt exposed that `check-shard` requires a positive-integer `--run-id` (now enforced, default epoch seconds); then `--only-shards 28 --workers 1 --run-id 8002` printed `SUBSET PASS (shards 28 of 32; NOT a full-suite result ...)` with `check-shard` passing on the real TRX. Worktrees were removed by the run; no cluster directory was left.

Current wrapper (after the independent review fixes), on `origin/main` 5e416322fce04641b3161c99b1890a90666b5c0a: `--shards 32 --only-shards 28 --workers 1 --run-id 8102` printed `SUBSET PASS (shards 28 of 32; NOT a full-suite result ...)`. The build ran under the clean `env -i` whitelist (85 s, restore from the package cache), `pg-shard.js` ran from the trusted checkout and `check-shard` passed on the real TRX; worktrees were removed and the reservation released. The two-worker real run and a real SIGTERM against the real harness were NOT repeated with this version (covered only by the fake-harness tests).
