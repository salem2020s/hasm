# Supervised Claude Local worker (simple mode; no Local SDK activation needed)

Owner directive 2026-12-13: start productive local work through the simplest safe restricted mode and defer the rest of the Local SDK infrastructure. This mode does NOT use, bypass or falsify the SDK activation gates (`local_workers_enabled` stays false; `docs/LOCAL-SDK-QUEUE.md` is unchanged). It is a **human-supervised** session: the owner starts a normal Claude Code session in an isolated clone, watches it, and delivers its commits through a manual bundle.

## Authority (unchanged)
Claude Cloud is the sole permanent lead: task allocation, priorities, independent review, approvals and merging. Claude Local implements the assigned task, runs product tests and delivers an isolated branch/bundle. It never merges, never approves its own work, never changes protected files, never decides scope. Every product change is reviewed by Cloud and passes the mandatory hosted CI before merging.

## What protects what (honest limits)
| Control | Mechanism | Strength |
|---|---|---|
| No GitHub credential in the worker | public repo cloned over HTTPS with `GIT_TERMINAL_PROMPT=0` and an empty credential helper; push URL set to `no-push://disabled-for-local-worker`; the owner pushes with their own credentials from Windows | strong for git; the Claude session itself still has the owner's normal WSL user rights |
| Isolation of the work | clone on native WSL ext4 under `~/hasm-local/<task>`; nothing under `/mnt` | normal user isolation only: NOT the SDK sandbox (no namespace, no seccomp, no separate uid) |
| Dangerous actions | Claude Code permission mode `default` (the owner approves every command; never `--dangerously-skip-permissions`) plus deny rules in `.claude/settings.local.json` (secret paths, `/mnt/c`, `git push/remote/config`, `gh`, `curl`, `wget`, `ssh`, `sudo`, protected files) | best effort; the supervision is the real control |
| Scope of the change | `finish.sh` refuses anything outside the task allow-list, any protected path, deletions/renames, binaries, merge commits, foreign authors, dirty trees | enforced mechanically at export |
| Delivery | `git bundle` into `C:\HASM\transfer`; the owner compares the SHA-256, fetches it into the Windows repository, REVIEWS the diff and pushes the branch `local/<task>` (never `main`, never force) | owner-controlled |
| Verification | Cloud fetches the branch, runs the verifier/scope checks, opens the normal PR, independent review, hosted CI, merge | unchanged gates |

Not provided in this mode (deferred, NOT VERIFIED): kernel-level sandboxing, uid separation, the PostgreSQL boundary and prefetch (PostgreSQL work stays on the Cloud VM until LS-001 passes), automatic checkpoints, reservations/fencing, Windows mutex handling.

## Procedure
1. **Cloud** assigns the task: a brief under `docs/local-worker/` (goal, allowed paths, tests, report format) and the base commit.
2. **Owner** prepares the clone (one command, `setup.sh`), starts `claude` in it and pastes the one-line start instruction. The brief is in `.local-worker/TASK.md`.
3. **Claude Local** works only inside the allowed paths, runs only the tests named in the brief, commits normally (identity is fixed), and stops when done.
4. **Owner** runs `finish.sh` (scope check + bundle), then the printed PowerShell commands: hash check, `fetch` of the bundle, review of `git diff origin/main...local/<task>`, `git push origin local/<task>`.
5. **Cloud** fetches `origin/local/<task>`, reviews the full diff independently, opens the PR, and merges only under the Autonomous merge policy. Any violation found at intake means the branch is discarded.

## Rules for the local session (also in the brief)
Work only on the assigned task; change only allowed paths; do not read credentials, `~/.ssh`, `/mnt/c`, or other directories; do not run network commands except package restore explicitly named in the brief; do not alter git configuration, remotes or hooks; no merges, rebases of published history or force operations; no production data or database schema work; PostgreSQL integration tests are NOT run locally in this mode; report results with exact commands and exit codes; never claim a test passed unless executed.
