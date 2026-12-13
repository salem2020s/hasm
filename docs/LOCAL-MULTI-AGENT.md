# Claude Local multi-agent operation (up to four concurrent agents)

Status: IMPLEMENTED and TESTED on Linux (core + simulation); the PowerShell launcher is edited but NOT VERIFIED on Windows (no PowerShell available to the author); NOTHING is ACTIVATED. Owner authorization (direct, 2026-12-13): Claude Local may run at most FOUR concurrently active development agents in the CURRENT supervised HASM-Worker environment (`docs/LOCAL-WORKER-SUPERVISED.md`), independent of the Cloud cap of five including the lead. No API budget, duration or turn cap (cost reporting only). Cloud keeps allocation, review, approval and merging; Local never merges, approves or pushes. The protected-text change is prepared, not applied: `docs/owner-requests/LOCAL-MULTI-AGENT-PROTECTED-CHANGES.md`.

Dependencies (read-only, not merged here): `origin/claude/lw-m1-setup` (launcher, merged into this branch), `origin/claude/local-pg-runner` (under review: `local-pg-test.sh`, `local-pg-gate.js`, `benchmark-run.sh`; this design only codes against its interfaces), `origin/claude/local-broker-b0` (Broker, `submit.sh`/`broker-run.js`; interface only). The active LW-M4 workspace and every `local/*` ref are never touched.

## 1. Agent model
One agent = one package (`LW-Mx`) = one slot (1..4) = one live supervisor process (`multi-agent.js start`) that owns exactly one child (the console). Package lock and slot lock are separate: the same package can never run twice, and a fifth agent is refused (exit 3).

| Per agent | Location (root `~/hasm-local`) |
|---|---|
| workspace (own clone) | `<root>/<Package>` (unchanged: created by `setup.sh`, kept if present) |
| branch | `local/<Package>` inside that clone |
| session state, supervisor record | `<root>/agents/<Package>/agent.json`, `state/` |
| logs | `agents/<Package>/logs/` |
| delivery evidence / Broker outbox | `agents/<Package>/outbox/` (bundle + request JSON; `HASM_OUTBOX`) and `evidence/` |
| Claude config and session cache | `agents/<Package>/claude-home/` (`CLAUDE_CONFIG_DIR`) |
| temp and PostgreSQL scratch | `agents/<Package>/tmp/` (`HASM_ISO_TMP`), `agents/<Package>/pg/` (cluster dir), port `5440+slot` (`HASM_PG_PORT`: 5441..5444, never 5432) |

## 2. Audit of every runtime file the launcher writes
| File / resource | Before | Now |
|---|---|---|
| `C:\HASM\wsl\setup-state.txt` | one file for all packages, appended by every launch | base steps only (setup mode, single process); package steps (`kit`, `workspace`, `restored`) move to `state-<Package>.txt`; the legacy file is still read, never rewritten; append retries |
| `C:\HASM\wsl\linux-user.txt`, tar | setup mode only | unchanged (not written at launch) |
| `wsl.exe --terminate HASM-Worker` in `Verify-Isolation` | EVERY launch: killed all running agents | only in setup mode and only when `multi-agent.js status --count-active` is 0; a launch never terminates the distro (idempotent start) |
| `~/hasm-local/locks/normalize.lock` (new) | none; the normaliser deleted credential-looking files under `~/.claude`, `~/.nuget/NuGet` while others ran | one normaliser at a time (flock, waits); per-agent `claude-home` keeps agents from sharing `~/.claude` session state |
| `~/hasm-kit` (shared clone, `fetch` + `checkout --detach origin/main`) | unsynchronized | under `locks/kit.lock` |
| `~/hasm-local/.venv`, `kit/finish.sh`, `kit/hasm_console_v07.py` (shared) | created / overwritten in place | `setup.sh`: venv and kit files under `locks/setup.lock`; kit files replaced atomically (temp + rename), so a running agent never reads a half-written file |
| `kit/tasks/<task>.base|.allowed|.executable` | per task | per task (unchanged; cannot collide) |
| `~/<Package>-brief.md` | per package | unchanged |
| `<root>/<Package>` clone, `obj/bin`, `.local-worker/` | per package | unchanged |
| `~/.nuget/packages` (restore cache) | shared | shared on purpose (content-addressed, NuGet locks itself); restore is a heavy build step under the heavy mutex |
| `/tmp/hasm-test.lock`, `/tmp/hasm-iso-capacity/slot<N>.lock`, port 5433 (run-oneshot.sh) | machine-wide | shared on purpose: this is the existing PostgreSQL serializer (section 6) |
| `locks/pkg-*.lock`, `slot-*.lock`, `registry.lock`, `heavy.lock`, `pg.lock` (new) | none | created atomically (link), holder = pid + start time; stale locks taken over by rename; never removed by a start |
| `agents/<Package>/*` (new) | none | single writer (that agent's supervisor) |

## 3. Start rules (never harm another agent)
1. Idempotent distro start (`wsl -d` of a running distro is a no-op); no `--terminate`, no `--shutdown`, no `--unregister`, no import after setup.
2. Package lock, then orphan check (an earlier child of the package still running: refuse, exit 6; never killed), then slot lock.
3. Overlap check and registry write are one critical section (`registry.lock`): two simultaneous starts with overlapping files cannot both pass (tested).
4. Signals only go to the caller's own recorded child (pid plus start time, so a recycled pid is never signalled); `stop --package` does the same; no `pkill`, no process-name matching.
5. A crash (SIGKILL) of one supervisor leaves the other slots running; its locks become stale and are taken over by the next start of that package once its orphan is gone.

## 4. File-ownership overlap prevention
At launch the package's allowed globs (from the launcher's package table, the same list `finish.sh` enforces) are compared with (a) every ACTIVE agent's globs and (b) every not-released row of other packages in `docs/COORDINATION.md` section (l) (`--coordination`, read from the kit checkout of `origin/main`). Two globs overlap when one literal prefix (text before the first wildcard) is a prefix of the other; because `*` crosses `/` in `finish.sh`, the test is conservative. A launch that overlaps is refused (exit 5) with the pair named. `multi-agent.js overlap --allowed ...` is the dry run. Limit: the register is parsed by column position; a malformed row is ignored (fail-open for that row), so section (l) must keep its table format.

