# Startup configuration audit (2026-12-15)
Scope: every HASM Cloud session (manual, scheduled, resumed, container-restart recovery) must use the same initialization. Read-only audit from the lead session `session_01JFrf3ZBnAJiwKhccGDcYgQ` at base `a55697c8e`. Statuses: PRESENT = file/definition exists; ACTIVE = shown running in this runtime; VERIFIED = proven by a command output in this audit; NOT VERIFIED = could not be inspected from this subagent context. The subagent has no `CronList`, `Monitor` or `ListAgents`, so those are NOT VERIFIED here and are made a mandatory check of the startup skill (section C).

## 1. Mechanisms
| Mechanism | Source | PRESENT | ACTIVE | VERIFIED here | Note |
|---|---|---|---|---|---|
| Startup checklist | `.claude/skills/hasm-session-resume/SKILL.md` (rewritten by this change), `docs/SESSION-ROTATION.md:144-158` (section 14), `:102-109` (section 12 Layer 1), `:160-165` (section 15) | yes | n/a | yes | Four partial lists; the skill is now the single ordered one |
| Session lock / ownership | `scripts/session/session-lock.sh` (`status`, `deadlines`, `acquire`, `heartbeat`, `verify-owner`, `drain`, `ready`) | yes | yes | yes: `status` ACTIVE owner = lead, `verify-owner --for finish` printed `RESULT OWNER ok` | Deadlines stored: stop_new 2026-12-15T20:45+01:00, drain 21:00+01:00 |
| Heartbeat (seq increments) | `session-lock.sh heartbeat`; cron `13,43 * * * *` (SESSION-ROTATION `:106`) | yes | NOT VERIFIED | NOT VERIFIED | Only the lead can run `heartbeat`/`CronList`; skill step A4/C requires a seq increment proof |
| Guard cron `3,28,53 * * * *` | defined only in `docs/RESTART-HANDOFF.md:480` (job id of a past session) | handover only | NOT VERIFIED | NOT VERIFIED | Not in any rule document; missing configuration, now in the skill |
| Two shutdown one-shots | `session-lock.sh deadlines`; SESSION-ROTATION `:107`, section 3 | yes | NOT VERIFIED | deadlines printed (yes), jobs NOT VERIFIED | Derive from stored deadlines, never recompute |
| Session crons are session-only, 30-day expiry | SESSION-ROTATION `:106`, `:161` | partly | n/a | n/a | Platform facts were scattered; new section 22 (draft patch) |
| Monitor 30-minute cap | SESSION-ROTATION `:162` (event watcher only) | partly | NOT VERIFIED | NOT VERIFIED | Cap applies to every per-agent watchdog too; skill A6 |
| Event watcher | `scripts/ops/session-watch.sh` | yes | NOT VERIFIED | NOT VERIFIED | `WATCH-READY` is the proof |
| Agent watchdog | `scripts/ops/agent-watchdog.sh` (header `:1-17`); CLAUDE.md "Subagent progress watchdog" | yes | 6 `agent-watchdog` processes found in `ps` | yes (processes), per-agent mapping NOT VERIFIED | Each must correspond to a running agent; stale ones are the lead's to stop |
| Cloud PostgreSQL wrapper | `scripts/test-pg/cloud-validate.sh`, `docs/CLOUD-PG-VALIDATION.md` | yes | n/a | yes: `cmp` against `git show origin/main:` copy printed identical | Run directories exist under `/root/hasm-cloud-validate/` |
| Disk guard | `scripts/session/disk-guard.sh ensure 15` | yes | yes | yes: 42% used, 40 GB free | |
| Token-efficiency tools | `scripts/ops/hasm-query.js`, `test-summary.js`, `session-brief.sh`, `pr-status.sh`, `classify-changes.sh`; skills `hasm-query`, `test-summary`, `hasm-ci-diagnose`, `hasm-pr-review-merge`, `hasm-next-task` | yes | n/a | files exist; not executed in this audit | Referenced from section 14; no new tooling needed |
| Agent definitions | `.claude/agents/hasm-implementer.md`, `hasm-reviewer.md` | yes | n/a | yes | Contain `verify-owner --for finish` before push; no stale agent count found |
| Checkpoint procedure | D-635 (`docs/DECISIONS.md:626`), SESSION-ROTATION section 18 item 3 | yes | n/a | n/a | Now one line in skill A8 |
| External scheduler / routines | SESSION-ROTATION sections 6, 12 Layer 2; `docs/SESSION-WATCHDOG-SETUP.md:3` "NOT CREATED" | yes (docs) | DISABLED by owner | not started | Must stay disabled; skill forbids creating or firing it |
| SessionStart hook | SESSION-ROTATION `:145`; no `.claude/settings*` or hooks present | no | no | yes (absent) | Stays disabled |

