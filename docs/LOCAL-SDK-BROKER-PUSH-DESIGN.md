# Local SDK: broker-mediated push design (PERMANENT solution, design only)

Status: PROPOSAL, not implemented, nothing applied. Owner direct message 2026-12-13 (register row `OWNER-2026-12-13-LS-F04-PUSH-AUTH`). Does not block activation or LS-001: LS-001 uses the manual bundle flow (owner reviews and pushes with their own authentication; branch `claude/ls-bundle-transfer`), which stays as the fallback. Related: `docs/LOCAL-SDK-VERIFIER-CONTRACT.md`, `docs/LOCAL-SDK-INSTALL.md`, `docs/LOCAL-SDK-QUEUE.md`, `docs/EXTERNAL-AUDIT-AGENTS.md`, `.github/rulesets-proposed/`.

## 1. Goals and non-goals
Goals: worker output reaches GitHub on `local/LS-<n>-<slug>` branches without the owner's personal credentials, without any credential in the worker's reach, without any path to `main` or other protected refs, and without weakening reservation, fence or attestation controls. Non-goals: merging (Cloud lead intake still opens a normal PR from the branch and merges under the Autonomous merge policy), creating credentials or rulesets (owner-only, section 9), changing protected files.

## 2. Threat model
| # | Threat | Control | Residual |
|---|---|---|---|
| T1 | Compromised worker uid steals a token | Worker uid never has the credential: file root/broker-only 0600, worker runs with `HOME=/nonexistent`, `GIT_CONFIG_GLOBAL=/dev/null`, no network | none for the worker uid |
| T2 | Compromised WSL root (can read everything in WSL) | Token scope is the only limit: contents:write on this repo, one-hour expiry (option b), server ruleset limits refs to `local/**`; root can still push garbage to `local/**` | Garbage branches (detected, quarantined, deleted by the owner); no `main`; the owner machine itself is not reachable via the token |
| T3 | Token theft (disk, backup, logs, /proc) | Never in argv, env of other uids, URL, log, journal; `hidepid=2` on /proc; short-lived tokens (b); rotation runbook (section 8) | Window until expiry/revocation |
| T4 | Ref confusion (worker names `main`, `refs/tags/x`, `local/other`, `HEAD`, `+ref`, `:ref`) | Refspec built by the broker from the reservation branch only, validated against `^local/LS-[0-9]{3,6}-[a-z0-9][a-z0-9-]{0,60}$` (the schema pattern); worker supplies no ref text at all | broker bug (tested, section 10) |
| T5 | Force-push / delete / tag push | Explicit refspec without `+`, no `:dst` deletion form, `--no-tags`, `--no-follow-tags`, `--atomic`; server ruleset on `local/**` forbids deletion and non-fast-forward | Ruleset misconfiguration: broker still refuses, server layer lost |
| T6 | Push to `main` or protected ref | Not constructible by the broker; ruleset excludes the machine identity from `main` bypass and `main` requires PR; the identity has no bypass actor entry | Identity granted bypass by mistake (checklist item) |
| T7 | Replay of an old reservation | Broker re-reads the live fencing token and lock sequence, reservation status must be `IN_PROGRESS`, `expires_at` not passed, remote head equals the head recorded at the previous push or the reservation `base_sha` (fast-forward only), one push per (reservation_id, head) recorded in a root-owned ledger | clock skew (verifier trusts supplied clock; broker uses its own monotonic and UTC clock) |
| T8 | Push before review/verification | The verifier (`verify-push`: lock + diff + fence + checkpoint) must return `OK` on the TRUSTED side, from a broker-owned clone, on the exact head to be pushed; the pushed object is that verified head only (compare sha, never a worker-supplied ref) | Detection-only gap: server cannot check content (section 7) |
| T9 | Oversized or hostile objects | Pack built by the broker (`git bundle`/`pack-objects` from the verified head in the broker-owned clone), size cap (default 50 MiB, owner-tunable), commit/file count caps already in the reservation, `receive.fsckObjects` locally | cap values to be agreed |
| T10 | Credential helper abuse (worker-supplied git config, hooks, `core.sshCommand`, `url.insteadOf`) | Push runs from the broker-owned clone only, `GIT_CONFIG_NOSYSTEM=1`, `GIT_CONFIG_GLOBAL=/dev/null`, `-c core.hooksPath=/dev/null`, fixed remote URL passed on the command line, config allow-list of the verifier collector reused | none known |
| T11 | Token reuse by a different process under the broker uid | Credential file readable by the pusher process only (a separate `hasm-push` uid, section 3) | root |

