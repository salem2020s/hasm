# Daily development-session rotation (owner instruction 2026-11-29)

TEAM implementation of the owner's request for a permanent, automated daily session rotation (fresh conversation context every day, no overlapping development sessions, no lost work). It adds to, and never weakens, CLAUDE.md (protected, unchanged here), docs/AUTONOMOUS-POLICY.md and every merge, review and CI gate. Not an owner decision ID. All times are Europe/Vienna (daylight saving handled by the zone).

## 1. Verified capabilities (inspected 2026-11-29 from a running cloud session)
| Question | Result |
|---|---|
| Recurring cloud routine from a session | YES: `create_trigger` with a cron expression, `CRON_TZ=Europe/Vienna`, `create_new_session_on_fire=true` (fresh session per firing, no conversation carry-over, runs in the cloud, no owner computer needed). Verified by `list_triggers` / `get_trigger`. |
| Session schedules its own check-ins | YES: `send_later` (one-shot, delivered into the same session; survives container restarts; waits until a running turn ends). |
| Event-driven restart after handover | PARTLY: no session-end event exists. A session may `fire_trigger` the daily routine after `HANDOVER_READY` (optional; duplicates are harmless because acquisition is atomic). |
| Model of the fired session | `create_trigger` has no model field; `update_trigger` can set it (done for this routine, see section 6). |
| Atomic coordination primitives | GitHub REST writes to git objects (`git/trees`, `git/commits`), custom refs (`refs/hasm/*`) and tags are REFUSED by this environment's proxy; deleting a branch is refused too. Pushing a branch works and git rejects a non-fast-forward push. The lock therefore is ONE orphan branch moved by fast-forward-only pushes. |
| Needs manual owner action | Nothing for the rotation itself. Optional: delete the leftover test branch `feature/session-coordination-test` in the GitHub UI (sessions cannot delete branches here); optional: add the GitHub connector to the routine. |

## 2. Coordination: `scripts/session/session-lock.sh` (the only ownership mechanism)
* State lives in `LOCK.json` on the orphan branch `feature/session-coordination` (never merged, never a PR; no workflow triggers on it: push triggers are `main` only). Fields: `state`, `seq`, `owner` (session id), `acquired_at`, `last_activity`, `handover {commit, main_sha, verified_remote}`, `note`.
* States: `NONE` (before the first session), `ACTIVE`, `DRAINING`, `HANDOVER_READY`, `BLOCKED`.
* **Atomicity:** every transition is a new commit whose parent is the state the caller read, pushed WITHOUT force. If another session moved the branch, git rejects the push (non-fast-forward), nothing changes and the caller gets `LOST_RACE`. A status read alone is never trusted. Tested: two concurrent `acquire` from `NONE` gave exactly one `ACQUIRED` (exit 0) and one `LOST_RACE` (exit 3).
* **Rules:** `acquire` succeeds only from `NONE` or `HANDOVER_READY` (or the same owner resuming its own `ACTIVE`/`DRAINING`). From another session's `ACTIVE`/`DRAINING` it answers `WAIT` (exit 5) and the caller must not start implementation or create subagents; from `BLOCKED` it answers `BLOCKED` (exit 4). An expired `last_activity` NEVER permits takeover by itself.
* `verify-owner` (exit 0 only for `ACTIVE` + own id) must pass before every merge, push to a shared branch and before assigning every substantial task; `heartbeat` refreshes `last_activity` at milestones (about every 30 minutes). A stale session whose ownership moved gets `NOT_OWNER` (exit 6) and must stop all implementation, merges and pushes and tell no one to continue.
* `drain` (owner only) announces shutdown. `ready` (owner, from `DRAINING` only) requires `--handover-commit` and `--main-sha` (40-hex) and refuses unless the commit is on `origin/main` OR is the tip of a pushed `--handover-branch docs/<name>` (the next session then merges it through its own PR); it records `verified_remote=true`.
* `block` records a blocker and preserves the recorded handover: the owner may block its own lock; any other session may block only when no session is working (`NONE`/`HANDOVER_READY`/`BLOCKED`), so a healthy `ACTIVE`/`DRAINING` owner can never be blocked from outside. `recover` applies only to `ACTIVE`/`DRAINING`/`BLOCKED` and the script enforces a structured evidence line and the lock's `last_activity` older than 3 h (see 5). Never automatic.
* `ready` also requires `--main-sha` to be the `origin/main` tip or one of its 5 latest first-parent commits (freshness by position, not age, so quiet days work), `docs/RESTART-HANDOFF.md` at the handover commit to mention that SHA (first 7 characters), a successful fetch of `origin/main`, and for an unmerged handover a `docs/` branch other than the lock branch whose tip equals the commit.
* A network or git error reading the lock is fatal (exit 9, `RESULT ERROR`) and is never read as "no lock"; a branch tip without `LOCK.json` is an error, not `NONE`.
* Session ids are not authenticated: any session that knows another's id could pass `verify-owner` as that session. The protection is procedural (ids come from `get_session`) plus the rule that only the owner session creates agents; a remaining window exists between `verify-owner` and the action it guards (seconds), acceptable because no second owner can exist while `ACTIVE`.
* Subagents of the owner session must run `bash scripts/session/session-lock.sh verify-owner --session <owner id>` before pushing or merging (the lead puts this in every agent brief).
* Duplicate scheduled executions: the second run finds `ACTIVE` owned by another session and exits; both cannot own.
* Maximum three concurrent agents applies globally: only the owner session may create agents, so at most one session counts.

