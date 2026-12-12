# Local SDK delegated-worker queue and combined concurrency policy (PROPOSAL, 2026-12-12)

Status: PROPOSAL. Binding only after the owner approves the protected-file text (CLAUDE.md / docs/SESSION-ROTATION.md) listed in section 6. Until then the Local SDK
receives no task from this queue. Cloud never depends on it.

## 1. Roles
- Claude Cloud = permanent primary technical lead; sole canonical lock owner (`session-lock.sh`) while ACTIVE; owns planning, reservations, integration, independent reviews, hosted CI, merges, owner packages, accounting decisions, handover.
- Local SDK = OPTIONAL subordinate worker. It never acquires, transfers or duplicates the lead lock and never impersonates a Cloud session id. It has a worker id `local-sdk-<n>` that appears only in this queue.
- Codex = UI/UX implementation and review per `docs/COORDINATION.md`; unchanged.

## 2. Combined concurrency policy (proposal)
- Cloud: at most 5 agents including the lead (unchanged; the Local SDK is NOT counted in it and does not raise it).
- Local SDK: at most 2 concurrent local agents (own machine resources), no nested delegation. Heavy PostgreSQL runs on its machine are serialized (one lock).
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
