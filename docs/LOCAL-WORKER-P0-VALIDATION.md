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
Setup: section 5 of `docs/LOCAL-WORKER-P0-BROKER.md` steps 0a-2 done (dedicated worktree `C:\HASM\broker-wt` at the pinned commit, pins True, Test-HasmBroker PASS, App/PAT created, rulesets R2/R3/R4 created, dry-run broker installed and running). Run the generic launcher template with Cloud's pinned line for `P03-TEST` (`-BaseSha` = the `origin/main` SHA Cloud names, `-Allowed 'docs/p03-test/*'`, `-BrokerSha`, `-Launch`): it passes `--auto-delivery` to `setup.sh` and creates the reservation itself before the model starts; no separate reservation command.
| # | Step | Expected | Result |
|---|---|---|---|
| L1 | launcher run with a WRONG `-BriefSha256` (Windows check, before setup), a launcher copy that differs from the template at `-BrokerSha`, then with a `-BaseSha` that is not a commit | stops with `BRIEF_HASH_MISMATCH` / `BASE_MISSING`; no reservation file; model not started | |
| L2 | launcher run while `C:\HASM\broker-wt` is at another commit, then with an uncommitted change in it | `broker worktree HEAD ... is not the pinned -BrokerSha` / `not clean`; nothing reserved | |
| L3 | after a successful launch: `PS> Get-Content C:\HASM\broker\reservations\P03-TEST.json`; in the worker add `docs/other/` to kit `P03-TEST.allowed`, then relaunch with the SAME line | `derived_from` is `launcher`; relaunch renews (new fencing, same scope); the kit edit has no effect on the reservation | |
| L5 | relaunch with another `-BriefSha256` for an existing reservation | `reservation refused ... differs from the launcher parameters`; later receipts show `briefSha256` | |
| L4 | relaunch with an extra `-Allowed` entry or another `-BaseSha` | `reservation refused ... differs from the launcher parameters`; reservation file unchanged; model not started | |
| D0 | `PS> Get-Content C:\HASM\broker\reservations\P03-TEST.json` | branch `local/P03-TEST`, allowed `["docs/p03-test/"]`, your base, expiry ~72 h, fencing | |
| D0b | `WSL$ ls /mnt/c` and `WSL$ cmd.exe /c ver` | both FAIL (no automount, no interop): the worker cannot reach Windows | |
| D1 | In the worker clone create `docs/p03-test/hello.md`, commit with the console `/commit`, then `/finish` | output ends `SUBMITTED ...`; `ls ~/hasm-local/outbox` shows `*.bundle` and `*.request.json` | |
| D2 (dry run, pushEnabled false) | `PS> Get-ChildItem C:\HASM\broker\state\receipts` | a `*.dry-run.json` receipt; `git ls-remote https://github.com/salem2020s/hasm.git refs/heads/local/P03-TEST` prints NOTHING | |
| D3 | `PS> node ...\broker-run.js verify-audit --config C:\HASM\broker\config.json` | `{"ok":true,...}`, exit 0 | |
| D4 | enable push (section 5 step 3), then relaunch with the same pinned line (`--ensure`; keeps the trusted scope, refreshes fencing/expiry only) and in the worker `/finish` again (re-submit; remove the old outbox files first) | a `*.delivered.json` receipt with `mainUnchanged: true` | |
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
| N11 PR merge, local base (EXPECTED allowed: documented residual) | the owner creates a throwaway branch `local/p03-n11` and a throwaway PR `claude/p03-n11 -> local/p03-n11`, then with the BROKER credential only calls the merge endpoint as in N9 | merge SUCCEEDS (Contents:write); verify that ONLY `local/p03-n11` changed (`git ls-remote origin` for `main`, `claude/*`, `codex/*`, tags unchanged); record the result, then delete the throwaway branches as owner. Confirms docs section 4e | |
| N12 open a PR | with the BROKER credential call `gh api -X POST repos/salem2020s/hasm/pulls` (title, head, base `local/p03-n11`) | refused 403 (the App has no `pull_requests` permission) | |
| N13 binary through the broker | in the worker commit six small PNGs and one font under the allowed path, `/finish`; push enabled | delivered (`*.delivered.json`); then a polyglot (PNG with an appended ELF) is refused by `/finish` and, if forced by a hand-made bundle, by the broker (`binary policy`) | |
| N14 identities after R2-R4 | the table of section 4 of `docs/LOCAL-WORKER-P0-BROKER.md`, row by row, with the Cloud identity, the Codex identity (owner confirms which account) and the owner | every cell matches; a Cloud or Codex push of `claude/*`, `docs/*`, `feature/*`, `codex/*` still works | |
| N10 delete other branch | `git -C C:\HASM\broker\broker.git push origin :refs/heads/claude/p03-probe` (a throwaway non-local branch the owner created) | refused by ruleset R3 `Restrict deletions` (App identity); with a PAT expected ALLOWED (record that limit) | |
After the run: delete the throwaway `local/P03-TEST` branch from GitHub (as owner; the ruleset R2 must allow the owner via temporary disable or the UI, record that), `Stop-ScheduledTask HASM-Broker` if desired, and report the table. Linux-side evidence (NOT a substitute): `scripts/ops/local-worker/validate-broker.sh` (74 tests including `broker-single.test.js` and `broker-launcher.test.js`).
