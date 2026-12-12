# Local SDK delegated-worker queue and combined concurrency policy (PROPOSAL, 2026-12-12)

Status: PROPOSAL. Binding only after the owner approves the protected-file text (CLAUDE.md / docs/SESSION-ROTATION.md) listed in section 6. Until then the Local SDK
receives no task from this queue. Cloud never depends on it.

## 1. Roles
- Claude Cloud = permanent primary technical lead; sole canonical lock owner (`session-lock.sh`) while ACTIVE; owns planning, reservations, integration, independent reviews, hosted CI, merges, owner packages, accounting decisions, handover.
- Local SDK = OPTIONAL subordinate worker. It never acquires, transfers or duplicates the lead lock and never impersonates a Cloud session id. It has a worker id `local-sdk-<n>` that appears only in this queue.
- Codex = UI/UX implementation and review per `docs/COORDINATION.md`; unchanged.

## 2. Combined concurrency policy (proposal)
- Cloud: at most 5 agents including the lead (unchanged; the Local SDK is NOT counted in it and does not raise it).
- Local SDK: configurable limit `local_agent_limit` (initial value 2, owner-approved in principle 2026-12-12; hard ceiling 4 only with explicit owner approval AND recorded resource validation: CPU, RAM, disk, PostgreSQL capacity). The value lives in the registry header of this file (section 8); a worker reads it at start and never exceeds it. No nested delegation. Heavy PostgreSQL runs on its machine are serialized (one lock). Local workers are NOT ACTIVATED yet; no task below may be started.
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
8. Resource reservation: a task names CPU/RAM/disk share and whether it needs the single local PostgreSQL slot.

## 9. Exact protected-file changes proposed (for OWNER review; none applied)
No protected file is edited by this proposal. Proposed text, to be applied only after the owner's recorded instruction:
- `CLAUDE.md`, new section "Cloud lead and optional Local SDK worker (owner 2026-12-12)": (a) Claude Cloud is the sole canonical lead-lock owner while active; (b) the Local SDK is an optional subordinate worker acting only through `docs/LOCAL-SDK-QUEUE.md` tasks, with no merge authority, no protected-file, accounting-decision, SQL-activation or coordination-document authority and no re-delegation; (c) its concurrency is `local_agent_limit` (initial 2, ceiling 4 by owner approval) and is outside the five-agent Cloud limit; (d) Cloud never waits for it; (e) every earlier sentence that makes a local lead a lead (hand-over to a "local lead") is superseded.
- `docs/SESSION-ROTATION.md`: add one paragraph: the lock is Cloud-only; workers register only through the queue; a local session must never run acquire/ready.
- `docs/CLAUDE-OPERATIONS-REFERENCE.md`: pointer to this document and the claim/reclaim comment formats.
Impact: CLAUDE.md and the two docs are on the never-self-merged list, so the PR needs the owner's explicit merge instruction. No effect on CI gates, tests, migrations or runtime. If not approved, the queue stays a proposal and workers stay disabled.
