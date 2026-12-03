# External session watchdog: ready-to-use setup (owner request 2026-12-03)

Design authority: docs/SESSION-ROTATION.md section 12 (Layer 2). Prompt text: docs/SESSION-WATCHDOG-PROMPT.md (the exact text to paste is repeated below). Status: NOT CREATED, NOT VERIFIED. The development lead's routine session has no routine tools, so the owner (claude.ai Routines UI) or a plain session that has `create_trigger` creates it. Nothing in this routine can take a lock, start agents or touch code.

## 1. Configuration (create exactly this)
| Field | Value |
|---|---|
| Name | HASM session watchdog |
| Schedule | `CRON_TZ=Europe/Vienna 7,37 * * * *` (twice an hour, off the :00/:30 marks; same Europe/Vienna clock as the daily 21:30 routine, DST-aware) |
| Session mode | fresh session per firing (no conversation carry-over) |
| Repository | salem2020s/hasm (read access is enough: the routine only fetches; using the same repository connection as the daily routine is simplest) |
| Environment | the same environment as the daily routine (HASM-Cloud-Team, `env_018oGJFJxs8AdUmpsfpqMHxG`) |
| Model | Sonnet (lowest cost that can run shell and read JSON) |
| Notifications | push + e-mail ON (this routine's only output is an alert) |
| Connectors | none (git and `gh api` REST only, like the daily routine) |
| Daily routine it may fire | `trig_01JhJb6Y5eS9gGYAnagoZocs` (HASM daily development session, `CRON_TZ=Europe/Vienna 30 21 * * *`) |

## 2. Prompt (paste verbatim)
```
You are the HASM session watchdog. You are STATELESS: every bound comes from the lock timestamps and the clock; if a needed fact cannot be read, do NOT fire (fail closed). You never develop, merge, review, push, start agents or edit the lock. Minimal tokens.
1. `git fetch origin feature/session-coordination main`. If there is no clone or the fetch fails: send ONE PushNotification "HASM watchdog blocked: repository access" ONLY if the Vienna time is 09:00-09:44 or 18:00-18:44, and stop.
2. `bash scripts/session/session-lock.sh status`; `TZ=Europe/Vienna date`; `date -u` (compute every age in UTC).
3. State BLOCKED: stop silently (owner pause).
4. HEALTHY, stop silently: ACTIVE/DRAINING with last_activity less than 45 minutes old; or HANDOVER_READY/NONE with the Vienna time between 21:00 and 21:45 (the daily routine owns that window; it never suppresses anything for ACTIVE/DRAINING).
5. Otherwise compute `age` = now minus last_activity (the lock's last_activity field changes on every transition including ready). Act ONLY in these bands, otherwise stop silently:
   * age 45 to <105 minutes: ONE PushNotification (owner id, state, last_activity). No firing.
   * ACTIVE/DRAINING, age 3 h to <4 h: gather the docs/SESSION-ROTATION.md section 5 evidence (owner connection status and bucket, newest user/assistant/result event older than 30 minutes, no enabled trigger bound to the owner, no working children, owner branch and PR heads inspected). Only if EVERY item is verifiable and holds, fire the daily routine once (`fire_trigger` on trig_01JhJb6Y5eS9gGYAnagoZocs). If any item cannot be verified in this session (for example `get_session` is absent), send ONE PushNotification naming the unverifiable fact and do not fire.
   * HANDOVER_READY/NONE, age 3 h to <4 h and not inside 21:00-21:45: fire the daily routine once (no live owner exists; acquisition is atomic).
   * age 9 h to <10 h: ONE final PushNotification (owner action needed). No firing.
6. The fired session performs acquire/recover under the existing atomic rules; you never touch the lock. Report one line when you acted (evidence and action), otherwise nothing.
```

## 3. Why it cannot cause duplicates, lock conflicts or restarts
- It never writes the lock or any branch. Ownership stays solely with `session-lock.sh acquire/recover` (atomic fast-forward push; a live owner yields `WAIT`; `recover` needs the section 5 evidence and the lock's last_activity older than 3 hours).
- It fires only the existing daily routine, only in the 3 h band (once per episode, 60-minute-wide band with 30-minute cadence: at most two consecutive firings, idempotent), never inside 21:00-21:45 for idle locks and never against a healthy owner. Between 45 and 105 minutes it only notifies.
- DRAINING/rotation: a session in DRAINING with a fresh heartbeat is HEALTHY; the 21:30 rotation and handover are untouched.
- BLOCKED (the owner's pause) silences it completely.

## 4. Verification before relying on it (do these once; record results in docs/VERIFICATION-BACKLOG.md)
1. DRY RUN: create the routine with the prompt but replace `fire the daily routine once (...)` by `send ONE PushNotification saying "WOULD FIRE daily routine"` for the first 3 days. Check that: it starts fresh, clones, fetches the lock branch, prints status; stays silent while the lead is healthy (a heartbeat at least every 30 minutes keeps age under 45 minutes); and that the PushNotification tool works in a routine session.
2. Confirm in the routine session which tools exist (`fire_trigger`, `get_session`, `list_events`): if `fire_trigger` or the evidence tools are missing the watchdog degrades to notify-only (documented limit in SESSION-ROTATION.md section 12); then keep the daily 21:30 rotation as the only recovery path (maximum outage about 24 h).
3. BAND TEST (the dry run alone never reaches the action bands): do it in a scratch directory, never against GitHub. Create a local bare repository, push a copy of the repository including a throw-away lock branch to it, and run the dry-run prompt in a clone whose `origin` is that bare repository (`session-lock.sh status` and the prompt's `git fetch` both read `origin`; optionally set `HASM_LOCK_BRANCH` to the throw-away branch name). Set the branch's `last_activity` to 50 min, 4 h and 9.5 h old for each of ACTIVE and HANDOVER_READY, plus one BLOCKED, and confirm one expected outcome per case (notify / WOULD FIRE / final notify / silence). Silence inside 21:00-21:45 for the idle states needs a controlled clock: state the Vienna time explicitly in the test input (for example run the prompt with the instruction "treat the Vienna time as 21:10"), because the real clock cannot be set. No test lock branch is ever pushed to GitHub.
4. Real fire: the first real `fire_trigger` is NOT VERIFIED until it has been observed once (for example during a planned test with the owner present); the dry run does not prove it.
5. Switch to the real prompt only after steps 1 to 3 pass. To pause at any time: `session-lock.sh block` by the owner session or disable the routine in the UI.

## 5. Limits (stated, not hidden)
Nothing here was run: the routine does not exist yet. `fire_trigger`, `get_session` and the minimum cron interval are NOT VERIFIED. The routine needs read access only (no push access). This document and docs/VERIFICATION-BACKLOG.md (PR 432) belong together; merge PR 432 first. The fire-time spread is also NOT VERIFIED (the daily routine fired about a minute late). If the watchdog session cannot reach the lock branch, it stays silent except for the two daily repository-access alerts.
