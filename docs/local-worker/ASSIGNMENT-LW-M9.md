# Assignment package LW-M9: phases 3.20 and 3.21 API surface (bank reconciliation sessions, recurring documents management), end-to-end over the LW-M3 services

**Assigned by:** Claude Cloud (sole lead, independent reviewer, approver and merger). **Developer:** Claude Local. **Branch:** `local/LW-M9`. State file `docs/evidence/lw-m9/STATE.md`. No owner interaction, no budget cap, no duration limit. Rules, evidence files, never-lists and the final `ALL_TASKS_COMPLETE` line are those of `docs/local-worker/ASSIGNMENT-LW-M2.md` ("How to work" 1, 2, 4, 5, with `lw-m9` paths).

## Genuine dependency and launch gate (mandatory check first)
Base: `origin/main` that CONTAINS PR #794 (verified on `origin/claude/lw-m3-integration`: `BankReconciliation/ReconciliationSessionManager.cs`, `ReconciliationSessionRules.cs`, `Recurring/RecurringRunEngine.cs`, `RecurringRunLedgerStore.cs`; NOT on main `17273f7e`). If absent, write NEEDS.md and stop: Cloud launches after #794 merges. Open items that stay with Cloud/owner and that this package must NOT decide (LW-M3 NEEDS): N-320-2 (MT940/CAMT.053 import refused, needs per-record source text decision), N-320-3 (closing rule with non-zero difference: accounting decision, so NO close endpoint), N-320-4 (retention store for original statement bytes), N-320-5 (V-37 correction/reopen: no endpoint), and 0074 activation (not authorized, `docs/INTEGRATION-STATUS.md` D-587/V-36). Therefore this package builds the API only up to, and never including, anything that activates reconciliation or closes a session.

## Consolidated delivery (owner direction 2026-12-13)
One package, one consolidated delivery: P1 to P3 in dependency order, `docs/evidence/lw-m9/<phase>/PLAN.md` then `RESULTS.md` per phase (unit and real-PostgreSQL results; failures analysed, fixed, rerun; skipped is NEVER success), automatic progression, comprehensive local validation once at the end, no PR per phase. Cloud-owned shared files (`PermissionCatalog.cs`, backend.yml registry, `errorCodes.test.ts`): Local writes requests (`CATALOG-REQUEST.md`, `PG-REGISTRY-REQUEST.md`, `ERRORCODES-REQUEST.md`), never edits them.

## Slice evidence
| Slice | Status | Evidence |
|---|---|---|
| 3.20 pure matching, formats | on main | `BankReconciliation/StatementMatcher.cs`, `CanonicalCsvParser.cs`, `Mt940Parser.cs`, `Camt053Parser.cs` (main per LW-M3 tree) |
| 3.20 session manager (open, import, suggest, match, review) | PR #794 only | `ReconciliationSessionManager.cs` on `claude/lw-m3-integration` |
| 3.20 HTTP API | NO | `git grep -E "Reconciliation" origin/main -- src/backend/Hasm.Api` finds only the ledger/stock reconciliation reports and a flow-mode evidence class; permission `company.reconciliation.view` exists (`PermissionCatalog.cs` line 403) for a different purpose |
| 3.20 close, acknowledge, correction, activation | BLOCKED | owner/lead items above |
| 3.21 pure schedule, run ledger (0073), run engine | main + PR #794 | `Recurring/RecurrenceSchedule.cs`, `RecurringRunLedgerService.cs` (main); `RecurringRunEngine.cs` (#794) |
| 3.21 management API (list schedules/runs, run history, retry/skip a failed cycle, dry-run preview of due cycles) | NO | no `Recurring` file under `src/backend/Hasm.Api` |
| 3.21 scheduler host/wiring | BLOCKED | no activation instruction; `IRecurringDocumentFactory` stays `UnregisteredRecurringDocumentFactory` until document types are registered (3.15/3.16 registration is test-composition only) |

