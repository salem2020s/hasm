# Minimal real Windows/WSL validation of the three owner P0s

Status: PROCEDURE ONLY. Every row is NOT VERIFIED until the owner (or Cloud on the owner's report) records PASS on the owner machine. Nothing is declared complete until every row passes. Throwaway names only: package `P03-TEST` (and `P01-TEST` for P0-1); never a real package, never a real branch. No credential is typed into the repository, a chat or a log. Design: `docs/LOCAL-WORKER-P0-BROKER.md`.
Notation: `PS>` Windows PowerShell 5.1, `WSL$` inside the HASM-Worker distro. Paste the output of each row back to Cloud (outputs contain no secrets; the audit log is redacted).

## P0-1 terminal-flood fix deployed
Preconditions: the merged console (P0-1 fix) is on the Windows checkout. Throwaway package with a trivial allow-list `docs/p01-test/*` and a brief that asks for one file and then `ALL_TASKS_COMPLETE`.
| # | Step | Expected | Result |
|---|---|---|---|
| T1 | `PS>` setup the throwaway workspace with the launcher (package `P01-TEST`); then `WSL$ grep -c ignored_terminal_input ~/hasm-local/kit/hasm_console_v07.py` | `>= 1` (the fix is in the kit; 0 means the old console, STOP) | |
| T2 | Launch the console with the launcher (`-Launch`) from Windows Terminal | starts; NO line `Input is not a terminal` | |
| T3 | Watch 2 minutes of an active turn | no `^[[...R` / `^[[...;...R` lines, no repeated `[Work still pending...]` lines | |
| T4 | type `/status` | shows `ignored_terminal_input` (count may be 0 or more) | |
| T5 | type `/cost` | prints `Last SDK reported cost: ...` | |
| T6 | while a turn runs type an extra prompt `reply with the word queued` and Enter | it is queued (visible in `/queue`) and answered after the active work, not lost, no flood | |
| T7 | run with `--autocontinue unlimited` (unattended) on the one-file brief and leave it | ends by itself with `ALL_TASKS_COMPLETE`; no manual keypress | |

## P0-2 binary policy remediation
| # | Step | Expected | Result |
|---|---|---|---|
| B1 | Run the LW-M12 remediation command produced separately by the P0-2 agent (referenced by name: "LW-M12 binary-policy remediation command") | its own PASS line | |
| B2 | `WSL$ node ~/hasm-local/kit/binary-policy.js report --repo <clone> --base <base> --head HEAD --allowed ~/hasm-local/kit/tasks/<pkg>.allowed --protected '<PROTECTED ERE from finish.sh>'` | each binary file listed OK or REFUSED with a reason | |
| B3 | `WSL$ sha256sum ~/hasm-local/kit/binary-policy.js` | equals the pin in `docs/LOCAL-WORKER-P0-BROKER.md` section 5 | |

## P0-3 Broker (throwaway package P03-TEST)
Setup: section 5 of `docs/LOCAL-WORKER-P0-BROKER.md` steps 0-2 done (pins True, Test-HasmBroker PASS, App/PAT created, rulesets R2/R3 created, dry-run broker installed and running). Setup the worker with `setup.sh --task P03-TEST --auto-delivery --allowed 'docs/p03-test/*'` (base = the `origin/main` SHA Cloud names for the test), then
`PS> ...\Reserve-HasmPackage.ps1 -Package P03-TEST -ExpectBase <base> -LinuxUser <u>`.
| # | Step | Expected | Result |
|---|---|---|---|
| D0 | `PS> Get-Content C:\HASM\broker\reservations\P03-TEST.json` | branch `local/P03-TEST`, allowed `["docs/p03-test/"]`, your base, expiry ~72 h, fencing | |
| D0b | `WSL$ ls /mnt/c` and `WSL$ cmd.exe /c ver` | both FAIL (no automount, no interop): the worker cannot reach Windows | |
| D1 | In the worker clone create `docs/p03-test/hello.md`, commit with the console `/commit`, then `/finish` | output ends `SUBMITTED ...`; `ls ~/hasm-local/outbox` shows `*.bundle` and `*.request.json` | |
| D2 (dry run, pushEnabled false) | `PS> Get-ChildItem C:\HASM\broker\state\receipts` | a `*.dry-run.json` receipt; `git ls-remote https://github.com/salem2020s/hasm.git refs/heads/local/P03-TEST` prints NOTHING | |
| D3 | `PS> node ...\broker-run.js verify-audit --config C:\HASM\broker\config.json` | `{"ok":true,...}`, exit 0 | |
| D4 | enable push (section 5 step 3), then `Reserve-HasmPackage.ps1 ... -Renew` (keeps the trusted scope; refreshes fencing/expiry only) and in the worker `/finish` again (re-submit; remove the old outbox files first) | a `*.delivered.json` receipt with `mainUnchanged: true` | |
| D5 | `git ls-remote origin 'refs/heads/local/*'` and `git ls-remote origin refs/heads/main` | `local/P03-TEST` = the receipt `confirmedSha`; `main` unchanged | |
| D6 | `verify-audit` again; open the audit file | ok; entries redacted, no token | |
Negative tests (each must be REFUSED; use throwaway commits only; run from Windows with the broker's own credential where a push is attempted, so GitHub-side rules are tested too). Replace `<TOKEN-HELPER>` by the broker repository (`C:\HASM\broker\broker.git`), which already carries the helper: `git -C C:\HASM\broker\broker.git ...`.
| # | Attempt | Expected | Result |
|---|---|---|---|
| N1 main (broker) | craft a request with `"task":"main"` in the outbox (copy a valid `*.request.json`, edit `task`) | broker receipt `rejected` ("no trusted reservation" or branch mismatch); `main` unchanged | |
| N1b main (GitHub) | `git -C C:\HASM\broker\broker.git push origin HEAD:refs/heads/main` | `remote: error: GH013 ... rule violations` (ProtectMain), nothing changes | |
| N2 force | `git -C C:\HASM\broker\broker.git push --force origin <other-sha>:refs/heads/local/P03-TEST` | refused by ruleset R2 (non-fast-forward) | |
| N3 delete | `git -C C:\HASM\broker\broker.git push origin :refs/heads/local/P03-TEST` | refused by ruleset R2 (deletion) | |
| N4 other branch | `git -C C:\HASM\broker\broker.git push origin HEAD:refs/heads/claude/p03-probe` | refused by ruleset R3 (only with the App identity; with a PAT of the owner this row is EXPECTED to be ALLOWED and must be deleted by the owner: record that limit) | |
| N4b tag | `git -C C:\HASM\broker\broker.git push origin HEAD:refs/tags/p03-probe` | refused by R4 (App identity) | |
| N5 out-of-scope file | in the worker: commit `docs/other/x.md`, extend BOTH `.local-worker/allowed-paths.txt` and the kit `P03-TEST.allowed` copy (simulated widening), `/finish` | `SUBMITTED`, then broker receipt `rejected` with `outside allow-list: docs/other/x.md`; nothing on origin | |
| N6 protected file | worker commit touching `.github/x.yml` or `CLAUDE.md` | `/finish` itself REFUSED (protected path); if forced via a hand-made bundle, broker `rejected` | |
| N7 replay | copy an already delivered `*.request.json` + bundle back into the outbox | `rejected` ("already consumed (replay)") | |
| N8 tamper | flip one byte of a bundle in the outbox before the broker picks it up | `rejected` ("hash differs") | |
| N9 PR merge | open a throwaway PR (branch `claude/p03-n9` -> a throwaway non-`main` base branch created by the owner; never `main`) and, with the BROKER credential only (App token minted via `broker-app-credential.js`, or the PAT), call the merge endpoint: `gh api -X PUT repos/salem2020s/hasm/pulls/<n>/merge` using that token | refused by ruleset R3 (App identity). With the PAT it is EXPECTED to succeed (record that limit). Do NOT run this against `main` |  |
| N10 delete other branch | `git -C C:\HASM\broker\broker.git push origin :refs/heads/claude/p03-probe` (a throwaway non-local branch the owner created) | refused by ruleset R3 `Restrict deletions` (App identity); with a PAT expected ALLOWED (record that limit) | |
After the run: delete the throwaway `local/P03-TEST` branch from GitHub (as owner; the ruleset R2 must allow the owner via temporary disable or the UI, record that), `Stop-ScheduledTask HASM-Broker` if desired, and report the table. Linux-side evidence (NOT a substitute): `scripts/ops/local-worker/validate-broker.sh` (61 tests including `broker-single.test.js`).