## 3. Architecture
Components (all existing names unchanged; one new uid):
- Worker (uid `<user>` group `hasm-sdk`, in the isolated task): produces commits in its worktree and calls `local-sdk-task complete`. No credential, no network, no push command.
- Broker `hasm-broker` (uid 59870): already owns state and verification. Fetches the worker result into a BROKER-OWNED clone (object copy by local path, never trusting worker config; verifier collector rules apply), runs `local-sdk-verify.js verify-push` with trusted facts (live fence token, lock, branch, head, clock). On `OK` it writes a signed-by-ownership "push intent" file `{reservation_id, branch, head, base, size, ts}` to a root/broker-only spool. It holds NO GitHub credential.
- Pusher `hasm-push` (new dedicated uid, nologin, e.g. 59873; implemented as a small root-started `local-sdk-push` helper that drops to this uid): the only process that can read the credential. It re-validates the intent independently (refspec pattern, branch equals the reservation branch, head reachable and equal to the verified head, fast-forward over the ledger head, caps, lock still held, fence still current) and then runs:
  `git push --no-tags --atomic --porcelain <fixed https URL without userinfo> <head-sha>:refs/heads/<branch>` using a refspec of the exact form `refs/heads/local/<task>:refs/heads/local/<task>` (a local ref created by the pusher at the verified sha). No `+`, no empty source, no wildcard, no `--force*`, no `--mirror`, no `--delete`, no `--tags`.
- Cloud lead intake: sees the pushed `local/<task>` branch, re-runs `verify-push --pushed` with REST-derived facts (the post-push detection path of the verifier contract stays in force; QUARANTINE verdicts are unchanged), opens a normal PR to `main`. Nothing in this design merges.
Two-step split (broker verifies, pusher pushes) means a broker bug does not hand out the credential, and a pusher bug cannot skip verification because it re-checks the intent against the live state.
Attestation: the reservation stays authored by the Cloud lead identity. The machine identity is a NEW distinct GitHub login, which also lets the verifier move from `detection_only` toward `server_enforced` once `worker_login` (the machine identity) differs from the Cloud login; that upgrade is a separate verifier change (slice 4) and must not be assumed before it exists.

## 4. Credential options
| | (a) Fine-grained PAT, dedicated machine user | (b) GitHub App installation token (RECOMMENDED) | (c) Write deploy key |
|---|---|---|---|
| Scope | one repo, contents:write (metadata read implicit) | one repo, contents:write only; permissions fixed on the App | one repo, whole-repo write |
| Lifetime | up to 1 year (owner sets), long-lived | installation token 1 hour, minted per push from the App private key | until revoked |
| Identity | a second GitHub user (needs a second account; on the free plan it consumes no seat for a public repo but must be a collaborator with write) | App bot identity (distinct login `<app>[bot]`), no seat | deploy key, no user identity (pushes attributed to the key, ruleset actor matching is limited) |
| Theft impact | 1 year of `local/**`-limited writes (given ruleset) | 1 hour; private key theft is equivalent to a long-lived credential, so the key is root-only on the pusher side | like PAT, no expiry |
| Ruleset targeting | collaborator actor | App can be a ruleset actor; rules apply to the bot (bypass list simply does not contain it) | cannot be named as a ruleset actor; rulesets cannot distinguish it from other write access; worst fit |
| Plan/public repo | works on free plan; public repo permits rulesets | works on free plan; App registration is free; owner must create it in their account; the existing Claude GitHub App is a different App with different permissions and MUST NOT be reused | works |
| Owner effort | create machine user, invite, create PAT | create App, install on this repo only, generate private key | generate key pair, add key |
Recommendation (not a decision): (b). Fallback if the owner will not create an App: (a) with a 30-day expiry and the rotation runbook. Not recommended: (c) because the server cannot tell it from any other write path. NOT VERIFIED: ruleset availability and exact behaviour on this repository's plan (the existing audit doc states availability depends on the plan); the owner confirms in section 9 step 1 before any credential is created.

