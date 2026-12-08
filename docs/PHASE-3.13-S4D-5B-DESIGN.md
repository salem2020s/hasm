# Phase 3.13 S4d-5b: delivery revenue posting (design)

Status: DESIGN PROPOSAL (team, 2026-12-08), docs only. No code, no test, no migration file, nothing activated, no decision row. Backlog item A-3 (`docs/ROADMAP-BACKLOG-2026-12-08.md`); closes OR-17 of `docs/OWNER-DECISION-REPORT-3.13-2026-12-08.md` (class TECH, team). Nothing here is an owner decision; every choice the sources do not settle is in section 8 and is OPEN.

Sources read: OR-17 in the owner decision report and in `docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md`; `docs/PHASE-3.13-S4D-6-DESIGN.md` (sections 3.4, 5, row S4d-5b); `docs/PHASE-3.13-S4D-6-ZERO-VALUE-ADDENDUM.md`; D-204, D-353, D-471 (P1-3) in `docs/DECISIONS.md`; migration 0053 and `CompanySchema.RevenueRecognitionRecord.cs`; `RevenueRecognitionRecordStore.cs` and `CommercialRevenueAccountingEffect.cs`. `docs/ACCOUNTING-REFERENCE-PLAYBOOK.md` was not opened for this document: it adds no source for a rule used here. Status marks: VERIFIED = read in the file named; NOT VERIFIED = not read or not run.

## 1. Conclusion (OR-17)

A 5b implementation fits WITHOUT a new migration; migration 0053 suffices for the record (see section 4 for the evidence and its limits). The work is code only: a kind-1 write path in the record store, the delivery branch of the revenue effect, and tests. It stays inert (ClearingEnabled false, no production registration) until S4d-8. OPEN questions in section 8 do not change this conclusion; only Q-5b-3 could, and its default keeps it.

This is a design finding, not an accounting decision. It rests on reading 0053 and the code; the 5b implementation PR must re-run the table checks in section 4 against a real 5433 cluster (NOT VERIFIED here: nothing was run).

## 2. Scope

In: the delivery of a symmetric (2,2) separate-mode pair posts revenue and the unbilled receivable (Dr unbilled receivable U, Cr revenue, per the carrier matrix) in the approval transaction, and writes the kind-1 record (header per attempt and one line per delivery line) in the same transaction. Amounts are allocated from the approved ORIGINAL order-line terms (D-471 P1-3).

Out: the invoice-side reconciliation (S4d-6d, kind 2, already designed), returns and credit notes (S4f), the D-351 recovery path, the rounding method for partial events (OR-2, section 8 Q-5b-4), tax (the judge keeps Pending for taxed documents), activation (S4d-8). Direct-mode invoice revenue already posts today and is untouched.

## 3. Current state (VERIFIED by reading)

- The pure planner and judge exist (S4d-5a, D-353): proportional allocation from approved snapshots, residual on the final event, finality derived from `PriorQuantity + EventQuantity == Quantity`, over-allocation refused. The judge returns Ok for the delivery event of a symmetric (2,2) pair with no tax and the accounts present, else Pending `accounting_configuration_missing`.
- `CommercialRevenueAccountingEffect.ApplyAsync` returns Pending `accounting_delivery_revenue_disabled` for any role other than a direct-mode invoice, so a delivery posts nothing today. The comment there says the missing input is the cumulative recognised gross and discount per source line.
- Migration 0053 is merged and holds the kind-1 and kind-2 record (two append-only tables, deferred outcome-aware check, late-link and cancel guards). Nothing writes kind 1 yet: `RevenueRecognitionRecordStore` has `InsertHeaderAsync` (generic over kind) and `InsertReconciliationLineAsync` (kind 2 only), and no kind-1 line insert.
- D-353 recorded the open reading (OQ-1 of the S4d-6 design): allocate from the ORDER line, not the delivery's own sealed quote. D-471 P1-3 (owner) decided the order line's original terms. OQ-1's recommended default and P1-3 agree.

## 4. Does 0053 suffice? Evidence

Question (OR-17): must the order-line reference be stored beyond 0053?

What the planner needs per delivery line: the order line's approved gross, discount and net and quantity; the prior cumulative quantity, gross and discount recognised against that order line by earlier live deliveries.

