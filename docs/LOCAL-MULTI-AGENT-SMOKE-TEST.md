# Local multi-agent: Windows/WSL smoke-test procedure

Status: **NOTHING in this document has been run (NOT VERIFIED).** It is the acceptance procedure the owner (or an operator on the owner machine) executes BEFORE the multi-agent HASM-Worker environment is declared production-ready. Production-ready is declared only when EVERY row of the results table (section 12) is PASS on the owner machine; a single FAIL, SKIP or blank row means NOT production-ready. Authors have no Windows, no PowerShell, no real Claude SDK and no real remote here; every expected output below is what the code and the design documents say should happen, not an observation.

Related: `docs/LOCAL-MULTI-AGENT.md` (core), `docs/LOCAL-WORKER-SUPERVISED.md`, `docs/LOCAL-SDK-CONSOLE-CHANGES.md` (console), `docs/LOCAL-WORKER-BROKER-DESIGN.md`, `scripts/ops/local-worker/package-plan.js` (Cloud pre-validation), `docs/local-worker/LAUNCH-PLAN-2026-12-14.md`.

## 0. Rules of this procedure (read first)

- **No change to running sessions.** Never stop, restart or touch a running HASM-Worker console, its workspace under `~/hasm-local/<package>`, the distro, or any process you did not start in this procedure. If real agents (for example LW-M12) are running, leave them; the smoke test uses its own throwaway names and root. Slots are shared: if all four slots are busy, section 6 and 7 cannot run: wait or do them on a later day (record SKIP, which is not PASS).
- Throwaway names: packages `LW-SMOKE-1` to `LW-SMOKE-4`; throwaway root `~/smoke-root` inside the HASM-Worker distro for the core-only layer (Linux side, no API), and a COPY of the launcher for the SDK layer. Never edit `C:\HASM\Setup-HasmWorker.ps1`.
- Read-only where possible: sections 1, 2 and 3 only read. Anything that writes says so.
- Real SDK steps use a tiny prompt and a tiny package; record the cost the console reports. Real push (section 10b) only with the owner's explicit authorization of that run.
- Replace `<user>` with the Linux user in `C:\HASM\wsl\linux-user.txt`. WSL commands: `wsl -d HASM-Worker -u <user> -- bash -lc '<cmd>'`.
- A step passes only when its criterion holds exactly. Paste the evidence (output excerpt) into the table; do not paraphrase.

## 1. Preconditions (read-only)

| Step | Command | Expected | Pass criterion |
|---|---|---|---|
| 1.1 | `wsl -l -q` | list contains `HASM-Worker` | present |
| 1.2 | `wsl -d HASM-Worker -u <user> -- bash -lc 'free -m; nproc; df -h ~ \| tail -1'` | RAM and disk figures | free RAM at least 8 GB for four agents (policy never starts new work under 4 GiB), disk free at least 15 GB |
| 1.3 | `powershell -NoProfile -ExecutionPolicy Bypass -File C:\HASM\Setup-HasmWorker.ps1 -Status` | slot table; says it never starts or stops anything | prints the slots, exit 0, nothing started |
| 1.4 | `wsl -d HASM-Worker -u <user> -- bash -lc 'node ~/hasm-local/core/scripts/ops/local-worker/multi-agent.js status --root ~/hasm-local --json'` | JSON with `agents`, `legacy`, `otherProcesses` | note how many agents run now (N0); record it |
| 1.5 | `wsl -d HASM-Worker -u <user> -- bash -lc 'cd ~/hasm-kit && node --test scripts/ops/tests/local-multi-agent.test.js scripts/ops/tests/package-plan.test.js 2>&1 \| tail -8'` | `# fail 0` | zero failures (Linux core tests on the owner machine; CPU-heavy, run when no agent builds) |

## 2. Real terminal (conhost and Windows Terminal)

Run the console interactively in BOTH hosts (classic console host: `powershell.exe` window; Windows Terminal: a new tab). Use a throwaway package from section 5 (the SDK-layer launcher copy), so nothing real is started.