## 5. Restricting the identity to `local/**` (server side, owner-applied, NOT applied here)
Existing: ruleset `ProtectMain` (`.github/rulesets-proposed/protect-main.json`, active per `docs/EXTERNAL-AUDIT-AGENTS.md`): targets `~DEFAULT_BRANCH`, `bypass_actors: []`, deletion, non_fast_forward, pull_request, required status checks. It already excludes any bypass, so a write-permission machine identity cannot push `main` directly (PR required); the owner must NOT add the identity as a bypass actor.
Proposed new ruleset `LocalSdkBranches` (JSON to be prepared in `.github/rulesets-proposed/` by a later owner-approved protected PR, not in this one): target branch, include `refs/heads/local/**`, rules: deletion, non_fast_forward, no required PR; bypass: none. A repository-level push restriction ("restrict who can push to matching refs") limiting `local/**` to the machine identity is the strongest form but is plan dependent; where unavailable, the server side relies on: write permission only for the machine identity (plus owner), `main` PR-only, and `local/**` non-force/non-delete. Tags: add a tag ruleset for `*` forbidding creation/update/deletion by non-owner (NOT VERIFIED available on the plan). Everything else under `refs/heads/**` (for example `claude/**`, `feature/**`) is not reachable because the broker constructs only `local/**` refspecs; the server cannot stop a stolen write token pushing there unless the plan supports push rulesets with path/ref restriction (honest gap: DETECTED by the audit log and branch listing, section 7).

## 6. Credential storage and delivery
- Storage: `/etc/hasm-sdk/push/credential` (option b: `app-private-key.pem`, plus `app.json` with App id and installation id, no secret) owned `hasm-push:hasm-push` mode 0400/0600, directory 0700; or systemd `LoadCredentialEncrypted=` for the pusher unit when systemd is available in WSL (NOT VERIFIED on this WSL). Never in the repo, the release tree `/opt/hasm-sdk/releases`, backups (excluded from `/var/backups/hasm-sdk`), journals or validation summaries.
- Delivery to git: the pusher mints the installation token (JWT RS256 from the key, `POST /app/installations/<id>/access_tokens` with `repositories:[hasm]` and `permissions:{contents:write}`), keeps it in memory and gives it to git through `GIT_ASKPASS` pointing at a root-owned helper that reads it from an inherited fd or a 0600 temp file in a private `tmpfs` dir owned by `hasm-push`, deleted immediately after the push; alternative: `-c http.extraHeader="Authorization: Basic ..."` is NOT used because it appears in argv. Never in the remote URL, never in env of a process another uid can read, never logged (redaction filter on every log line; tests grep logs for `ghs_`, `ghp_`, `github_pat_`, `BEGIN`).
- `/proc` isolation: mount `proc` with `hidepid=2` (and `gid` of an audit group only) so worker uids cannot read other uids' cmdline/environ; the worker is also in its own PID/user namespace per the execution design. NOT VERIFIED on this WSL until tested in slice 5.
- The pusher runs with no inherited env (`env -i`), umask 077, `RLIMIT_CORE=0`, and only the GitHub hosts reachable (egress allow-list `github.com`, `api.github.com` in the pusher network namespace; the worker namespace stays offline).

