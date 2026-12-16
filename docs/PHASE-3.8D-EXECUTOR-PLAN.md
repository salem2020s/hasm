# Phase 3.8D: atomic replay executor, implementation plan

Status: **PLAN ONLY, revision 2 (after the independent review `review-records/PR-216-executor-plan-review.md`: 5 Medium, 3 Low, all addressed; section 11 maps each finding to its place). Nothing in this document is implemented, and no code is written until the plan has been independently reviewed and the lead has released the first slice.** Branch `feature/3-8d-executor`, from main `4b52fd5` (PR 48 merged: the impact preview, the plan-execution database layer, company migration 0036, plan storage and approval services, execution disabled).

Authoritative sources: `docs/PHASE-3.8D-PLAN-EXECUTION-DESIGN.md` revision 3 (sections 2, 3.1 to 3.7, 5, 6, 8; the design is the source of truth, this plan only slices it), `docs/PHASE-3.8D-TRANSITION-MATRIX-DECISIONS.md` (TM-D1 to TM-D14), D-044, D-045, D-215. This plan invents no accounting rule and no architecture decision; where the design leaves a choice it is listed in section 9 for the reviewer.

**Out of scope, untouched (separate owner contracts):** revaluation (Q3, `PHASE-3.8D-REVALUATION-CONTRACT.md`) and method conversion (Q4, `PHASE-3.8D-CONVERSION-CONTRACT.md`). The method-immutability guard is not changed. Adjustments and stocktakes stay refused (TM-D14).

---

## 1. The owner's mandatory safeguards, verbatim

**Q1 (X1-A), recorded in the design header (owner, 2026-11-21):**

* preserve all existing CHECKs, triggers and immutability; never relax or replace an existing safeguard;
* an entry-level guard refusing unauthorized back-dated movements;
* the replay exception only for an operation bound, in the same DB transaction, to the single execution of an approved plan;
* every replayed operation and entry bound to the plan's approved item/warehouse closure;
* segregation of duties and Open fiscal periods enforced;
* no unauthorized reversals of original, event, storno and rebook operations;
* transactional consistency and an auditable execution record;
* never a client-controlled session flag or a general back-dating bypass;
* historical accounting records and traceability preserved.

**Q2 (X2 to X8), design section 9, APPROVED with mandatory safeguards:**

* **X2:** preserve the original effective dates; replay only in Open periods; reject Soft Closed and Final Closed.
* **X3:** the approver is never the creator, last editor or submitter of the plan or of the related stock document; execution follows the approved separation of duties.
* **X4:** dedicated scoped permissions and an Inventory Cost Approver role; no automatic widening of existing roles.
* **X5:** refuse a second replay plan on a position already affected by an executed epoch.
* **X6:** refuse unsupported reversals affecting an executed epoch, including original, event and rebook operations.
* **X7:** the source stock document follows normal approval; a document bound to a pending plan cannot be posted through normal posting.
* **X8 (D-215):** the original posted business stock document is counted once for Trial; internal replay operations and auto-generated compensation entries consume no additional Trial transactions.

*Note outside the quotation (not owner wording): the Inventory Cost Approver preset is an OPEN owner question; no preset exists, and nothing in this plan creates one.*

**Q3:** revaluation stays in 3.8D scope under a separate accounting contract; it needs independent accounting review and explicit owner approval before any financial execution; it does not block the ordinary replay increment.
**Q4:** conversion design work approved under D-044/D-045; the method-immutability guard is NOT changed until an independent review and explicit authorization.
**Q5:** migration-guard hardening is a separate security workstream; this design complies by construction (N17).

**Q1, before execution:** the full PostgreSQL safety, concurrency, rollback, audit, restore and migration tests, including N1 to N29 (and the additional N30 to N32), must pass.

---

## 2. What exists on main (the baseline every slice builds on)

