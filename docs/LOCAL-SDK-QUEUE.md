# Local SDK delegated-worker queue and combined concurrency policy (PROPOSAL, 2026-12-12)

Status: PROPOSAL. Binding only after the owner approves the protected-file text (CLAUDE.md / docs/SESSION-ROTATION.md) listed in section 6. Until then the Local SDK
receives no task from this queue. Cloud never depends on it.

## 1. Roles
- Claude Cloud = permanent primary technical lead; sole canonical lock owner (`session-lock.sh`) while ACTIVE; owns planning, reservations, integration, independent reviews, hosted CI, merges, owner packages, accounting decisions, handover.
- Local SDK = OPTIONAL subordinate worker. It never acquires, transfers or duplicates the lead lock and never impersonates a Cloud session id. It has a worker id `local-sdk-<n>` that appears only in this queue.
- Codex = UI/UX implementation and review per `docs/COORDINATION.md`; unchanged.

## 2. Combined concurrency policy (proposal)
- Cloud: at most 5 agents including the lead (unchanged; the Local SDK is NOT counted in it and does not raise it).
- Local SDK: configurable limit `local_agent_limit` (2 active development agents, owner-approved 2026-12-12; hard ceiling 4 only with a further explicit owner approval AND recorded resource validation: CPU, RAM, disk, PostgreSQL capacity). The value lives in the registry header of this file (section 8); a worker reads it at start and never exceeds it. No nested delegation. PostgreSQL capacity and heavy builds follow section 10 (this replaces the earlier single-PostgreSQL-slot restriction). Local workers are NOT ACTIVATED yet; no task below may be started.
- Codex: unchanged (not counted in the Cloud limit).
- Project-wide cap: 5 Cloud + 2 Local + Codex sessions as registered in COORDINATION.md. Any change needs the owner.
- Never two writers on one branch/worktree/file reservation; Cloud assigns, Local never self-assigns outside its queue row.

## 3. Task states
AVAILABLE, RESERVED (claimed, not started), IN_PROGRESS, REVIEW_REQUIRED, COMPLETED, PAUSED, BLOCKED.
Transitions: only Cloud sets AVAILABLE/RESERVED/COMPLETED/BLOCKED; the worker sets IN_PROGRESS, REVIEW_REQUIRED, PAUSED via its checkpoint row.

## 4. Task record (one row per task; the register is this file's table, mirrored by a GitHub issue labelled `track:local-sdk`)
| Field | Meaning |
|---|---|
| ID | LS-nnn |
| Priority | P0-P3 |
| Scope / allowed files | explicit glob list; anything else is forbidden |
| Reservation | files/components/migration numbers/ports/CPU-RAM budget; must not overlap COORDINATION.md |
| Dependencies | task or PR ids |
| Base SHA | exact origin/main (or batch) commit; worker starts only on it |
| Branch / worktree | `local/LS-nnn-<slug>`, non-PR branch, one writer |
| Expected tests | named test projects/filters; PG tests in bounded shards |
| Checkpoint | last pushed head + UTC time; mandatory at least every 30 min |
| Status | state above |
| Acceptance | measurable conditions + required evidence (test output, TRX counts) |

## 5. Safety rules
- Checkpoint: push to the assigned branch at least every 30 min, record head+time in the row. A row with no checkpoint for 60 min is STALE.
- Pause/reclaim: Cloud reclaims only after (a) confirmed worker shutdown or 60 min stale, (b) remote head verified, (c) reservation released in the register, (d) no active writer (branch push time unchanged for 10 min). Reclaimed work continues from the pushed head; nothing is rewritten.
- No merge authority, no PR to main, no edits to protected files (CLAUDE.md, `.github/**`, `tools/verify/**`), no SQL/migration activation, no accounting decision, no project-wide coordination edits. Results are reviewed by a separate Cloud/Codex reviewer on the FULL diff and go through hosted CI and the unchanged merge gates.
- Local results never replace hosted CI; unreproducible checks are listed, never claimed.
- Cloud never waits for the worker; abandoned tasks return to AVAILABLE.

