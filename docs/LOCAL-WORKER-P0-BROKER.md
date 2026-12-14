# P0-3: secure automated delivery for the single Local worker (Broker, single-worker integration)

Status: implemented and Linux-tested; NOTHING below is verified on the owner machine, on Windows or against GitHub (marked NOT VERIFIED). Requests no credential and embeds none.
Reuses the Opus-reviewed Broker (`docs/LOCAL-WORKER-BROKER-DESIGN.md`, `docs/owner-requests/BROKER-AUTHORIZATIONS.md`, reviews b2/b3/b4); the four-worker initiative stays frozen. Scope of the delivery: ONLY `refs/heads/local/<package>`.

## 1. Flow (no owner action per package)
1. Cloud assigns a package with a base SHA and an allow-list (brief). Owner runs setup (launcher) with `setup.sh --auto-delivery ...` (one added token in the launcher's setup.sh call; no other launcher change). This installs `submit.sh` into the kit and writes `.local-worker/FINISH` = `kit/submit.sh`.
2. Owner (once per package, before the model runs): `Reserve-HasmPackage.ps1 -Package <id> -ExpectBase <Cloud base>` reads `kit/tasks/<id>.base|.allowed|.executable` through `\\wsl.localhost\HASM-Worker\...` (Windows side), refuses a base that differs from Cloud's, converts the globs (`dir/*` or exact files only; protected paths and other forms refused) and writes the TRUSTED reservation `C:\HASM\broker\reservations\<id>.json` (branch `local/<id>`, base, allowed, executable, expiry 72 h, random fencing) plus the fencing token into the kit. The worker cannot widen its scope afterwards (test: tampered kit copy passes `submit.sh`, the broker refuses).
3. Worker: `/finish` in the console runs `submit.sh`: same scope checks as `finish.sh` (kit copy, protected set, binary policy), then bundle and `<name>.request.json` (written last, atomic) into `~/hasm-local/outbox` INSIDE the worker distro. No network, no credential, no Windows path (the HASM-Worker distro has automount and interop disabled, verified by the launcher's Verify-Isolation).
4. Broker (Windows, scheduled task, user context) polls that outbox through `\\wsl.localhost\HASM-Worker\home\<user>\hasm-local\outbox`: quarantine copy, hash, `git bundle verify`, fsck, per-commit validation (NUL check, protected set, scope, modes, caps, identity) AND, as a second layer, the shared `binary-policy.js` (never instead of the NUL check), replay and fast-forward checks, then `git push origin <sha>:refs/heads/local/<id>`, `ls-remote` confirmation, receipt, hash-chained redacted audit.
5. Cloud sees the branch with `git ls-remote origin 'refs/heads/local/*'`, re-checks scope at intake (authoritative), reviews and merges. Follow-up commits: owner reruns `Reserve-HasmPackage.ps1 ... -Renew` (new fencing; a consumed fencing is refused as replay).
The manual `/finish` export without `--auto-delivery` remains the fallback. `docs/local-worker/QUEUE.json` stays optional (`transition` reads it only if Cloud published it).

## 2. Technical prohibitions (what is enforced where)
| Prohibition | Broker (code, tested) | GitHub side (owner action, NOT VERIFIED) |
|---|---|---|
| push to `main` or any ref except `local/<id>` | one push call, refspec computed by `pushRefspec` (`<40hex>:refs/heads/local/<safe id>`), `task` = `main`/`../main`/`HEAD` has no reservation and is refused; static test: no second push call | ProtectMain (already active, section 4a) + ruleset R3 |
| force push | refspec never has `+`; non-fast-forward vs `ls-remote` refused | ruleset R2 `non_fast_forward` on `local/**` |
| delete a branch / tags | no delete path, no `--tags`; static test | ruleset R2 `deletion`, R4 tags |
| merge or touch PRs | the broker never calls a PR API (static test: no `api.github.com`/`gh` in broker-run/core); the App has NO pull_requests permission | App permission set (section 3) |
| out-of-scope or protected file | reservation allow-list from the kit at derive time, protected set (any depth), modes, symlinks, binary, caps | Cloud intake re-check |
| credential in the worker | none exists there; the helper is set only in the broker repository (test) | credential only on Windows (section 3) |

## 3. Credential (owner creates ONCE; NOT VERIFIED, cannot be done from the authoring machine)
Honest limit: a PAT of the owner can write everywhere the owner can write; only GitHub rulesets (section 4) bound it, and they cannot target one actor (rulesets apply to all actors except the bypass list). Therefore recommend a SEPARATE identity.
- Recommended: GitHub App `hasm-local-broker`, installed only on `salem2020s/hasm`, permissions: Repository `Contents: Read and write`, `Metadata: Read` (automatic), NOTHING else (no Pull requests, Workflows, Actions, Administration, Issues). Click path: Settings (profile) > Developer settings > GitHub Apps > New GitHub App; untick Webhook Active; set the permissions above; "Only on this account"; Create; then "Generate a private key" (a .pem downloads); then Install App > select repository `hasm` only. Note App ID (page header) and Installation ID (the number in the URL `.../settings/installations/<id>` of the installed app).
- Store the key on Windows only: move the .pem to `C:\HASM\broker\secrets\app.pem` and restrict it: `icacls C:\HASM\broker\secrets /inheritance:r /grant:r "$env:USERNAME:(OI)(CI)F"`; delete the download copy. Optionally wrap it with DPAPI (not implemented here). Create `C:\HASM\broker\app.json`: `{"appId": <id>, "installationId": <id>, "privateKeyPath": "C:\\HASM\\broker\\secrets\\app.pem", "repository": "hasm"}` (no secret in it). The broker (`-AppConfig`) mints a 1-hour installation token per git operation (`broker-app-credential.js`, restricted to `hasm` and `contents: write`); nothing is cached or logged. A leaked token lives at most 1 hour; a leaked key is revoked in the App settings.
- Simpler alternative (weaker): fine-grained PAT, repository `salem2020s/hasm` only, `Contents: Read and write` only (nothing else), expiry 90 days, stored by Git Credential Manager under a namespace used only by the broker: install with `-CredentialHelper manager`, then once `git -C C:\HASM\broker\broker.git config credential.namespace hasm-broker` (the broker repository is created by the first request; run `broker-run.js once` first). The first push opens the GCM sign-in once; paste the PAT only there. The PAT acts as the owner, so only the section 4 rulesets bound it (R3 cannot confine it): use the App if possible.

## 4. Rulesets (owner, Settings > Rules > Rulesets > New branch/tag ruleset)
a) Already enforced (read via REST 2026-12-14, V): `ProtectMain` (id 27403223), enforcement active, target `~DEFAULT_BRANCH`, rules `deletion`, `non_fast_forward`, `pull_request`, `required_status_checks`, bypass list EMPTY: nobody (owner, admin or any token) can push, force-push or delete `main`; changes need a PR with the required checks. This already makes a leaked broker token harmless for `main`.
b) R2 `protect-local` (branch, include `refs/heads/local/**`, enforcement Active, bypass list empty): rules `Restrict deletions`, `Block force pushes`. Effect: delivered branches can only fast-forward and never be deleted, for every actor including admins.
c) R3 `confine-broker` (branch, include `~ALL` branches, exclude `refs/heads/local/**`, enforcement Active): rules `Restrict creations` and `Restrict updates`; BYPASS list: the Claude Cloud App and your own admin role (Repository admin), NOT `hasm-local-broker`. Effect: the broker App can only create/update `local/**`; everyone on the bypass list keeps working as before. Achievable only with a SEPARATE App identity; with your personal PAT the PAT inherits your bypass (you are on the list) and R3 does not confine it. Check before saving that the identity Cloud uses to push `claude/*`, `feature/*` branches is on the bypass list, otherwise Cloud pushes break (rollback: set R3 to Disabled).
d) R4 `no-tags` (tag, include `~ALL`, enforcement Active, bypass owner/Cloud App): `Restrict creations`, `Restrict updates`, `Restrict deletions` (the broker never pushes tags).
Each ruleset is verified by the negative tests in `docs/LOCAL-WORKER-P0-VALIDATION.md` (P0-3 rows N1..N6); until they pass, treat the broker as "detect and quarantine" only.

