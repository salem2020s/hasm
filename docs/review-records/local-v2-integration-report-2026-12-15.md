# Local V2 integration report (2026-12-15)

Branch `claude/local-v2-integrate` (from `origin/feature/batch-1-2-cloud`, later merged with its newer head a52b62b5f). No PR, no hosted CI, no merge into the feature branch. Prepared by the integration agent (Claude Sonnet 5.5). Inputs: `origin/local/LW-BATCH1-v2-final` @19d63e7c (217 files, all added), the mechanical and Opus intake records of 2026-12-15.

## 1. What was merged
`git merge --no-ff origin/local/LW-BATCH1-v2-final` (Local commits preserved, textual merge clean). Then `origin/feature/batch-1-2-cloud` (a52b62b5f) was merged in to pick up a Cloud comment fix that `EngineCallerEnumerationTests` depends on.

## 2. Compile collisions and fixes
| Item | Fix |
|---|---|
| CS0101 in `Hasm.Infrastructure.Inventory.Reservations` (5 duplicate types) | Local `StockReservationModel.cs` removed (it only duplicated Cloud `ReservationModel.cs`/`ReservationService.cs`; D-646/D-647/D-662, status 0 active/1 released/2 expired/3 consumed). Nothing else referenced it. |
| Local `Lw19/StockReservationTests.cs` | Kept (same file, same 6 test names and intent) and rewritten against the Cloud `ReservationService` using the Cloud test fakes (`FakeReservationStore`, `FakeAccess`). Behavioural differences by Cloud design: `ConfigResult` instead of a flat code result; field errors (`quantity`, `reason`, `hours`) instead of `quantity_invalid` and similar; expiry in decimal hours. No Local test was deleted. |
| FX `ClosingRateConfirmation` vs Cloud `FxContract.cs` | No compile clash (different namespaces `Ledger.FxRates` and `Ledger.Fx`, different type names). Functional overlap remains: Local enums are unnumbered (kind 0/1/2) and conflict with 0082/D-663 (kind 1..3, status 1..4). Kept as unrouted, inert source; the lead must decide drop or adapt (it must not be wired as is). Not changed. |

## 3. Opus findings fixed
- M-1: `AuthorizedAllocationService` now checks the allocate code at the SOURCE voucher/document branch as well (`SourceVisible`), and a hidden source returns the same field error as an unknown id (`sourceId`, `allocation_source_not_found` for a voucher, `allocation_document_not_found` for a document). The same guard covers the un-allocation request and approval (source of the stored allocation). The base `AllocationService` has no permission context, so the check lives in the wrapper (only entry point to the write path). New tests: `Lw21/AllocationSourceScopeTests.cs` (5 facts/theory rows: branch A holder cannot use a branch B voucher, company-wide holder can, hidden and unknown give the identical answer, guard is used on all three paths).
- L-2: malformed or missing `amount` on the allocate route now returns 400 `amount` (as the un-allocation route does).
- L-9: `ApiReferenceConformanceTests.DocumentedRows()` throws when `docs/api-reference` is missing.
- L-11: `messages.lwb1.index.ts` removed (no import; comment in `messages.lwb1.common.ts` updated).
- Pure number correction (D-659): `RecurringScheduler.cs:11` comment "0078" to "0080".

## 4. Build and tests (executed, under `nice`; offline restore from the local NuGet cache worked)
- Build: `Hasm.Infrastructure.Tests`, `Hasm.Api`, `Hasm.Api.Tests`: 0 errors.
- Whole `Hasm.Infrastructure.Tests`: 6311 passed, 1 failed (`EngineCallerEnumerationTests`, caused by a Cloud comment in `ReservationModel.cs` that was fixed on the newer Cloud head; after merging that head the class passes 4/4). The other 6311 passed before the merge; no full re-run after the merge (only that class re-run).
- Local/reservation/FX/allocation subset: 451 passed, 0 failed, 0 skipped (filter Lw*, Reservation, Fx, Allocation).
- `Hasm.Api.Tests` Lw15 + Lw21 + ReservationRoutesInertTests: 4 passed, 0 failed.
- NOT RUN: all PostgreSQL classes (policy), frontend typecheck/build/Playwright, `Hasm.Database.IntegrationTests` (compile not run), Tauri build.