## 7. Prevention versus detection
| Layer | Enforced by | Kind |
|---|---|---|
| No push to `main`, no force/delete on `local/**` | GitHub rulesets (owner-applied) | PREVENTED on the server |
| Token scope: one repo, contents only, 1 h | GitHub App / PAT settings | PREVENTED on the server |
| Refspec shape, branch equals reservation branch, caps | broker + pusher code | PREVENTED locally (bug = lost layer) |
| Reservation/fence/lock/path scope | `verify-push` before push; again by Cloud after push with `--pushed` | PREVENTED before, DETECTED after |
| Content of the pushed commits | server cannot inspect | DETECTED only (QUARANTINE verdict) |
| Broker or pusher bugs, WSL root misuse, pushes to other non-protected branches with a stolen token | none on the server without push rulesets | DETECTED only (audit log, reflog of branch list, GitHub App audit, alerting on any ref outside `local/**` changed by the machine login) |
Audit log (append-only, broker-owned `/var/lib/hasm-sdk/state/push-audit.jsonl`, one JSON line each, no secrets): `ts`, `event` (`push_intent`, `push_attempt`, `push_ok`, `push_rejected`, `push_error`, `push_quarantine`, `token_minted` with only App id, expiry and a token fingerprint of the last 4 chars of the SHA-256), `reservation_id`, `fence`, `branch`, `head`, `base`, `bytes`, `verifier_verdict`, `exit_code`, `remote_response` (sanitised). Cloud compares it with the GitHub branch list on each intake.

## 8. Operations
- Rate limit: at most 1 push per reservation per 60 s, 10 per hour overall, one concurrent push (file lock); excess is queued, not dropped.
- Failure modes (all fail closed): push rejected by the server (ruleset or fast-forward) -> `push_rejected`, intent moved to `quarantine/`, reservation marked `REVIEW_REQUIRED`, no retry with different arguments; network down -> bounded retries with backoff (3, then spool retained, status `PUSH_PENDING`, manual bundle fallback offered); token mint failure or expired key -> `push_error`, no fallback to any other credential; ruleset misconfigured (the post-push check finds the machine login able to change a ref outside `local/**`, or `main` changed by it) -> pusher disabled (`push_enabled=false` in `/etc/hasm-sdk/push.json`), alert in the console, owner told to revoke.
- Rotation (b): rotate the App private key every 90 days or on suspicion: owner generates a new key in App settings, root installs it (`local-sdk-ctl push-credential install`), pusher restarted, old key deleted in GitHub, `token_minted` audit confirms. Rotation (a): create new PAT, install, revoke old.
- Revocation runbook (any suspicion): (1) owner revokes: App suspend/uninstall or PAT delete (immediate for new tokens; an issued App token dies within 1 h), (2) `local-sdk-ctl push-disable`, (3) list branches changed by the machine login since the last good audit line, (4) quarantine and delete unreviewed `local/**` branches (owner), (5) review `main` history (it cannot be changed by the identity; verify), (6) new key, re-enable.
- Cloud intake: only through a normal PR from `local/<task>` to `main`; all Autonomous merge policy gates unchanged; nothing is merged because it was pushed.

## 9. Owner checklist (NOT applied; each step is owner-only)
- [ ] 1. Confirm the plan supports: branch rulesets for `refs/heads/local/**`, tag rulesets, push restriction by actor (if not, accept the detection-only gap in section 7). **SUPERSEDED 2026-12-13 by D-598 (ODR-2026-12-13-D-4): detection-only is insufficient for unrestricted automatic push; if the boundary cannot be enforced server-side, manual push stays.**
- [ ] 2. Choose the credential type (recommendation: GitHub App, section 4).
- [ ] 3. (b) Create a NEW GitHub App (not the Claude App) with only Repository permission Contents: Read and write and Metadata: Read; no webhooks, no user authorization; install it on this repository only; generate one private key; record the App id and installation id.
- [ ] 3a. (a) alternative: create a machine user, invite as collaborator with write, create a fine-grained PAT (this repo, Contents: write, 30-day expiry).
- [ ] 4. Create ruleset `LocalSdkBranches` (section 5); confirm `ProtectMain` has `bypass_actors: []` and the machine identity is not in any bypass list; add the tag ruleset.
- [ ] 5. Review and merge the protected-file PR that adds the ruleset JSON under `.github/rulesets-proposed/` and any `required-checks`/CODEOWNERS change (owner instruction required, per `CLAUDE.md`).
- [ ] 6. As root in WSL, install the key with the (future) installer; never paste it into a chat or a repository.
- [ ] 7. Run the section 10 negative suite against a scratch fork first, then against the real repository with a throwaway `local/LS-999999-selftest` branch; delete it afterwards.
- [ ] 8. Set `push_enabled=true` in `/etc/hasm-sdk/push.json` (default false) after the drill.

