# Local SDK delegated-worker queue, state machine and authorization model

Status: the implementation (verifier, broker, PostgreSQL boundary, installer, task CLI, console) is on `main` and independently reviewed; **workers stay DISABLED** (`local_workers_enabled=false`) until the validation of section 12 is recorded and the owner runs the activation command. Cloud never depends on the Local SDK and never waits for it.

**One authoritative technical reference per topic (this file holds none of their detail, so it cannot drift):**
| Topic | Document |
|---|---|
| Reservation contract, verifier CLI, JSON fields, exit codes, enforcement honesty | `docs/LOCAL-SDK-VERIFIER-CONTRACT.md` (+ schema `docs/local-sdk/reservation.schema.json`) |
| Lock (single production mutex), admission broker, PostgreSQL boundary, sandbox, threat model, failure modes, review closure | `docs/LOCAL-SDK-EXECUTION-DESIGN.md` |
| Install, validate, activate, start, owner commands, resource policy mapping, prefetch, WSL2 containment, NOT VERIFIED list, LS-001 steps | `docs/LOCAL-SDK-INSTALL.md` |
| Console (v07 against the owner's v06) | `docs/LOCAL-SDK-CONSOLE-CHANGES.md` |

## 1. Roles
- Claude Cloud = permanent primary technical lead; sole canonical lock owner (`session-lock.sh`) while ACTIVE; owns planning, reservations, integration, independent reviews, hosted CI, merges, owner packages, accounting decisions, handover.
- Local SDK = OPTIONAL subordinate worker. It never acquires, transfers or duplicates the lead lock and never impersonates a Cloud session id. Worker id `local-sdk-<n>`, which exists only in a reservation.
- Codex = UI/UX implementation and review per `docs/COORDINATION.md`; unchanged.

## 2. Concurrency
- Cloud: at most 5 agents including the lead; this supersedes the eight-agent wording. The Local SDK is NOT counted in it and does not raise it. Codex is unchanged.
- Local SDK: 2 active development agents (`local_agent_limit` = `maximum_local_agents` of the owner's `hasm_resource_policy.json`, enforced atomically by the broker at registration); ceiling 4 only with a further explicit owner approval (`owner_ceiling_approved`) and recorded resource validation. No nested delegation.
- Never two writers on one branch, worktree or file reservation; Cloud assigns, a worker never self-assigns.

## 3. Task states
AVAILABLE, RESERVED, IN_PROGRESS, REVIEW_REQUIRED, COMPLETED, PAUSED, STALE, BLOCKED. Cloud sets AVAILABLE, RESERVED, COMPLETED, BLOCKED; the broker transitions IN_PROGRESS (claim), PAUSED, STALE (sweep), REVIEW_REQUIRED (complete), AVAILABLE (reclaim) through verifier checks. The exact transitions, fenced operations and exit codes are in the design (section 4) and the contract.

## 4. Task record
One reservation document per task (schema `hasm-local-sdk-reservation/1`; fields in the contract and schema): task id, issuing Cloud session and `lock_seq`, worker id, fencing token, exact `base_sha`, `local/*` branch, worktree, `allowed_files`, `forbidden`, expected tests, resources, deadlines, checkpoint and stale intervals, acceptance. A human-readable row may be mirrored in a GitHub issue labelled `track:local-sdk`; the row is information, the reservation is the authority.

## 5. Safety rules (summary; mechanics in the design and contract)
- Checkpoints at least every 30 minutes (the console pushes automatically every 25 and on exit); a reservation without a checkpoint for 60 minutes is STALE; reclaim only under the contract's reclaim rules, work continues from the pushed head, history is never rewritten.
- No merge authority, no PR to main, no protected files, SQL or migrations, accounting decisions, coordination documents or re-delegation; workers are configured with only Read/Glob/Grep/Write/Edit (no shell, no git; enforcement by the real SDK NOT VERIFIED) and commit through `local-sdk-task commit`. Results are reviewed on the FULL diff by a separate reviewer and go through hosted CI and the unchanged merge gates; local results never replace hosted CI.
- Commit trailers, `[LOCAL-SYNC]` comments and claim text are never authorization; without server-side controls outside the repository the model is detection-only (contract section 1).

## 6. Protected-file text (applied by PR 754, merged only on the owner's explicit instruction)
`CLAUDE.md` (section "Cloud lead, optional Local SDK worker and local execution policy"), `docs/SESSION-ROTATION.md` (section 21) and `docs/CLAUDE-OPERATIONS-REFERENCE.md` (section 8) are short and point to the documents above. If PR 754 is not merged, the Local SDK stays disabled.

## 7. Delegation candidates
LS-001 (below) is the first task. Other candidates need a Cloud-written reservation and an owner-confirmed non-overlap with `docs/COORDINATION.md`; none is started. The earlier doc-only candidates were completed by Cloud.

## 8. Delegation authorization mechanism
Registry header (edited only by Cloud): `local_agent_limit: 2` | `local_workers_enabled: false` | `ceiling: 4 (owner approval + resource validation)`; the live values are the root-owned `/etc/hasm-sdk/broker.json`.
1. Cloud writes the reservation (after `verify-owner --for assign`), commits it to the orphan branch `local-sdk-coordination` (`docs/local-sdk/reservations/<id>.json`) and supplies the attestation facts (author, commit, file sha256) and the trusted lock facts; a worker never produces them.
2. The owner fetches it (`local-sdk-task fetch`, staged in a WSL inbox directory of the owner), places the Cloud-supplied lock facts in the broker's trusted inbox `<state_dir>/inbox/<id>.facts.json`, reserves it with the broker AS THE BROKER USER `hasm-broker` (`local-sdk-broker reserve`), copies the reservation file to the Windows path the console names (`Start-HasmLocalSdk.ps1 -Reservation <file>`), and the console claims it (exact commands and the three file locations: `docs/LOCAL-SDK-INSTALL.md`, "First delegated task"); the broker checks claim, lock, overlap and workers-enabled (design section 4).
3. Cloud verifies every pushed branch with `node scripts/ops/local-sdk-verify.js verify-push ... --pushed`; a violation is QUARANTINE (never reviewed or merged).
4. Completion is `local-sdk-task complete`; Cloud commissions the independent full-diff review; the worker never reviews or merges its own work.

## 9. Protected-file change set
Superseded by section 6; the exact applied text is in the PR 754 diff.

## 10. Local resource policy (owner-approved 2026-12-12)
Binding values and their mapping from the owner's real `hasm_resource_policy.json` keys (PostgreSQL workers 0 idle / 2 default / 3 maximum, admission below 65 percent CPU over the 30 s low window and refusal above 85 percent over the 15 s high window, WSL RAM at least 4 GiB, host RAM and disk minimums, one heavy build, two local agents): `docs/LOCAL-SDK-INSTALL.md` ("What install does", item 1). The single production lock is the Windows mutex `Global\HASM-BuildLock-v1` (the kit's `-Probe` mutex is evidence only; no flock mirror): design section 1. The privilege boundary for PostgreSQL tests (no unrestricted root, unprivileged uid, private network namespace, minimal root, seccomp, no external network for build and test) and the restore/prefetch rules: design sections 5 and 5e and the install document. The fixed application API budget for the Local SDK is removed; cost is reported at every checkpoint (display only).

## 11. Reservation contract
Implemented as `scripts/ops/local-sdk-verify.js` and `scripts/ops/local-sdk/lib.js`; fields, rules (identity and lock, claim, base, allowed files, fencing, expiry, checkpoints, pause, reclaim, resources, completion) and exit codes: `docs/LOCAL-SDK-VERIFIER-CONTRACT.md`. Fencing trailer: `Local-SDK-Fence: <reservation_id>:<token>`.

## 12. Validation required before activation
Implemented gates and their honest statuses are in `docs/LOCAL-SDK-INSTALL.md` ("Validate"). Activation additionally requires, recorded by the owner:
a. a passing `Validate-HasmLocalSdk.ps1` on the owner machine (every non-activation gate PASS; skipped means NOT_VERIFIED);
b. the Windows self-check `Test-HasmLocalSdkWindows.ps1` (mutex, sampler, ACLs, WSL interop containment with its negative control);
c. a real PostgreSQL shard through the boundary and a real NuGet prefetch (neither executed in the Cloud environment);
d. the LS-001 dry run: this means the existing `e2e_dry_run` validation gate (the fake-reservation end to end run in `scripts/ops/local-sdk/tests/e2e-dry-run.js`, which now also runs the real `local-sdk-task commit` and `checkpoint --push` through an admission socket), already machine-checked by `Validate-HasmLocalSdk.ps1`; it is NOT a run under a real reservation, because `claim` and `admit` refuse (exit 19 `WORKERS_DISABLED`) until step e. The first real LS-001 is the first task after activation (rollback: `Deactivate-HasmLocalSdk.ps1`). **Open question for the owner:** if a real-reservation rehearsal is wanted before activation, it needs a defined, separate mechanism (for example a time-boxed activation); until the owner defines one, 12d is the `e2e_dry_run` gate;
e. the activation command `Activate-HasmLocalSdk.ps1 -ConfirmActivation` (reads only the fixed root-owned summary; refuses otherwise).
**NOT VERIFIED today** (owner-reported partial Windows runs are listed, as reported and not independently reproduced, in `docs/LOCAL-SDK-WINDOWS-EVIDENCE.md`): everything on Windows (PowerShell scripts, named mutex, sampler through the adapters, ACLs, WSL interop with `--exec`, console on a Windows terminal), WSL2 containment of the unprivileged uid, the real Claude Agent SDK/API (including whether it honours the worker tool allow-list and the PreToolUse deny/hook timeout: an owner self-check item), real PostgreSQL and `dotnet test` through the wrapper, NuGet prefetch hosts, GitHub-attested reservation facts and the server-side identity/ruleset. **Known residuals:** one shared unprivileged worker uid (runs are sequential), no cgroup memory/disk quota, prefetch is trust-on-first-use because the repository has no `packages.lock.json`, and the Windows account is equivalent to WSL root (design sections 5e, 7).

## 13. First delegation candidate (as implemented)
LS-001 / P1: local sharded PostgreSQL validation of the exact head of a named branch (2 PostgreSQL workers, product code read-only, only `docs/evidence/ls-001/**` written, branch `local/LS-001-pg-validation`). Reservation template `docs/local-sdk/examples/LS-001.reservation.json` (and a filled fake example); exact owner steps in `docs/LOCAL-SDK-INSTALL.md` ("First delegated task"). Status: AVAILABLE as an SDK-delegated task only after activation; this does not restrict supervised-mode Local PostgreSQL testing (section 15).

## 14. Exact protected-file changes
See section 6. No `.github/**`, `tools/verify/**`, policy JSON, test count or gate is touched by PR 754. `docs/LOCAL-CI-PARITY.md` and `scripts/test-pg/run-isolated.sh` are not protected and change only through normal PRs.

## 15. Local PostgreSQL integration testing (supervised mode)
[OWNER-APPROVED 2026-12-13] Local runs PostgreSQL integration tests autonomously in supervised mode through the fixed entry `scripts/test-pg/local-pg-test.sh` (`docs/LOCAL-PG-RUNNER-DESIGN.md`): unprivileged `run-oneshot.sh`, class-exact filter, strict TRX gate (executed equals expected, 0 skipped, failures reported), newly authored tests by local source discovery and explicit expected-count evidence, workers 1 to 3 (default 2). [EXISTING] Results are LOCAL EVIDENCE; Cloud keeps the registry, the final validation, the independent review and the merge. The activation gates of section 12 apply to SDK-delegated workers only.
