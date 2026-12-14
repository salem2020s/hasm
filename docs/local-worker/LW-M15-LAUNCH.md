# LW-M15 standalone launch (supervised; NOT launched)

Status: prepared by Cloud. Start ONLY when the owner decides (the package has no dependency and may run in parallel with LW-M14: disjoint files, brief section "Start condition"). Nothing here starts a worker; the owner pastes the command.

## Pins
| Item | Value |
|---|---|
| Package / brief | `LW-M15`, `docs/local-worker/ASSIGNMENT-LW-M15.md`, sha256 `2f4662308cd87544d7b9bdcefc4796aa75f042e1cefd75b8c632f7659bea1c48` |
| Launcher | `scripts/ops/local-worker/Setup-HasmWorker.ps1` at commit `b1b76b816a507d493ea9f945f4271b70289417c9` (branch `docs/lw-m15-package`), sha256 (uppercase, what `Get-FileHash` prints) `39517529EF7ECE4FD1CE5CCE6FBD483F065D65312DFA0A6884D8807538058A24` |
| Clone base (`setup.sh --base`, parameter `-BaseSha`) | `e8f3a8071d91c8c0e6d1de6fd3832c1072a051c1` (`origin/main` when prepared, merge of PR 816). The command passes it explicitly (the launcher default stays the LW-M14 pin). When `main` moves before the launch Cloud reissues the command with the new base |
| Console | PR #806 `claude/console-interactive-launch` head `4a51c1c2`, file sha256 `0ea91193fbb946635eeeb3ee1019299e43b290b5860886fffaf508c8d388a84e` (launcher defaults; verified inside the distro before launch). The direct-push wrapper (`claude/local-direct-push`) is NOT approved and NOT used |
| Allowed scope | the 12 entries of the brief's "Compact allowed-path list" (exact files and `dir/*` only; identical list in the launcher; accepted by `broker-reserve.js globToAllowed`; none protected; checked by `scripts/ops/tests/lw-m15-launch.test.js`). Documentation and test files only; no source, migration or frontend path |

## Pre-launch checks
1. No Local console is running (the launcher refuses a non-idle worker and terminates nothing). If LW-M14 is still running, its workspace `/home/salem/hasm-local/LW-M14` stays untouched (separate workspace `LW-M15`); only start both if the owner's resource policy allows two active Local workers (`docs/LOCAL-SDK-QUEUE.md`), otherwise start LW-M15 after LW-M14 is delivered.
2. Windows-side setup of `C:\HASM\wsl` is complete (same as for LW-M13 and LW-M14).
3. Reminder: the brief requires LOCAL VALIDATION BEFORE PUSH (the package authors no PostgreSQL class; the whole-solution build, the whole unit project and the whole `Hasm.Api.Tests` project are mandatory with real counts).

## Command (PowerShell 5.1, ONE line; takes the launcher from the owner's existing authenticated clone `C:\HASM\Repository` with fetch + show only (no checkout), writes raw bytes through cmd redirection, refuses and deletes on hash mismatch, then launches)
```powershell
$f='C:\HASM\Setup-HasmWorker.ps1'; $h='39517529EF7ECE4FD1CE5CCE6FBD483F065D65312DFA0A6884D8807538058A24'; git -C C:\HASM\Repository fetch origin docs/lw-m15-package; cmd /c "git -C C:\HASM\Repository show b1b76b816a507d493ea9f945f4271b70289417c9:scripts/ops/local-worker/Setup-HasmWorker.ps1 > C:\HASM\Setup-HasmWorker.ps1"; if ((Get-FileHash $f -Algorithm SHA256).Hash -ne $h) { Remove-Item $f; throw 'LAUNCHER HASH MISMATCH' }; powershell -NoProfile -ExecutionPolicy Bypass -File $f -Package LW-M15 -LinuxUser salem -BriefRef b1b76b816a507d493ea9f945f4271b70289417c9 -BaseSha e8f3a8071d91c8c0e6d1de6fd3832c1072a051c1 -ConsoleRef origin/claude/console-interactive-launch -ConsoleSha256 0ea91193fbb946635eeeb3ee1019299e43b290b5860886fffaf508c8d388a84e -Launch
```

## What the launch does
New workspace `/home/salem/hasm-local/LW-M15` (branch `local/LW-M15`, no push path) cloned at the pinned base, task files and brief from `-BriefRef`, `dotnet restore`; the first message is written to `~/hasm-local/kit/first-message-LW-M15.txt` BEFORE the console is installed (rm -f + set -C), then the pinned console is installed and started with `--initial-prompt-file` (no pipe). Gate files: `scripts/test-pg/local-pg-gate.js` has sha256 `afd4ecf9fdfc8a34ca0d9986c32f0bb10d337ffd760969e429369e3b2f4b3c6f` at the base (verified with `git show`); LW-M15 authors no PostgreSQL class, so the gate is not exercised.

Expected first output: `[hasm-worker]` progress lines, `BRIEF_READY`, `WORKSPACE_READY`, `RESTORED`, `CONSOLE_INSTALLED`, then the HASM prompt with the initial prompt queued and the agent starting on M-A; `/status` answers while the agent works.

## Delivery
No bundle and no export step. Validate locally first (the brief's mandatory local validation), commit the evidence `docs/evidence/lw-m15/VALIDATION.md` containing a `Validated HEAD:` line, then the owner pushes with the standard git commands (state PUSH-PENDING until done). One-time setup of the push URL:
```
wsl.exe -d HASM-Worker -u salem -- git -C /home/salem/hasm-local/LW-M15 remote set-url --push origin https://github.com/salem2020s/hasm.git
```
Push (the token is typed at the prompt, never stored):
```
wsl.exe -d HASM-Worker -u salem -- git -C /home/salem/hasm-local/LW-M15 -c credential.helper= push origin HEAD:refs/heads/local/LW-M15
```

NOT VERIFIED: execution on Windows/PowerShell 5.1 and wsl.exe tty pass-through (no PowerShell on the authoring machine); only the allow-list, base, console pins and command structure are tested on Linux. The Linux server package (LP-15) is NOT part of this launch and awaits the owner's scope confirmation.
