# LB-NEXT immediate Local assignment (PROPOSED for owner launch; supersedes further preparation)

Status: ready to launch by the owner. Cloud does not launch Local. Detail per task: `LB-NEXT-LOCAL-BATCH-PREPARATION-2026-12-15.md` section 1 (task table, paths, tests, gates); this file only fixes the scope, base and rules. Task IDs N1..N7 = phases P-REC, P-RPT, P-RES, P-FXS, P-PUR, P-SAL, P-QA.

## 1. Base
- Branch `feature/batch-1-2-cloud`, commit `69ea478a11144c12199ef24145a00bebcbb2f822` (LB-1/2/3 corrections merged and independently reviewed; r7 migration candidates 0076..0082 present as `.candidate` files; no migration is installed or authorized).
- Local work branch: `local/lb-next` created from that exact SHA (same delivery mechanism as LB-LAUNCH `local/lb-launch`). Never rebase or force-push; Cloud merges `local/lb-next` into the integration branch after its independent review.

## 2. Scope: 20 tasks that start now (no pending migration, no owner answer)
N1-T1, T2, T4, T5; N2-T1, T2, T4, T5; N3-T1, T2, T3; N4-T1, T2, T4; N5-T2, T3, T4; N6-T1, T2, T3; N7-T4.
Plus the four Cloud REQUEST documents that are Local deliverables and need no migration: N3-T5, N5-T5, N6-T5 (and N2-T5 with N2). Everything else, unchanged from the preparation doc:
- QUEUED (needs the schema installed in the test base, so the run is deferred; write the code and unit tests, record the PostgreSQL class run as `PENDING-CLOUD`): N1-T3 (0079), N2-T3 (0077), N3-T4 (0078), N4-T3 (0081), N5-T1 PostgreSQL part (0076), N7-T1..T3.
- EXCLUDED: UI/Playwright/Tauri, posting/activation (D-214, D-569, D-587), migrations and generators (Local writes MIGRATION-REQUESTs only), protected files, cheque and retention items 0083..0087, system migrations, N6-T4 (stays fail-closed, OA-23).

## 3. Order and autonomy
- Start any eligible task; two agents at most, disjoint write sets. When a task waits (test run, review, dependency) pick the next eligible task; do not wait for Cloud. Order of value: N3-T1/T2/T3 and N1-T1/T2/T4 first (largest accounting/concurrency surface), then N2, N4, N5, N6, N7-T4.
- Ordinary technical decisions (naming, internal structure, test design) are Local's own, recorded in the task evidence. A missing business rule or a conflict with an approved decision = write the question once in the task's evidence file, mark the task `BLOCKED-OWNER`, continue with the next task. Never invent accounting rules; cite the decision register or the migration candidate for every rule.
- Stop only when: no eligible task remains, ownership/fencing is lost, a safety gate or resource threshold refuses execution.

## 4. Rules (unchanged, restated)
- Allowed paths: those listed per task in the preparation doc section 1; any write outside them, to protected files (`CLAUDE.md`, `.github/**`, `tools/verify/**`, `tools/schema/**`, migrations, `PermissionCatalog`/`PrivilegedAccess`/presets) is forbidden and detected.
- Inert components: nothing is wired in `Program.cs`/DI/endpoints; wiring is a REQUEST to Cloud.
- Tests: unit project locally with `nice`/`-m:1`; PostgreSQL only through `scripts/test-pg/local-pg-test.sh` (class-exact, strict TRX gate: executed equals expected, skipped zero); no `Skip`, `[Ignore]`, `[Explicit]`. Mutation-prove every new guard or accounting rule. Results are LOCAL EVIDENCE.
- Checkpoint: commit and push `local/lb-next` at least every 15 minutes of productive work via the delivery mechanism; interrupted work as `wip(...)`; handover note per task in `docs/evidence/lb-next/nN/PROGRESS.md`.
- Independent review, hosted CI and merge stay with Cloud (Opus for accounting/security/concurrency tasks N3, N4, N5-T3, N1-T4).

## 5. Mandatory owner actions to launch (only these)
1. NuGet prefetch for the base SHA on the owner machine (`local-pg-test.sh` builds with `--no-restore`).
2. The owner's activation command / reservation (fencing token) for `local/lb-next` with the allowed-path list above, issued by the runtime (ChatGPT) per `docs/LOCAL-SDK-QUEUE.md` section 12. Cloud has no further launch prerequisite.
No migration authorization, FXQ-6 answer or protected-file change is required to start the 20 tasks.