| Step | Action | Expected | Pass criterion |
|---|---|---|---|
| 2.1 | Start the console (section 5.3 command with `-Interactive`) in conhost, wait 60 s idle | prompt appears, idle | no stream of escape sequences, no repeated cursor-position request lines (the "cursor-position flood") |
| 2.2 | Same in Windows Terminal | same | same |
| 2.3 | Read the first 30 lines of output in each | banner, commands list `/status /cost /queue /clear /interrupt /exit` | the text `Input is not a terminal` appears in NEITHER host (this requires the console-flood fix to be merged: record the commit of `hasm_console` used; if it is not merged yet, record NOT RUN) |
| 2.4 | Resize the window, type a long line, use arrow keys and Backspace | line editing works | no garbled redraw, no crash |

## 3. Real SDK, one harmless turn

Throwaway package from section 5 with a tiny prompt (no repository work). Needs the owner's API key forwarded as the launcher does (never printed).

| Step | Command | Expected | Pass criterion |
|---|---|---|---|
| 3.1 | at the console prompt: `Reply with exactly the word OK and do nothing else.` | one turn, the word OK | one turn completes, no file written (check `git -C ~/hasm-local/LW-SMOKE-1 status --short` is empty) |
| 3.2 | `/cost` | `Last SDK reported cost: <amount>` | an amount is printed (record it) |
| 3.3 | `/status` | slot, package, busy/idle, queue | idle, package `LW-SMOKE-1`, correct slot |
| 3.4 | `/queue` | `Locally queued: 0; active: False` | exact form |
| 3.5 | send a long prompt, then `/interrupt` during the turn | turn stops | console returns to idle, no hung process (`multi-agent.js status` still shows the agent) |
| 3.6 | `/clear` | conversation cleared | prompt returns, `/status` still works |
| 3.7 | `/exit` while idle | console exits, slot released | `status` no longer lists LW-SMOKE-1; exit refused while busy or queued (test once with a running turn: it must refuse) |

## 4. Interactive commands during active development

With the console busy on a multi-step throwaway prompt (for example "count to 20 slowly using the shell tool sleep 2 between numbers"):

| Step | Action | Expected | Pass criterion |
|---|---|---|---|
| 4.1 | type `/status` while busy | answers immediately, shows busy | answered within 2 s, turn continues |
| 4.2 | type two more prompts | queued | `/queue` shows `Locally queued: 2` (never more than the queue limit; a prompt over the limit is refused with a message) |
| 4.3 | `/interrupt`, then `/queue` | active turn stops; queued prompts handled per console design | no crash, state consistent, record behavior |
| 4.4 | `/exit` while busy | refused | message says busy/queued; process stays |

## 5. Throwaway packages: preparation (writes only under the throwaway root and a copy)

### 5.1 Core-only layer (Linux side, no Claude, no API key)
```bash
wsl -d HASM-Worker -u <user> -- bash -lc 'mkdir -p ~/smoke-root && cd ~/hasm-kit && git fetch -q && git rev-parse origin/main && ls scripts/ops/local-worker/multi-agent.js'
```
Expected: a 40-hex SHA and the file path. The core-only commands use `--root ~/smoke-root` ONLY (so locks, slots and registry are separate from the real root `~/hasm-local`). Note: with a separate root the real agents are still detected only if they run under the same root; the shared global resources (`Global\HASM-BuildLock-v1` on Windows, ports 5440 to 5444) are per machine, so keep section 6/7 to a quiet time.

### 5.2 Pre-validate the four dummy packages (Cloud tool, read-only)
Create `~/smoke-root/packages.json`:
```bash
wsl -d HASM-Worker -u <user> -- bash -lc 'cat > ~/smoke-root/packages.json <<EOT
{"packages":[
 {"name":"LW-SMOKE-1","status":"active","allowed":["smoke/1/*"]},
 {"name":"LW-SMOKE-2","status":"active","allowed":["smoke/2/*"]},
 {"name":"LW-SMOKE-3","status":"active","allowed":["smoke/3/*"]},
 {"name":"LW-SMOKE-4","status":"active","allowed":["smoke/4/*"]}]}
EOT
cd ~/hasm-kit && node scripts/ops/local-worker/package-plan.js --packages LW-SMOKE-1,LW-SMOKE-2,LW-SMOKE-3,LW-SMOKE-4 --table ~/smoke-root/packages.json | head -12; echo exit=${PIPESTATUS[0]}'
```
Expected: `PROVABLY ORDER-INDEPENDENT`, `exit=0`. Pass: exit 0. (Also run it with `--packages LW-SMOKE-1,LW-SMOKE-2` and change smoke 2 to `smoke/1/*` once: must exit 1; restore it.)