| Part | State |
|---|---|
| Planner `CostFlowSnapshotService.LoadCompensationPlanAsync` (read-only; history, comparison, classification evidence, compensation lines, fiscal dates, live re-authorization), `CostFlowComparison`, `CostReplay*`, `CompensationCalculator` | merged |
| Database layer, company migration 0036: nine append-only tables, entry/operation/posting guards, deferred completeness checks (3.4), byte-exact closure hash, X5, X6, X7, next-sequence rule and deferred position check | merged, additive, forward-only, reviewed |
| `CompensationPlanService` (storage) and `CompensationPlanApprovalService` (approve, reject, cancel, stale) | merged; internal; **no endpoint, no registration**; permission codes `company.compensationplans.create` and `.approve`, privileged, no preset |
| Per-company runtime role: **SELECT only** on the four execution tables (execution, its journals, epoch members, epoch lineage); INSERT only where the storage/approval services write | merged (review M1); tests `PlanExecutionRuntimeRoleDisabledTests`, `PlanExecutionDisabledTests` |
| Engine barrier `backdated_not_supported` (`InventoryCostingService`, entry date earlier than the position's last date) and the equivalent barriers in negative-stock, stocktake and adjustment paths | **unchanged**, still the only application answer to a back-dated request |
| Database N1 to N32 tests, written against a TEST-ONLY INSERT grant (`PrepareRuntime(executorGrant: true)`) | merged |

So today: the database accepts an epoch only from a writer holding INSERT on the four tables, and nothing in the application writes one.

---

## 3. What the executor is (design section 5, mapped to the code seams)

One company transaction, READ COMMITTED with locks first, all or nothing:

1. **Idempotency** (N21): an execution row exists for the plan: return it, write nothing.
2. **Locks, ALL of them, up front** (section 6 gives the inventory and why): the company posting/structure advisory lock (`CompanyBranchService.LockKey1/2`); the positions of the closure by (warehouse, item) as `LockPositionsAsync`; the plan row; then, in one fixed order, every further row lock that steps 5 to 8 and the compensation journals take (documents, warehouses, items, units, journal numbering counters, accounts, branches, periods `FOR SHARE`). After step 2 no step takes a blocking lock; the audit stream lock is taken by the first audit append and stays the last lock (section 6).
3. **Re-plan** on this same connection and transaction under the EXECUTOR's permissions (the planner overload of section 4, E3, contract in L3); every fingerprint and the closure hash must equal the approved ones. If not: **roll the execution transaction back first**, and only then mark the plan stale in its own short transaction (revision re-checked there), so the second transaction never waits on a plan row that the first still holds. Stale is not applied for executor-permission failures, cancellation, budget, serialization or transient errors.
4. **Audit and execution row**: execution id, the audit event 1154 (subject = plan, `TargetUserId` = execution id), then the execution row naming the audit event and (deferred) the posting.
5. **Storno** per affected original operation in global descending entry order: storno operation (natural kind, `reverses_operation_id` NULL), its `EpochMember` row (role 1) before its entries, entries with entry-level reversal links.
6. **Event**: posted through the NORMAL posting path inside its own savepoint (`PostInWorkAsync`); the plan-scoped hook inserts the event operation's member row (role 2) before its entries; the position date is written with `GREATEST` (3.5).
7. **Rebook** in global ascending (date, original entry id) order: rebook operations, members (role 3), entries with the replayed amounts, lineage rows.
8. **Verify** position totals and layers against the replay's proposed final state (mismatch rolls everything back); create the compensation journals as DRAFT journals under the existing journal approval policy (TM-D9); mark the plan `executed`; the deferred checks of 3.4 run at commit.

The executor is the only code that may write the four execution tables and the only code that may obtain the barrier exception; there is no setting, flag or parameter that does either (Q1).

---

## 4. Slices (each about 1 to 2 days, independently reviewable, in dependency order)

Legend: **[X]** = this executor workstream. **[CI]** = depends on the **compensation and accounting integration** workstream. **[P]** = depends on the **close-probe extension and compensation repair** workstream. Every slice is a Draft PR from current main; it merges only after its independent review and exact-head CI. **Nothing is enabled before E5, and the runtime INSERT grant does not ship even in E5 (section 7).**

### Changes to EXISTING production paths (all of them, and the treatment each one gets)
Every one of these touches a path that every ordinary posting, reversal or read uses. Each gets the same four proofs in its slice: **(1) an ordinary-path pin** (a test that the ordinary request returns exactly what it returns today: same codes, same rows, same written dates); **(2) the existing suites unchanged** (posting, reversal, costing FIFO and average, transfers, adjustments, stocktake, period close, the costing and snapshot suites; no assertion edited); **(3) mutation proofs** (removing the new condition or the guard fails a named test); **(4) an inertness proof**: the change is guarded so that it acts only for a plan-bound document, an `EpochMember` operation or an `EpochWriteScope`, and a dedicated test runs the ordinary scenario with the plan and epoch tables empty and shows identical results and rows.

| # | Existing code changed | Slice | What changes | Guard that makes it inert |
|---|---|---|---|---|
| 1 | engine barrier `backdated_not_supported` (`InventoryCostingService`) and the position write | E2a | an earlier date is accepted only under an `EpochWriteScope` AND when the database condition holds for that entry | scope absent: no new code runs; scope present without a member row of this transaction: the barrier answers as today |
| 2 | position `last_effective_date` write (`GREATEST`, design 3.5) | E2a | the written date is `GREATEST(old, entry date)` | equals the entry date on every ordinary path (pinned); `f_589a0a19` untouched (N6) |
| 3 | `PostInWorkAsync` (normal posting function): the plan-scoped member hook for the event | E2b | inserts the event operation's member row before its entries, only when an `EpochWriteScope` is passed in | parameter absent on every ordinary call: no code runs |
| 4 | normal posting service: `document_bound_to_plan` answer (N13) | E2c | refuses a document bound to a proposed or approved plan before the database does | one indexed lookup of the live-plan index by document; the plan table is empty until a plan exists |
| 5 | reversal service: `operation_rewritten_by_epoch` answer (N14, N27) | E2c | refuses the reversal of an operation that is an epoch member or has stornoed entries, before the database rule | one indexed lookup of `EpochMember` and of the lineage table; empty until an epoch exists |
| 6 | snapshot readers (`CostHistorySnapshot`, `CostFlowSnapshot`, `ClassificationEvidence` readers): refuse histories that contain epoch members (design section 6, X5/X6 for readers) | E2c | `plan_on_epoch_position` / epoch-history refusal | one indexed lookup of `EpochMember` per position set; empty until an epoch exists |

### E1. Replay derivation (pure, no database write) [X] (about 1 day)
`EpochSchedule`: from the planner result (comparison changes, proposed steps, revised trace, closure) derive the exact ordered list of epoch operations: storno entries in global descending entry id, the event, rebook entries in global ascending (date, original entry id), with the expected rebook amount per entry and running figures, the deterministic (position, sequence) key of every entry, the expected final quantity and value per position (with the open layers of the revised trace passed through, NOT yet their identity, sequence or source: that is E1b), and the lineage map (original to storno to rebook). Transfers are paired across positions, equal-date legs keep their original sequence (N29). Refuses what section 6 of the design refuses (obligations, settlements, reversals in history, adjustments, mixed provenance, unposted journals, closed periods, closure with an executed plan) as far as the planner's data shows it, and, fail closed: changed entries that are not a contiguous suffix of their position (`epoch_not_a_suffix`), a transfer with exactly one changed leg (`epoch_partial_transfer_unsupported`: the engine writes a transfer as a unit and a FIFO mirror layer follows its out leg; a widening needs a reviewer and owner decision), a rebook order that is not ascending (date, original entry id) (`epoch_order_inconsistent`), a storno order that would drive a position below zero (`epoch_storno_negative`), and any plan whose signed-sum ledger proof disagrees with the revised trace (`epoch_schedule_inconsistent`). Epoch members already in the history are refused by the readers (E2c), not here (the snapshot carries no epoch flag).
* **Tests:** unit and property tests only: the schedule reproduces `CostReplay`'s final state for FIFO and average, single- and two-warehouse chains, both directions with equal dates (N29 derivation), every refusal of section 6. No database, no grant. **Changes no existing code.** Review-driven additions (PR 219): the allow-list of `PlanExecutionDisabledTests` is by type identity with the exact shape pinned (static function, data records, no task, no service or database type); the written order of the rebooks, the totality of the end-state proof over the closure, and the item of every entry are checked; `Fingerprint` is a plain hash and is NOT the T2 epoch digest.

### E1b. Epoch content as data and the T2 epoch text [X] (about 2 days; pure, no database write) [implemented in PR 221]
Split out of E1 (T2 design section 13, change 1; ODC review of PR 219, M1). **Dependency: E1b lands before E2b and before slice A's commit-time epoch comparison** (E2b's tests compare positions, layers and values with this content; slice A compares the rebuilt text with the signed digest). Stacked on E1; no existing code is changed. Scope:
* **L lines:** every layer an event, storno or rebook creates (a receipt makes one, a transfer in one mirror per consumed layer in the same order), with its arrival sequence on the position (the engine's `max + 1` in write order), its entry as (position, entry sequence), its ordinal, and its source layer as a deterministic key, never an engine id or uuid.
* **C lines:** every consumption row, including the storno's `restores` rows that give back exactly what the original consumed, and a stornoed inflow's whole untouched layers; keyed by (position, entry sequence, ordinal).
* **R lines:** the post-epoch remaining quantity and amount of every layer the epoch creates, consumes or restores.
* **O lines (metadata):** the deterministic operation key E2b will write, the source type and id (the event as `execution-posting`, a storno as `replay-storno`, a rebook as `replay-rebook`), `reverses-operation` NULL, and the creator as an input.
* **P lines (T2 follow-up S1):** per-position running totals: baseline and final quantity and value, last sequence, open layers.
* **The byte-exact T2 epoch-text builder** with T2's known-answer vectors, and **the schema-pinning test 4c** (T2 section 12) unless slice A takes it.
* **Proofs inside the derivation:** the engine's own planner (`CostingMath.PlanFifo`) recomputes every outflow and must equal the replay's amount; for FIFO the open layers sum to each position's quantity and value at the baseline and the end and equal, in order, the open layers of the revised trace; a stornoed receipt's layers must be untouched at that moment (`epoch_layer_consumed`).
* **R3 (ODC delta confirmation of PR 219): the P lines change T2's epoch-text format** (T2 4.4, message version `hasm-replay-v4`). Before slice A this needs a T2 amendment with a new message version and recomputed known-answer vectors; E1b must not emit P lines into the signed text under v4.
* **Tests:** unit and property tests (an independent layer ledger as oracle), mutation proofs, and a PostgreSQL oracle test that performs the same epoch through the REAL `InventoryCostingService` (reversals, event, rebooks) and compares every entry, layer, consumption, remaining figure and position row with the derived content. Nothing is registered, no caller exists.
* **R2 (ODC delta confirmation of PR 219): the caller allow-list is enforced by IL or reflection in E2 and E3.** The name-based reachability tests cannot see code in a type whose name does not match (for example an extension method in another class); from E2 on, the set of types and methods allowed to reference `EpochSchedule`, `EpochContent`, the scope and the writers is enforced by an IL or reflection scan with a positive control, not by names. The CALLEE side (ODC T2/N6: a reflective `Activator.CreateInstance`, a `MethodInfo.Invoke`) landed in E1b: `PlanExecutionDisabledTests.AssertCalleesPermitted` scans the IL of `EpochSchedule`, `EpochContent` and their closures and refuses every call outside the permitted set, with a positive control. T1 (an allow-list of plain member types, so `IDisposable`, `Array`, `MethodInfo` and `object` members are refused) landed there too. The CALLER side stays an E2a requirement.


### E2a. The guarded exception in the engine [X] (about 1.5 days; existing-path changes 1 and 2)
**Specification (the scope alone never opens anything):**
* **The database condition is re-read per entry.** Even when an `EpochWriteScope` is present, for every entry whose date is earlier than the position's last date the engine executes the database check "the entry's operation is an `EpochMember` of an execution whose `created_xact` is THIS transaction" (the same condition the 0036 guard enforces, one indexed query by operation id). No member row of this transaction: the barrier answers `backdated_not_supported` exactly as today. The scope is a statement of intent, never evidence.
* **The scope is unforgeable by construction.** `EpochWriteScope` is a sealed class with a **private constructor**; the only way to obtain one is `EpochWriteScopeFactory.Create(CompanyAuditedWork work, Guid executionId)`, a method of the executor's own assembly part, bound to ONE `CompanyAuditedWork` (one transaction, one connection) and to one execution id. The scope carries that transaction; the engine compares it with the transaction of every call and refuses any other (`epoch_scope_wrong_transaction`). The scope cannot be stored, cached or passed to another unit of work.
* **Only the executor may call the factory.** Enforced by test (below), not by convention: `internal` visibility alone would let any code in the Infrastructure assembly and every `InternalsVisibleTo` assembly call it.
* The position's last date is written with `GREATEST(old, entry date)` (3.5); `f_589a0a19` stays unrelaxed (N6). The other barriers (negative stock, stocktake, adjustments) are not changed (TM-D14, TM-D13a).
* **Requirements carried from the ODC confirmation of PR 221 (Lows T3 and T4), with the IL machinery of the caller scan above:**
  * **T3, do not trust arbitrary record constructors and accessors.** The callee scan of `PlanExecutionDisabledTests` accepts any constructor and any `get_`/`set_` of any backend record, struct or enum. E2a limits "other plain data" to an explicit list of the types the derivations actually use (the snapshot, comparison and replay records) and/or requires a permitted accessor to be compiler-generated (an auto-property) and a permitted constructor to be the record's primary or a compiler-generated one. **Negative controls:** R1 (a NEW backend record whose hand-written property getter writes a file, read in `Derive`) and R2 (a NEW backend record whose constructor writes a file, constructed in `Derive`) must each fail the test.
  * **T4, scan field access.** `CalleesOf` follows only method operands, so `ldsfld`, `stsfld` and `ldsflda` are invisible. E2a refuses `stsfld` and `stsflda` entirely and refuses `ldsfld` of any backend type other than the Epoch types' own literals and the compiler's closure caches (`<>9...`). **Negative controls:** R3 (a read of a static field of a NEW backend static class, `Hook?.Dispose()`, and a write, `Counter++`) and R4 (a delegate held in a NEW static field, invoked through the allowed `Enumerable.Select`) must each fail the test.
* **Tests (E2a):** N6, N12, N16, N22, N23 (with the executor-level variant: the application still answers `backdated_not_supported` before the database guard for every ordinary request); the ordinary-path pin (the written date equals the entry date; a unit test); **a scope without a member row of this transaction is refused with `backdated_not_supported`**; **a scope created for another transaction is refused** (`epoch_scope_wrong_transaction`); a scope used after its transaction ended is refused; **an IL scan (token based, in the style of the audit-constant scan of `PlanExecutionDisabledTests`, with a positive control) shows that only `CompensationPlanExecutor` (and its nested types) references the factory and the scope constructor**; **mutation proofs: removing the per-entry member check, and removing the transaction binding, each fail a named test**; the inertness test of existing-path changes 1 and 2; `InventoryCostingTests` and every existing costing, posting and period suite unchanged.

### E2b. Entry-level storno and rebook writers and the event hook [X] (about 1.5 days; existing-path change 3)
`EpochWriter` (internal, requires an `EpochWriteScope`): insert operation, then its `EpochMember` row, then entries; storno entry mirrors its original exactly on the original date with the entry-level link (FIFO: restores the layer and consumption rows the original issue consumed, as the existing reversal does; average: the running figures advance by sequence); rebook entry writes the replayed amount; lineage rows. The event hook in `PostInWorkAsync` (plan-scoped member row first, inside the savepoint) takes the scope as an optional parameter.
* **L2 (ODC review of PR 221): the E2b oracle must also compare entry dates and operation rows.** The E1b engine oracle compares every entry, layer, consumption, remaining figure and position row except dates and the operation rows (kind, effective date, source, key, creator); the writers of E2b write those, so their oracle compares them against the derived plan and the O lines of the epoch text.
* **Tests (writer level, under the test-only grant, no orchestration):** N2, N4, N7, N9, N10, N11, N20, N26, N30, the writer part of N27; positions, layers and values equal E1's expectation for FIFO and average; `ReconcileAsync` empty. Existing-path change 3: ordinary-path pin (every `PostInWorkAsync` caller unchanged), the posting suites unchanged, a mutation proof (the hook runs only with a scope), the inertness test.

**E2b implementation notes and E3 prerequisites (PR 689, recorded once, not decided here).**
* **O line of the event vs the real event posting.** The T2 O line of the event (E1b `EpochText.FromEpoch`) states key `epoch:<plan>:2`, source type `stock-posting` and source id `execution-posting`. The E2b hook leaves the event to the ordinary `PostInWorkAsync`, which writes its own key `stock_document:<document id>` and source `stock_document` / document id. The signed epoch text and the commit check must agree with what the database holds, so E3 (with a T2 amendment if the signed text changes) must either amend the event O line to the posting's real key and source, or give the hook a key and source override carried only by the scope. E2b's oracle therefore compares the event operation's kind, date, member row and entries, not its key or source.
* **Execution row first.** The event posting takes its posting id from the execution row of the SAME transaction (company migration 0036 refuses a plan-bound document otherwise: `document_bound_to_plan`). E3 must insert the execution row, with the posting id it names, before it calls `PostInWorkAsync` with the scope; without that row the posting fails closed (`epoch_execution_missing`).
* The writers take plain plan data (`EpochOperationPlan`, `EpochEntryContent`, `EpochLineagePlan`), not the derivation types, so the engine stays unreferenced by the E1 reachability pin.
* **Review of PR 689 (Opus), recorded once.**
  * **O-line fix (L-3).** Migration 0043 (`f_ed7de326`) rebuilds the O line from the rows and prints `execution-posting` only when an operation's source id EQUALS the execution's posting id; it is permanent. The fix that works with 0043 as it is: a key and source override carried ONLY by the scope for the executor's event (key `epoch:<plan>:2`, source type `stock-posting`, source id = the execution's posting id). Amending the O line to the posting's ordinary key and source would need a NEW migration. E3 chooses the override unless the owner decides otherwise.
  * **Lock order (L-3).** E3 takes the company advisory lock (`CompanyBranchService` "HBRC") BEFORE any storno writer, exactly as an ordinary posting does, so that epoch writers and ordinary postings never invert the lock order (design section 6). E2b takes no lock of its own beyond the position locks.
  * **Caller scan (L-4).** E2b adds no IL caller scan for `WriteEpochOperationAsync`, `WriteEpochLineageAsync` or `PostInWorkAsync(..., epoch)` (plan R2: enforced from E2 on). Inertness holds transitively (only the executor may create a scope, `PlanExecutionEpochScopeTests` A06), but E3 must add the by-identity scan of these callers, with a positive control, and must now also pin the derivation output types the writers consume (the name-based `EpochScheduleReachabilityTests` cannot see them).
  * **Defence in depth, not testable today (M-1).** (1) `epoch_event_unsupported` for tracked items: `PostInWorkAsync` never passes the tracking opt-in, so the document check (`ResolveLines`) refuses a tracked item first; the guard in `ExecuteAsync` is for a future caller that opts in (the other three variants, issue-counter override, settlement and negative-stock exception, are tested). (2) `epoch_execution_missing` (`EventPostingIdReader`): the member row of the event is written first and has a foreign key to the execution row, so a scope of an execution that does not exist in this transaction is refused there (tested: `A_scoped_event_posting_for_an_execution_that_does_not_exist...`); the reader's own refusal can only fire if the member insert passed, which the database prevents.
  * **Scoped replays (L-1).** A scoped call for an already posted document, or for a costing key that already exists, now fails `epoch_event_already_posted` instead of returning the existing posting (tested).

