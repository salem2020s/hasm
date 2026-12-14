# LW-M14 standalone launch (supervised; NOT launched)

Status: prepared by Cloud. Start ONLY after LW-M13 is validated and delivered (brief section "Start condition"). Nothing here starts a worker; the owner pastes the command.

## Pins
| Item | Value |
|---|---|
| Package / brief | `LW-M14`, `docs/local-worker/ASSIGNMENT-LW-M14.md`, sha256 `fd0361d6d38407a2f8357764ac3ad5749fc1e66dcb45c3b791f194e903be0cf4` |
| Launcher | `scripts/ops/local-worker/Setup-HasmWorker.ps1` at commit `e36bc27e240c1de6ee0e0aee0e660e20e4349bb9`, sha256 (uppercase, what `Get-FileHash` prints) `3D88024503C2045BF509DF7E040D2B72F9EB41CFC0E685808ABEC812EAEE0187` |
| Clone base (`setup.sh --base`, parameter `-BaseSha`) | `b743ce5a5b6f3f851f0e6d43d54f0b8d7c4afb24` (`origin/main` when prepared; includes the recursive-discovery fix PR #809 `3c2edbfe`). When `main` moves before the launch Cloud reissues the command with the new base; the launcher default is only a convenience |
| Console | PR #806 `claude/console-interactive-launch` head `4a51c1c2`, file sha256 `0ea91193fbb946635eeeb3ee1019299e43b290b5860886fffaf508c8d388a84e` (launcher defaults; verified inside the distro before launch). The direct-push wrapper (`claude/local-direct-push`) is NOT approved and NOT used |
| Allowed scope | the 42 entries of the brief's "Compact allowed-path list" (exact files and `dir/*` only; identical list in the launcher; accepted by `broker-reserve.js globToAllowed`; none protected; checked by `scripts/ops/tests/lw-m14-launch.test.js`) |

## Pre-launch checks
1. LW-M13 is delivered (its `local/LW-M13` pushed and validated); the LW-M13 workspace `/home/salem/hasm-local/LW-M13` is left untouched.
2. No Local console is running (the launcher refuses a non-idle worker and terminates nothing).
3. Windows-side setup of `C:\HASM\wsl` is complete (same as for LW-M13).
4. Reminder: the brief requires LOCAL VALIDATION BEFORE PUSH (real PostgreSQL classes through `scripts/test-pg/local-pg-test.sh`, no compilation-only evidence).

## Command (PowerShell 5.1, ONE line; takes the launcher from the owner's existing authenticated clone `C:\HASM\Repository` with fetch + show only (no checkout), writes raw bytes through cmd redirection, refuses and deletes on hash mismatch, then launches)
```powershell
$f='C:\HASM\Setup-HasmWorker.ps1'; $h='3D88024503C2045BF509DF7E040D2B72F9EB41CFC0E685808ABEC812EAEE0187'; git -C C:\HASM\Repository fetch origin claude/lw-m14-launch; cmd /c "git -C C:\HASM\Repository show e36bc27e240c1de6ee0e0aee0e660e20e4349bb9:scripts/ops/local-worker/Setup-HasmWorker.ps1 > C:\HASM\Setup-HasmWorker.ps1"; if ((Get-FileHash $f -Algorithm SHA256).Hash -ne $h) { Remove-Item $f; throw 'LAUNCHER HASH MISMATCH' }; powershell -NoProfile -ExecutionPolicy Bypass -File $f -Package LW-M14 -LinuxUser salem -BriefRef e36bc27e240c1de6ee0e0aee0e660e20e4349bb9 -BaseSha b743ce5a5b6f3f851f0e6d43d54f0b8d7c4afb24 -ConsoleRef origin/claude/console-interactive-launch -ConsoleSha256 0ea91193fbb946635eeeb3ee1019299e43b290b5860886fffaf508c8d388a84e -Launch
```

## What the launch does
New workspace `/home/salem/hasm-local/LW-M14` (branch `local/LW-M14`, no push path) cloned at the pinned base, task files and brief from `-BriefRef`, `dotnet restore`; the first message is written to `~/hasm-local/kit/first-message-LW-M14.txt` BEFORE the console is installed (rm -f + set -C), then the pinned console is installed and started with `--initial-prompt-file` (no pipe). Gate files: `scripts/test-pg/local-pg-gate.js` in the clone has sha256 `afd4ecf9fdfc8a34ca0d9986c32f0bb10d337ffd760969e429369e3b2f4b3c6f` (verified at the base with `git show`), so no gate overlay is needed for LW-M14.

Expected first output: `[hasm-worker]` progress lines, `BRIEF_READY`, `WORKSPACE_READY`, `RESTORED`, `CONSOLE_INSTALLED`, then the HASM prompt with the initial prompt queued and the agent starting on M-A; `/status` answers while the agent works.

## Delivery
No bundle and no export step. Validate locally first (the brief's mandatory local validation, real PostgreSQL classes through `scripts/test-pg/local-pg-test.sh`), commit the evidence `docs/evidence/lw-m14/VALIDATION.md` containing a `Validated HEAD:` line, then the owner pushes with the standard git commands (state PUSH-PENDING until done). One-time setup of the push URL:
```
wsl.exe -d HASM-Worker -u salem -- git -C /home/salem/hasm-local/LW-M14 remote set-url --push origin https://github.com/salem2020s/hasm.git
```
Push (the token is typed at the prompt, never stored):
```
wsl.exe -d HASM-Worker -u salem -- git -C /home/salem/hasm-local/LW-M14 -c credential.helper= push origin HEAD:refs/heads/local/LW-M14
```

NOT VERIFIED: execution on Windows/PowerShell 5.1 and wsl.exe tty pass-through (no PowerShell on the authoring machine); only the allow-list, base, console pins and command structure are tested on Linux.
