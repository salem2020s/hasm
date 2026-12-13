---
name: hasm-session-resume
description: Start or resume a HASM development session. Use at session start, after a context reset or container restart, or when asked for the current state. Recovers state from the repository and GitHub with one compact command instead of re-reading handover documents.
---
# HASM session resume
Canonical rules: `CLAUDE.md`, `docs/SESSION-ROTATION.md` (lock, deadlines, shutdown), `docs/RESTART-HANDOFF.md` (latest handover section only). Do not copy or restate them here.

0. STANDING OWNER INSTRUCTIONS (2026-12-13, top of `docs/RESTART-HANDOFF.md`, register row OWNER-2026-12-13-STANDING-CONCURRENCY-AND-LOCAL-SDK-P0): minimum FIVE active agents including the lead (at least four subagents), proactive assignment without owner reminders, Local SDK P0 until LS-001 is validated (single-line PowerShell commands for the owner, no unevidenced Windows claims, no worker activation without all gates plus explicit owner authorization). Read it before anything else.
1. `git fetch origin`; `scripts/session/disk-guard.sh ensure 15`.
2. `scripts/ops/session-brief.sh <session-id>` gives lock ownership, `main` head and its push runs, every open PR with exact head and check summary, disk. Read full logs only for what is red or pending.
3. Read only the LAST section of `docs/RESTART-HANDOFF.md` and the open-PR/owner rows you need in `docs/INTEGRATION-STATUS.md` (grep, do not load the whole file; it is ~240 KB).
4. Session-only crons and agents are lost on a container restart: `CronList`, recreate the heartbeat and the stop/drain check-ins, re-subscribe open PRs, relaunch lost agents from the state in the PR (never redo merged work).
5. Run `scripts/session/session-lock.sh verify-owner --session <id> --for assign` before assigning agents and `--for finish` before any push or merge. NOT_OWNER means stop.
6. PostgreSQL validation on the Cloud VM: only via scripts/test-pg/cloud-validate.sh per docs/CLOUD-PG-VALIDATION.md; never run run-isolated.sh/dotnet test against PostgreSQL directly there; never bypass admission/limits. Read `docs/CLOUD-PG-VALIDATION.md` before any PostgreSQL work; the handover records any running PostgreSQL job.