## Phases
**P1 3.20 reconciliation API, no close (risk H, no posting, D-214 closed).** New `Hasm.Api/Company/BankReconciliationEndpoints.cs` + setup: open a session for a bank account and period, upload a canonical-CSV statement (size limit, content-type check, source hash retained through the existing seam; MT940/CAMT refused with the manager's code), list lines, get suggestions from `StatementMatcher`, manual match/unmatch (maker-checker rules enforced by the manager and PostgreSQL, never re-implemented loosely), submit for review, review decision by a different identity, difference view. Permission codes (import/match/review) are requested via CATALOG-REQUEST.md and defined in your own constants file; no preset; the endpoints answer `501 reconciliation_not_enabled` until registered. Errors map the manager's codes one-to-one. Contract `docs/api-contracts/bank-reconciliation.md`.
**P2 3.21 recurring management API (risk H).** New `Hasm.Api/Company/RecurringEndpoints.cs`: list schedules and cycle ledger rows (paged), cycle history for a template, dry-run preview of cycles due at a date (pure `RecurrenceSchedule` + ledger, writes nothing, time zone and catch-up policy as the engine defines), retry or skip a failed cycle through the ledger service with an audited reason (only operations the service already offers; invent none), no endpoint that triggers production of documents. Contract `docs/api-contracts/recurring-documents.md`.
**P3 Isolation and security suite.** Company isolation, permission matrix, identity-separation (opener != reviewer), replay/idempotency of statement upload and match, oversized/hostile uploads (zip-bomb-like CSV, formula cells, invalid UTF-8, BOM, 1M lines refused at the limit), no-store headers, unknown properties refused, audit rows present for every state change.

## PostgreSQL tests (Local runs them: `scripts/test-pg/local-pg-test.sh`)
New classes `BankReconciliationEndpointTests` and `RecurringEndpointTests` (+ isolation class) in `tests/integration/Hasm.Database.IntegrationTests/`, run ONLY via `local-pg-test.sh --class <Class> [--expect <Class>=<N>]` (isolated 5433, unprivileged, gate-verified executed==expected, skipped 0; script on `origin/claude/local-pg-runner` `fcc3cbb0`, NOT on main at writing: if absent, write unrun, NOT VERIFIED, NEEDS.md); Cloud VM only `cloud-validate.sh`; never 5432. Record in `docs/evidence/lw-m9/PG-RUNS.md`; registry only as `PG-REGISTRY-REQUEST.md`. Note LW-M3's own run covered 53 tests across three classes (`docs/evidence/lw-m3/PG-EXECUTION.md`); do not duplicate them.

## Acceptance criteria
Build 0 errors; whole unit project green with counts; no existing test changed; each rule has a test that fails without it; nothing activates reconciliation or recurring production; no posting; no migration/protected/Cloud-owned file; endpoints fail closed when permissions or services are unregistered; NEEDS.md complete; DONE.md honest with NOT VERIFIED listed.

## Allowed paths
`src/backend/Hasm.Api/Company/BankReconciliationEndpoints.cs`, `RecurringEndpoints.cs` and setup files (new), `src/backend/Hasm.Api/Program.cs` (ONE added line per group, listed), `src/backend/Hasm.Infrastructure/BankReconciliation/*` and `Recurring/*` (new files only, adapters/DTOs; the #794 files are read-and-call only), `tests/unit/Hasm.Infrastructure.Tests/*`, `tests/integration/Hasm.Database.IntegrationTests/*` and `Hasm.Api.Tests/*` (new files, names containing `Reconciliation` or `Recurring`), `docs/api-contracts/bank-reconciliation.md`, `recurring-documents.md`, `docs/evidence/lw-m9/*`.
## Forbidden
`.github/**`, `tools/**`, `scripts/**`, `CLAUDE.md`, migrations and generators, `PermissionCatalog.cs`, `PrintTemplates/*`, `Reporting/*`, other packages' files, `src/frontend/**`, existing tests, governance documents, new packages, network.

## Stop conditions / If blocked
Stop a slice and continue when it needs an owner/lead decision (N-320-2..5), a close or activation path, a migration, a protected or Cloud-owned file, or a change to an existing service (DEFECTS.md). NEEDS.md: phase, task, missing item, done instead, how Cloud can unblock. Never present an unrun item as done.

## Authority
None to merge, approve, edit the registry, touch protected files or decide scope. Output is untrusted until Cloud's independent full-diff review and all gates; the owner delivers with `/finish`.