### E2c. The service answers and reader refusals [X] (about 1 day; existing-path changes 4 to 6)
The normal posting service answers `document_bound_to_plan` (N13), the reversal service answers `operation_rewritten_by_epoch` (N14, N27 service part), and the snapshot readers refuse histories with epoch members, each before the database does. Today only the database (0036) refuses these.
* **Tests:** N13, N14, N27 service part, N15 (the planner refusal `plan_on_epoch_position`), the reader refusals; for each change: ordinary-path pin, the posting, reversal, costing and snapshot suites unchanged, mutation proof (removing the lookup fails the named test while the database backstop still refuses), the inertness test (identical results and rows with empty plan and epoch tables).

* **Note L-2 (review of the plan revision): the executor's own event posting must not be refused by change 4.** The refusal `document_bound_to_plan` is skipped ONLY for a call that carries the `EpochWriteScope` of THAT plan's execution (the same unforgeable, transaction-bound scope as E2a, never a flag or a parameter anyone can pass); the posting service verifies, through the same per-entry database condition, that the plan bound to the document is the plan of the scope's execution. **Tests of both sides:** an ordinary posting of the plan-bound document is refused (`document_bound_to_plan`); the same posting with the scope of the plan's execution is accepted; a scope of ANOTHER plan's execution, or of another transaction, does not lift the refusal.