## 5. PostgreSQL registry
Request prepared, NOT applied: `docs/review-records/local-v2-pg-registry-request.md` (6 classes, 13 PostgresFact, counts from source; MigrationReferenceDataReaderTests is 3, not Local's 2).

## 6. Unresolved
- M-2: 42 free-text GUID filters in Lw16/Lw26 report specs and raw GUID columns (QA-08 pickers needed before wiring).
- M-3: frontend (20 screens) unrouted, no catalog merge, no screenshots in AR/EN at the 3 sizes, no design-fidelity evidence: design gate OPEN; the frontend is functional-only unrouted source (no frontend test was run here).
- L-1 (allocation write routes lack `StrictJson.CanonicalIdFilter`/body limits), L-3 (approval authority must enforce branch scope at target and source), L-4 (posting coordinator limits), L-5 (reservation permission model: now Cloud's `ReservationService`, so the Local L-5 points about the removed Local service are moot), L-6 (`IsReversal` unused in `CostOfSalesDerivation`), L-7 (silent skip beyond 200 templates), L-8 (weak assertions in `CashPostingD214QaTests`), L-10 (Linux scripts: SHA256SUMS check, `Wants=`, `xargs` with spaces). Also open: a PostgreSQL case for a hidden source (M-1 follow-up), Cloud-owned wiring/registration list of the mechanical report section 5, `Lw21/AllocationEndpointsInertTests` and `Lw25/RecurringSchedulerTests` pins break by design at wiring, and the `docs/DECISIONS.md` duplicate D-647 row.
- Compile of the whole solution and `Hasm.Database.IntegrationTests` was not run; hosted CI not run.

## 7. Stale number citations left for Local V3 (docs untouched; list from the mechanical report section 3)
`CLOUD-DEPENDENCIES-CONSOLIDATED.md` :30 (0077 to 0076), :32 (0078 to 0080), :33 (0079 to 0078), :66 (0077 to 0076), :69 (0078/0079 to 0080/0078), :31 and :34 (cheque link storage and stage/evidence numbers); `NEEDS.md` :15, :18, :19, :27, :28; `STATE.md:22`; `V2-HANDOVER.md:23`; `PLAN.md:24`; `lw-m25/WIRING-REQUEST.md:6`; `lw-m19/MIGRATION-REQUEST-1.md` (FX numbering superseded by 0082) and `MIGRATION-REQUEST-2.md` (reservations superseded by 0079/D-662, "0049-style" in the removed model). Edited here: only the shipped-source comment `RecurringScheduler.cs:11` (0078 to 0080).

## 8. Follow-up of the Opus integration review (branch `claude/local-v2-integrate-fixes`)
- Review M-1 (test strength): `AuthorizedAllocationService` got two internal test seams (`IAllocationScopeFacts`, `IAllocationOperations`; the public constructor and production behaviour are unchanged, the PostgreSQL lookups moved into `PgScopeFacts`). `Lw21/AllocationSourceScopeTests.cs` is rewritten as 13 behavioural cases with fakes: branch A holder versus branch B voucher and document refused with the exact error of an unknown id (status, field, code), audited service never reached, visible source reaches it, company-wide holder, target branch still not found, gate order, request AND both un-allocation paths, no code gives forbidden.
- Mutation proof (each applied temporarily, rebuilt, restored; final source has 0 occurrences of the mutation): (1) `&& false &&` in the source check: 7 of 13 FAIL; (2) source removed from `ApproveUnallocationAsync`: 2 FAIL; (3) source removed from `RequestAsync`: 3 FAIL. Before the rewrite the same mutation (1) left all tests green.
- Lows: L-a comment in `AllocationEndpoints.cs` corrected. L-e: the reservation test now asserts error codes (`invalid`, `expiry_invalid`, `required`). L-b fixed: an undefined kind or empty source id is no longer judged by the guard (the audited service answers with its precise errors; covered by a test). L-c: left as is (a `sourceId` field error on the un-allocation routes) because the status and code are a contract decision for Cloud; wiring condition. L-d: not cheap and not safe to add here: `ApproveAsync` has no permission code to scope by (D-637) so a branch check would invent a rule; recorded as a WIRING CONDITION: the approved `IAllocationApprovalAuthority` must scope the target and the source branch and fail closed.
- Registry request: a DB-level case (open test gate, holder at branch A, voucher at branch B: expect `sourceId/allocation_source_not_found`, no row, no audit event) is meaningful as one extra PostgresFact in `AllocationOpenGateTests`; it is a DESIGN STUB only (not written, not run). If written, `AllocationOpenGateTests` goes from 1 to 2 and the registry line must be recounted from source.
- Tests run (nice): affected classes 30/30 passed; whole `Hasm.Infrastructure.Tests` 6319 passed, 0 failed. No PostgreSQL run.
