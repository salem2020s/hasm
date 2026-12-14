# Local Worker Broker: design and threat model (B0)

Status: design only. Nothing here is activated. Everything not demonstrated is marked NOT VERIFIED. This document requests no credential and embeds none.
Source requirement: `docs/LOCAL-WORKER-ALLOCATION.md` sections 4 and 5, item 3 (Broker). Core library (B1): `scripts/ops/local-worker/broker-core.js`.

## 1. Requirements
R1 The worker (model-run code) holds no credential of any kind and has no network path to GitHub.
R2 A trusted Windows-side broker holds the push identity and is the only component that pushes.
R3 The broker pushes only to `refs/heads/local/**`: fast-forward only, no force, no deletes, no tags, no other refs.
R4 Every delivery is validated against the machine-verified reservation (allowed files, base SHA, branch) before any push.
R5 Every delivery arrives as a git bundle and is validated (integrity, size and count caps, protected paths, no submodules, symlinks or LFS).
R6 Every decision is written to an append-only, hash-chained, redacted audit log.
R7 After a validated delivery the broker moves automatically to the next Cloud-authorized package; if the broker is unavailable the manual `/finish` flow (`scripts/ops/local-worker/finish.sh`) stays the fallback.
R8 The broker never merges, approves, edits protected files or decides scope. Pushed work stays untrusted until Cloud review.

## 2. Trust boundaries
- Untrusted: worker (WSL distro or container, model-run code), its clone, its kit copy of scope, every bundle and commit message.
- Trusted (NOT VERIFIED on the owner machine): the broker process on the Windows side, its credential store, its copy of the reservation (obtained from Cloud/lead out of band, not from the worker).
- Channel: a one-way transfer directory (bundle file plus a request JSON). The worker can write there; the broker reads, copies into a private quarantine, and never executes anything from it.
- The scope of truth is the reservation held by the broker, never the `.local-worker` files in the clone.