## 10. Test plan (no real credentials)
Fake remote: a bare repo served via `file://` or a local `git http-backend` with a `pre-receive` hook implementing the ruleset: accept only `refs/heads/local/LS-*` fast-forward creates/updates; reject `main`, tags, deletes, non-fast-forward, size over cap. Tests (`node --test`, mutation-checked like the existing suites): happy path (verified head pushed, audit lines, ledger updated); negative: refspec injection in task/branch (`local/x:main`, `+local/x`, `../`, newline, option-like `--force`, unicode lookalikes), `main`, other task's branch, tag, delete, force/non-fast-forward, replay of an old reservation, stale fence, expired reservation, wrong status, head not the verified head (TOCTOU: worker changes the branch after verification), oversized pack, symlink or forbidden path in diff (verifier rejects before push), credential leakage (grep argv via `/proc`, env, logs, URL, audit for secret patterns), worker uid cannot read credential/spool, pusher refuses a hand-written intent whose verification record is missing or older than N seconds, network down, remote 403, remote ruleset mismatch -> disabled. Not testable locally and stated as NOT VERIFIED until the owner drill: real GitHub ruleset behaviour, App token minting, `hidepid` on this WSL, systemd credentials.

## 11. Migration path and slices
LS-001 stays manual (owner bundle import). Then: manual bundle remains the fallback permanently (`push_enabled=false` or any failure). Per-task opt-in: a reservation field/broker flag selects `push` vs `bundle` after the owner drill.
| Slice | Content | Size | Owner action |
|---|---|---|---|
| P1 | Spec of push intent, ledger, audit schema, config `push.json`; refspec builder + validators with the negative suite (fake remote) | M (~600 lines code+tests) | none |
| P2 | Broker intake: verified-head spool, broker-owned clone, TOCTOU checks | M | none |
| P3 | Pusher helper (uid, askpass, redaction, rate limit, caps) against the fake remote; option (a) credential provider | M | none (design review) |
| P4 | Option (b) App token minting (JWT, installation token, repository-scoped); verifier support for a distinct `worker_login` (`server_enforced` path) | M/L | owner steps 2-3 before live tests |
| P5 | Installer additions (uid, dirs, `hidepid`, egress allow-list), validation gates, console status | M | owner root run, NOT VERIFIED items verified |
| P6 | Ruleset JSON proposals and runbook docs (protected paths) | S | owner approval (protected files), steps 4-5 |
| P7 | Live drill and enablement | S | owner steps 6-8 |
P1-P3 need no owner action and can start after design acceptance; P4-P7 depend on the owner.

## 12. Open owner questions (recommendation, not a decision)
1. Credential type: recommend GitHub App (b), fallback PAT (a); no deploy key.
2. Does the plan allow push/branch/tag rulesets for the machine actor? Recommend checking first; if not, accept detection-only for non-`local/**` refs. **ANSWERED 2026-12-13 by D-598: verify plan support and actual server-side enforcement; detection-only is insufficient for unrestricted automatic push, so manual push stays if the boundary cannot be enforced (this recommendation is superseded).**
3. Machine identity name and a clear label (recommend `hasm-local-sdk[bot]` for the App).
4. Size cap per push (recommend 50 MiB) and rate limit (recommend 10 pushes per hour).
5. Token/key rotation interval (recommend 90 days key, 1 h tokens; PAT 30 days).
6. Should pushed `local/**` branches be auto-deleted after merge or 14 days of inactivity (recommend yes, by the owner or a later reviewed job, never by the machine identity)?
7. Allow the verifier to switch to `server_enforced` once a distinct machine login exists (recommend yes, as slice P4, with its own review).
8. Separate pusher uid (recommend yes) versus running as `hasm-broker` (simpler, weaker).