## 2. Stale or conflicting instructions and the correct current rule
Current rule for the agent count: `CLAUDE.md` "Standing operating instructions" (D-589, owner C-2 2026-12-13): at most FIVE Cloud agents including the lead; target four to five only when eligible work and resources exist; never an unconditional minimum; Local SDK workers and Codex outside the cap.
| Where | Stale text | Action |
|---|---|---|
| `CLAUDE.md` sections "Development efficiency" (Agent limit "At most 3"), "continuous-development" (Up to FOUR), "Permanent minimum of five", "Strict maximum of five", "Maximum of eight" | five generations of count rules, each saying it supersedes the previous | Protected: draft patch `docs/owner-requests/STARTUP-CLAUDE-MD.patch.draft` collapses them, keeps their non-count guardrails |
| `docs/SESSION-ROTATION.md` section 12 item 3 ("cap three"), section 14 item 9 ("at most three"), section 17 items 1, 11, 12, section 20 ("Up to FOUR") | superseded counts | Protected: draft patch `STARTUP-SESSION-ROTATION.patch.draft` |
| `.claude/skills/hasm-next-task/SKILL.md` step 0 | "MINIMUM of FIVE ... at most THREE" | Fixed in this change (non-protected) |
| `docs/SESSION-ROTATION.md` sections 8-10 (single run lifecycle, A/B split), section 12 Layer 2 | describe the external routine/watchdog design | Kept as history; the scheduler is disabled (section 22 draft states it) |
| `docs/SESSION-ROTATION.md` section 15 item 2 | Monitor cap stated only for the event watcher | Section 22 draft generalizes |
Not changed (outside scope, listed): `docs/DECISIONS.md`, `docs/INTEGRATION-STATUS.md` still carry history rows with old caps (D-466, D-539, D-541, 2026-12-03/05 owner rows); they are historical decisions, correctly superseded by D-589 and need no edit.

## 3. Missing configuration and minimal corrective action
| Gap | Corrective action | Status |
|---|---|---|
| Guard cron (`3,28,53`) is documented only in a handover | listed in skill A5 and C | done (skill) |
| No command-level proof that mechanisms are active | skill section C (CronList, observed fire, seq increment, Monitor lines, cmp, ListAgents) | done (skill) |
| Restoration after container restart not written down | skill section D | done (skill) |
| Common vs schedule-specific content mixed | skill sections A and B | done (skill) |
| Platform facts (session-only, 30-day, 30-minute Monitor cap) scattered | SESSION-ROTATION section 22 | draft patch, needs owner |
| CLAUDE.md pointer to the one startup checklist, collapsed count sections | CLAUDE.md patch | draft patch, needs owner |
| Stale `agent-watchdog` processes (6 running in this runtime, count of live agents unknown to this subagent) | the lead compares with `ListAgents` and stops only watchdogs of finished agents (never by process name pattern) | NOT VERIFIED, lead action |

## 4. What was not done
No tests, no PostgreSQL, no scheduler, no edit to protected files. Crons and Monitors were not inspected (no tool in this context).