| Need | Where it is | Evidence |
|---|---|---|
| Recognised gross, discount, net, quantity, final flag of an earlier delivery line | kind-1 line columns Quantity, Gross, Discount, Amount (net), IsFinal | `CompanySchema.RevenueRecognitionRecordLine`; 0053 header text "kind 1 lines name the document line recognised, its quantity, gross, discount and net (net = gross minus discount) and the final flag". VERIFIED |
| Which delivery line, and its physical issue | `DocumentLineId`, outbound event and event line (goods) | same file; 0053 guards (event line of the same document and line, same quantity). VERIFIED |
| Which order line a delivery line executes | the document link table (the executing link of the delivery line into its order line), which existing guards already lock and the store already reads for invoices (`InvoiceLinksAsync`, `ReturnLinkedAsync`) | the join exists for kind 2 (the line names the link and delivery line); the delivery-to-order link table read for kind 1 is NOT VERIFIED here beyond the pattern; 5b must confirm the link kind and columns in code |
| The order line's original approved terms | the order document's sealed line pricing (`DocumentQuote.Lines`, sealed at approval) | `CommercialDocumentService` record `DocumentQuote` and the sealing at approval. The exact column holding the per-line sealed pricing is NOT VERIFIED |
| Prior cumulative per order line | derived: sum of live kind-1 lines whose delivery line links to that order line | no stored aggregate needed; the "live" test already exists (`StoredRecognition.IsLive`) |
| One recognition per delivery line, whole quantity | 0053 line guard (whole quantity, no other live line for the same document line or event line) | 0053 header comment. VERIFIED |
| Idempotency and a stable key | header PK (document, kind, attempt), event key `commdoc:<document>:accounting:revenue`, journal UNIQUE | 0053 CREATE TABLE and header text. VERIFIED |

Result: the order-line reference is NOT stored in the record, and does not need to be. It is derivable through the link table and the order's sealed quote, and every amount the planner needs as "prior" is stored on the kind-1 lines. Storing a second copy would be redundant and could drift from the link table. D-354's list therefore needs no new row for 5b, and OR-9 is not engaged.

Limits of this finding (each is fail-closed if wrong): (a) if the link read cannot give exactly one order line per delivery line, 5b refuses (Pending, never a guess); (b) if the order line's sealed terms are not readable as gross, discount and net exactly, 5b stays Pending `accounting_snapshot_not_representable` (the existing code for a non-representable snapshot); (c) if either proves structurally impossible at implementation, the fix is an additive record column inside D-354's recognized-amount list, handled per OR-9, and 5b stops there instead of working around the record.

## 5. Design

### 5.1 Flow (inside the delivery's approval transaction, after its own locks)
1. The delivery document row is already locked FOR UPDATE by the approval; the delivery lines are locked FOR NO KEY UPDATE in line order (0045 order, as for the kind-2 path), BEFORE reading any prior recognition.
2. Judge the event (existing judge). Refused aborts the approval; Pending writes nothing and does not abort.
3. For each delivery line: read the source order line through its link; read the order line's original sealed terms; read the live kind-1 lines of all delivery lines linked to that order line (prior quantity, gross, discount). Refuse (not Pending) if the sum of prior quantity plus this event exceeds the order line quantity (`accounting_event_exceeds_document`, existing).
4. Plan with the existing pure planner. Result: lines, `NoJournalRequired`, or a refusal.
5. Outcome 1: create the journal through the existing journal service with the key `commdoc:<delivery>:accounting:revenue`, then insert the kind-1 header (attempt from `NextAttemptAsync`) and its lines (new store method, code only). Outcome 2 (planner returns no journal, zero reasons of the addendum): header and lines, no journal, outcome and zero reason as in the addendum section 3.
6. The deferred 0053 check validates at commit that the journal is balanced, carries the key and equals the recorded amount; a mismatch aborts the whole approval.

### 5.2 Idempotency and source key
- Event key `commdoc:<delivery document>:accounting:revenue` (0053 CHECK on kind 1). The journal source key is UNIQUE among non-cancelled journals; the header PK allows one live attempt per document and a new attempt only after the previous journal is Cancelled.
- A repeated approval (retry, replay) finds the live header or the keyed journal and returns the existing effect without a second journal (the direct-mode invoice path already does the same: `KeyJournalAsync`-style lookup). A journal without a header, or a header without a journal for outcome 1, is the inconsistency the S4d-6 design maps to `accounting_effect_missing` and the derived finding; 5b never repairs it silently (recovery is D-351).