## 6. Protected-file text needed (owner approval request, to be consolidated)
1. CLAUDE.md: replace the local-lead references with the three-role model above; state Local SDK is subordinate and outside the agent cap.
2. docs/SESSION-ROTATION.md: lock stays Cloud-only; worker registration only through this queue.
3. docs/CLAUDE-OPERATIONS-REFERENCE.md: pointer to this file.

## 7. First candidates for delegation (independent, bounded, none started)
| Candidate | Why independent |
|---|---|
| LS-001 Batch 8 Lows L-1/L-2 doc fixes (PHASE-NOTIFICATION-CENTER s12, PROGRESS-REPORTING-PROCEDURE s6) | docs only |
| LS-002 Batch 8 L-6: cheque endpoints validate params before permission (code + test) | one endpoint file, small test |
| LS-003 Batch 8 L-5/L-8 activation gates in PHASE tracker rows | docs only |
| LS-004 Local PG sharded validation harness runs of batches (bounded shards, TRX per shard) | tooling, outside product code |
| LS-005 Flaky `workspace-regions.spec.ts:72` diagnosis | frontend test only; needs Codex reservation check |

## 8. Delegation authorization mechanism (design; inactive until the owner activates workers)
Registry header (edited only by Cloud): `local_agent_limit: 2` | `local_workers_enabled: false` | `ceiling: 4 (owner approval + resource validation)`.
1. Identity: a worker id `local-sdk-<n>`; it never uses the lock's session id and never calls acquire/drain/ready/recover. `verify-owner` stays Cloud-only; a worker's push permission comes from its queue row, not from the lock.
2. Authorization: a task becomes RESERVED only when Cloud writes the full row (section 4) on the queue issue (label `track:local-sdk`) AFTER `verify-owner --for assign`. The row is the authority: branch, allowed files, base SHA, reservation, expected tests, deadline.
3. Claim: the worker comments `[LOCAL-SYNC] state=IN_PROGRESS task=LS-nnn worker=local-sdk-n base=<sha> branch=<b>`; Cloud accepts it only if the row is RESERVED, the base SHA equals the row and no other writer exists.
4. Scope guard: Cloud rejects (and does not review or merge) any pushed diff that touches a file outside the allowed list, a protected file, a migration, `.github/**`, `tools/verify/**`, or coordination documents.
5. Checkpoint comment every 30 minutes with head SHA; Cloud verifies via REST that the remote head matches.
6. Completion: worker posts `[LOCAL-SYNC] state=REVIEW_REQUIRED head=<sha>`; Cloud commissions the independent full-diff review; a worker never reviews its own work. Cloud may fold the branch into a batch PR.
7. Reclaim: section 5 conditions; only then AVAILABLE again.
8. Resource reservation: a task names CPU/RAM/disk share and how many PostgreSQL workers (0 to `maximum_pg_capacity`=3, default 2) and whether the heavy-build slot it needs.

## 9. (superseded by section 14) Exact protected-file changes proposed
No protected file is edited by this proposal. Proposed text, to be applied only after the owner's recorded instruction:
- `CLAUDE.md`, new section "Cloud lead and optional Local SDK worker (owner 2026-12-12)": (a) Claude Cloud is the sole canonical lead-lock owner while active; (b) the Local SDK is an optional subordinate worker acting only through `docs/LOCAL-SDK-QUEUE.md` tasks, with no merge authority, no protected-file, accounting-decision, SQL-activation or coordination-document authority and no re-delegation; (c) its concurrency is `local_agent_limit` (initial 2, ceiling 4 by owner approval) and is outside the five-agent Cloud limit; (d) Cloud never waits for it; (e) every earlier sentence that makes a local lead a lead (hand-over to a "local lead") is superseded.
- `docs/SESSION-ROTATION.md`: add one paragraph: the lock is Cloud-only; workers register only through the queue; a local session must never run acquire/ready.
- `docs/CLAUDE-OPERATIONS-REFERENCE.md`: pointer to this document and the claim/reclaim comment formats.
Impact: CLAUDE.md and the two docs are on the never-self-merged list, so the PR needs the owner's explicit merge instruction. No effect on CI gates, tests, migrations or runtime. If not approved, the queue stays a proposal and workers stay disabled.