### E3. Executor orchestration [X] (about 2 days)
`CompensationPlanExecutor.ExecuteAsync` (internal, **unregistered**, no endpoint): steps 1 to 8 with the lock inventory of section 6, the re-plan, stale marking after rollback, audit 1154, execution row, verification, mark executed, idempotent return; new permission code `company.compensationplans.execute` (catalog, privileged, no preset, no system migration while no preset holds it).
* **The re-plan overload (contract, review L3).** An internal overload of `LoadCompensationPlanAsync` that: runs on the **same connection and transaction** as the executor (it opens no connection); **asserts READ COMMITTED** (refuses another isolation level); loads the executor's permissions **live**; uses the same command budget mechanism; runs **after** the step 2 locks are held; and uses **the same planner core as the approval** (the same code path computes the seven fingerprints and the closure hash, so they are comparable). **Race test:** an ordinary posting on a closure position waits for the execution at the position lock and neither sees nor changes half of an epoch; the re-plan sees the state the locks protect.
* Compensation journals are behind an interface `ICompensationJournalWriter` whose default implementation **refuses** a plan that has compensation lines (`compensation_not_integrated`, fail closed); a plan without lines can execute cost-only. E5 tests that the registered writer is the real one and that the refusing default is registered nowhere in production.
* **Note L-1 (review of the plan revision) for the lock inventory and its tests:** (i) the normal posting path also creates the posting's own journal through the journal and numbering services (`NumberingService` reads the numbering rule `FOR UPDATE`) AFTER the stream lock of step 4 would be taken: the numbering rule and counter, the accounts and the inventory-accounting rows belong in the step 2 inventory (items 4 and 5 of section 6) and E3 enumerates them by reading that path; (ii) FIFO layer rows are locked `FOR UPDATE` by storno and rebook after step 4: that is safe ONLY because every writer takes the position lock first (the engine's documented order), so section 6 states this as the one explicit exception to "no blocking lock after step 4", pinned by a test that attempts the opposite order and sees the engine's own lock order hold; (iii) PostgreSQL does not list row-level locks in `pg_locks` (only while someone waits), so the lock-set test of section 6 uses a TEST-ONLY recorder of every locking statement the executor issues, with its step number (or `pgrowlocks` where installed), not `pg_locks` tuple locks; the deadlock test (which includes an ordinary journal creation) remains the decisive proof.
* **Tests:** section 8 (the table of N tests with their proving tests), the rollback matrix of section 8, the structural X8 pins of section 9, the concurrency and lock tests of section 6, fresh and upgrade migration, masking and SoD. **Not enabled:** the runtime role keeps SELECT only on the four tables; the executor runs only under the test-only grant.