## 3. Threat model
| Threat | Mitigation | Status |
|---|---|---|
| Worker steals credential | Credential never enters the worker domain | design; NOT VERIFIED |
| Bundle with extra refs or history rewriting | Accept only one ref `refs/heads/local/<task>`; base must be ancestor and equal the reserved base; linear history | core implemented |
| Out-of-scope or protected file change | Allow-list plus protected regex (mirrors `finish.sh` PROTECTED) | core implemented |
| Symlink, submodule (gitlink), LFS pointer, mode change, rename, delete | Rejected by descriptor validation | core implemented |
| Path tricks (`..`, absolute, backslash, control or Unicode-confusable chars, case variants of protected paths) | Strict path charset, case-insensitive protected match | core implemented |
| Oversized bundle or file flood (DoS) | Caps on bytes, files, per-file bytes, commits | core implemented |
| Force push, delete, ref other than local/** | Broker computes refspec itself; server ruleset as a second layer | refspec in core; ruleset NOT VERIFIED/owner |
| Replay of an old request | Request carries reservation id, fencing token and expiry; broker records consumed ids in the audit chain | core checks fields |
| Audit tampering | Hash chain with `verifyChain`; head hash also copied to Cloud handover | core implemented |
| Secret leakage in log | Redaction of tokens and URLs credentials before append | core implemented |
| Commit message used as authorization | Messages are data, never parsed for authority | by design |
| Compromised broker host | Out of scope; owner machine trust domain | accepted |

## 4. Server-side restrictions (second layer, owner action later)
Ruleset on `refs/heads/local/**`: block deletion, block non-fast-forward, restrict push to the broker identity, require no other ref patterns. The broker alone is not a security boundary without it (unauthorized pushes are only detected). NOT VERIFIED.

## 5. Scope validation
Input: reservation `{id, task, base_sha, branch, allowed[], executable[], expires, fencing}` plus a delivery descriptor `{branch, base, head, merges, authors[], bundleBytes, changes[{status, path, oldMode, newMode, size, binary}]}` (built locally from the bundle with `git`, no network). Rules: branch equals `local/<safe id>` and the reservation branch; base equals reserved base; no merges; author is the fixed identity; every change is `A` or `M`, mode 100644 (100755 only for reserved executables), path inside allowed (exact file or `dir/` prefix), outside the protected set, safe charset, binary/text decided by the shared `binary-policy.js` (allowed asset types only, everything else refused), size within caps; not expired.

## 6. Bundle validation
1. `git bundle verify` in a scratch clone with network disabled (broker shell step; NOT VERIFIED on Windows).
2. Bundle lists exactly one ref and prerequisites equal the reserved base.
3. Descriptor derived by `git diff-tree --raw -z --no-renames` for EVERY commit of `base..head` (parent..commit, not only the net diff), then checked by `validateDelivery`; a file added and later removed is therefore still judged (deletions are refused). The bundle is first unpacked into a throw-away repository and checked with `git fsck --strict` (git does not fsck bundle objects on fetch), then imported.
4. Caps (defaults, configurable): 20 MiB bundle, 200 files, 2 MiB per file, 200 commits.
5. Only after all pass does the broker fetch the bundle ref into its own repository and push `head:refs/heads/local/<task>` (no `+`).

## 7. Audit log format
JSON Lines, append-only. Each entry: `{seq, ts, event, task, reservation, detail, prev, hash}`, `hash = sha256(prev + canonical JSON of entry without hash)`, first `prev` is 64 zeros. Events: `request`, `validated`, `rejected`, `pushed`, `transition`, `finish-fallback`. Details are redacted (tokens, `user:pass@` URLs, `Authorization` lines). The chain head is reported to Cloud at each handover.

## 8. Transition and fallback
After `pushed`, the broker asks Cloud for the next authorized package (a signed or verified reservation file placed by the lead); it never selects work itself. Without a new package it idles. If the broker is down or a validation is unclear, the owner runs the manual `/finish` bundle export, and Cloud's intake re-check remains the authoritative scope gate.

## 9. Owner authorizations needed later (none requested or used now)
1. A dedicated GitHub identity or GitHub App for the broker, with its credential stored only in the Windows credential store (owner creates; never shared in chat or committed).
2. Repository ruleset on `refs/heads/local/**` (restrict push to that identity, block deletions and force pushes).
3. Permission for the broker to run on the owner machine and to read the transfer directory.
4. Activation of `local_workers_enabled` (separate, per `docs/LOCAL-SDK-QUEUE.md` section 12).
5. Any protected-file change this needs (for example workflow or ruleset docs) as one consolidated request.

## 10. Not verified
Windows execution, PowerShell wrapper, real `git bundle verify` under containment, credential handling, ruleset behaviour, GitHub App flow, the real Claude Agent SDK behaviour.

## 11. Implementation status (B2)
Implemented (credential-free, Linux-tested): `scripts/ops/local-worker/broker-run.js` (outbox poller `watch`, `once`, `verify-audit`; quarantine copy, sha256 and size check, `git bundle verify`, exactly-one-ref check, import into a private ref namespace with fsck, scope validation via `broker-core.js`, fast-forward check, push of `<sha>:refs/heads/local/<task>` only when `pushEnabled`, `ls-remote` confirmation, main-unchanged check, replay refusal, JSON receipts, hash-chained redacted audit, next package read from `origin/main:docs/local-worker/QUEUE.json` into `next-package.json`), worker-side `submit.sh`, Windows `Install-HasmBroker.ps1` and `Test-HasmBroker.ps1`, `validate-broker.sh`. Request format: `{version:1, task, reservation?, fencing, base, head, bundle, bundleSha256, bundleBytes}` written after the bundle. Owner authorizations: `docs/owner-requests/BROKER-AUTHORIZATIONS.md`. PowerShell scripts and `submit.sh` end-to-end are NOT VERIFIED (no pwsh here; submit.sh syntax-checked only).

## 12. Review 1 corrections (Opus findings, B0 fix round)
Per-commit validation (High); protected set extended to CODEOWNERS in any location, `.gitattributes`, `.gitmodules` (mirrored in `finish.sh` and `hasm_console_v07.py`); expiry fails closed; `loadConfig` rejects credentials in the remote URL and tolerates a UTF-8 BOM (the installer writes UTF-8 without BOM, NOT VERIFIED: no PowerShell here); audit head anchor (`audit.anchor`) plus receipts check detect truncation or deletion (an attacker who rewrites both log and anchor is not detected; the head is also reported to Cloud); wider redaction; bounded `O_NOFOLLOW` copy with size re-check after the copy; exact ref match in `ls-remote`; request base compared with the reservation; stale lock takeover by dead pid or age; transient failures (origin unreadable, push failed) are retried up to `maxAttempts` (default 5) instead of being marked done; quarantine copies of delivered requests are removed and rejected ones pruned after `quarantineDays` (default 14). Round-2 fixes: agent-instruction files (CLAUDE.md, CLAUDE.local.md, AGENTS.md, .claude) protected at any depth (three mirrors byte-identical, asserted by a test); fencing token recorded as consumed on the idempotent path; lock heartbeat plus verified atomic takeover and nonce-checked release; ls-remote errors make main state unknown (never "unchanged") and a failed confirmation after a push is retried; trailing dot/space, 8.3, ADS and backslash path forms refused; remote URLs with query/fragment, ext:: and file transports refused; commit and file caps applied incrementally and fsck bounded by a timeout. Still open (Low, documented carried prerequisite): bundle prerequisites are checked by ancestry of the reserved base (`merge-base --is-ancestor`), not by exact equality; the reserved-base compare, single-ref and per-commit checks bound the effect.
