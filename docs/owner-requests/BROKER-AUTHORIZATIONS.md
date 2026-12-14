# Owner request (ONE consolidated): authorize the Local Worker Broker delivery

Status: REQUEST ONLY. Nothing below is activated. No credential is requested, printed or embedded here or anywhere in the repository.
Purpose: Claude Local packages are delivered to GitHub automatically (no manual bundle export, hash check, import or push). Design: `docs/LOCAL-WORKER-BROKER-DESIGN.md`; code: `scripts/ops/local-worker/`.

## What the broker does and never does
Does: watch the worker outbox, verify the bundle and scope against a trusted reservation, push ONLY `refs/heads/local/<task>` (fast-forward, no force, no delete), confirm with `git ls-remote`, write a JSON receipt and a hash-chained redacted audit log.
Never: touch `main` or any non-`local/**` ref, push tags, approve or merge a PR, edit protected paths, run anything from a bundle, store or read a secret itself, or choose work (only a package that Cloud recorded in `docs/local-worker/QUEUE.json` on `origin/main`).

## Decisions requested
1. Identity that pushes (choose one): (a) your existing Windows Git credential helper / Git Credential Manager identity (zero new secrets; the broker then pushes as you, so the ruleset in item 2 is what limits it), or (b) a dedicated GitHub machine user or fine-grained token limited to this repository with Contents write, stored only in Windows Credential Manager (recommended: pushes are attributable and revocable). Either way the worker distro never receives it.
2. GitHub ruleset on `refs/heads/local/**` (recommended): block deletion and non-fast-forward; restrict pushes to the broker identity (needs (b)). Without it the broker is not a security boundary, unauthorized pushes are only detected.
3. Permission to run the broker (scheduled task, your user, hidden) reading `C:\HASM\transfer` and `C:\HASM\broker`.
4. `local_workers_enabled` stays separate (`docs/LOCAL-SDK-QUEUE.md` section 12).

## Commands you run once (PowerShell, Windows)
```
# 1. automated validation (no network, no credential): must print BROKER VALIDATION PASS
powershell -NoProfile -ExecutionPolicy Bypass -File C:\HASM\Repository\scripts\ops\local-worker\Test-HasmBroker.ps1
# 2. install in DRY RUN (verifies bundles, writes receipts, pushes nothing)
powershell -NoProfile -ExecutionPolicy Bypass -File C:\HASM\Repository\scripts\ops\local-worker\Install-HasmBroker.ps1 -Remote https://github.com/salem2020s/hasm.git
# 3. after authorizing items 1-2, enable delivery (reruns the same script; no secret in any argument)
powershell -NoProfile -ExecutionPolicy Bypass -File C:\HASM\Repository\scripts\ops\local-worker\Install-HasmBroker.ps1 -Remote https://github.com/salem2020s/hasm.git -EnablePush -AuthorizationRef <your authorization id>
```
First `git push` may open the Git Credential Manager sign-in once; sign in there, never in the repository or a chat.
Reservations: Cloud provides `C:\HASM\broker\reservations\<task>.json` (`id, task, base_sha, branch, allowed[], executable[], expires, fencing`) out of band; the worker's own scope copy is never trusted.

## Risks
Broker host is in the owner's trust domain (accepted). Without the ruleset a bug in the broker could push to another branch (the refspec is computed by the broker, hard-coded to `local/*`, and tested). Windows execution of the PowerShell scripts is NOT VERIFIED until you run item 1 above.

## How Cloud detects a delivery
`git ls-remote origin 'refs/heads/local/*'` shows the delivered tip; Cloud then fetches the branch, repeats the scope check at intake (authoritative) and reviews. The receipt (`<state>\receipts\*.delivered.json`) and the audit-chain head (`broker-run.js verify-audit`) are reported by the owner machine's broker for the handover; no note ref is pushed.