## 5. Installation (owner, PowerShell 5.1, Windows)
Pins (SHA-256 of the files at the merge of `claude/finish-binary-policy` 32d78775 (binary-policy.js) into `claude/broker-single-worker`; other files unchanged since 9e04c516; recompute on the exact reviewed head, a different hash means STOP):
```
8445935e7d1c0a79a1663067968773aea15e64d7b51b887eef1d778cb100b113  Install-HasmBroker.ps1
bc916c80ed529dd5f9cf13e72d8e1d91369870a2a7b991caa28eb1b35b761650  Reserve-HasmPackage.ps1
119f02395105e6e0cb595e8cdbadcc0e6d4eaa64eb978c6c13528c32b33184ce  Test-HasmBroker.ps1
e8d2ffc708dbec0cbbb6ac9ec1e2d1850b18b26530cda0771800efc18377234c  broker-run.js
20a8b27aa19584c1b0a8a6782b5c9ceab5c4d3e85e47eddfab28cdb3224098b9  broker-core.js
c290a9c98d2fab3cb890068f191530b72a64035042ec80dcf096261eb8640df3  broker-reserve.js
57235c55c97cb92927c069fa55e8051d2defdc3f17e2315a51b38ba4be12aabe  broker-app-credential.js
0819b8e37483b13aa3ea312adeaef5984a52fcc05b6f7fd3591bb81f1343dfe8  binary-policy.js
783dfd57b3e4c47e7db55c52db53bc5ff3e3dfe5e805e7cfc15530aef214664a  submit.sh
a46ee9ae7c37cd8cd64fdaca1a39ae2fea5bc02e6f78cf36632239d6cd76cd8b  setup.sh
2f410c97e72c3ceb77f66301d97b945900e53bcbd58be461a985b6e31507285e  finish.sh
```
```powershell
# 0. verify the pins (run in the Windows repository checkout of the reviewed commit; every line must print True)
$d = 'C:\HASM\Repository\scripts\ops\local-worker'
$pins = @{ 'Install-HasmBroker.ps1'='8445935e7d1c0a79a1663067968773aea15e64d7b51b887eef1d778cb100b113'; 'Reserve-HasmPackage.ps1'='bc916c80ed529dd5f9cf13e72d8e1d91369870a2a7b991caa28eb1b35b761650'; 'Test-HasmBroker.ps1'='119f02395105e6e0cb595e8cdbadcc0e6d4eaa64eb978c6c13528c32b33184ce'; 'broker-run.js'='e8d2ffc708dbec0cbbb6ac9ec1e2d1850b18b26530cda0771800efc18377234c'; 'broker-core.js'='20a8b27aa19584c1b0a8a6782b5c9ceab5c4d3e85e47eddfab28cdb3224098b9'; 'broker-reserve.js'='c290a9c98d2fab3cb890068f191530b72a64035042ec80dcf096261eb8640df3'; 'broker-app-credential.js'='57235c55c97cb92927c069fa55e8051d2defdc3f17e2315a51b38ba4be12aabe'; 'binary-policy.js'='0819b8e37483b13aa3ea312adeaef5984a52fcc05b6f7fd3591bb81f1343dfe8' }
$pins.GetEnumerator() | ForEach-Object { '{0} {1}' -f $_.Key, ((Get-FileHash -LiteralPath (Join-Path $d $_.Key) -Algorithm SHA256).Hash.ToLower() -eq $_.Value) }
# CRLF note: if git autocrlf changed line endings the hashes differ; use a checkout with core.autocrlf=false.
# 1. self-test (no network, no credential): must print BROKER VALIDATION PASS
powershell -NoProfile -ExecutionPolicy Bypass -File "$d\Test-HasmBroker.ps1"
# 2. DRY RUN install (pushEnabled=false: verifies bundles, writes receipts, pushes nothing); outbox = the worker outbox through the WSL share
powershell -NoProfile -ExecutionPolicy Bypass -File "$d\Install-HasmBroker.ps1" -Remote https://github.com/salem2020s/hasm.git -Outbox '\\wsl.localhost\HASM-Worker\home\<linuxuser>\hasm-local\outbox' -AppConfig C:\HASM\broker\app.json
Start-ScheduledTask HASM-Broker
# 3. ENABLE push only after the owner authorization is recorded (docs/owner-requests/BROKER-AUTHORIZATIONS.md; AuthorizationRef = its id) and rulesets R2/R3 exist
powershell -NoProfile -ExecutionPolicy Bypass -File "$d\Install-HasmBroker.ps1" -Remote https://github.com/salem2020s/hasm.git -Outbox '\\wsl.localhost\HASM-Worker\home\<linuxuser>\hasm-local\outbox' -AppConfig C:\HASM\broker\app.json -EnablePush -AuthorizationRef <your-authorization-id>
Stop-ScheduledTask HASM-Broker; Start-ScheduledTask HASM-Broker
# 4. per package (after the launcher's setup.sh --auto-delivery, before the model runs)
powershell -NoProfile -ExecutionPolicy Bypass -File "$d\Reserve-HasmPackage.ps1" -Package <id> -ExpectBase <cloud base sha> -LinuxUser <linuxuser>
```
Owner checklist: [ ] GitHub App `hasm-local-broker` (Contents write only) created and installed on `hasm` only; [ ] private key in `C:\HASM\broker\secrets` (ACL), `app.json` written; [ ] rulesets R2, R3 (and R4) created; [ ] owner authorization recorded and its id in hand; [ ] pins verified; [ ] Test-HasmBroker PASS; [ ] dry-run installed and a throwaway delivery shows `dry-run` receipt; [ ] push enabled; [ ] launcher `setup.sh` call carries `--auto-delivery` (the only launcher change; the two launcher variants `lw-m13-launch`/`4a7141b1` each add the token to their `setup.sh --task ... __ALLOWED__` line).

## 6. Residual risks (stated)
Broker host is in the owner's trust domain. Reading the outbox over `\\wsl.localhost` from Windows node (symlink/`O_NOFOLLOW` semantics across the 9P share, mtime settling, UNC path handling) is NOT VERIFIED; the broker's `lstat` re-check and hash check still apply and the worker cannot execute anything on Windows. The worker could write a hostile bundle into its own outbox: all checks run on a quarantine copy. Cloud intake re-check remains authoritative; delivered branches are untrusted until reviewed. Tags are never pushed by the broker, R4 is defence in depth.
