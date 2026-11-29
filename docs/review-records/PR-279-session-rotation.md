# Independent review record

* **Pull request:** #279 (docs/session-rotation), round 6 delta confirmation
* **Head SHA reviewed (full 40 characters):** dbcfe0b6fa6d53d172179676fbd2e47bea4bcd1d
* **Reviewer context:** same separate reviewer agent as rounds 1-5 (Claude Opus, claude-opus-5-5; not the author's context). Prompt summary: verify `git diff d104120 dbcfe0b` (generic session-id regex, usage text, docs 5a, prompt steps 0/1/3/5/8), attack the id regex, re-run a quick lifecycle in a local sandbox only, compare the stored routine prompt with the repository copy.
* **Scope read:** script delta (`need_sid` regex and usage line); prompt steps 0-10 at dbcfe0b; get_trigger of `trig_01JhJb6Y5eS9gGYAnagoZocs`; `git diff --name-only origin/main...dbcfe0b` = the 4 PR files (no protected file).
* **Checks run (commands and results):** local sandbox (bare repo as `origin`; the real lock and the test branch untouched):
  * Id regex `^[A-Za-z0-9][A-Za-z0-9_-]{7,63}$`: these ids are all refused with exit 2:
    * 7 chars; 65 chars; a leading `-`; a leading `_`
    * ids containing `"`, `;`, a space, `$(id)`, a newline, or a non-ASCII letter
  * The id never reaches a shell unquoted and reaches the JSON only through python argv.
  * Lifecycle with a 64-char id and a uuid-style id:
    * acquire, then drain, then ready with attest; a non-owner id gets NOT_OWNER; post-ready verify-owner gives NOT_OWNER.
    * The next acquire carries `previous.handover`; heartbeat and drain work.
    * `--for assign` while DRAINING exits 8.
    * Outsider block on DRAINING: NOT_OWNER. The owner can block itself; then acquire exits 4.
    * recover on a fresh lock: REFUSED.
  * Stored prompt: from "You are the lead" on, 15 lines with the same steps 0-10. Steps 0 and 1 were compared in full, and 6 distinctive new phrases from steps 1, 3, 5 and 8 (plus step 7) are present verbatim in the file. persist_session false; exactly one trigger with this name (round 5 list_triggers; this round get_trigger only).
* **Findings:** no Critical/High/Medium.
  * **Low** the trigger now has `notifications.email: true`, while docs/SESSION-ROTATION.md:55 still says "e-mail off". Align the doc, or turn e-mail off if the owner did not ask for it.
  * **Low** a session that uses the uuid fallback id and later uses its `session_...` id would see itself as NOT_OWNER. That fails safe; the prompt fixes one id per session.
* **Blocker or High findings open:** none
* **NOT VERIFIED:** byte identity of the stored prompt (the stored text cannot be exported to a file here; the comparison is phrase and line level); the fix itself, attaching the repository in the routine UI (owner action); the 20:31Z firing; cron DST; recover on the real remote after 3 h.
* **Verdict:** approve

## Round 5 (head 68c21fbd10337208082ec966eaeb2d11ac22c709, approve)

* Round 5 Pull request: #279 (docs/session-rotation), round 5 delta confirmation (owner-requested changes)
* Round 5 Head SHA reviewed (full 40 characters): 68c21fbd10337208082ec966eaeb2d11ac22c709
* Round 5 Reviewer context: same separate reviewer agent as rounds 1-4 (Claude Opus, claude-opus-5-5; not the author's context). Prompt summary: verify `git diff 145df6a 68c21fb` (verify-owner --for assign|finish, DRAINING_NO_NEW_WORK, ready --attest and live-main check, atomic `previous`, retry template, repository bootstrap) in a local sandbox only; compare the stored routine prompt; approve if no Critical/High/Medium.
* Round 5 Scope read: the full script at 68c21fb; `git diff 145df6a 68c21fb` of SESSION-ROTATION.md and SESSION-ROTATION-PROMPT.md; `git diff --name-only origin/main...68c21fb` = the 4 PR files (no protected file); list_triggers.
* Round 5 Checks run (commands and results): local sandbox (bare repo as `origin`; the real lock and the test branch untouched):
  * Concurrent acquire: one ACQUIRED, one LOST_RACE.
  * Normal shutdown:
    * `drain` succeeds.
    * `verify-owner --for assign` gives DRAINING_NO_NEW_WORK (exit 8); `--for finish` gives OWNER.
    * `heartbeat` in DRAINING without `--for` exits 8; with `--for finish` it works.
    * `ready` refuses every malformed attest: empty, missing `ci`, empty `ci`, duplicate `ci`, `agents=1`, trailing `;`, extra token.
    * `ready` with `agents=none;checkins=none;ci=none` (also `ci=123,456`) gives HANDOVER_READY.
    * Afterwards `verify-owner --for finish` gives NOT_OWNER.
  * Delayed handover: a new session gets WAIT while ACTIVE; after `ready` its retry gives ACQUIRED with `previous.handover` equal to the exact handover written by `ready`.
  * `previous` is carried unchanged through heartbeat, drain and block, and through `ready` from an earlier state.
  * Stale ownership: after the transfer the old owner gets NOT_OWNER on verify-owner (finish), heartbeat, drain and block.
  * Recovery guards:
    * Outsider `block` and `recover` on a fresh ACTIVE lock: NOT_OWNER and REFUSED.
    * `recover` with valid evidence on a fresh BLOCKED lock: REFUSED (3 h floor).
    * `acquire` on BLOCKED: exit 4.
    * Invalid `--for`: exit 2.
  * Live main: an `ls-remote` that differs from the fetched tip (git wrapper) is REFUSED.
  * No regression: a `--main-sha` 6 first-parent commits back is REFUSED.
  * Stored routine prompt (list_triggers):
    * Exactly one "HASM daily development session" (`trig_01JhJb6Y5eS9gGYAnagoZocs`), `persist_session: false`, cron `CRON_TZ=Europe/Vienna 30 21 * * *`, next run 2026-11-29T20:31:25Z.
    * Its steps 0-10 match the repository copy from "You are the lead". Spot-checked: 7 distinctive phrases all present and the same step list; not byte-diffed.
* Round 5 Findings: no Critical/High/Medium. Owner items (1)-(6) are implemented and behave as documented.
  * **Low** `ready --attest` is a self-attestation: the script checks only its form, not that agents and check-ins are really stopped. Prompt step 8 (a)-(c) orders the real checks; accepted.
  * **Low** `recover` carries the old `previous` forward and records the recovered state only in `note`; the history is still in the lock branch commits.
  * **Info** list_triggers shows the daily task already fired once at 2026-11-29T19:09:35Z (run SUCCEEDED, session `cse_01JFrf3ZD1LYbPtYysN9KcDy`); SESSION-ROTATION.md 5a calls it a read-only dry run. That session's current state was not inspected. If it is still alive and retrying, the 20:31Z firing is a second waiting session; the lock makes this harmless.
* Round 5 Blocker or High findings open: none
* Round 5 NOT VERIFIED: byte-identity of the stored prompt; recover on the real remote after 3 h; the 20:31Z firing; cron DST; proxy claims; REST endpoints on a routine session.
* Round 5 Verdict: approve

## Round 4 (head a5b6b6047b026684a6c20b206360473b79da504b, approve)

* Round 4 Pull request: #279 (docs/session-rotation), round 4 delta confirmation
* Round 4 Head SHA reviewed (full 40 characters): a5b6b6047b026684a6c20b206360473b79da504b
* Round 4 Reviewer context: same separate reviewer agent as rounds 1-3 (Claude Opus, claude-opus-5-5; not the author's context). Prompt summary: verify `git diff 4bd2db2 a5b6b60` (6 h age check replaced by a first-parent position check), try to defeat it in a local sandbox only, approve if no Critical/High/Medium.
* Round 4 Scope read: `git diff 4bd2db2 a5b6b60` (session-lock.sh `ready`, one line of docs/SESSION-ROTATION.md); `git diff --name-only origin/main...a5b6b60` = the 4 PR files, no protected file.
* Round 4 Checks run (commands and results): local sandbox (bare repo as `origin`, all commits dated 2020, so a quiet main; real lock and test branch untouched). `--main-sha` 6th first-parent commit: REFUSED. 5th: HANDOVER_READY on a docs/ handover branch. Merge flow (H = PR head naming the pre-merge tip, M = `--no-ff` merge on main, `--main-sha` = first parent of M): HANDOVER_READY. A merged handover naming the 7th first-parent SHA: REFUSED. A second-parent commit as `--main-sha`: REFUSED. Short SHA: ERROR exit 2. The previous night's handover commit plus its main SHA, one merge back: HANDOVER_READY (see Low).
* Round 4 Findings: round-3 Medium resolved; quiet days no longer stall the handover. No new Critical/High/Medium.
  * **Low** script `ready`: staleness is bounded only by position, so a handover up to 5 first-parent merges old is still accepted (sandbox: the previous night's handover). Only the owner can run `ready`, and prompt step 4 re-checks against GitHub; accepted.
  * **Low** `git rev-list -n 5 | grep -qx` under pipefail: in theory SIGPIPE could cause a false REFUSED, but 5 lines are written before grep exits, so practically nil; fails safe.
* Round 4 Blocker or High findings open: none
* Round 4 NOT VERIFIED: as in round 2 (recover on the real remote after 3 h, first routine firing, cron DST, proxy claims, REST endpoints on a routine session).
* Round 4 Verdict: approve

## Round 3 (head 6e4b0f48e4ce55d7f59f84b0e0961ff1d1bb8ac6, request changes)

* Round 3 Pull request: #279 (docs/session-rotation), round 3 delta confirmation
* Round 3 Head SHA reviewed (full 40 characters): 6e4b0f48e4ce55d7f59f84b0e0961ff1d1bb8ac6
* Round 3 Reviewer context: same separate reviewer agent as rounds 1-2 (Claude Opus, claude-opus-5-5; not the author's context). Prompt summary: verify `git diff 133377e 6e4b0f4 -- scripts docs/SESSION-ROTATION-PROMPT.md` (the rest is a clean merge of main), try to defeat the new checks in a local sandbox only, confirm no Critical/High/Medium.
* Round 3 Scope read: the delta above; `git diff --name-only origin/main...6e4b0f4` lists only the 4 PR files (no protected file).
* Round 3 Checks run (commands and results): local sandbox only (bare repo as `origin`; real lock and the test branch untouched). Evidence on a forged 3 h+ old ACTIVE lock: `bucket=SESSION_STATUS_BUCKET_WORKING`, duplicate `conn`, trailing `;`, empty bucket, extra key `x=1` all REFUSED; `conn=archived;bucket=SESSION_STATUS_BUCKET_IDLE;...` ACCEPTED (intended). `ready` with fresh main and a handoff mentioning it: HANDOVER_READY. `ready` with a CORRECT handover whose `--main-sha` is the current origin/main tip but was committed 8 h ago: REFUSED ("older than 6 hours").
* Round 3 Findings: round-2 Lows on SIGPIPE, duplicate keys, WORKING substring and the prompt-copy claim are resolved. One new Medium, introduced by this delta:
  * **Medium** scripts/session/session-lock.sh:75 (6-hour freshness check on `--main-sha` commit time): this measures how old main's commit is, not whether `--main-sha` is the current main. If nothing merged into main in the 6 h before shutdown, a correct handover is refused (sandbox check). The normal flow makes it worse: once the handover docs PR is merged, the handoff can only name the pre-merge main SHA (a document cannot contain its own merge SHA), and that SHA is as old as the previous merge. `ready` then cannot succeed, the lock stays DRAINING, and the next session WAITs, so the rotation stalls. It fails safe but breaks the mechanism on quiet days. Fix: drop the age test and require `--main-sha` == current `origin/main`, or == the first parent of origin/main when the handover commit is that merge, or, on the branch path, == origin/main.
* Round 3 Blocker or High findings open: none
* Round 3 NOT VERIFIED: as in round 2 (real-remote recover after 3 h, first routine firing, cron DST, proxy claims, REST endpoints on a routine session).
* Round 3 Verdict: request changes

## Round 2 (head a82913fc8ad7a617e9ba327c1003d53bc264be4c, approve)

* Round 2 Pull request: #279 (docs/session-rotation: daily development-session rotation), round 2 delta confirmation
* Round 2 Head SHA reviewed (full 40 characters): a82913fc8ad7a617e9ba327c1003d53bc264be4c
* Round 2 Reviewer context: same separate reviewer agent as round 1 (Claude Opus, claude-opus-5-5; not the author's context). Prompt summary (round 2): independently verify the lead's fixes in a82913f for every round-1 finding and try to defeat the new checks (ready with a main SHA not on main, docs/ branch tip trick, evidence tricks such as repeated keys or odd timestamps, outsider block on ACTIVE, the 3 h staleness floor on a fresh lock); approve only if no Critical/High/Medium remains.
* Round 2 Scope read: full diff `62ffdf6..a82913f` (session-lock.sh, SESSION-ROTATION.md, SESSION-ROTATION-PROMPT.md) and the resulting full script; stored routine prompt via get_trigger (updated 19:01:50Z).
* Round 2 Checks run (commands and results):
  1. Real test branch `feature/session-rotation-review-test-r2931612124` (only test branch used; still on origin, BLOCKED): `recover` with well-formed evidence on the fresh BLOCKED lock: REFUSED exit 7 (3 h floor holds; last_activity cannot be forged through the script).
  2. Local sandbox (bare repo as `origin`, copy of main, lock branch name default; no network, real lock untouched): outsider `block` on ACTIVE: NOT_OWNER exit 6. Outsider `recover` on fresh ACTIVE: REFUSED. heartbeat/drain ok. `ready` with a 40-hex main SHA not on main: REFUSED. `ready` with current main as handover whose RESTART-HANDOFF.md does not mention it: REFUSED. Outsider `block` on HANDOVER_READY: handover fields preserved. Branch tip without LOCK.json: ERROR exit 9. Unreachable origin: ERROR exit 9 (not NONE).
  3. Sandbox with a hand-forged ACTIVE lock 19 h old (forgery possible only by bypassing the script): `bucket=SESSION_STATUS_BUCKET_WORKING` evidence ACCEPTED; repeated key `conn=connected;conn=disconnected` ACCEPTED (last wins); future `last_event`, `+00:00` timestamp, trailing junk with `triggers=pending` REFUSED.
  4. `ready` with an OLD main commit (312cd5a) and an older main SHA (31bad51) that its RESTART-HANDOFF.md mentions: ACCEPTED (both on main and as a docs/ branch tip pointing at that old commit).
  5. Stored routine prompt compared with the repository copy.
* Round 2 Findings: all round-1 Critical/High/Medium findings are resolved; 5 Low remain.
  * Round-1 High (recovery by a live owner): resolved. recover now requires ACTIVE/DRAINING/BLOCKED, structured evidence incl. conn not connected, bucket not WORKING, no triggers, no children, last_event >30 min, AND lock last_activity >3 h; section 5 says idle != stopped; subagents must run verify-owner (prompt step 9, doc section 2).
  * Round-1 Medium `ready`: resolved (main_sha must be on origin/main; fetch failure refuses; handoff must mention main_sha; docs/ only, not the lock branch).
  * Round-1 Medium `block`: resolved (outsider only when NONE/HANDOVER_READY/BLOCKED; handover preserved).
  * Round-1 Medium recovery path: resolved by documenting the deliberate halt and next-night re-evaluation (section 5, prompt 9a).
  * Round-1 Lows: fetch/network errors exit 9; missing LOCK.json is an error; client-side push error re-checked via ls-remote; unauthenticated id and verify-owner window documented; ccr wording fixed.
  * **Low (new)** script line 102: bucket check is an exact-string test, so the raw get_session value `SESSION_STATUS_BUCKET_WORKING` passes (check 3). Mitigated by the independent conn/triggers/children/3 h checks; fix with a substring test for WORKING.
  * **Low (new)** script line 98: duplicate keys are accepted (last wins); reject duplicates/unknown keys.
  * **Low (new)** script lines 71-77: `ready` does not require freshness; an old main commit plus an older main SHA it mentions is accepted (check 4). Owner-only command and prompt step 4 re-verifies against GitHub; recommend main_sha == origin/main at ready time.
  * **Low (new)** script line 73: `git show | grep -q` under pipefail can yield a false REFUSED via SIGPIPE once RESTART-HANDOFF.md exceeds the pipe buffer (now 26.7 kB); fail-closed.
  * **Low (open)** docs/SESSION-ROTATION-PROMPT.md header says the routine stores the same text, but the stored prompt still differs (repo copy has `*-selftest` and the "If the script is missing on main" / first-night clauses in step 3; WAIT wording differs). Both versions are safe; the claim is inaccurate.
* Round 2 Blocker or High findings open: none
* Round 2 NOT VERIFIED: successful `recover` on the real remote (needs a 3 h old lock; tested only in the local sandbox); first routine firing; cron DST; proxy refusal claims of section 1; REST merge/ccr endpoints on a routine session.
* Round 2 Verdict: approve

## Round 1 (head 62ffdf63f9d41ab517ae94820c529a390d404ac0, request changes)

* Round 1 Pull request: #279 (docs/session-rotation: daily development-session rotation)
* Round 1 Head SHA reviewed (full 40 characters): 62ffdf63f9d41ab517ae94820c529a390d404ac0
* Round 1 Reviewer context: separate agent (subagent spawned by the lead session, own detached worktree, not the author's context); model family Claude Opus (claude-opus-5-5). Prompt summary: adversarial security/concurrency review of scripts/session/session-lock.sh, docs/SESSION-ROTATION.md and docs/SESSION-ROTATION-PROMPT.md against the owner's rotation requirements (four states, unique ownership, atomic acquisition, session id/last activity/handover status/verified remote reference, duplicate scheduled runs, safe recovery without trusting an expired heartbeat, no stale resumption, never two implementing sessions, max three agents, no paid infrastructure); attack races, TOCTOU, `ready` verification, block/recover, injection, exit codes, fetch failure; check docs claims and protected files; test only on a throw-away lock branch.
* Round 1 Scope read: full diff `origin/main...62ffdf6` (3 files, +142); CLAUDE.md; docs/review-records/TEMPLATE.md; trigger `trig_01JhJb6Y5eS9gGYAnagoZocs` via get_trigger; this lead session via get_session.
* Round 1 Checks run (commands and results): All against `HASM_LOCK_BRANCH=feature/session-rotation-review-test-r2931612124` (one test branch, created and left on origin because the proxy refuses deletion; final state BLOCKED; never the real lock branch).
  1. Two concurrent `acquire` from NONE (first creation of the branch): exactly one ACQUIRED (exit 0), one LOST_RACE (exit 3). Root-commit creation race is a CAS.
  2. `acquire` and `block` with `git fetch` forced to fail (PATH wrapper) while the branch is ACTIVE: both LOST_RACE exit 3 (parentless commit rejected as non-fast-forward); lock unchanged. Fail-closed confirmed.
  3. `block --note 'x"},"state":"ACTIVE'` by a non-owner: JSON stays well formed (python json.dumps from argv; no injection); ACTIVE owner B then gets NOT_OWNER exit 6.
  4. `recover --evidence "x"` from BLOCKED: accepted (RECOVERED).
  5. `ready` with `--handover-commit` = root commit of main (9f857136) and `--main-sha` all zeros: HANDOVER_READY with `verified_remote: true`.
  6. `ready --handover-branch <the lock branch itself>` with its own tip SHA: HANDOVER_READY.
  7. `block` from HANDOVER_READY: handover commit/main_sha wiped to empty in the new state.
  8. get_trigger: cron `CRON_TZ=Europe/Vienna 30 21 * * *`, enabled, persist_session false, model claude-sonnet-5-5, push on/e-mail off, no MCP connections, next_run 2026-11-29T20:31:25Z: matches section 6.
  9. get_session (lead session, while this subagent was running): `session_status: SESSION_STATUS_IDLE`, `connection_status: connected`, `status_bucket: WORKING`, `unpushed_work: false`.
  10. `git diff --name-only origin/main...HEAD`: only the 3 files; no protected file changed. Workflow push triggers are `branches: [main]` or path-filtered; LOCK.json matches none.
* Round 1 Findings: 1 High, 3 Medium, 5 Low (details below)
  * **High** docs/SESSION-ROTATION.md:38 (and script lines 73-75): the recovery evidence criteria can be met by a LIVE owner. Check 9 shows an owner whose turn has ended while a background subagent works reports IDLE (not "running") and may have no new transcript events for >30 min; an owner idle on a `send_later` CI wait (encouraged by prompt step 7) looks the same. A new session following section 5 could `recover` while the old owner's subagents are still implementing and pushing; those subagents never run `verify-owner` (prompt step 6 binds only the lead), so two sessions' work would overlap. `recover` itself has no precondition and accepts free text. Needed: criteria such as `connection_status` not connected AND `status_bucket` not WORKING, no pending scheduled tasks bound to the old session (`list_triggers` persistent_session_id), no working child sessions/agents; require subagents to run `verify-owner` before pushes; otherwise `block` and leave recovery to the owner.
  * **Medium** scripts/session/session-lock.sh:63-69: `ready` "verification" only proves the commit exists somewhere on main or is the tip of any `docs/|feature/` branch (checks 5, 6: main's root commit, the lock branch itself). `--main-sha` is never checked (all zeros accepted) yet `verified_remote=true` is recorded. Require main_sha == current `origin/main` (or an ancestor) and the handover commit to be a descendant of/equal to main_sha and to touch docs/RESTART-HANDOFF.md; exclude the lock branch from `--handover-branch`; fail if `git fetch origin main` fails instead of `|| true`.
  * **Medium** scripts/session/session-lock.sh:72: `block` may be run by any session in any state, including over a healthy ACTIVE owner (check 3: halts it) and over HANDOVER_READY, where it erases the verified handover reference (check 7). Fail-closed, but a WAITing or stale session can stop the program and lose the recorded handover. Carry the previous handover fields forward and restrict non-owner `block` (or document that only the recovery path may call it).
  * **Medium** docs/SESSION-ROTATION-PROMPT.md step 3 / stored routine prompt: no recovery path. After 8 WAITs the fresh session reports and stops, and every following night repeats, so an unexpected termination halts the rotation until a human acts. Acceptable only if stated as the intended design; state who runs `recover` and how (fixing High above).
  * **Low** script:19,28,48: a fetch or push network error is reported as "another session changed the lock" (check 2). A push that updated the remote but failed on the client leaves the lock ACTIVE under a session that then stops. Distinguish errors and tell the caller to re-run `status`.
  * **Low** script:20: a branch tip without LOCK.json reads as NONE and `acquire` fast-forwards onto it.
  * **Low** script:17: session ids are not authenticated; any session can pass another's id (same account; trust-based).
  * **Low** verify-owner to action TOCTOU: the window between `verify-owner` and a merge/push remains (merges are bound only to the PR head SHA, not to the lock). Acceptable once recovery cannot happen under a live owner (High above); document it.
  * **Low** docs/SESSION-ROTATION-PROMPT.md:63 and stored prompt step 10: `pulls/N/ccr/ready_for_review` is not a public GitHub REST endpoint and is not marked NOT VERIFIED. The stored routine prompt differs from the repository copy (e.g. omits `*-selftest`, different first-night wording) although the doc says to update both together.
  * Resolution: none fixed (review only, per instructions).
* Round 1 Blocker or High findings open: 1 High (recovery criteria can be met by a live owner; subagents unbound to the lock)
* Round 1 NOT VERIFIED: proxy refusal of tags/custom refs/git-objects REST (section 1, line 12) not re-tested; cron DST behaviour; whether the fired session reads the prompt and acquires (first firing not yet run); REST merge and `ccr/ready_for_review` endpoints; heartbeat-vs-recover race not tested (same CAS path as tested transitions).
* Round 1 Verdict: request changes