## 10. Local resource policy (owner-approved 2026-12-12; replaces the single-PostgreSQL-slot restriction)
Basis (owner benchmark, commit 9c9b876d): 68/68 test executions passed, 0 failed, 0 skipped; WSL 8 logical CPUs, 16 GB RAM, 4 GB swap; native PostgreSQL 16.16; the existing `scripts/test-pg/run-isolated.sh` harness gives isolated on-demand workers. Two workers ran the same 26 tests in 24.39 s, three workers in 26.17 s (no gain from the third).
- PostgreSQL workers: zero idle workers (a cluster exists only while a job runs); default capacity 2; hard maximum 3. These map to `HASM_ISO_WORKERS` (the harness already caps it at 3).
- Admission control: a new PostgreSQL job (or a scale-out from 2 to 3) is admitted only while sustained CPU is below 65 percent AND at least 4 GiB WSL RAM is available AND the Windows host has sufficient free CPU/RAM/disk. Above sustained 85 percent CPU or under memory/disk pressure no NEW job is admitted; active tests are never terminated by the admission control. "Sustained" = the measurement window is fixed in the worker config (initial proposal: 2 consecutive samples 30 s apart) and the samples are logged.
- Heavy builds (dotnet build/publish, npm ci/build, tauri/cargo) are serialized across Windows and WSL by exactly ONE authoritative lock domain: the production Windows named mutex `Global\HASM-BuildLock-v1` (the owner's tested cross-OS mutex; WSL reaches it through a hash-pinned adapter). There is no flock lock, no lock-file mirror and no second domain; the old kit probe `Global\HASM-BuildLock-v1-Probe` is evidence only. At most one heavy build at a time (`maximum_heavy_builds`=1).
- Agent caps: Cloud 5 including the lead; Local SDK 2 active development agents (outside the Cloud cap, ceiling 4 only by a further owner approval); Codex unchanged. A reviewer or tool run counts as an agent while it runs.
- Cost: the fixed application API budget cap for the Local SDK is removed; cost reporting stays mandatory (each checkpoint comment reports cumulative tokens/cost of the task; Cloud records it in the queue row).
- Privileges: local agents get NO unrestricted root. The `unshare --net` harness needs privilege; it is exposed to workers only through a fixed wrapper (sudoers entry or a capability-restricted helper) that accepts an allow-listed worktree path under the worker's task directory and runs only `scripts/test-pg/run-isolated.sh`; the wrapper rejects other paths/arguments. Workers request admission only through an unprivileged broker interface; root-side steps run only from the root-owned wrapper with a root-owned, hash-pinned configuration (see docs/LOCAL-SDK-EXECUTION-DESIGN.md). Dependency restore runs unprivileged with only the network access it needs; build and test run in a private namespace without external network.

## 11. Machine-verifiable delegation contract
A reservation is one JSON document, written by Cloud only, stored as a GitHub issue comment on the queue issue (label `track:local-sdk`) and mirrored at `docs/local-sdk/reservations/<reservation_id>.json` on the branch `local-sdk-coordination` (an orphan branch like the lock branch; never on main). A worker acts only if `scripts/ops/local-sdk-verify.js` (to be written, non-protected, with tests) validates the document and the live GitHub state.
```json
{
  "schema": "hasm-local-sdk-reservation/1",
  "reservation_id": "RSV-<utc yyyymmddThhmmssZ>-<4 hex>",
  "task_id": "LS-001",
  "issued_by": "cloud-lead:<lock session id>",
  "lock_seq": 17,
  "worker_id": "local-sdk-1",
  "fencing_token": 1,
  "base_sha": "<40 hex, exact origin/main or batch commit>",
  "branch": "local/LS-001-<slug>",
  "worktree": "<path under the worker task directory>",
  "allowed_files": ["glob", "..."],
  "forbidden": ["protected files", "migrations", ".github/**", "tools/verify/**", "CLAUDE.md", "docs/COORDINATION.md", "docs/INTEGRATION-STATUS.md"],
  "expected_tests": ["filter or shard ids"],
  "resources": {"cpu_share": 2, "ram_gib": 4, "disk_gib": 10, "pg_workers": 0, "heavy_build_slot": false},
  "issued_at": "UTC", "claim_deadline": "UTC", "expires_at": "UTC",
  "checkpoint_interval_min": 30, "stale_after_min": 60,
  "acceptance": ["measurable conditions"],
  "status": "RESERVED"
}
```
Rules (all machine-checked by the verifier before every push and before Cloud accepts a branch):
1. Identity and authority: `issued_by` and `lock_seq` must equal the current lock owner and sequence (`session-lock.sh status`); a reservation from an earlier lock sequence is void unless Cloud re-issues it. The worker never reads or writes the lock.
2. Claim acknowledgement: the worker posts `[LOCAL-SYNC] claim reservation_id=<id> fencing_token=<n> base_sha=<sha> worker_id=<id>` before `claim_deadline`; Cloud sets IN_PROGRESS only if every field matches and no other reservation holds the same branch/files/resources. No claim by the deadline: the reservation lapses to AVAILABLE.
3. Base: the first commit's parent chain must contain `base_sha`; no work starts on another base.
4. Allowed files: `git diff --name-only base_sha..HEAD` must match `allowed_files` and no `forbidden` pattern; any other path voids the checkpoint.
5. Fencing: every worker commit carries the trailer `Local-SDK-Fence: <reservation_id>:<fencing_token>` and every checkpoint comment repeats it. Cloud increments `fencing_token` whenever it pauses, reclaims or re-issues; the verifier rejects any commit/comment whose token is lower than the current one (stale worker). The branch is pushed only by that worker id; Cloud never pushes it while the status is IN_PROGRESS.
6. Expiry: after `expires_at` the reservation is void; pushes after expiry are quarantined (not reviewed, not merged). Extension is a new reservation with a higher token.
7. Checkpoints: a comment `[LOCAL-SYNC] checkpoint reservation_id head=<sha> time=<UTC> tests=<summary> cost=<tokens/cost> resources=<used>` at least every `checkpoint_interval_min`; the head must equal the remote branch head (REST). A missed checkpoint beyond `stale_after_min` marks the row STALE.
8. Pause: Cloud (or the worker on shutdown) posts `[LOCAL-SYNC] paused`, the worker pushes its last checkpoint, releases PostgreSQL workers and locks, and the status becomes PAUSED. Resume needs a new claim with the new fencing token.
9. Reclaim: allowed only when (a) the worker confirmed shutdown or the row is STALE for `stale_after_min`, (b) the remote head equals the last checkpoint head or Cloud has fetched it, (c) resources are released (no `run-isolated` PID for that worktree, lock files free), (d) no push to the branch for 10 minutes. Cloud then bumps `fencing_token`, sets AVAILABLE or re-issues, and continues from the pushed head; history is never rewritten.
10. Resources: the worker reserves resources through the admission control of section 10 using the numbers in the reservation; exceeding them or running a non-reserved heavy job is a violation (task paused).
11. Completion: `[LOCAL-SYNC] review-required head=<sha>`; Cloud commissions the independent full-diff review; the worker never reviews or merges its own work and never opens a PR to main.
12. Activation: `local_workers_enabled` stays `false` until section 12 is validated and the owner records the activation.

## 12. Validation required before activation (all must be recorded; nothing here is claimed done)
a. Verifier script and tests written and independently reviewed; fencing/expiry/stale-worker negative tests pass.
b. Wrapper for the PostgreSQL harness validated without general root; admission control tested at the 65/85 percent thresholds and the 4 GiB RAM rule.
c. Heavy-build cross-OS lock validated.
d. A dry-run task (LS-001 below, read-only validation) executed under a real reservation with the contract end to end.
e. Owner records activation.

## 13. First delegation candidate
LS-001 as originally listed (Batch 8 doc Lows) is NO LONGER AVAILABLE: Cloud already completed it (batch/8-local c79dc176). Replacement LS-001 (independent, bounded, read-only on the product code, not started, not assigned):
| Field | Value |
|---|---|
| ID / priority | LS-001 / P1 |
| Goal | Run the local PostgreSQL validation of the exact head of `batch/8-9-integrated` in bounded observable shards (2 workers, TRX per shard, registry check with `tools/verify/pg-trx-check.js`) and report per-class results; classify every failure with evidence as product regression vs environment (rerun the failing test alone and on main) |
| Base SHA | exact head of `batch/8-9-integrated` at issue time |
| Branch / allowed files | `local/LS-001-pg-validation`; only `docs/evidence/ls-001/**` (result summaries, no secrets, no databases) |
| Reservation | pg_workers 2, ram 6 GiB, no heavy build slot after the one build |
| Expected tests | the full PostgreSQL suite (3166 registry tests, 545 classes), registry equality |
| Acceptance | TRX per shard attached, registry match, failures classified with evidence, no code edits |
Status: AVAILABLE only when local workers are enabled; until then Cloud runs the same validation itself (section 14).

## 14. Exact protected-file changes (replaces the section 9 text; NOT applied, owner approval required)
No protected file is edited by this proposal. After the owner records approval, ONE PR (merge only on the owner's explicit instruction) changes:
1. `CLAUDE.md`: append a new section titled "Cloud lead, optional Local SDK worker and local execution policy (owner 2026-12-12)" with: (a) Claude Cloud is the permanent primary technical lead and sole canonical lead-lock owner while active; (b) the Local SDK is an optional subordinate worker acting only on reservations of `docs/LOCAL-SDK-QUEUE.md` section 11, with no merge authority, no protected-file, accounting-decision, SQL-activation or coordination-document authority, no re-delegation and no unrestricted root; (c) concurrency: Cloud five including the lead, Local SDK two active agents outside that cap (ceiling four only by a further owner approval), Codex unchanged; (d) the local resource policy of section 10 (PostgreSQL workers 0 idle / default 2 / maximum 3; admission 65 percent and 85 percent CPU, 4 GiB RAM; serialized heavy builds); (e) the fixed application API budget for the Local SDK is removed, cost reporting stays; (f) `local_workers_enabled` is false until section 12 is validated and the owner records activation; (g) earlier wording that treats a local session as a lead is superseded; Cloud never waits for the Local SDK.
2. `docs/SESSION-ROTATION.md`: add a paragraph: the lock is Cloud-only; a local session never runs acquire/heartbeat/drain/ready/recover and never impersonates a Cloud session id; workers exist only through section 11 reservations.
3. `docs/CLAUDE-OPERATIONS-REFERENCE.md`: add a section "Local SDK delegation" pointing to docs/LOCAL-SDK-QUEUE.md sections 10 to 12 and quoting the claim/checkpoint/pause/reclaim comment formats.
4. `docs/LOCAL-CI-PARITY.md` and `scripts/test-pg/run-isolated.sh` are not protected; they may be updated by normal PRs (HASM_ISO_WORKERS default 2 and the admission control are implementation work, not part of this approval).
Impact: CLAUDE.md and the two operations documents are on the never-self-merged list; no CI gate, test count, migration, accounting rule or runtime behaviour changes; no `.github/**` or `tools/verify/**` file is touched. If not approved, the queue stays a proposal and no worker is enabled.