## 5. Shared mutexes
`with-lock --kind heavy -- CMD`: the single global heavy-build mutex (dotnet build/restore/publish/test of the solution, one at a time; the Windows-side `Global\HASM-BuildLock-v1` of `docs/LOCAL-SDK-QUEUE.md` is separate and unchanged). `with-lock --kind pg -- CMD`: the PostgreSQL serializer. Both wait (no timeout shorter than a day), are crash-safe (stale holders are taken over) and record the holder (`status`).

## 6. PostgreSQL (serialized initially)
Local PostgreSQL runs only through the proven unprivileged harness (`run-oneshot.sh`, reached through the pg-runner entry `local-pg-test.sh` of `origin/claude/local-pg-runner`, interface only). Per agent: `HASM_ISO_TMP=agents/<Package>/tmp` gives a unique work/cluster dir; every run is wrapped in `with-lock --kind pg`, so at most one agent runs PostgreSQL at a time. Honest limit: `run-oneshot.sh` today listens on 5433 only, refuses when 5433 is taken and takes the machine-wide `/tmp/hasm-test.lock`; the per-agent ports 5441..5444 (`HASM_PG_PORT`) are reserved and exported, but become effective only after a harness change that is PLANNED (not made here). Never 5432.

## 7. Evaluation to 2 then 3 PostgreSQL workers (PLANNED, nothing changed by this design)
Machine: 8 logical CPUs, 15 GiB RAM, 932 GiB disk. Procedure: (1) baseline with 4 agents active and one PostgreSQL worker: run `scripts/test-pg/benchmark-run.sh --runner local-oneshot --workers 1` (from `origin/claude/local-pg-runner`) three times on one class-exact shard; record wall, CPU, peak RSS, minimum MemAvailable, CPU PSI. (2) Same with `--workers 2` while the other agents build normally. Accept 2 only if, in all runs, MemAvailable stays at least 4 GiB, sustained CPU stays below 65 percent when a new job starts (the owner policy values), the test window shrinks by at least 25 percent against `--workers 1`, and no TRX gate failure or flake appears. (3) Repeat for 3 against the accepted 2 with the stricter condition that no other agent's heavy build is delayed more than 2x. Each step is a lead decision recorded with its JSON evidence under `docs/evidence/`; a failing step keeps the previous value. Until then: 1 PostgreSQL worker, serialized.

## 8. Broker integration
Each agent writes bundle and request JSON to its own `outbox` (`submit.sh --outbox agents/<Package>/outbox`, request written last and atomically, as the Broker interface requires). The Broker handles concurrent deliveries with per-task locks and a per-task quarantine (one `local/<task>` ref per package, so tasks never share a ref or a lock); the multi-agent core adds no Broker code and the Broker needs no change beyond watching one outbox per agent directory.

## 9. Not changed / not claimed
No budget, duration or turn caps. No cap of Cloud changes. `local_workers_enabled` and the Local SDK gates are untouched. Windows launcher behaviour, WSL containment, the real console under four simultaneous sessions, and the real Claude SDK are NOT VERIFIED.

## 10. Verification
- Linux, executed: `node --test scripts/ops/tests/local-multi-agent.test.js scripts/ops/tests/local-worker-launcher.test.js` (four simultaneous slots, refusal of the fifth and a duplicate, overlap refusal incl. simultaneous starts, no shared file changed, crash isolation, orphan protection, mutex serialization, stale takeover; static launcher assertions) and `node scripts/ops/local-worker/multi-agent-validate.js` (four dummy agents with measured load/RAM/disk).
- Windows: `scripts/ops/local-worker/Test-HasmMultiAgent.ps1` (automated; copies the validator into HASM-Worker, runs it, adds Windows CPU/RAM/disk and a boot_id check that the distro was not restarted). NOT RUN here.