## 3. Daily timeline (every day, weekends included)
| Time | Event | Mechanism |
|---|---|---|
| 20:45 | Stop assigning new substantial tasks | `send_later` set by the session at start |
| 21:00 | Graceful shutdown: `drain`, let agents finish at safe points, commits, pushes, reviews and merges only where every gate holds, handover PR, `ready`, cancel own check-ins (`delete_trigger` on the session's own `send_later` ids), stop agents | `send_later` set at start |
| 21:30 | Fresh session starts (new conversation) | cloud routine "HASM daily development session" (section 6) |
Correctness wins over the clock: a late shutdown just delays the next start (section 4).

## 4. Delayed handover at 21:30
If `acquire` answers `WAIT`: no implementation, no subagents, no modification of the previous session's work, no forced termination. Set `send_later` for 20 minutes and re-run only `status`/`acquire`; each retry costs one short tool call. After 8 retries (about 2.5 hours) report the blocker (`PushNotification` if available, otherwise final chat message) and stop. If the previous owner finishes the handover (`ready`), the waiting session's next retry acquires. Event-driven option: the finishing session may `fire_trigger` the routine after `ready`; duplicates are harmless.

## 5. Recovery after unexpected termination
Do not treat an old `last_activity` as proof, and do not treat `SESSION_STATUS_IDLE` as stopped: the review of the first version found a live owner (turn ended, subagents running, or waiting on a `send_later`) can look idle for 30 minutes. A new session may use `recover` only when it has checked ALL of: `get_session(owner)` has `connection_status` not connected (or the session is archived) and `status_bucket` not WORKING; `list_events(owner, kinds=[user,assistant,result])` newest event older than 30 minutes; `list_triggers` shows no enabled scheduled task bound to the owner session (`persistent_session_id`); `list_sessions(children=true)` / the owner's agents show none working; the owner's branch and PR heads on origin were inspected. It then passes exactly `--evidence "conn=disconnected;bucket=IDLE;last_event=<UTC>;triggers=none;children=none"` (the script validates form and thresholds, it cannot check the facts). If anything is unknown: `block` is NOT allowed against a working owner; report instead (push notification) and stop.

**Rotation after a stuck night.** After 8 `WAIT` retries the fresh session reports and stops; the next 21:30 session re-evaluates (the previous owner has by then usually finished). If it is still `ACTIVE`/`DRAINING` after the evidence in this section holds, that session performs the recovery; otherwise the halt is the intended safe outcome and needs a human (owner) to look. This halt is deliberate: overlapping sessions are worse than a missed night.

## 6. Cloud routine configuration (created and read back with `list_triggers` / `update_trigger` on 2026-11-29)
* Trigger id `trig_01JhJb6Y5eS9gGYAnagoZocs`, enabled, cron `CRON_TZ=Europe/Vienna 30 21 * * *`, fresh session per firing (`persist_session: false`), model `claude-sonnet-5-5`, push notification to the owner on, e-mail off, environment = the creating session's environment (HASM-Cloud-Team). First computed fire time: 2026-11-29T20:31:25Z (21:31 Vienna, about one minute after the nominal 21:30; the platform spreads fire times). NOT VERIFIED until it has run: that the fired session really starts fresh, reads the prompt and acquires the lock; the first firing is the test.
* The routine stores NO MCP connectors (create-time warning): fired sessions have no `mcp__github__*` tools and must use git and `gh api` REST (step 10 of the prompt). `gh api -X PUT .../pulls/N/merge` with the exact head SHA and `.../ccr/ready_for_review` (a harness route, not a public GitHub endpoint) both worked for the lead on 2026-11-29 (PR 277 was merged that way); on a routine session they are NOT VERIFIED until used. Add the connector in the claude.ai routines UI if the owner wants the MCP tools there (optional).
* Daylight saving: the cron expression is evaluated in Europe/Vienna; the first DST change (2027-03-28) is NOT VERIFIED.
* Name: HASM daily development session. Schedule: `CRON_TZ=Europe/Vienna 30 21 * * *`. Mode: create a fresh session on each firing. Environment: HASM-Cloud-Team (`env_018oGJFJxs8AdUmpsfpqMHxG`), repository salem2020s/hasm, model claude-sonnet-5-5.
* If the routine ever has to be recreated manually in the Claude Code Scheduled UI use exactly these settings and the prompt in `docs/SESSION-ROTATION-PROMPT.md`.

## 7. Governance notes
* Branch policy: CLAUDE.md allows only `main` and `feature/<phase-name>` branches. `feature/session-coordination` is a coordination branch, not a backup or development branch; it holds no code. This is recorded as a TEAM decision; the owner may veto it or move the lock to another mechanism. No protected file is changed by this document; adding a CLAUDE.md pointer needs the owner's explicit approval and is NOT done.
* Nothing here changes tests, CI, review or merge gates. A session that cannot complete a gate leaves the work in a pushed branch or Draft PR and says so in the handover.