**E3 implementation notes (branch `feature/3.8d-e3-local`, inert; recorded once).**
* `CompensationPlanExecutor.ExecuteAsync(user, company, plan, grant)`: internal, sealed, unregistered, no endpoint; the runtime role still holds SELECT only (tests run under the test-only grant). Lock protocol: section 6.1 (D-562).
* T2 (design 13, E3): the executor takes the signed grant file as input, writes the grant, the audit event 1154, the execution row and the grant use in the one transaction, and fails closed without a grant (`grant_required`). It recomputes the epoch digest from its own re-plan and refuses a different one before writing (`epoch_differs_from_the_signed_epoch`); 0043 repeats it at commit.
* The event's cost operation carries the identity the signed epoch names (key `epoch:<plan>:2`, source `stock-posting`, source id = the execution's posting id), read from the execution row of the same transaction and applied ONLY when the posting carries the scope (review L-3 of PR 689, the override option; no migration).
* Re-plan: `CostFlowSnapshotService.LoadCompensationPlanInWorkAsync`, the same planner core as the approval (`PlanCoreAsync`), on the executor's transaction, READ COMMITTED asserted.
* SoD: the executor differs from the creator (design 4: "the approver may execute"); nothing stricter is invented.
* `ICompensationJournalWriter` with the refusing default (`compensation_not_integrated`) only; the real writer is CI.
* Not done here: carrying the D-215 binding requirement of section 9 into `docs/INTEGRATION-STATUS.md` and the Phase 4.2 entry of `docs/ROADMAP.md` (lead-owned coordination files; left to the lead); the test-only statement recorder of L-1 (iii) (replaced by the `NOWAIT` lock-presence probe and the deadlock tests, which are the decisive proof).

