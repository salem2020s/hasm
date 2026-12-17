# Local Batch 1 master execution: procedure, limits and reconciliation (2026-12-14)

Status: lead's analysis of the EXISTING mechanism, read from source (not executed on Windows). Binding rules are CLAUDE.md, D-634, D-635 and `docs/local-worker/ASSIGNMENT-LW-BATCH1.md`; this file only states how they combine. No new worker system, broker, scheduler or environment is introduced.

## 1. Scope of the current command
The prepared command (`LW-M15-LAUNCH.md`) launches package LW-M15 ONLY (T-ADM-004, documentation and tests, 12 allowed paths, clone `~/hasm-local/LW-M15`, branch `local/LW-M15`). It does not launch LW-M16..M29 and is not the Local Batch 1 execution scope.

## 2. Is a launch per package technically necessary?
Yes, in the existing mechanism, for three verified reasons:
1. `hasm_console_v07.py` `supervised_setup` derives the task id from the branch name `local/<task>` and reads the allow-list only from `<root>/kit/tasks/<task>.allowed`, written once by `setup.sh` (`--allowed` is mandatory). One clone = one task = one branch = one allow-list, fixed for the console's lifetime.
2. The launcher `Setup-HasmWorker.ps1` has a hard-coded `$Pkgs` table (`LW-M1`..`LW-M15`); `LW-M16`..`LW-M29` have no entry, so `-Package LW-M16` is refused.
3. The console stops at `ALL_TASKS_COMPLETE`, two idle turns or an unrecoverable error; `ASSIGNMENT-LW-BATCH1.md` section 6 item 4 ("Local never assumes a later package exists") encodes the per-package model.
Also: a path outside the allow-list can only be added by a new `setup.sh` run (review M-6), and later packages need exact new endpoint/contract file names that depend on Cloud prerequisites (P-01..P-27).

## 3. Minimum safe resolution (existing mechanisms only): master wave clones
- The master assignment is the whole approved Local Batch 1 scope; LW-M15..M29 are its internal milestones. It is executed in WAVES. A wave is ONE ordinary package id (for example `LW-B1A`) whose launcher row, brief (`ASSIGNMENT-LW-BATCH1.md`, TASK.md) and allow-list are the exact union of the dependency-ready packages whose exact paths are known. Local works through the packages of the wave in dependency order in ONE console session (`--autocontinue unlimited`), continues to the next dependency-ready package while a finished one awaits review, and ends with `ALL_TASKS_COMPLETE` only when the wave is done or blocked.
- Preserved: exact-file/`dir/*` allow-lists only, no protected path, no shell/git/network outside the allow-listed commands, no migration, Cloud-owned prerequisites (requests go to `CLOUD-REQUESTS.md` and the package request files), independent Opus/Sonnet review of the full diff before any integration, one writer per clone.
- Honest downgrade: inside a wave the console enforces the UNION, not each package's own list. Package ownership is kept by (a) the `local(LW-M<n>/<milestone>)` commit prefix, (b) a per-package path table in the wave PLAN.md, and (c) Cloud's per-commit path-ownership check in the review. A commit outside its package's paths is a review finding (High).
- Next wave: when later packages become startable (their exact files and prerequisites exist) Cloud issues the next wave row. Owner interventions are then one launch per WAVE (expected few), not per package. Waves are prepared by Cloud ahead of the previous wave's end so Local is not idle.
- Preparation status: Wave A (`LW-B1A` = LW-M15 + LW-M17 + LW-M18 + non-Linux LW-M20) is being prepared on branch `docs/lw-master-launch` (launcher row, launch file, tests). Until its exact command is issued the existing LW-M15-only command remains valid but is NOT the master launch.

