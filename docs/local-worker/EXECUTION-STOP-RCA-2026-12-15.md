# Execution stop root cause analysis, 2026-12-15 (Cloud lead and Claude Local)

Method: timestamps from the Cloud session transcript (`/root/.claude/projects/.../624f623b-....jsonl`, event gaps over 15 minutes), `uptime`, the PostgreSQL run logs and Local's own `docs/evidence/lw-batch1/{STATE,FINAL,METRICS}.md` on `origin/local/LW-BATCH1-pre-refresh`. Only observed facts are stated; what could not be observed is listed under NOT VERIFIED.

## Cloud lead (OBSERVED)
- Session start 2026-12-14T20:30Z. Productive until 2026-12-14T23:36:11Z (last tool action: start of the full-suite PostgreSQL validation of `ef7d7aec` with `nohup ... &`).
- 23:36:17Z: the lead ended its turn with a progress report. Nothing was left that could generate a new turn: no running subagent (all had reported), no harness-tracked background task (the PostgreSQL run was started with `nohup` inside a Bash call, so completion could not notify the session), no scheduled wake-up.
- The transcript has exactly one gap over 15 minutes: 23:36:18Z to 03:21:37Z (225 minutes). It ended only when the owner sent a message. `uptime` at 03:45Z was 23 minutes, so the container was also replaced during the gap: the `nohup` PostgreSQL run did not survive (no result existed for it).
- ROOT CAUSE: premature turn termination by the lead (a report was treated as a stopping point) combined with a wait mechanism the harness cannot see (`nohup`). Session limits, agent notifications and the PostgreSQL wrapper were not the cause: no notification was pending, the wrapper never reported an error, and the transcript shows no limit message. The container restart destroyed the run but did not by itself stop the session; the idle turn did.
- Contributing: the lead relied on a background operation to continue the session. It does not.

## Cloud corrective operating rule (no new tool; existing mechanisms only)
1. Never end a turn while executable work remains; a report is written in the same turn that launches the next work.
2. Every wait is on a harness-tracked mechanism: subagents (notify on completion), Bash `run_in_background` waiting on the process (notifies on exit), never a bare `nohup`.
3. Before any turn that could end, a `send_later` watchdog (existing tool) is scheduled so an idle session is woken (25 minutes).
4. After a container restart (`uptime` small), recover from committed state: `git fetch`, branch heads, run logs under `/root/hasm-cloud-validate`.

## Claude Local (OBSERVED from its own evidence)
- Local did not fail technically. `FINAL.md` and `STATE.md` show it delivered LW-M15, LW-M17, LW-M19 (inert) and parts of LW-M18/M20, then recorded N-2..N-14 as blockers and wrote its final report: every remaining milestone was dependency-blocked (stale base, missing permission codes, no migration above 0075, no D-214 composition, no lead unlock). The owner's message of the same day reports the same: it stopped normally after exhausting dependency-ready work.
- ROOT CAUSE (Local): exhaustion of dependency-ready work, caused by the stale base and missing Cloud prerequisites, not a console or SDK fault. This is why clearing the whole dependency chain before the refresh is the correct remedy.
- NOT VERIFIED by Cloud (needs the owner's console logs): whether any stop in Local was also caused by `error_max_turns`, the oversized-argv failure, or a premature `ALL_TASKS_COMPLETE`; whether the corrected console (`936e1fca`) recovers during a real long run. Cloud cannot observe the owner's machine. After the refresh the owner should keep the console log of the first long run for this check.