### CI. Compensation and accounting integration [CI] (separate workstream; about 1 to 2 days plus its own review)
`CompensationJournalWriter` (the real `ICompensationJournalWriter`): from the approved compensation lines create the compensation journals as DRAFT journals in the same transaction under the existing journal approval policy (TM-D9), ONE journal per affected original posting (amended 2026-12-16, CI-Q2: the bucket of the TM-D11 computation is not a journal granularity; header branch = the original posting's journal header), **source key = plan id + bucket with a SYSTEM source** so a repeat cannot create a second set (A6, TM-D12) and the journals are identifiable as automatic (X8/D-215), original accounts and original period (D-044, TM-D8(a)); `CompensationPlanExecutionJournal` rows; the plan's lines equal the journals' lines (verified before commit). **Additive company migration M-A** (number to be allocated by the lead; I do not pick one): a deferred check that every compensation-line bucket of the plan has its `CompensationPlanExecutionJournal` row at commit (the database backstop of TM-D9/A6 in the style of 0036), required before enabling per the review's ruling.
* **Tests:** journal balance and accounts valid (TM-D4), dates permitted (TM-D8), fingerprint unchanged, original journals and operations untouched (hash-identical), idempotent source key, rollback with the epoch, the ledger totals of E1 132, E2 120, E6 156 after posting, the close probe's cost-ledger versus general-ledger comparison; **the matching X8 structural pin** (section 9): every compensation journal carries the system source key of its plan and bucket and the SYSTEM source with the executing user as creator (amended 2026-12-16, CI-Q1: identifiable as automatic by source and key prefix, never by the creator column); M-A refuses a commit with a missing bucket row.
* **Depends on:** E3 (the interface) and the existing journal service. **Blocks:** E5.

### P. Close-probe extension, compensation repair and audit-verification block [P] (separate workstream; about 1 to 2 days)
The close probe's failed-journal check is extended to compensation journals; the probe blocks the period while compensation drafts are pending and reconciles after they post; the repair action re-creates a CANCELLED compensation draft (TM-D5). Design section 5 names both as **prerequisites for enabling execution**. **If the owner chooses (a) and (b) of the T2 question (section 7): (b) belongs here** as a second probe: a fiscal period cannot be closed while it contains a replay whose audit event does not verify against the audit key held outside the database; it gets its own test (a replay with a forged audit row blocks the close; a genuine one does not).
* **Tests:** a cancelled compensation draft blocks the close and can be repaired; pending drafts block, posted drafts reconcile; N28 with the extended probe; the audit-verification probe test (if (b) is chosen).
* **Depends on:** CI. **Blocks:** E5.

### E5. Registration and full-matrix verification [X] (about 1 day)
* The executor is registered in the container and `ICompensationJournalWriter` is the real writer (a test pins that the refusing default is registered nowhere in production). **The runtime INSERT grant is NOT part of E5** (section 7).
* **Tests:** the full N1 to N32 matrix, the cost and ledger E tests, the restore drill (N18) and the upgrade migration run with a **test-scoped GRANT, applied by the test to the disposable database, whose privilege list is exactly the future catalog entry** (INSERT on the four tables), so the production behaviour is proven before the grant exists; `PlanExecutionRuntimeRoleDisabledTests` stays as it is (the production catalog still refuses the runtime role); `PlanExecutionDisabledTests` changes only where it names the executor (registration now exists; still no route, preset or endpoint).
* **Depends on:** E3, CI (with M-A), P, and the independent review of the whole path (the combined diff of E1 to E3, CI and P).

### Sequence and parallelism
```
E1 -> E1b -> E2a -> E2b -> E2c -> E3 ----------\
                          \-> CI -> P ----> E5 (registration, full matrix)
                                              \
                       endpoint slice (later phase) + owner T2 decision --> runtime INSERT grant
```
E1 to E2c (E1b included) are sequential and reviewable one by one; E1b must land before E2b. CI and P start once E3's interface is merged and run in parallel with E3's review. Nothing on the E1 to E5 path can execute anything in production: **the grant has not returned and no caller exists.**

---

## 5. What stays disabled, and until when

| Disabled | Until | How it is enforced |
|---|---|---|
| Any write to the four execution tables by the runtime role | the **first real caller (the endpoint slice) AND the owner's T2 decision** (section 7), not E5 | `CompanyRuntimePrivileges` SELECT only; `PlanExecutionRuntimeRoleDisabledTests` (42501) |
| The executor (internal class; registered only in E5; `EpochWriteScope` not constructible elsewhere) | E5 registers it; nothing calls it | `PlanExecutionDisabledTests`, the IL scan of the factory |
| The barrier exception | only under an executor-held `EpochWriteScope`, and only for a member of this transaction's execution (re-read per entry) | E2a tests (member check, transaction binding, mutation proofs), N6, N12, N16, N23 |
| Executing a plan that has compensation lines | E5 (after CI) | `compensation_not_integrated` in E3 |
| Any endpoint, route or UI for plan creation, approval or execution | a later phase | route-table test |
| Any preset holding `create`, `approve` or `execute` (X4 open) | owner decision | catalog and system-database tests |
| Revaluation, method conversion, adjustments and stocktake replay, reversal replay (M6), obligations and settlements | their own contracts | refusals of design section 6 |

---

## 6. Lock order and the audit-stream rule (review M5)

`CompanyAuditedWork.AppendAuditAsync` takes the business stream lock immediately and requires it to be the LAST lock of the transaction. The executor appends audit 1154 at step 4 and the event's posting appends its own audit event at step 6, after which rebook, the event's posting locks and the compensation journals would take further locks: an ordinary transaction that holds such a lock and waits for the stream lock would deadlock with the executor.

**Decision: take every lock that steps 5 to 8 and the compensation journals need in step 2, in one fixed order (option A of the review). I do not pre-allocate audit ids and do not change the audit trail (option B).** Justification: the audit trail is the authenticated, hash-chained record, and an executor-only way to allocate event ids in advance would be a change to the most security-critical component, for an advantage (a later stream lock) that locking up front already gives. Cost: the executor holds its locks a little longer, which the closure bound (planner limits) and the single-writer model of N8 accept.

**Lock inventory of step 2 (fixed order; enumerated and pinned in E3 by reading the code paths that take them):** (1) the company posting/structure advisory lock; (2) the closure positions by (warehouse, item); (3) the plan row; (4) every row `PostInWorkAsync` locks for the event's document (document, its warehouses, items and units, in its own order); (5) the compensation journal creation's rows (journal numbering counters if a draft takes a number, accounts and branches `FOR SHARE`); (6) fiscal periods `FOR SHARE`. After the first audit append (step 4) the executor takes no blocking lock: it only inserts new rows into tables whose uniqueness is already protected by a lock held in step 2.

**Tests (E3 and CI):**
* **Deadlock test:** an ordinary posting on a closure position, an ordinary journal creation and an ordinary period close are started against the executor at each of its steps (test hooks pause the executor after step 2, after step 4 and after step 6); every transaction finishes, none ends in 40P01, and exactly the right ones wait.
* **Lock-set test:** the set of non-`RowExclusive` relation locks and tuple locks held by the executor's transaction right after step 4's audit append equals the set held just before commit (nothing blocking is taken after the stream lock).
* The posting's own audit append inside the event savepoint is accounted for: it takes the stream lock a second time (already held), and a rolled-back event savepoint restores the audit state as `CompanyAuditedWork` does (N9).

### 6.1 E3 lock-order protocol, as implemented (written before the code; D-562)

This is the binding protocol of `CompensationPlanExecutor` (slice E3). It refines the inventory above after reading every code path steps 4 to 8 run (the posting service, the costing engine, the journal draft creation, the inventory-accounting resolution and the triggers of company migrations 0006, 0014, 0034, 0036, 0038 and 0043). Where it differs from the list above, the reason is given.

**The hazard it removes.** Every company transaction appends its audit event last, and that append takes the business stream lock S. A transaction X that does NOT take the company posting lock (`HBRC`) can hold a row lock R and then wait for S. If the executor holds S (from step 4) and then requests R, the two deadlock. So every R the executor can request after its first audit append is taken BEFORE it, in step 2. Transactions that DO take `HBRC` first (every stock posting, reversal, adjustment, stock document mutation, negative-stock settlement, branch change) cannot hold anything the executor needs: they wait at `HBRC`, which the executor takes first.

**Step 2, fixed order (all in the executor's own company transaction, READ COMMITTED, before any audit append):**

| # | Lock | Mode | Why here, and in this order |
|---|---|---|---|
| L1 | company posting/structure advisory lock `HBRC` (`CompanyBranchService.LockKey1/2`) | transaction advisory, exclusive | the first lock of every stock posting; serialises the executor against every stock writer |
| L2 | the plan's event stock document | `FOR UPDATE` | the posting takes it right after `HBRC` (`StockDocumentService.Load(..., true)`) |
| L3 | the warehouses of the document and of the plan's closure, in id order, then their branches in id order | `FOR SHARE` | the posting's `ResolveWarehouses` (warehouses, then the branch); the branch is also the journal's branch (foreign keys) |
| L4 | the plan item, then every group of its group chain (root last), then the inventory settings row | `FOR SHARE` | the posting's `ResolveLines` locks items BEFORE the cost positions; an item master change locks the item and then the item's positions (company migration 0057), so items must precede positions here too (**deviation from the list above, which put positions second**) |
| L5 | the fiscal periods covering every date the epoch writes (the event date, every storno and rebook date), by start date | `FOR SHARE` | a period close updates the period row and then appends its audit event; the posting (`FiscalPeriodGate`) and the entry triggers (0034, 0036) take these rows after step 4 |
| L6 | the inventory-accounting accounts the event posting books (inventory, receipt counter, issue counter and the other accounts of the resolved configuration of the item's group), in id order | `FOR SHARE` | the posting's `EnsureConfiguredAsync` and the draft journal's foreign keys; an account change updates the row and then appends its audit event |
| L7 | the cost positions of the closure that exist, in the engine's order (warehouse, item) | `FOR UPDATE` | the engine's own lock; a missing position is created later by the event posting under `HBRC` (no other writer can create it) |
| L8 | the plan row | `FOR UPDATE` | plan approve, reject, cancel and stale lock it and then append; the execution insert trigger (0036) and the executed-status update lock it again (already held) |
| L9 | the costing engine's operation-key advisory lock of the event key `epoch:<plan>:2` | transaction advisory, exclusive (re-entrant) | the engine's `FindReplayAsync` takes it inside the event posting, after step 4 |

**After step 4 the executor only:** inserts new rows (operations, members, entries, layers, consumptions, lineage, the posting and its lines and events, the draft journal and its lines, the grant use); updates rows it already holds (positions, the plan); takes foreign-key `KEY SHARE` locks on rows it already holds `FOR SHARE` or stronger (documents, items, warehouses, branches, accounts, positions, plan) or on rows no concurrent transaction can lock `FOR UPDATE` (the signer key: it is never deleted and its revocation is a non-key update, compatible with `KEY SHARE`); re-takes locks it holds (`HBRC`, the operation-key lock, S, the plans, positions and periods), which never waits.

**The one explicit exception (design L-1 (ii)).** FIFO layer rows are locked (`UPDATE`, and `FOR UPDATE` by the engine) by storno, event and rebook after step 4. This is safe ONLY because every layer writer is the costing engine, which always holds the position lock first (L7), and every engine caller takes `HBRC` first. No transaction outside `HBRC` locks a layer row.

**Not taken, on purpose.** The namespace advisory locks of master data (`HINV`, `HCOA`, `HFCA`, `HIAC`) are NOT taken: no ordinary posting takes them, and adding them only to the executor would create lock-order edges that exist nowhere else. The rows those namespaces protect are taken individually (L3 to L6).

**Residual, accepted and stated.** An inventory-accounting configuration saved and committed between L6 and the event posting (a different configuration version) makes the posting lock accounts that are not in L6. A concurrent account change that then waits for S can deadlock with the executor; PostgreSQL aborts one of them (40P01) and the executor's transaction is rolled back completely (no partial effect; the grant is not consumed, so the same grant can be used again within its window). Correctness is never affected; only availability in that double race.

**Re-plan, stale and rollback.** The re-plan runs on the same connection and transaction, after L1 to L9, under the executor's live permissions, asserting READ COMMITTED; it uses the same planner core as the approval. A fingerprint or closure-hash difference rolls the execution transaction back FIRST and only then marks the plan stale in its own short transaction (revision and Approved status re-checked under that transaction's plan lock); a failure of that second transaction still answers `plan_stale` and changes nothing. Permission, cancellation, budget, serialization, deadlock and transient failures never mark a plan stale. Every failure at any step rolls the one transaction back: nothing of an epoch is ever committed partially, and a re-run after a crash starts from the unchanged state. A re-run after a commit returns the existing execution and writes nothing (idempotent, N21).

**Tests that pin the protocol (E3):** the deadlock tests (an ordinary journal draft and post, a period close of an epoch date, an item master change of the plan item, an account change of a booked account, a cancellation of the SAME plan row (the adversary locks the plan row the executor holds), and an ordinary stock posting on a closure position, each started while the executor is paused after step 2, after step 4 and after step 6: all finish, none ends in 40P01, and exactly the expected ones wait); the lock-presence probe (right after step 2, the rows of L2 and L4 to L8 are held (the branch row, L3, is not probed): a `NOWAIT` request of a conflicting lock from another connection fails with 55P03); mutation proofs: MANUAL runs by the reviewer, not automated tests (removing the fiscal-period `FOR SHARE` of L5 from step 2 makes the deadlock tests fail; the L4 and L6 mutations were not independently re-run).

---

### 6.2 Tracker: items carried to the wiring (endpoint) slice

| Item | Source | Implementing slice | Status |
|---|---|---|---|
| Stock-ledger document number on epoch rows: the executor's event operation carries source type `stock-posting` with the posting id (signed epoch, D-562), and storno/rebook operations carry no source; the stock ledger query (`Inventory/StockBalance.cs`) joins the document number only for `stock_document` / `stock_document_reversal`, so epoch rows show no document reference. Resolve `stock-posting` through the posting to its document. No accounting effect (reversal and later planning fail closed for epoch operations). | Review E3 L3 (`docs/review-records/3.8D-E3-review.md`) | the slice that wires execution (endpoint slice, section 7) | OPEN |
| Tighten `A_plan_is_found_and_executed_only_in_its_own_company` further when wiring exists (done for the refusal: it now pins the `CompanyDatabaseException` "The company database is not available."). | Review E3 L5 | the wiring slice | partly done |

## 7. T2 and the runtime INSERT grant (review M4)

After the INSERT grant returns, any holder of the per-company runtime database credential could write a complete, well-formed back-dated epoch directly (with a raw plan, approval and audit row), because the database compares ids and cannot authenticate the application user. **The grant has no product use until a caller exists.** Therefore:

* E5 registers the executor and proves the full matrix with a test-scoped grant, but **the runtime catalog grant (`CompanyRuntimePrivileges`, applied by `grant-company-runtime`) ships only with the FIRST REAL CALLER (the endpoint slice), together with the owner's decision on T2 below.**
* The SECURITY DEFINER writer of design 3.6 ("M-B") is **not a precondition**: as specified it does not close T2 against a holder of the runtime credential (that role holds EXECUTE on the definer function, and the database cannot authenticate the application user). What a database-only attacker cannot forge is the audit authentication code, whose key lives outside the database. M-B stays an optional design alternative that needs a `search_path` exception to the migration guard under the Q5 security process.

**OPEN, owner (question proposed by the independent review, verbatim):**
> "Before compensation-plan execution is enabled, do you accept that a holder of the company's runtime database password could write a complete, well-formed back-dated replay directly in the database, provided that (a) every execution must carry its audit event, whose authentication code is made with the audit key held outside the database, and (b) a fiscal period cannot be closed while it contains a replay whose audit event does not verify against that key? Or do you require prevention inside the database (the SECURITY DEFINER writer of design 3.6, which needs a `search_path` exception to the migration guard under the Q5 security process), knowing that it does not stop an attacker who controls the application process itself?"

Status: **OPEN, owner.** If (a) and (b) are chosen, (b) goes into slice P with its own test (section 4). If prevention inside the database is chosen, that is a separate security workstream and slice that this plan does not pre-empt.

---

## 8. Tests of design section 8, by slice, with the test that proves each

"Existing" names a test already merged (PostgreSQL, `tests/integration/Hasm.Database.IntegrationTests`); "E3 new" a test written in that slice (class `CompensationPlanExecutorTests` unless stated). N25 is conditional on design 3.6 (not built).

| N | Proving test | First proven / re-run in |
|---|---|---|
| N1, N22 | existing `PlanExecutionGuardTests.N01_*`, `.N22_*` | merged; re-run every slice; extended E2a |
| N2 | existing `PlanExecutionEpochTests.N02_*` | E2b writer level |
| N3 | existing `PlanExecutionPlanTests.N03_*` (database) and `CompensationPlanApprovalTests.N03_*` (service); E3 new: executor refuses the creator and a non-independent user | E3 |
| N4 | existing `PlanExecutionGuardTests.N04_*` | E2b |
| N5 | existing `PlanExecutionPlanTests.N05_*` | merged; re-run |
| N6 | existing `PlanExecutionGuardTests.N06_*`; E2a new: `GREATEST` never lowers | E2a |
| N7 | existing `PlanExecutionGuardTests.N07_*` | E2b |
| N8 | existing `PlanExecutionEpochTests.N08_*`; E3 new: two concurrent executors | E3 |
| N9 | existing `PlanExecutionEpochTests.N09_*` (two tests); E3 new: the real event posting inside `PostInWorkAsync`'s savepoint, rolled back and continued | E2b, E3 |
| N10 | existing `PlanExecutionEpochTests.N10_*` (accepts the stock-period guard's messages explicitly, `RefusedByPeriod`) | E2b |
| N11 | existing `PlanExecutionEpochTests.N11_*` | E2b |
| N12 | existing `PlanExecutionGuardTests.N12_*` | E2a |
| N13 | existing `PlanExecutionEpochTests.N13_*` (database); E2c new: the service answer `document_bound_to_plan` | E2c |
| N14, N27 | existing `PlanExecutionEpochTests.N14_*`, `.N27_*` (two); E2c new: the reversal service answers `operation_rewritten_by_epoch` | E2c |
| N15 | existing `PlanExecutionEpochTests.N15_*`; E2c new: the planner refusal | E2c |
| N16, N23 | existing `PlanExecutionGuardTests.N16_*`, `.N23_*` | E2a, re-run every slice |
| N17 | existing `PlanExecutionCatalogTests.N17_*` (must stay green; E3/CI add objects only through M-A, extending its counts explicitly) | every slice; CI |
| N18 | existing `PlanExecutionCatalogTests.N18_*` (data with a real executed epoch, written by the executor) | E3, E5 |
| N19, N31 | existing `PlanExecutionEpochTests.N19_*`, `.N31_*` | E3 |
| N20 | existing `PlanExecutionEpochTests.N20_*` | E2b |
| N21 | existing `PlanExecutionEpochTests.N21_*` (database); E3 new: the executor returns the existing execution and writes nothing | E3 |
| N24 | existing `PlanExecutionPlanTests.N24_*` and `CompensationPlanApprovalTests.N24_*` (stale per fingerprint) | E3 re-plan |
| N26, N30 | existing `PlanExecutionEpochTests.N26_*`, `.N30_*` | E2b |
| N28 | existing `PlanExecutionCatalogTests.N28_*` (two, database); E3 new: the REAL period-close service racing the executor; CI/P: with the extended probe | E3, P |
| N29 | existing `PlanExecutionEpochTests.N29_*` (SQL level); E1 unit derivation; E3 new: real executor, both directions | E1, E3 |
| N32 | existing `PlanExecutionPlanTests.N32_*` | E3 |
| E1 132, E2 120, E6 156 cost side | E3 new `Executes_E1_E2_E6_on_the_cost_side` (positions, layers, values, originals hash-identical, `ReconcileAsync` empty) | E3 |
| E1/E2/E6 ledger side, drafts post, probe reconciles and blocks while pending | CI new, P new | CI, P |
| Fresh and upgrade migration; masking and SoD; FIFO and average; single- and two-period | E3 new; upgrade through `PlanExecutionMigrationCompatibilityTests` (existing) | E3, CI (M-A) |

**Rollback matrix (E3, one injected failure per row; each must leave every table byte-identical and the plan still approved, except where stated):** the eight points of section 5 of the design (after step 1 to after step 8) **and** the eight the review added: (a) between an epoch member row and its entries; (b) inside the event savepoint, rolled back and continued (N9); (c) mid-storno (after some storno entries); (d) mid-rebook; (e) a verification mismatch (step 8); (f) a failure of the compensation journal writer (CI); (g) a failure at commit (a deferred check refuses); (h) cancellation of the request; and (i) a failure of the stale-marking transaction after the rollback (the plan stays as it was, the caller still gets `plan_stale`).

---

## 9. Trial counting, D-215 and X8 (review M3)

There is no counting path to test yet: `TrialEntitlementPolicy` has `posted_business_transactions` `NotEnforced` ("No posting module exists yet"; Phase 4.2 builds it). So E3 and CI do not test a counter; they **pin the structural facts a counter will rely on:**
* **E3:** the event's document has **exactly one stock posting** (the execution's), the one the normal posting path creates; **epoch operations (storno and rebook) carry no document and no posting of their own**; the execution creates no other stock posting.
* **CI:** every compensation journal carries a **system source key** (plan id + bucket) and the SYSTEM source (`Automatic`); the creator column holds the EXECUTING user (the column is mandatory and the audit trail must name who caused the entry; review ruling CI-Q1, 2026-12-16), so the journals are identifiable as automatic by source and key prefix, never by the creator. The Phase 4.2 Trial counter excludes them by `Source = Automatic` AND the `stock-compensation:` key prefix, never by CreatedBy/PostedBy.

**Binding requirement for Phase 4.2 (recorded here and carried into `docs/INTEGRATION-STATUS.md` and the Phase 4.2 entry of `docs/ROADMAP.md` by the E3 slice; quoted, not restated).** D-215, owner text (verbatim): *"APPROVED: Count each unique, user-originated posted business transaction once at its first successful posting. Draft, submitted and unposted documents do not count. Internal replay epochs, automatic compensation journals, system-generated accounting entries and internal technical operations do not count separately. Cancellation does not refund an already consumed Trial transaction. A separate, user-originated posted reversal or adjustment counts if it is itself an independent business transaction. Enforce the 100-transaction limit atomically under concurrency. Never double count the same transaction through its stock, invoice and ledger effects. Keep this consistent with the previously approved Phase 3.8D X8 decision."* X8 (design section 9, verbatim): *"the original posted business stock document is counted once for Trial; internal replay operations and auto-generated compensation entries consume no additional Trial transactions"*. Phase 4.2's counter must carry its own test that a replay epoch and its compensation journals add nothing to the count.

---

## 10. Migrations

* **E1 to E3, E5, P: no migration.** The nine tables, the guards, the deferred checks, the closure hash, X5 to X7 and the next-sequence rule are company migration 0036, merged. The permission code `execute` and (later) the grant are catalog changes; the engine scope, writers, hooks, service answers, executor, probes are application code.
* **CI: one additive company migration, M-A** (the deferred compensation-bucket completeness check, section 4): **number to be allocated by the lead; I do not pick one.** It must keep N17 green (the test's counts are extended explicitly) and is subject to the migration guard.
* **M-B (design 3.6 definer function): not planned**, not a precondition (section 7); only if the owner chooses prevention inside the database.

---

## 11. Review response, and choices still open

| Finding | Addressed in |
|---|---|
| M1 scope specification and proofs | section 4, E2a |
| M2 four further existing-path changes (here six items including the position write) | section 4 table, E2a to E2c |
| M3 structural X8 pins and the Phase 4.2 binding requirement | section 9, E3, CI |
| M4 grant only with the first caller and the owner's T2 decision; owner question verbatim, OPEN; M-B dropped as precondition; (b) in P | sections 4 (E5, P), 5, 7 |
| M5 lock order against the audit-stream rule | section 6 (option A, justified, with tests) |
| L1 proving test per N, and the missing rollback points | section 8 |
| L2 roll back first, then mark stale | section 3 step 3, rollback matrix (i) |
| L3 planner overload contract and race test | section 4, E3 |
| X4 note outside the verbatim text | section 1 |

Choices still left to the reviewer: whether E2c should be split further (the three existing-path changes are small and share one proof pattern, so I keep one PR), and whether the lock inventory of step 2 is complete (it is enumerated in E3 by reading the journal and posting paths, and pinned by the lock-set test).

---

## 12. Process

Each slice: its own branch from current main, Draft PR, targeted tests through the CPU gate, one full local PostgreSQL suite on the final head, hosted CI on the exact head, an independent review (separate agent, full diff against main, recorded in `docs/review-records/`) with no open Critical or High finding, then merge under the autonomous merge policy. This plan is reviewed before any implementation starts.