### 5.3 SDK layer: launcher COPY with throwaway entries (only for sections 2, 3, 4)
```powershell
$src = 'C:\HASM\Setup-HasmWorker.ps1'; $dst = Join-Path $env:TEMP 'Setup-HasmWorker-SMOKE.ps1'
$t = Get-Content $src -Raw
$add = "  'LW-SMOKE-1' = @{ Status = 'active'; Brief = 'docs/local-worker/TASK-LW-001-classify-changes-test.md'; Allowed = @('smoke/1/*'); Phases = '(smoke: answer OK only)'; Dir = 'lw-smoke-1' }`n"
$t = $t -replace "(\`$Pkgs = @\{\r?\n)", ('$1' + $add)
Set-Content $dst $t -Encoding UTF8
powershell -NoProfile -ExecutionPolicy Bypass -File $dst -Launch -Interactive -Package LW-SMOKE-1
```
Expected: the launcher prepares `~/hasm-local/LW-SMOKE-1` and opens the console. Pass: console prompt reached. Repeat for `-2` to `-4` (add the matching entries) for section 6. Delete the copy afterwards (section 11). The Brief file must exist on `BriefRef` (`origin/main`); use another existing file if it does not.

## 6. Four concurrent workers (core-only layer; no API cost)

Starts four harmless sleepers at the same instant in the throwaway root.
```bash
wsl -d HASM-Worker -u <user> -- bash -lc 'cd ~/hasm-kit; R=~/smoke-root
for i in 1 2 3 4; do node scripts/ops/local-worker/multi-agent.js start --root $R --package LW-SMOKE-$i --allowed "smoke/$i/*" -- sleep 600 > $R/out-$i.txt 2>&1 & done; sleep 8
node scripts/ops/local-worker/multi-agent.js status --root $R --json | node -e "const s=JSON.parse(require(\"fs\").readFileSync(0));console.log(JSON.stringify(s.agents.map(a=>({p:a.package,slot:a.slot,port:a.pgPort,pid:a.pid,child:a.child&&a.child.pid}))))"'
```
| Step | Check | Expected | Pass criterion |
|---|---|---|---|
| 6.1 | the printed list | four entries, slots 1..4 all different, ports 5441..5444 (5440+slot) all different | 4 distinct slots and ports, none 5432 |
| 6.2 | `multi-agent.js status --root ~/smoke-root --count-active` | `4` | exactly 4 |
| 6.3 | start a 5th: `node .../multi-agent.js start --root ~/smoke-root --package LW-SMOKE-5 --allowed 'smoke/5/*' -- sleep 5; echo exit=$?` | refused | `exit=3` (no free slot), the four keep running |
| 6.4 | start LW-SMOKE-1 again | refused | `exit=4` (package already active) |
| 6.5 | start `LW-SMOKE-6` with `--allowed 'smoke/1/*'` after stopping nothing | refused | `exit=5` (overlap) |
| 6.6 | `ps -eo pid,comm,args \| grep -c "[H]ASM-Worker"` and `wsl -l -v` from Windows | distro `Running` | the HASM-Worker distro was NOT terminated or restarted at any point (uptime `wsl -d HASM-Worker -u <user> -- uptime -s` unchanged from before 6) |
| 6.7 | resources: `powershell -NoProfile -ExecutionPolicy Bypass -File C:\HASM\Test-HasmMultiAgent.ps1` (its own four dummy agents, its own throwaway root; start it only after 6.x are stopped, or on another day, because it needs the four slots of ITS OWN root, not of this one) | `PASS` with measured CPU/RAM/disk, report in `C:\HASM\validation\` | PASS and the report values under the policy limits (RAM free stays above 4 GiB, CPU below the thresholds of `docs/LOCAL-SDK-INSTALL.md`) |

Wait until section 7 and 8 (which reuse these four) are done, or stop them: `for i in 1 2 3 4; do node .../multi-agent.js stop --root ~/smoke-root --package LW-SMOKE-$i; done` (SIGTERM to each recorded child only; nothing else is signalled).

## 7. Legacy agent protection and rescope of a pre-revision workspace (core-only; writes only under the throwaway root)

Legacy = a console started by the OLD launcher variant (a process whose command line contains `hasm_console_v...py` and not `multi-agent.js`). Never use a real one; simulate with a harmless process whose command line matches, using the old-variant console text if the owner has it. If no old console is available record SKIP and rely on the automated test (`local-multi-agent.test.js`, legacy cases), which is NOT the owner-machine evidence.

| Step | Action | Expected | Pass criterion |
|---|---|---|---|
| 7.1 | start LW-SMOKE-1 with the OLD launcher variant (old `-Launch`), then run the new launcher/`multi-agent.js start --package LW-SMOKE-2 --allowed 'smoke/2/*'` | the second starts; the first keeps running | LW-SMOKE-1 process alive before and after; `status` lists it under `legacy` |
| 7.2 | start `LW-SMOKE-1` again with the new launcher | refused | `exit=7` (legacy console of this package is running); the legacy process is not signalled |
| 7.3 | start a package whose glob overlaps the legacy list (`smoke/1/*`) | refused | `exit=5` naming the legacy agent |
| 7.4 | with the package STOPPED: `multi-agent.js rescope --root ~/smoke-root --package LW-SMOKE-1 --allowed 'smoke/1/a*'` on a workspace prepared with the wider list `smoke/1/*` | `RESCOPED ...` | `kit/tasks/LW-SMOKE-1.allowed` now holds the narrow list; workspace contents unchanged (compare `git -C ~/smoke-root/LW-SMOKE-1 status --short` before and after) |
| 7.5 | rescope with a WIDER list | refused | `exit=9`, nothing changed |

## 8. Unattended execution without a TTY (pipe mode)

The point: a console started with stdin redirected (no terminal) runs a package to `ALL_TASKS_COMPLETE` without hanging or warning.
```powershell
'Reply with exactly the word OK, then write ALL_TASKS_COMPLETE.' | powershell -NoProfile -ExecutionPolicy Bypass -File $env:TEMP\Setup-HasmWorker-SMOKE.ps1 -Launch -Package LW-SMOKE-2
```
| Step | Expected | Pass criterion |
|---|---|---|
| 8.1 | the run ends by itself | exit code 0 within a few minutes, output contains `ALL_TASKS_COMPLETE`, no `Input is not a terminal`, no endless cursor-position output |
| 8.2 | `multi-agent.js status` after the end | slot released | package no longer listed; no orphan (`status` reports no orphan) |
| 8.3 | cost line printed at the end | an amount | recorded |

## 9. Heavy-build mutex and PostgreSQL serialization (writes build output; run at a quiet time)

| Step | Command | Expected | Pass criterion |
|---|---|---|---|
| 9.1 | two heavy waiters: `multi-agent.js with-lock --kind heavy --root ~/smoke-root -- sleep 20 &` twice, then `status --json` heavy holder | the second waits until the first ends | never two holders at the same time (poll `status` 5 times: `heavyBuild` is one holder or empty) |
| 9.2 | on a package workspace with a restored repo: `scripts/test-pg/local-pg-test.sh --list` | class list with counts | prints, exit 0 |
| 9.3 | two `local-pg-test.sh --class <one small class> --no-build` started together from two shells | serialized/limited by the machine-wide tokens (default 2 workers) | both finish `gate PASS`; never more than the token count running together; ports within 5440..5444 and 5433 only, never 5432; no leftover cluster afterwards (`pgrep -a postgres` shows none of the run) |
| 9.4 | free RAM below 4 GiB simulated is NOT done (never starve the machine); read the refusal path from the test log instead | n/a | record N/A, covered by the automated test only |

## 10. Broker delivery

### 10a. Dry run (`pushEnabled=false`), the default
```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File C:\HASM\Test-HasmBroker.ps1
```
Expected: `BROKER VALIDATION PASS` (local bare repositories as a fake origin, no network, no credential). Then, with the real broker config left at `pushEnabled` false (the default), submit a harmless throwaway bundle from LW-SMOKE-1 (`scripts/ops/local-worker/submit.sh`) and run `node broker-run.js once --config <config.json>`: expected receipt `status: dry-run`, remote unchanged (`git ls-remote origin refs/heads/local/*` identical before and after). Pass: dry-run status AND no remote change.

### 10b. Real push (ONLY when the owner authorizes this run in writing)
One harmless commit (a file under `smoke/`) to `refs/heads/local/smoke-<date>`; `pushEnabled` true only for this run. Expected: ls-remote confirms exactly that ref, nothing else changed, never `main`, a receipt and an audit record. Afterwards set `pushEnabled` back to false; the ref is deleted by the owner on GitHub (the broker never deletes). Pass: the above. Not authorized = row stays NOT RUN (not PASS).

## 11. Failure injection and cleanup

| Step | Action | Expected | Pass criterion |
|---|---|---|---|
| 11.1 | with the four sleepers of section 6 running: kill ONE child by its recorded pid (`kill <pid of LW-SMOKE-3 child>`) | LW-SMOKE-3 slot is released/reported ended; the other three keep running | the other three agents and their children alive (`kill -0`), `status --count-active` = 3, HASM-Worker distro untouched |
| 11.2 | restart LW-SMOKE-3 | starts in the freed slot | `exit` as a normal start, slot reused |
| 11.3 | kill a SUPERVISOR (`multi-agent.js start` process) of one package but not its child | the package is reported as orphan and stays protected | a new start of the same package is refused (`exit=6`), overlapping globs refused; nothing signalled automatically |
| 11.4 | cleanup: stop the remaining sleepers with `multi-agent.js stop --package ...` (own children only), then `rm -rf ~/smoke-root`; delete `$env:TEMP\Setup-HasmWorker-SMOKE.ps1`; remove `~/hasm-local/LW-SMOKE-*` workspaces created in section 5.3 (only these names); delete bin/obj/node_modules left by section 9 | clean | `status` shows none of the SMOKE packages, the real packages (for example LW-M12) untouched and still running, `ls ~/hasm-local` contains no `LW-SMOKE-*` |

## 12. Results table (fill in on the owner machine)

Result values: PASS, FAIL, SKIP (with reason; SKIP blocks production-ready), NOT RUN. Date, operator and the exact commit of the kit/core used go in the header line below.

Run header: date ______ operator ______ kit/core commit ______ console version ______ N0 (agents running before) ______

| Row | Section | Result | Evidence (excerpt or file) |
|---|---|---|---|
| R01 | 1.1-1.5 preconditions | NOT RUN | |
| R02 | 2.1-2.4 real terminal conhost | NOT RUN | |
| R03 | 2.1-2.4 real terminal Windows Terminal | NOT RUN | |
| R04 | 3 real SDK one turn, cost reported | NOT RUN | |
| R05 | 3.2-3.7 /status /cost /queue /clear /interrupt /exit | NOT RUN | |
| R06 | 4 interactive commands during active turn | NOT RUN | |
| R07 | 5.2 plan pre-validation exits 0 / 1 | NOT RUN | |
| R08 | 6.1-6.2 four concurrent: slots, ports | NOT RUN | |
| R09 | 6.3-6.5 fifth refused (3), duplicate (4), overlap (5) | NOT RUN | |
| R10 | 6.6 no HASM-Worker termination | NOT RUN | |
| R11 | 6.7 Test-HasmMultiAgent.ps1 PASS, resources | NOT RUN | |
| R12 | 7.1-7.3 legacy agent protection | NOT RUN | |
| R13 | 7.4-7.5 rescope narrowing and widening refusal | NOT RUN | |
| R14 | 8 unattended pipe mode to ALL_TASKS_COMPLETE | NOT RUN | |
| R15 | 9.1 heavy-build mutex | NOT RUN | |
| R16 | 9.2-9.3 PostgreSQL serialization via local-pg-test.sh | NOT RUN | |
| R17 | 10a broker dry run, no remote change | NOT RUN | |
| R18 | 10b broker real push (owner-authorized only) | NOT RUN | |
| R19 | 11.1-11.3 failure injection, others unaffected | NOT RUN | |
| R20 | 11.4 cleanup, real agents untouched | NOT RUN | |

**Decision rule.** Production-ready only if R01 to R20 are all PASS. Anything else: the environment stays "supervised, not production-ready" and the failing rows are reported to Cloud with their evidence. Cloud never records a PASS it did not receive.
