# Phase 3.8C: implementation plan for slices S2 to S6 (PLAN ONLY; no code, no migration written, nothing activated)

Status: PROPOSAL for the lead and the independent reviewer. Branch `docs/phase-3-8c-plan`, base: the latest `origin/main` (`87d0c59f` when revised; `cdf1d2a5` when first written). Source of truth: `docs/PHASE-3.8C-DESIGN.md` (design, section numbers below refer to it; invariants T1-T13, tests CT1-CT32), owner decisions D-219 (OD-11), D-256 (CQ-1..CQ-17 approved with the owner's interpretations), D-257 (reservations), the costing decisions D-017/D-018/D-019 (cost per item and warehouse), and `docs/PHASE-3.8C-PLAN-SLICE1.md` (the S1 plan). This plan decides no accounting rule: whatever the approved CQ answers do not settle is in section 11 ("Open questions for the owner") and the slices that depend on it are marked BLOCKED.

File naming: existing plans in `docs/` are flat (`PHASE-3.8C-PLAN-SLICE1.md`, `PHASE-3.13-S4D-IMPLEMENTATION-PLAN.md`); there is no `docs/design/` directory, so this file follows the flat convention.

## 1. Where the phase stands (verified in the repository, not copied from the roadmap)

* `node scripts/ops/hasm-query.js phase 3.8C` says "Not started (design proposal PR #197 only)". That text is STALE: slice S1 is merged. S1a (PR 515, D-427): the shared tracking flag rule of the three item writers and the read-only CQ-15 pre-check (service only, `TrackingFlagRules.cs`). S1b (PR 543, merge `cdf1d2a5`, D-452): company migration 0054 `0054_company_lot_serial_registers.sql` (lot register, serial register, new item tracking-flag trigger; nothing writes the registers; no runtime UPDATE grant). The roadmap/phases state line should be corrected by the lead in the next handoff PR (it is a protected-looking generated source, `tools/roadmap/phases.js`; not touched here).
* Still true on `main`: the refusal `tracked_item_not_supported_yet` stands in `InventoryCostingService.ItemAsync` (`Costing/InventoryCostingService.cs:171`), `StockDocumentService.ResolveLines` (`:233`) and `StocktakeService.ResolveLines` (`:266`). A tracked item cannot be received, issued, transferred, counted or costed. T11 (nothing reserves stock) holds.
* Migrations: company 0001-0055 on `main` (0054 = S1b, 0055 = reversal date guard, D-455); system 0001-0044. Next free company number: **0056**. Numbers follow MERGE ORDER and are allocated in `docs/INTEGRATION-STATUS.md` BEFORE the migration is written (pattern of the 0054 allocation line); one migration-carrying PR at a time; the loader refuses gaps; generated names are never reused; generators live in `tools/schema/company-00NN-*.cjs` with logical dictionaries in `CompanySchema.*.cs`.

## 2. Code paths the slices touch (read for this plan)

* `Inventory/StockPosting.cs`: `PostAsync` -> `PostInWorkAsync` -> `PostCoreAsync` -> `ExecuteAsync` (line 271). `ExecuteAsync` re-resolves the document (`StockDocumentService.ResolveLines`, where the tracked refusal sits), checks the fiscal period (`FiscalPeriodGate`), resolves inventory accounts (`ItemGroupsAsync`, `EnsureConfiguredAsync`), then costs through `InventoryCostingService` (Receive/Issue/Transfer), writes one stock posting line per document line, plans and books the journal (`PlanJournal`). `StockPosting.Reversal.cs` reverses per operation; `StockPosting.Negative.cs` is the negative-stock exception (tracked items stay excluded; unchanged).
* `Costing/InventoryCostingService.cs`: `ReceiveAsync`/`IssueAsync`/`TransferAsync`/`ReverseAsync` (in-work overloads take the caller's `CompanyAuditedWork`), `LockPositionsInWorkAsync` (the per item and warehouse position lock, line 233), `ReconcileAsync` (line 571, per company), `ItemFacts.Tracked` (line 66) and the single refusal at 171. Cost is keyed item x warehouse; this plan never changes that key (D-018, OD-11).
* Real engine callers in the code (grep of `src/backend`, review L2): `StockPosting`, `StockAdjustment`, `NegativeStock`, `CostReplay`, `EpochContent`, `CostFlowSnapshot.Source`. Every one except the S2 posting paths must keep refusing tracked items (T13); CT27 is derived from this list (re-grepped in S2.0, not assumed). If landed cost, revaluation or conversion later call the engine they join the list and refuse.
* `TrackingFlagRules.cs` (S1a) and the S1b trigger already own the flag rules, including "switching OFF needs no tracking balance": S1b's trigger cannot yet see a tracking balance (none exists); the S2 schema slice MUST extend that check (see S2b).

## 3. Cross-cutting rules for every slice

1. **Additive only; no DROP.** Migrations create new tables, columns that are nullable or defaulted, new functions and new triggers. No existing function, trigger, constraint or guard is dropped, replaced, disabled or widened (T9). Two NEW triggers on EXISTING tables are named in advance: the cost-side reconciliation trigger (S2b) and the stock-document-line pairing guard if used (S2a, optional); each is listed in the PR description and the DB-safety review.
2. **DB-safety review and drill, per migration slice.** Independent DB-safety reviewer (separate agent/session, full diff; the model, e.g. Opus for a complex migration-guard review, is the lead's choice per CLAUDE.md, not a rule of this plan); the migration drill (company migration chain applied from empty, and from the previous head with data) on the isolated 5433 cluster; the before/after catalog comparison of every existing guard function, trigger and constraint (CT15) as a standing test; the pinned migration counts and the PostgreSQL registry re-reconciled when `main` moves (registry count and pinned migration lists follow the migration, as the S1b commits show). Never port 5432.
3. **PostgreSQL tests only on the isolated 5433 cluster** (destructive tests included); concurrency tests use real parallel transactions (CT5, CT6, CT8, CT22), not mocks. Mutation checks: each new refusal is killed by at least one test with the guard removed.
4. **Fail-closed activation.** Merging a slice never activates tracked-item posting. The gate is a per-company stored state, default OFF. It NEEDS STORAGE: one additive row/table in the company database, created in migration S2a (0056) with a guarded writer (no activation action yet; tests set it through a test-only helper on 5433). S2c-S2e read it; the audited ACTIVATION action with its checks is the last step (S2f). Activation is refused while the S1a CQ-15 pre-check list is non-empty, while the reconciliation (`ReconcileAsync` extension) reports any discrepancy, or while any required mapping/test is missing (D-256: "No tracked-item posting is activated before the applicable migration, reconciliation and tests pass"). Until the gate is ON the existing `tracked_item_not_supported_yet` behaviour is unchanged. The gate mechanism reuses the existing company activation/feature-state pattern of earlier phases (to be identified in the S2a PR, which carries the storage; if none fits, a small dedicated state table is a routine D-048 decision recorded in `docs/DECISIONS.md`, not an owner question).
5. **No cost effect from tracking** (T5): costs, layers, positions and journals are identical with and without tracking for receipts, issues, transfers and reversals; no specific identification (D-256 CQ-10/11).
6. **Authorization, audit, concurrency:** all server-side and company-scoped; separation of duties unchanged; audit events fail closed; position lock first, then lot/serial rows in deterministic order (design 5.2). Codes and permission names are allocated by the lead per slice, never added to existing presets.
7. **Frontend/Codex boundary (CLAUDE.md collaboration section, `docs/COORDINATION.md`):** Claude owns backend, schema, APIs, accounting and the API contract; Codex (when assigned) owns the shared Web/Tauri UI. For every UI-bearing slice the API contract (endpoints, DTOs, stable error codes, permissions) is merged in `docs/COORDINATION.md`/a GitHub issue labelled `api-contract` + `track:codex` BEFORE UI work starts; Claude mirrors only `errorCodes*` entries and API client types. UI reservations are recorded in the COORDINATION register (section (d)); no UI work overlaps a Claude row on the same file. All UI: Combobox for lot/serial pickers that can grow (server-paged lists keep `SearchPicker`), shared `Pagination`/`DataTable`, AR RTL + EN LTR, three approved viewport sizes, screenshots inspected, design-fidelity evidence (`docs/DESIGN-FIDELITY-DOD.md`); never a reservation column or badge (T11, CT24).
8. **Independent full-diff review per slice** (separate agent, recorded in `docs/review-records/`); every Critical/High/Medium fixed.

## 4. Slice order

Gate safety (review L7, binding for the S2a PR): the test-only helper that turns the gate ON lives in the test assembly only and is never reachable from production code; the guarded writer is granted to no runtime role; the S2a PR carries a CT9-style test that the runtime role cannot change the gate.

Dependency check (revised after review M1): S2.0 (none) -> S2a (schema + gate storage) -> S2b (needs S2a tables) -> S2c (needs S2.0 opt-in, S2a tables and gate, S2b) -> S2d, S2e (need S2c) -> S3a (needs the ledger) -> S2f (needs S2c-S2e and S3a) -> S3b, S3c -> S4a, S4b (need S2c-S2e; S4b needs S3a for the N1 expired-lot refusal) -> S5 (contract per slice) -> S6. Nothing is used before it is built.

```
S2.0  engine opt-in + caller enumeration (no migration)      ---- recommended FIRST
S2a   tracking ledger schema + gate storage (migration 0056, inert)
S2b   reconciliation triggers both sides + OFF-rule extension (migration 0057, inert)
S2c   receipts of tracked items (service, behind the gate)
S2d   issues and transfers
S2e   reversal
S3a   expiry: refusal of expired dispatch, expiry required, identification reads
S2f   audited activation action (gate stored since S2a) + CQ-15 reconciliation tooling   (activation; needs S2c-S2e merged)
S3b   privileged audited expiry correction
S3c   expired-stock disposal exit            ---- BLOCKED on OQ-1 (CQ-16 mapping shape)
S4a   stocktake/adjustment per lot and serial, net posting
S4b   tracking reassignment document (migration, CQ-14 a)
S5    shared screens and trace reads (Codex track after API contract)
S6    returns of tracked goods                ---- BLOCKED on commercial-return slice dependency (OQ-5)
R     reservations: separate stock-allocation contract (D-257)   ---- separate track, see 10
```

Migration numbers are indicative (0056, 0057, ...) and are FINAL only at merge order; each is recorded in `docs/INTEGRATION-STATUS.md` before the migration is written.

## 5. Slice detail: S2 (tracking ledger and posting)

### S2.0 Engine opt-in and caller enumeration (no migration) - RECOMMENDED FIRST SLICE
* **Scope.** Add an explicit, default-off "tracked items accepted" opt-in to the costing requests (design 5.2, T13) so that `ItemAsync` keeps refusing unless the caller opts in; nothing opts in yet. The opt-in must flow through BOTH the position-lock helper (`LockPositionsInWorkAsync`, which reaches the refusal through `ItemAsync` and is the only way `ReverseAsync` reaches it) and the reversal request, as well as the Receive/Issue/Transfer requests, or reversal of tracked operations is not covered. Add the enumeration test CT27, derived from the real caller list of section 2, (every caller of the engine other than the future S2 paths refuses a tracked item). Write the S2 API contract (document-line tracking DTO: lot code + base quantity, or serial list; refusal codes of 5.2; permissions) into `docs/COORDINATION.md` / an `api-contract` issue so that Codex can plan the tracking dialog while backend slices proceed.
* **Files (expected).** `Costing/InventoryCostingService.cs` and its request records; new unit/integration test under `tests/`; `docs/COORDINATION.md` (contract), `docs/DECISIONS.md` row.
* **Migration.** None. Behaviour unchanged for every user (opt-in never set).
* **Invariants/tests.** T13, CT27, T9 (no existing function changed in behaviour); CT15 untouched. Regression: whole costing and stock posting PostgreSQL classes on 5433.
* **Why first.** Settled entirely by approved text (design 5.2, T13; D-256 interpretations); needs no owner answer; small; independently reviewable; unblocks S2c-S2e; reversible; also the point where the contract for the UI is fixed.

* **STATUS (LW-M2 verification, 2026-12-13): S2.0 is ALREADY BUILT on main** (`TrackedItemsAccepted` on the four request records and on `LockPositionsInWorkAsync`; CT27 `EngineCallerEnumerationTests`; PostgreSQL `TrackedEngineOptInTests`). LW-M2 added only `TrackingOptInCallSiteScanTests` (source scan of the engine's internal call sites: opt-in explicit, never literal true, both refusal sites present) and changed no production file. See `docs/evidence/lw-m2/phase-3.8C/DONE.md`.

### S2a Tracking ledger schema (migration, inert)
* **Scope.** New tables only: document-line tracking (lots with base quantity / serials, belongs to the line and its revision), tracking entry ledger (append-only; FK to the stock posting line), tracking balance per item, warehouse and lot, and the per-company activation gate state (default OFF, changed only by a guarded function; no UI or endpoint; nothing sets it in production; section 3 rule 4), with guards (append-only, quantity never negative, serial quantity one, one parent per entry, no DELETE/TRUNCATE; serial state changes only together with an entry). The serial state row already exists in the S1b register (state 1 with warehouse / state 2 without; only state+warehouse may change); S2a adds the runtime UPDATE grant for exactly those columns through the reviewed grant code (`CompanyRuntimePrivileges`), because S1b deliberately granted none. Stocktake/adjustment tracking tables and the reassignment document are NOT here (S4).
* **Files.** `src/backend/Hasm.Infrastructure/CompanyDatabase/Migrations/0056_company_*.sql` (name by generator), `tools/schema/company-0056-*.cjs`, `CompanySchema.*.cs` logical dictionary, grants, pinned migration counts/registry, review record.
* **Migration.** Company 0056 (allocate first). Additive, forward-only, no DROP; nothing writes the tables (S2c does).
* **Tests (5433).** CT9 (runtime role cannot update/delete entries, cannot make a balance negative, cannot put a serial in two warehouses), CT15 catalog comparison, migration drill, empty-table inertness (no behaviour change: whole PostgreSQL assembly count only grows by the new tests, expected counts never lowered), T2, T4, T12 (the "exactly one parent" CHECK may be added in S4b when the second parent exists; S2a ships a single parent).
* **Open decisions.** None.

### S2b Reconciliation triggers and OFF-rule extension (migration, inert)
* **Scope.** (1) Deferred constraint trigger on the tracking tables comparing at commit the tracked quantity per item and warehouse with the cost position (pattern of migration 0020); (2) a NEW deferred constraint trigger on the EXISTING cost entry table that makes the same comparison for any item that is tracked at that moment (principle 6, T1 from both sides); both lock the position row before reading (no stale pass); (3) extend the S1b item-flag trigger's "switching a flag OFF needs no tracking balance" check, which was vacuously true in S1 (TrackingFlagRules.cs comment) and must be wired now (T10); (4) extend `ReconcileAsync` with the tracking comparison per item, warehouse and company.
* **Migration.** Company 0057 (or next free). Creates new functions/triggers only; does NOT replace the S1b trigger function: the OFF check is added in a NEW function and trigger (the 0054 and 0020 triggers stay). The DB-safety reviewer confirms against the merged guard (PR 188 hardening: no trigger disabling, no guard replacement). Because no tracked item can have entries before S2c, it is inert: the cost-side trigger fires for tracked items only and a tracked item has no postable path yet; a measurement of the trigger's cost on untracked items (early exit before any lookup) is part of the PR.
* **Tests.** CT8 (raw SQL tracking insert that desyncs fails at commit; raw SQL cost entry for a tracked item with no tracking row fails at commit; two concurrent transactions cannot both pass), CT12 (flag OFF refused with a tracking balance, same through update, import and raw SQL), CT13, CT15, CT21 skeleton.
* **Open decisions.** None.

### S2c Receipts of tracked items (service, behind the gate)
* **Scope.** Tracking details on receipt document lines (create/edit/approve revision rules; sums must equal the base quantity exactly: `tracking_incomplete`), creation of lot/serial register rows at posting (lot per item and code across warehouses CQ-2; serial unique per item for all time CQ-1; existing lot with different dates refused `lot_attribute_mismatch`, CQ-17; whole-unit serials), tracking ledger entries and balances written in the stock posting transaction under the position lock, with the engine opt-in set only by this path. `ResolveLines` (stock document and posting re-resolve) lets a tracked item through only when the gate is ON for the company. Expiry flag items: expiry date required on first receipt (dates are already in the registers); expiry-only items carried as date batches (CQ-8). No expiry refusal logic yet (S3a), receipt refusal of expired goods (CQ-6) lands with S3a and is therefore a precondition of activation, not of this slice's merge.
* **Files.** `StockDocumentService.cs` (+ validation, DTOs), `StockPosting.cs` (a tracking write step after costing, before journal), new `TrackingLedger` service file, `StockPostingEndpoints.cs`/document endpoints, `errorCodes*` mirror, audit codes (lot created, serial registered), unit and PostgreSQL tests.
* **Migration.** None expected (S2a/S2b carry the schema); if a column is found missing it is a new additive migration in its own reviewed PR first.
* **Tests (5433).** CT1 (receipt part), CT2 (twin item, identical costs/layers/journals, T5), CT3, CT4 (serial receipt), CT5 (16 parallel receipts of the same serial and lot code, same and different warehouses; no duplicate, no deadlock), CT22 (idempotent retries), CT28, CT29, CT24.
* **Gate.** Stored since S2a, default OFF; S2c-S2e tests turn it ON per test company through a test-only helper on 5433.
* **Open decisions.** None.

### S2d Issues and transfers
* **Scope.** Issue and transfer-out must name existing lots/serials (explicit picking, CQ-7; the server never picks); `lot_quantity_insufficient`, `serial_not_in_warehouse`; transfer = one outflow and one inflow of the SAME lot/serial identity, cost moves as today (D-018); serial in exactly one warehouse. Dispatch of tracked items, transfers included, still has no expiry refusal until S3a (so S2f activation requires S3a).
* **Files.** `StockPosting.cs`, ledger service, document line DTOs.
* **Tests.** CT1 (examples 7.1, 7.2, 7.3 with journals and FIFO/average numbers), CT4, CT6 (parallel issues against the last quantity), CT31 prepared for S2e, T1, T3.
* **Open decisions.** None.

### S2e Reversal of tracked postings
* **Scope.** Negating entries for exactly the posting's lots/serials; reversal of an inflow only while the lot still holds the quantity and the serials are still there (`tracking_lot_consumed`, `tracking_serial_moved`), AND the engine's cost rule; reversal of an issue restores the same lots/serials (`StockPosting.Reversal.cs`).
* **Tests.** CT7, CT31 (after the 7.1 issue neither receipt can be reversed, each with its own code), T4.
* **Open decisions.** None.

### S2f Activation gate and CQ-15 reconciliation tooling
* **Scope.** The audited activation ACTION on the gate state stored since S2a (default OFF) and its fail-closed checks (section 3 rule 4); the explicit reconciliation tooling D-256 CQ-14/15 requires for items that are already tracked and hold stock: the S1a read-only pre-check list plus the OFF path (flags OFF while no tracking balance, which is already allowed); an audited activation action refused while the list is non-empty. No "assign tracking" document (CQ-9/CQ-15 default: not built; any later one needs its own owner decision).
* **Preconditions.** S2c-S2e merged; S3a merged (an activated company must not be able to dispatch expired stock, D-219); the whole-assembly reconciliation green. Activation in production-like terms is NOT a deployment: it is a company setting default OFF; actually switching it on for a real company is an owner/operations act and is not performed by an agent.
* **Tests.** CT28 (S2 cannot be enabled while the list is non-empty), CT21 (150-step deterministic random scenario with T1 and `ReconcileAsync` after every step), CT24.
* **Open decisions.** None for the gate; the unsupported-goods surfacing is OQ-3.

## 6. Slice detail: S3 (expiry)

### S3a Refusal of expired dispatch and identification
* **Scope.** CQ-3 as approved: expired when the LATER of the effective date and the posting date is on or after the expiry date; every outflow of expired stock refused (issue, transfer, no stocktake exit); CQ-6: a receipt of a lot/serial whose expiry date is not after the receipt date is refused; CQ-5 as interpreted by the owner: no override of any kind; derived (never stored) states valid / expiring within a configurable number of days / expired; balance-by-lot read with the state; soon-expiring window is a company setting with a default (routine D-048 decision, see OQ-6 for the one value to confirm).
* **Files.** `StockPosting.cs` outflow checks, ledger read service, endpoints, audit code for a refused dispatch.
* **Migration.** None expected; the setting for the expiring window reuses the company configuration table pattern (a migration only if no suitable settings store exists; recorded then).
* **Tests.** CT10, CT11, CT30 (document dated before expiry but posted after it refused), CT3.
* **Open decisions.** None (CQ-3, CQ-5, CQ-6 decided).

### S3b Privileged audited expiry correction
* **Scope.** The one allowed change of an expiry date: a privileged, reasoned, audited action with old and new date in the event; a new permission (never in an existing preset); the lot register is append-only (S1b refuses every UPDATE), so correction needs a new additive structure (a correction record the effective-date read applies, or a guarded UPDATE of the expiry column through a new function). The choice is a routine implementation decision but touches an append-only guard, so it ships with a migration and DB-safety review, and it MUST keep CQ-17 (contradictory attributes on receipt are still refused).
* **Migration.** Company next free (after S2b). Additive.
* **Tests.** CT30 (correction that makes stock valid again is audited and then permits dispatch), CT20, CT15.
* **Open decisions.** None (the audit/privilege shape is D-256-consistent: "privileged approval and audit").

### S3c Expired-stock disposal exit - BLOCKED on OQ-1
* **Scope.** The only exit of expired stock (CQ-4 as approved with D-256: disposal issue marked as such, privileged, audited; no quarantine transfer yet; no sale/delivery override). D-256 CQ-16 says to prefer a DEDICATED company-configured expiry-disposal account mapping and to REFUSE posting until the mapping and its accounting tests exist. The shape of that mapping is an accounting configuration choice (see OQ-1); this slice is not started until it is answered.
* **Tests (when unblocked).** CT10 (permitted exit only), accounting tests of the disposal journal, refusal without mapping, T7.

## 7. Slice detail: S4 (stocktakes and adjustments per lot/serial)

### S4a Counting per lot/serial, net posting
* **Scope.** Counts entered per lot/serial; variance per lot/serial; only the NET variance per item and warehouse goes through the cost path (CQ-14 as approved), with tracking details for exactly the net quantity; a surplus of a serial item needs serial numbers, of a lot item names the lot (the registering source of a lot/serial created by a surplus is the stock adjustment, S1b's source rule). The "when several lots are short and over, which lots carry the net" rule is review finding N2 of PR 197 and MUST be deterministic and reproducible: not settled by the CQ answers (OQ-2).
* **Files.** `StocktakeService.cs`, `StockAdjustment.cs` (and the posting path), tracking details for stocktake/adjustment lines (needs additive tables in the S4 migration).
* **Migration.** Company next free: stocktake/adjustment tracking tables (additive).
* **Tests.** CT14, CT25 (zero-net count posts no cost entry or journal; net shortage posts exactly the net), T5 for stocktakes under (a).
* **STATUS (2026-12-08): PART 1 BUILT (company migration 0063, D-491; branch `feature/phase-3.8c-s4a`): counting per lot/serial, variance per lot/serial, the NET against the costing book, the pure naming validation and non-binding suggestion (OQ-2 option (b), D-490), zero net posts nothing (CT25). PART 2 (posting the net of a tracked item with tracking entries) is BLOCKED on OQ-8 below; until then a non-zero net of a tracked item is refused with `tracked_adjustment_posting_not_available` (gate ON) or `tracked_item_not_supported_yet` (gate OFF).**
* **Blocked part.** OQ-8 (the third entry parent); the attribution rule OQ-2 is DECIDED (D-490).

### S4b Tracking reassignment document (CQ-14 a)
* **STATUS (2026-12-08): BUILT as company migration 0061 on the owner approval of OQ-7 option (a) (D-485), recorded in D-487; branch `feature/phase-3.8c-s4b2`; independent security and database-integrity reviews required before merge.** Lots only (serials not moved; the target lot must exist), inert behind the per-company gate. **HTTP surface wired (P-STOCK, 2026-12-14; D-632 proposed, contract `docs/api-contracts/tracking-reassignment.md`): the service-only statement of D-487 (6) is superseded for the route only; the gate, maker-checker, privileged no-preset permissions and the OQ-3 activation refusal are unchanged; no UI yet (Codex).** The text below is the original plan; where it says "migration 0060" read 0061.
* **Scope.** Quantity-only document moving quantity between lots/serials of one item and warehouse: no cost entry, no journal, own number, independent approval (not creator/last editor/submitter), audit events, period rule (Open only; Soft Closed, Final Closed, missing refused), nets to zero per item and warehouse, no invented cost entries (D-256: "Do not invent cost entries for relabeling"). Review finding N1 of PR 197 is binding: a reassignment OUT of an EXPIRED lot is refused (or needs the expiry-correction permission) with a test, so it cannot sidestep the dispatch refusal. Adds the second parent of tracking entries and the "exactly one parent" CHECK (T12).
* **Migration.** Company next free (document header, lines, header period guard, parent CHECK). Additive. New header insert guard against closed/missing periods, same kind as the other header tables (design section 9).
* **Tests.** CT25, CT26 (approval, closed period, no total change, raw insert without document refused), CT16 (period guard for each kind of parent), T12, N1 test.
* **Open decisions.** None beyond OQ-2 if the attribution rule is shared.

## 8. Slice detail: S5 and S6

### S5 Shared screens and trace reads (Codex track after the API contract; Claude owns the APIs)
* **STATUS (2026-12-08): Claude API part BUILT (D-489, branch `feature/phase-3.8c-s5-api`, no migration).** Routes `/api/v1/company/stock-tracking` (settings read and update, balances, lot, serial and line traces) and `tracking` on stock document lines; contract in `docs/COORDINATION.md` section (i). Reassignment and the OQ-3 activation have NO HTTP route. The Codex screens are not started.
* **Claude (first):** API contract merged per slice: item tracking-flag refusal reasons (already server codes), tracking-detail DTOs for stock document lines, balance-per-lot/serial read with expiry state, trace endpoints (lot/serial to documents and line to lots/serials, T8, CT19), permissions (trace/balance view; never in existing presets).
* **Codex (when assigned in `docs/COORDINATION.md`):** tracking dialog (lots with quantities, serials list, paste/barcode as plain text), completeness indicator, submit blocked while incomplete (server refuses regardless), stocktake dialog pattern, balance breakdown with expiry state, trace view, the existing "Tracking settings" tab with refusal reasons (no new tab). Combobox for growing lot/serial pickers (QA-08), `Pagination`/`DataTable`, AR/EN, RTL/LTR, 1920x1080 / 1366x768 / 960x600, design-fidelity evidence, Playwright suite, Tauri build check (CT23), no reservation column or badge (CT24). Claude independently reviews every Codex PR.
* **Open decisions.** OQ-3 (how goods that cannot be represented are shown as unsupported).

### S6 Returns of tracked goods - BLOCKED on a dependency, not an owner decision
* **Scope.** CQ-13 as interpreted: a returned serial re-enters only through a return linked to the original issuing document (D-203), history kept; a lot return names the original lot; an EXPIRED return is refused at receipt and never re-enters saleable stock; no quarantine-receipt workflow (own reviewed rules later).
* **Dependency.** The commercial return documents (Phase 3.13 line, `PhysicalLineMapping.cs` already notes tracking is out of scope there) must be able to name tracking details and the original document; sequencing with the 3.13 owner track is recorded in `docs/COORDINATION.md` before work (OQ-5).
* **Tests.** CT32.

## 9. Invariants and test plan summary (PostgreSQL on the isolated 5433 cluster only)

| Invariant | Slices | Primary tests |
|---|---|---|
| T1 tracked quantity = cost position at every commit, from both sides | S2b, S2c-S2e | CT8, CT21, `ReconcileAsync` |
| T2 no negative lot balance; serial in at most one place; uniqueness | S2a, S2c, S2d | CT4, CT5, CT6, CT9 |
| T3 complete tracking for exactly the base quantity | S2c, S2d | CT3 |
| T4 append-only entries, one parent, reversal negates exactly | S2a, S2e | CT7, CT9 |
| T5 tracking never changes costs, layers, positions, journals | S2c-S2e, S4a | CT2, CT25 |
| T6/T10 flag/eligibility/negative-stock rules, every writer | S1 (done), S2b | CT12, CT13 |
| T7 no dispatch of expired stock except the allowed exit | S3a, S3c | CT10, CT30 |
| T8 trace both directions | S5 reads | CT19 |
| T9 no existing guard dropped/replaced/disabled | all migrations | CT15 catalog comparison |
| T11 nothing reserves stock | all | CT24 |
| T12 exactly one parent; reassignment nets to zero, no cost | S4b | CT26 |
| T13 engine opt-in only from tracking-complete paths | S2.0 | CT27 |

Standing for every slice: targeted tests locally, the whole PostgreSQL assembly on 5433 when a migration or posting path changes (counts pinned, never lowered), `node tools/verify/check-docs.js`, the Playwright suite and `tools/verify/check-qa.js` for UI PRs, exact-head CI verified through `verify-head.js`, independent full-diff review recorded.

## 10. Reservations (D-257): a separate track, not a slice of this plan

D-257: reservations stay in Release 1 scope as a later independently designed capability, NOT automatically part of the lot/serial implementation; a separate stock-allocation contract must first cover reservation creation, release, expiry, concurrency, warehouse restrictions and available-stock calculation; reservations never oversubscribe available stock; no document silently reserves stock until specified, reviewed and implemented; this must not block lot/serial/expiry work. Consequently: (1) this plan builds nothing reservation-related and T11/CT24 stay in force through S6; (2) a design document (stock-allocation contract) is the next task of that track (planning only, independent review, then owner-visible OQ-4 below); (3) the roadmap acceptance criterion "reservations never exceed available stock" is not met by S2-S6 and the phase is not complete until the reservation track merges (OQ-4 asks whether to split the roadmap row).

## 11. Open questions for the owner (none decided here; each has options and a recommendation)

* **OQ-1 (blocks S3c): the shape of the expiry-disposal account mapping (D-256 CQ-16).** The owner chose "a dedicated, company-configured expiry-disposal account mapping" and refusal of posting until it and its accounting tests exist; the shape is unsettled. Options: (a) an extra optional counteraccount per item group inside the existing versioned inventory accounting configuration (3.7A), disposal posting refused when absent; (b) one company-wide expiry-loss account; (c) a per-disposal-document account chosen at posting from a restricted account class. Recommendation: (a), because it reuses the validated, versioned configuration and its review path, keeps issue and disposal accounting distinguishable per item group, and fails closed per group. Accounting reviewer to confirm the debit side (expense vs loss account class). Until answered S3c stays BLOCKED and S2f activation does not expose any disposal exit; expired stock then simply cannot leave (strict, safe).
* **OQ-2 (blocks the deterministic part of S4a; review finding N2 of PR 197): attribution of the NET stocktake variance to lots/serials** when several are short and others over. Options: (a) shortages consume the lots with the earliest expiry first (then oldest receipt), surpluses go to the lot the counter names, never auto-created; (b) the counter explicitly names the lots carrying the net on the adjustment; (c) pro-rata. OWNER DECIDED 2026-12-08 (D-490): option (b) binding, option (a) only as a non-binding UI suggestion. Original recommendation: (b) (explicit, reproducible, no server rule choosing which goods leave, consistent with CQ-7), with (a) only as a suggestion in the UI.
* **OQ-3 RESOLVED 2026-12-08: the owner approved option (b) (D-485 (2)); built as company migration 0062 and the offline `acknowledge-tracking-quantity-only` command, recorded in D-488 (the refusal code is now `tracking_activation_awaits_quantity_only_acknowledgement`).** Original text: **OQ-3 (S5, S2f): how goods whose required accounting treatment this model cannot represent are identified as unsupported** (D-256 CQ-10/11: serial goods needing specific identification). Options: (a) a company-level documented notice plus an item-level acknowledgement when the serial flag is switched ON; (b) a hard stop with a company setting "serial tracking is quantity-only" that must be confirmed; (c) documentation only. Recommendation: (b) at the S2f activation (the same audited action that turns tracking ON for the company carries the acknowledgement), with no per-item cost effect.
* **OQ-4 (phase boundary): reservations.** D-257 settles that reservations are in Release 1 and designed later, but not whether roadmap Phase 3.8C is marked complete without them. Options: (a) keep one phase "not complete until reservations merge"; (b) split the roadmap row into 3.8C (lots/serials/expiry) and a new reservations phase. Recommendation: (b), so that completion is measured per genuinely verified capability and the stock-allocation contract has its own dependency-ready entry. Changing the roadmap is the owner's/lead's act, not made here.
* **OQ-5 (S6 sequencing, may be a lead decision rather than owner):** which Phase 3.13 return slice carries the tracking details of commercial returns. Recommendation: S6 starts only after the lead records the receiving 3.13 slice in `docs/COORDINATION.md`; no owner decision unless a return rule changes.
* **OQ-6 (low, confirm default):** the default of the "expiring soon" window (days). Recommendation: 30 days, company-configurable, display only (no posting effect); a routine D-048 decision unless the owner prefers another number.
* **OQ-8 (blocks S4a part 2; safeguard change, owner-reserved): a parent for the tracking entries of a stock adjustment.** The tracking entry table has exactly one parent: a stock posting line or a reassignment line (CHECK and guard function of company 0061). A stock adjustment is posted by its own posting table (not a stock document), so the entries of its net cannot be written without a THIRD parent, i.e. a second replacement of the entry guard function and of the parent CHECK (migration-guard allowlist entries, the same class as OQ-7 / D-485). Recommendation: approve a third parent (adjustment posting line), strictly limited as in D-485 (exactly one parent; entries carry item, warehouse, date and quantity of the adjustment line; OUT only of non-expired lots by the effective expiry; the guard keeps every old behaviour word for word), then S4a part 2 posts the net with the counter's explicit naming (D-490). Until answered: fail closed.
* **OQ-7 RESOLVED 2026-12-08: the owner approved option (a), strictly limited (D-485; built in S4b, D-487).** Original text: **OQ-7 (blocks S4b; safeguard change, owner-reserved): the second parent of tracking entries cannot be added additively.** S4b needs reassignment entries in the existing tracking entry table (balances, serial states and the T1 reconciliation compare only that table). Its columns `PostingId` and `PostingLineNo` are NOT NULL and its guard function (0056) requires a posting line. A second parent therefore needs `ALTER COLUMN ... DROP NOT NULL` (refused by the migration guard: `DROP` has no allow path, see 0020 for the same finding) and a replacement of the entry guard function (needs an `ApprovedFunctionReplacements` entry: owner approval, independent security review, catalog test; `docs/MIGRATION-GUARD.md`). No additive workaround exists (a new entry table breaks the balance and serial checks; a synthetic stock posting would be a cost-bearing parent). Options: (a) owner approves the two safeguard changes narrowly (DROP NOT NULL on exactly those two columns and the allowlisted replacement of exactly the 0056 entry guard function) and S4b ships as planned with migration 0060 (recommended: smallest change, keeps one ledger); (b) the reassignment is not built and a mis-labelled lot is corrected only by reversal and re-receipt (loses CQ-14 (a)); (c) a later migration pair that rebuilds the ledger with a nullable parent from the start (not additive, needs its own design). S4b is NOT started; no migration number is consumed.

## 12. Risks

* **Cost-side trigger on a hot table (S2b):** a new deferred trigger on the cost entry table runs on every cost entry; it must exit before any lookup for untracked items and be measured; a bug here blocks all stock postings. Mitigation: inert-first migration, DB-safety review, catalog comparison, drill, mutation tests.
* **Lock ordering and deadlocks:** position lock per item/warehouse first, then lot/serial rows in deterministic order; CT5/CT6 under real concurrency.
* **Divergence between ledgers:** FIFO layer consumed differs from lot issued (design 7.1); reversals can be blocked by either ledger (CT31); user expectation risk for serial goods (OQ-3).
* **Existing tracked items holding stock (CQ-15):** frozen today; activation must not occur for a company with a non-empty pre-check list.
* **Registry/migration churn:** parallel migration PRs shift numbers; numbers allocated in INTEGRATION-STATUS before writing, renumber by regenerating at merge.
* **Scope creep into replay, revaluation, landed cost, negative stock:** all keep refusing tracked items (CQ-12, design 9); any extension needs its own design.
* **UI contract drift between tracks:** mitigated by merging the API contract first (S2.0) and mirroring only error codes/types.
* **Stale roadmap state text** ("Not started") may mislead agents: handoff correction needed (section 1).

## 13. Recommended first slice

**S2.0** (engine opt-in and caller enumeration, no migration, plus the S2 API contract in `docs/COORDINATION.md`). It depends on no open owner decision: it implements design 5.2 and T13 exactly as approved, changes no behaviour for any user (nothing opts in), carries no migration number, and unblocks both the backend chain (S2a onward) and the Codex UI planning. The first migration slice after it is S2a (company 0056, allocated in `docs/INTEGRATION-STATUS.md` first), which also needs no owner decision. The only owner-gated slices are S3c (OQ-1), the attribution rule of S4a (OQ-2), the surfacing in S2f/S5 (OQ-3, activation only) and the phase boundary (OQ-4).


## P-STOCK remainder (2026-12-14): what is still NOT done in 3.8C and why
After the reassignment wiring every implemented 3.8C service has an HTTP surface or is gated, and nothing else is source-verified as service-without-route (reads of balances, traces and settings, the expiry correction and the reassignment are all routed). Remaining, each with its blocker:
| Item | Blocker | Owner of the unblock |
|---|---|---|
| S2f activation of tracking per company (offline Admin) | OQ-3 acknowledgement not implemented (D-488); gate stays default OFF | owner decision, then Cloud |
| S3c expired-stock disposal exit | OQ-1 (CQ-16 mapping shape) | owner |
| S6 returns of tracked goods | commercial-return slice dependency (OQ-5) | dependency, then Cloud |
| S4a posting part (tracked count adjustment) | OQ-8 | owner |
| Reservations (R, D-257; `docs/PHASE-3.8C-RESERVATIONS-CONTRACT.md`) | needs a company migration (owner exact-hash authorization) | owner, Cloud drafts |
| UI for the expiry correction and the reassignment | design and implementation by Codex against the two contracts | Codex |
