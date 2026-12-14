# LW-B1A launch: Local Batch 1 master assignment, Wave A (supervised; NOT launched)

Status: prepared by Cloud. Nothing here starts a worker; the owner pastes the command. One clone, one task id (`LW-B1A`), one branch `local/LW-B1A`, ONE allow-list fixed at setup (the existing `setup.sh` and console mechanism; no new worker system, broker, scheduler or environment). The master assignment is ALL packages of Wave A that are dependency-ready now, worked as internal milestones in this order: LW-M15, LW-M17, LW-M18, then the non-Linux milestones M-A..M-D of LW-M20.

## Pins
| Item | Value |
|---|---|
| Package / brief | `LW-B1A`, `docs/local-worker/ASSIGNMENT-LW-BATCH1.md`, sha256 `8be240ac600df7284c967de0affc19d8602915fc33acafc78e4ffaa47a15a7f2` (read sections 1-3, 6 and the package sections of LW-M15, M17, M18, M20 only) |
| Launcher | `scripts/ops/local-worker/Setup-HasmWorker.ps1` at commit `23d3da8f7dbacba6457e4d28aaaab860d0e0ef15` (branch `docs/lw-master-launch`), sha256 (uppercase, as `Get-FileHash` prints) `2973BB68F53CE195D8AC7D53D08732D4235B2AAF633644F6E6C4852D338F979F` |
| Clone base (`-BaseSha`) | `e1da178973991a8bea7467e3de24829a9cf6ba94` (`origin/main` when prepared). It contains the master assignment and the startup prompt but NOT `docs/local-worker/ASSIGNMENT-LW-M15.md` (that file lives on `origin/docs/lw-m15-package` and is not on `main`); see Limitation 1 |
| Console | PR #806 `claude/console-interactive-launch` head `4a51c1c2`, file sha256 `0ea91193fbb946635eeeb3ee1019299e43b290b5860886fffaf508c8d388a84e` (same pins as `LW-M15-LAUNCH.md`) |
| Allowed scope | 29 entries (exact files and `dir/*` only; none protected; checked by `scripts/ops/tests/lw-b1a-launch.test.js`): the 12 LW-M15 entries unchanged, plus the entries below |

## Allow-list (union)
| Package | Entries (new unless noted) |
|---|---|
| LW-M15 (unchanged `$AllowedM15`, 12) | `docs/api-reference/*` and its 6 subfolders (`ledger`, `cash`, `inventory`, `parties`, `commercial`, `documents`, `company`), `docs/admin-guide/*`, `tests/unit/Hasm.Infrastructure.Tests/Lw15/*`, `tests/integration/Hasm.Api.Tests/Lw15/*`, `docs/evidence/lw-m15/*` |
| LW-M17 (8) | `src/backend/Hasm.Infrastructure/Reporting/Operational/*`, `.../Receivables/Reports/*`, `.../Diagnostics/Operations/*`, `.../Inbox/NotificationSettings/*`, `tests/unit/Hasm.Infrastructure.Tests/Lw17/*`, `tests/integration/Hasm.Api.Tests/Lw17/*`, `tests/integration/Hasm.Database.IntegrationTests/Lw17/*`, `docs/evidence/lw-m17/*` |
| LW-M18 (5) | `tests/unit/Hasm.Infrastructure.Tests/Lw18/*`, `tests/integration/Hasm.Api.Tests/Lw18/*`, `tests/integration/Hasm.Database.IntegrationTests/Lw18/*`, `docs/evidence/lw-m18/*`, `docs/runbooks/lw18-attachment-drills.md` (exact new file) |
| LW-M20 non-Linux (3) | `tests/unit/Hasm.Infrastructure.Tests/Lw20/*`, `tests/integration/Hasm.Api.Tests/Lw20/*`, `docs/evidence/lw-m20/*` |
| Master state (1) | `docs/evidence/lw-b1a/*` (PLAN.md, STATE.md, NEEDS.md of the master assignment) |

No existing source file is on the list (the packages only add new files; the assignment says existing production files are read, never edited). All new directories were verified absent in the base (`scripts/ops/tests/lw-b1a-launch.test.js`). Entries were NOT taken for: endpoint files, new `docs/api-contracts/*` files, `docs/user-guide/DRAFT-*`, drill scripts, anything Linux.

## Needs a later wave (an exact file cannot be named from the repository and the package text; a new `setup.sh` run by the owner with a wider list, or a later wave, is required)
- LW-M17: exact new endpoint files in `src/backend/Hasm.Api/Company/` and new `docs/api-contracts/<route group>.md` for new route groups (the package says the lead names them; none is determinable before M-A enumerates the remaining reports). Until then LW-M17 delivers services, documents and tests inert; the endpoint and contract needs go to `docs/evidence/lw-m17/CLOUD-REQUESTS.md`.
- LW-M18: new `docs/api-contracts/<new>.md` for any new 3.13 contract (not determinable).
- LW-M20 non-Linux: `docs/user-guide/DRAFT-*.md` chapters of M-D (exact names not determinable; chapter M-D also waits for LW-M15 delivery, P-12) and the drill scripts of M-C (not named by the package: drill procedures and scripts are delivered as text under `docs/evidence/lw-m20/` meanwhile).
- LW-M20 Linux milestones M-E..M-G (`deploy/linux/*`, `scripts/linux/*`, `docs/runbooks/linux/*`): excluded; they need the lead's Q-LNX-001/Q-LNX-002 confirmation and the Linux directory reservation (P-21).
- LW-M16 and LW-M19 (also Wave A) are not part of this launch.