### 5.3 Concurrency
- Two deliveries of the same order line approved concurrently: both read "prior". The order line has no row lock in the delivery path today. To make prior deterministic, 5b locks the SOURCE ORDER LINE row FOR NO KEY UPDATE after the delivery lines, always in order-line id order (same discipline as the 0045/0052 lock order), then reads prior. Whether the order line row may be locked by the delivery approval without conflicting with the 0045 order is NOT VERIFIED and must be proven by a two-session test on the 5433 cluster before the code is accepted.
- READ COMMITTED is already required by the 0053 guards; the order-line lock makes each later writer see the earlier one's committed rows.

### 5.4 Period gate and reversal
- Period: the journal service already refuses a posting in a closed or locked fiscal period; the delivery approval is aborted by that refusal (no partial state: record and journal are in one transaction). Whether a closed period should instead leave the delivery Pending is Q-5b-2.
- Reversal and cancellation: 0053's cancellation guard prevents a delivery with a live kind-1 header or an uncancelled keyed journal from leaving Approved or changing party, currency, date or mode. Cancelling the journal frees the key and permits attempt n+1 only through the recovery path (D-351, not pre-empted, section 2). 5b adds no reversal logic.

### 5.5 Inertness
No production registration of the delivery branch, `ClearingEnabled` stays false, the judge's Pending `accounting_delivery_revenue_disabled` stays the production result; the 5b code runs only in a test composition, as 6d does for the invoice side. S4d-8 activates.

## 6. Tests required when implemented
Pure and unit: planner with record-derived prior; refusal paths (no order link, two order lines, non-representable snapshot, exceeded quantity). PostgreSQL integration on the isolated 5433 cluster only: header and lines persisted with the journal, deferred check failures abort, idempotent retry creates no second journal or header, two concurrent deliveries of one order line (the order-line lock, no duplicate or over-recognition), closed period abort leaves no record, zero-value outcome 2, cancel guard blocks, a delivery after a cancelled attempt stays refused without recovery. AR/EN texts for any new reason code (none expected: existing codes cover section 5.1). Independent accounting and security review before merge.

## 7. Dependencies
S4d-6c (0053, merged), S4d-6a and 6d (planner and reconciliation, for the invoice side and the shared release method), OQ-1 reading recorded (D-471 P1-3). Activation depends on OR-2 (partial rounding, owner direction D-472 P1-3 "cumulative allocation", with the NOT VERIFIED measurement of backlog A-2) and on S4d-8.

## 8. Questions for the owner (all OPEN; none decided here; recommended defaults are fail-closed)

| # | Question | Recommended default | Owner needed |
|---|---|---|---|
| Q-5b-1 | If the order is revised or the order line's terms change after a partial delivery was recognised, which terms govern later deliveries? D-471 P1-3 says original terms and never silently repriced, but a revision of an approved order is not addressed by the sources read. | The terms sealed at the order's FIRST approval govern all deliveries of that line; if the line's sealed terms differ from those recorded on a prior live kind-1 line, 5b refuses and keeps the delivery Pending for review. | Only if the owner wants later revisions to apply. |
| Q-5b-2 | A delivery approved in a closed or locked period: abort the approval (current journal behaviour) or leave the delivery Pending? | Abort (nothing posts, approval fails), the existing journal behaviour; no new workflow. | Yes if Pending is wanted (a workflow change affecting stock timing). |
| Q-5b-3 | If the order-line link or sealed terms cannot be read exactly (section 4 limits), may a record column be added? | No: 5b stays Pending and the need is reported. A column is a recognized-amount record change inside D-354's list, handled per OR-9. | Per OR-9 (OPEN, backlog row 5). |
| Q-5b-4 | Rounding of partial events: the S4d-5a planner prorates each event from the line total (the D-353 M1 refusals); the owner direction of D-472 P1-3 is cumulative allocation. Which applies at activation? | Cumulative allocation per D-472 P1-3, as the inert variant of the planner, after the A-2 measurement and an independent accounting review. Not a 5b design choice. | No (owner direction exists); recorded here so 5b does not choose. |
| Q-5b-5 | Non-base currency, taxed documents and fractional minor units on a delivery. | Stay Pending (`accounting_snapshot_not_representable`, tax Pending of the judge); no new capability in 5b. | Yes only for tax recognition on deliveries (S4d0 matrix). |

## 9. Risks
Order-line locking (5.3) is the one concurrency point the code must prove. The prior-recognition join adds a read per delivery line; it is bounded by the live kind-1 lines of one order line. Acceptance by 5b alone proves nothing about activation (OR-2, S4d-8, V-12).
