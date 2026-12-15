---
name: hasm-session-resume
description: THE mandatory startup checklist for every HASM Cloud session (manual, scheduled, resumed, after a container restart or context reset). Common configuration, schedule-specific timing, and the runtime commands that prove each mechanism is ACTIVE.
---
# HASM session startup (one checklist for every session)
Rules are NOT copied here; this file only orders them and says how to PROVE each mechanism is active. Rule texts: `CLAUDE.md` (agent cap: "Standing operating instructions"; the one current count rule), `docs/SESSION-ROTATION.md` sections 2, 3, 12 (Layer 1), 14, 15, 17, 18, 22; `docs/CLOUD-PG-VALIDATION.md`; D-635 (checkpoints). The external scheduler is DISABLED: never create or fire it. A file existing is not proof: every item below ends in a command whose output you read.

## A. Common configuration (identical for every session)
1. `git fetch origin`; `scripts/session/disk-guard.sh ensure 15`.
2. Lock: `scripts/session/session-lock.sh status`; `acquire --session <id>` (same-owner resume restores the stored deadlines). Then `verify-owner --session <id> --for assign` must print `RESULT OWNER ok`; NOT_OWNER means stop. Resolve `<id>` from get_session (`session_...`).
3. State: `scripts/ops/session-brief.sh <id>` (lock, main, open PRs with exact heads, disk); last section of `docs/RESTART-HANDOFF.md`; `node scripts/ops/hasm-query.js handoff|status|ready`. Grep, never load `INTEGRATION-STATUS.md`/`DECISIONS.md` whole.
4. Heartbeat: `session-lock.sh heartbeat --session <id>`; the stored `last_activity` must advance to now (`seq` counts state changes, not heartbeats; re-run `status` to confirm).
5. Wake-up crons (session-only, lost on restart; `CronList` first, create only what is missing): guard `3,28,53 * * * *`; heartbeat/watchdog `13,43 * * * *` (SESSION-ROTATION section 12 item 3 defines its job); two one-shots at `stop_new_local` and `drain_local` from `session-lock.sh deadlines --session <id>`. Subscribe to every open PR (`subscribe_pr_activity`).
6. Monitors (30-minute platform cap, so re-arm at each heartbeat): `scripts/ops/session-watch.sh` (WATCH-READY must appear) and one `scripts/ops/agent-watchdog.sh <agent-id> <worktree>` per running subagent with a STALL-only filter.
7. PostgreSQL: only `scripts/test-pg/cloud-validate.sh` per `docs/CLOUD-PG-VALIDATION.md`; verify the wrapper is the trusted copy: `git show origin/main:scripts/test-pg/cloud-validate.sh | cmp - scripts/test-pg/cloud-validate.sh`. Never run `run-isolated.sh`/`dotnet test` against PostgreSQL directly; never bypass admission.
8. Allocation: `ListAgents` once, then `hasm-next-task`; `verify-owner --for assign` before every assignment, `--for finish` before every push or merge. Agents are briefed with the PostgreSQL policy line, UI preflight for frontend work, and push their own work (D-635: at most every 15 minutes of productive work; `git ls-remote origin <branch>` equals HEAD).
9. Token tools: `hasm-query.js`, `test-summary.js` (`--command-exit`, `--started-at`), `pr-status.sh`, `classify-changes.sh`, skills `hasm-ci-diagnose`, `hasm-pr-review-merge`.

## B. Schedule-specific timing (differs per session; read, never hard-code)
`session-lock.sh deadlines --session <id>` prints `stop_new_local` (normally 20:45 Vienna: no new substantial tasks) and `drain_local` (21:00: `drain`, handover, `ready`, cancel own crons). Manual or resumed sessions inherit the same stored deadlines of the lock's `acquired_at`; a container restart of the same owner restores them and does not reset them. After DRAINING no assignments.

## C. Runtime verification (report each line as ACTIVE or NOT VERIFIED)
- `CronList` shows guard, heartbeat, both one-shots; at least one fire was observed (`last_activity` advancing at a `13`/`43` minute without a manual heartbeat: observed 2026-12-15 08:53:28Z), not assumed.
- Monitor tasks running (WATCH-READY seen; watchdog first line per agent).
- `verify-owner` prints OWNER ok; heartbeat `last_activity` advances; `disk-guard` free space; `cmp` above silent; `ListAgents` count within the cap.
- Anything not proven is reported NOT VERIFIED in the first report, never assumed.

## D. After a container restart or context reset
Crons, Monitors, subscriptions and agents are gone: repeat A2-A8 (stored deadlines return with the lock; do not `acquire` a new day), then `ListAgents`, relaunch lost agents from state recorded in the PR or branch (never redo merged work, never second writer on a worktree). Check `/root/hasm-cloud-validate/` for a PostgreSQL run still recorded in the handover. Audit: `docs/strategy/startup/STARTUP-AUDIT-2026-12-15.md`.