## 4. Local validation, including PostgreSQL (confirmed from ASSIGNMENT-LW-BATCH1.md section 3 items 4 to 6)
- Mandatory before every delivery request: whole-solution build, whole `Hasm.Infrastructure.Tests`, whole `Hasm.Api.Tests` (offline, `--no-restore`), frontend typecheck/test/build for UI packages, real counts recorded in `docs/evidence/<pkg>/VALIDATION.md` (`Validated HEAD:` line).
- PostgreSQL: every package that authors or touches a PostgreSQL class (read-service isolation, concurrency, registers, migration chain, schedulers: LW-M17, M18 concurrency facts, M21 to M25, M28) runs it ONLY through `bash scripts/test-pg/local-pg-test.sh --class <Class> --expect <Class>=<N>` (class-exact filter, strict TRX gate: executed equals expected, PostgreSQL facts skipped = 0, failures named, never 5432). VALIDATION.md must record executed, passed, failed and skipped per class. A class whose schema is not yet authorized is NOT authored (test list goes into the MIGRATION-REQUEST). Documentation-only and UI-only packages (LW-M15, M16, M26, M27) have no unrelated PostgreSQL requirement. Results are LOCAL EVIDENCE; Cloud's `cloud-validate.sh` is the authoritative PostgreSQL run and no count is claimed that was not executed.
- NOT VERIFIED on the owner machine: the NuGet/npm offline prefetch for all packages, and the real PostgreSQL wrapper on Windows/WSL for Batch 1 classes.

## 5. Three levels of preservation (reconciling the LW-M15 brief with D-635)
| Level | What | Gate | Meaning |
|---|---|---|---|
| 1 WIP checkpoint | `wip(<pkg>/<milestone>): <what is unfinished>` commits pushed to `local/<task>` at most every 15 minutes of productive work and at the D-635 triggers | none beyond the scope check (allow-list, no protected path, A/M regular files) and a clean tree; NOT blocked by failing or missing validation | recovery point only; never validated, approved or merge-authorizing; STATE.md says `WIP`, never `DELIVERY-READY` |
| 2 Validated delivery | after the mandatory validation of section 4; `VALIDATION.md` `Validated HEAD:` | full validation | Cloud may start its independent review of that head |
| 3 Integration | Cloud review, batch integration, ONE comprehensive hosted CI after both scopes | existing merge policy | the only route to `main` |
The sentence in `ASSIGNMENT-LW-M15.md` "only when every step passed ... DELIVER" governs level 2 (delivery requests and validated pushes). It does not forbid level-1 WIP checkpoint pushes, which D-635 (later, owner-issued) requires. The first message of the wave launch states this explicitly; the pinned LW-M15 brief file is not edited.

## 6. Unattended checkpoint preservation (direct push) - verified gap and minimum resolution
- Today (`main`, console `4a51c1c2`): the console cannot push; the owner pushes with the one-line command and the lead verifies `git ls-remote origin refs/heads/local/<task>`. Nothing is remotely preserved until then.
- Existing candidate: unmerged `claude/local-direct-push` (`5cbec2a0`, reviewed, fake-origin tests only): fixed word `hasm-push` / `/push`, fixed argv, no arguments, scope check, clean tree. VERIFIED GAPS: (a) it refuses unless `VALIDATION.md` names a proper ancestor `Validated HEAD:`, so it CANNOT push a WIP checkpoint; (b) the token file `<root>/.git-credentials` is readable by the same WSL user as model-run code (guard-denied path, not an OS boundary); (c) the one-time GitHub setup (dedicated user, 90-day token, `local/**`-only ruleset incl. tags) is not recorded as done; (d) real GitHub push and Windows are NOT VERIFIED.
- Minimum resolution proposed (needs the owner's decision on the credential residual; not decided here): after review and merge of that branch as Cloud tooling, add ONE fixed word `hasm-checkpoint` (same fixed argv and scope check, no validation gate, HEAD subject must start with `wip(`, output labelled WIP NOT VALIDATED, rate limited to one push per 10 minutes) so unattended level-1 pushes work with the same token confinement (`local/**` only; content untrusted until Cloud review). Without the owner's token-residual acceptance level 1 stays owner-assisted (one-line push). Credentials are never put in the agent's environment by Cloud.

## 7. Recommended startup procedure
1. Launch the Wave A master command issued by Cloud (replaces the LW-M15-only command; prepared on `docs/lw-master-launch`). Console runs with unlimited auto-continue; type only to answer a blocker.
2. Every 15 minutes the Local session commits (`wip(...)` if unfinished) and updates `STATE.md` (`LOCAL-COMMIT`, `DELIVERY-READY`, `PUSH-REQUEST`). Owner step until `hasm-checkpoint` exists: run the one-line push (state PUSH-PENDING until done).
3. Cloud verifies the remote head with `git ls-remote`, reviews validated heads, and issues the next wave row ahead of need.
4. Local never merges, approves, pushes beyond its fixed word, or decides scope.
