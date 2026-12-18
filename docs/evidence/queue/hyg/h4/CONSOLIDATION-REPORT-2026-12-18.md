# Repository consolidation report (D-679), checkpoint 2026-12-18

Local lead (Agent 1) prepared this; a01d (Agent 2) verified each step independently and recorded its verdicts in `docs/review-records/cons-*`. Product development stays FROZEN (D-679) until the owner resumes it.

## Counts

| | Branches |
|---|---|
| Start (owner count, before deletions) | 1,223 |
| Now (checked `ls-remote`, exit 0) | **607** |
| Retired under D-678 | 617: Package 1 345, Package 2 249 of 251, Package 3a 16, Package 3c 7 of 8 |
| Created during the consolidation | 1 (`local/consolidation`) |
| Unintended removals | 0 (every vanished name is a package row; `main` and `feature/batch-1-2-cloud` untouched) |

Targets: below 900 reached, toward 650 reached. The roughly 7-10 operational branches of D-679 are NOT reached: most of the remaining branches need an owner decision (see below). None was deleted only to reach a number.

## Integrated into `feature/batch-1-2-cloud` during the consolidation

- Q-L41 (reviewed product work completed before the freeze; byte-identical to its approved head 6196c373). Q-L39 and Q-I1 were integrated just BEFORE the D-679 recording (c13b61d9), so they are outside the consolidation range.
- CONS-2: 14 approved Cloud design clearances and the full-roadmap design queue, plus 32 review records.
- CONS-3: 59 recovered historical evidence files, and the PURCHASING-S2-FOLLOWUPS register row.
- The hygiene packages and their execution records.
- Windows internal preview 17 documents (PREV-17, approved after the delta review).

## Retained branches (607) and why

| Class | Count | Reason or next action |
|---|---|---|
| RETAIN | 268 | Earlier reviewed KEEP verdicts: protected, owner-reserved (migrations, TAIL, MigrationGuard), Cloud lead lock, design archive, Codex track and history |
| RETAIN-UNTIL-REVIEWED | 75 | Code branches: 17 are already in Package 3b; the other 58 are owner decision rows, to be retired by a later owner-approved package (not the executed Package 3c) (discontinued tooling 30, TAIL 7, installer exemption 2, PostgreSQL validation provenance 9, vite bump 1, rejected template database 1, retained by rule 7, frozen UI 1; see `OWNER-DECISION-ROWS.tsv`) |
| OWNER-APPROVAL / OWNER-APPROVAL-OR-IMPORT | 89 + 93 | 174 of them are in Package 3b (191 rows in total with the 17 code rows above; content entirely in integration, non-ancestors): **awaits the owner's approval**. The other 8 category-4 rows are retained (open PR #826, owner-reserved migration, protected edit, unique historical content) |
| DEFER-48H | 48 | 31 integrated ancestors still under 48 h quiet: eligible under the standing authority after verification. 15 non-ancestors (9 with content identical in integration, 6 differing): need owner approval. Plus `launch/lb-master-01` (owner machine) and `claude/tail1-review` (possible worktree outside the shared clone) |
| OWNER-CONFIRM | 20 | Earlier hygiene rows that need the owner |
| REVIEW-NEXT, DEFER | 6 + 2 | `codex/*` (Codex track) and active worktree rows |
| Not in the residual table | 6 | Operational and frozen: `local/consolidation`, `local/q-i1-desktop-gate-e2e`, `local/q-l42-company-selection`, `local/q-l43-sync-readonly`; plus 2 Package 2 rows left on connection failures (`docs/review-3.20-0074-rev2`, `docs/review-tooling-batch-2`), to be rerun |

## Backups (owner folder, verified)

| Bundle | sha256 | Check |
|---|---|---|
| full 1327Z | acc09fd4…4c42 | pinned |
| integration 1327Z | fc92eef3…951b | pinned |
| integration 1839Z | 558f8f22… | pinned in Package 2 parts 1 and 3 |
| integration 1908Z | d46914c0… | pinned in Package 2 part 2 |
| extra 1327Z | c8d0f015… | pinned in Package 2 part 4 |
| residual 2213Z | 5948974167256677edf18226d1e2de35b230ed1c41ff32a2077a70155790f98c | `git bundle verify`; recovery into an empty repository gave all 624 residual heads identical, and fsck was clean (independently verified) |

## Tests on the integration tree (local; hosted CI deferred)

| Check | Result |
|---|---|
| Frontend typecheck and production build | PASS |
| UI tests | 462/462 |
| api-client tests | 418/418 |
| Web tests | 3411 passed / 6 failed: the 5 known `errorCodes` (D-310) failures and 1 load-flaky `ledger.test.tsx` case, which passed 3 of 3 runs on its own |
| Backend `Hasm.Infrastructure.Tests` | 8605 passed, 0 failed, 9 skipped |
| Licensing service tests | 25 passed; 51 PostgreSQL tests skipped (no database) |
| Playwright smoke | 344/344 |
| check-qa, check-docs, scan-secrets | PASS |
| Windows preview 17 | native Windows build, plus the installer smoke on the owner machine: 11 PASS |
| PostgreSQL integration suites | NOT run in this checkpoint |

## Blockers (owner)

1. Package 3b approval (191 rows) and the 15 DEFER-48H non-ancestors.
2. The decision items of `OWNER-DECISION-ROWS.tsv`, above all rejecting the discontinued tooling (30 rows).
3. The vite 8.3.8 npm prefetch (Q-C13).
4. The frozen items Q-L42, Q-L43 (REQUEST CHANGES M1) and Q-L37 wait for development to resume.
5. QA-2026-12-05/F-120 is open (journal draft edit has no automatic-source guard).
6. The 20 OWNER-CONFIRM rows.

## Main-merge readiness

NOT ready, and no merge is proposed:
- hosted CI is deferred;
- the independent full-diff review of the integration branch against `main` exists only for the individual items, not as one batch review;
- the PostgreSQL integration suites and the N-1 real-backend E2E have not run on this tree;
- protected and owner-reserved items stay closed.

A main merge needs the batch PR procedure (exact-head hosted CI, independent full-diff review, target-platform evidence) after the owner resumes development.

## Continuation

1. Rerun the 2 leftover Package 2 rows with the same script rows.
2. After 2026-12-19T18:35Z, verify and retire the 31 integrated DEFER-48H rows under the standing authority (a new int-mode package, independent verification first).
3. Execute Package 3b only after the owner approves; its script skips rows still under 48 h.
4. After the owner's decisions, build a new package (Package 4) from the decision rows.