## Limitations (stated, not hidden)
1. The clone base does not contain `ASSIGNMENT-LW-M15.md`, and the brief copied into the clone (`TASK.md`) is the master assignment only. The first message therefore tells Local to record the gap in `NEEDS.md` and start with LW-M17 when that file is absent. To run LW-M15 inside this launch, the lead must either give a `-BaseSha` of a commit that contains the LW-M15 package (after its documentation merged to `main`) and reissue this command, or launch LW-M15 separately with `LW-M15-LAUNCH.md`. Do not run both on overlapping scope.
2. M-B of LW-M18 and M-C of LW-M20 start only on the lead's recorded confirmation (Q-QA-004; start of T-QA-006). The launch message states it; the owner or lead confirms in a later message.
3. NOT VERIFIED: execution on Windows/PowerShell 5.1 and wsl.exe tty pass-through (no PowerShell on the authoring machine). Only the allow-list, pins, and command structure are tested on Linux. The `Message` override added to the launcher row is plain PowerShell (`ContainsKey`) and has been tested only by source inspection and the node tests.

## Command (PowerShell 5.1, ONE line; takes the launcher from the owner's authenticated clone `C:\HASM\Repository` with fetch + show only, writes raw bytes through cmd redirection, refuses and deletes on hash mismatch, then launches)
```powershell
$f='C:\HASM\Setup-HasmWorker.ps1'; $h='2973BB68F53CE195D8AC7D53D08732D4235B2AAF633644F6E6C4852D338F979F'; git -C C:\HASM\Repository fetch origin docs/lw-master-launch; cmd /c "git -C C:\HASM\Repository show 23d3da8f7dbacba6457e4d28aaaab860d0e0ef15:scripts/ops/local-worker/Setup-HasmWorker.ps1 > C:\HASM\Setup-HasmWorker.ps1"; if ((Get-FileHash $f -Algorithm SHA256).Hash -ne $h) { Remove-Item $f; throw 'LAUNCHER HASH MISMATCH' }; powershell -NoProfile -ExecutionPolicy Bypass -File $f -Package LW-B1A -LinuxUser salem -BriefRef 23d3da8f7dbacba6457e4d28aaaab860d0e0ef15 -BaseSha e1da178973991a8bea7467e3de24829a9cf6ba94 -ConsoleRef origin/claude/console-interactive-launch -ConsoleSha256 0ea91193fbb946635eeeb3ee1019299e43b290b5860886fffaf508c8d388a84e -Launch
```

## Pre-launch checks
1. No Local console running (the launcher refuses a non-idle worker). Windows-side setup of `C:\HASM\wsl` complete. If LW-M14 or another package is running, start only if the owner's resource policy allows it.
2. The lead re-checks `origin/main` against `-BaseSha` and the pre-assignment audit (P-19, P-24: `git cat-file -e e1da178...:<path>` for the documents the packages cite); if `main` moved, Cloud reissues the command with a new base.
3. Owner prefetch of NuGet packages (P-10) and the mandatory local validation of the briefs apply as for every package.

## First message (written to `~/hasm-local/kit/first-message-LW-B1A.txt` BEFORE the console is installed; the exact text is the `Message` of the `LW-B1A` row)
Local's master assignment is ALL packages of Wave A in dependency-ready order as internal milestones (LW-M15, LW-M17, LW-M18, LW-M20 non-Linux). Local writes `docs/evidence/lw-b1a/PLAN.md` first with one milestone section per package; commit prefix `local(LW-M<n>/<M-X>/<phase>): <task>` so Cloud can verify per-package path ownership; per-package evidence stays in `docs/evidence/lw-m<n>/`; the master keeps `docs/evidence/lw-b1a/STATE.md` with `LOCAL-COMMIT`, `DELIVERY-READY`, `REMOTE-VERIFIED`, current package and milestone, next step; WIP checkpoint rule D-635 (commit at least every 15 minutes, `wip(LW-M<n>/<M-X>): ...`, never presented as validated); sequencing: when a milestone awaits Cloud review, write `DELIVERY-READY` and continue with the next dependency-ready package, never idle; the final line `ALL_TASKS_COMPLETE` only when the whole Wave A scope is DONE or documented as blocked.

## Delivery
No bundle and no export step. Validate locally (each brief's mandatory local validation), commit the evidence per package (`docs/evidence/lw-m<n>/VALIDATION.md` with a `Validated HEAD:` line), then the owner pushes (state PUSH-PENDING until done). Cloud verifies per-package path ownership from the commit prefixes and the allow-list table above. One-time setup of the push URL:
```
wsl.exe -d HASM-Worker -u salem -- git -C /home/salem/hasm-local/LW-B1A remote set-url --push origin https://github.com/salem2020s/hasm.git
```
Push (the token is typed at the prompt, never stored):
```
wsl.exe -d HASM-Worker -u salem -- git -C /home/salem/hasm-local/LW-B1A -c credential.helper= push origin HEAD:refs/heads/local/LW-B1A
```
