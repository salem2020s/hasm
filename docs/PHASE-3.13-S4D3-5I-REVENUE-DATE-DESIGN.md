# Phase 3.13 slice S4d3-5i: revenue date when the invoice carries the revenue (OR-1, P1-1R) - implementation design

Status: DESIGN ONLY (docs, no code, no migration allocated, no protected file touched). Written 2026-12-10. Accounting-critical: an independent accounting review is required before any code (not yet done: NOT VERIFIED). Nothing here activates posting: production registers no accounting effect until S4d-8, and `ClearingEnabled` stays false.

This document EXTENDS, and does not repeat, these existing texts: `docs/PHASE-3.13-S4D3-5-IMPLEMENTATION-PLAN.md` (slice "S4d3-5i", scope sentence), `docs/PHASE-3.13-S4D3-COGS-CLEARING-DESIGN.md` (shapes, per-link attribution, returns, periods), `docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md` (entries P1-1 and OR-1), `docs/OWNER-DECISION-REPORT-3.13-2026-12-08.md` (OR-1), `docs/ACCOUNTING-REFERENCE-PLAYBOOK.md` (AR-12, AR-13), `docs/PHASE-3.13-S4D-6-DESIGN.md` (pairing, lock order), `docs/PHASE-3.13-S4D-5B-DESIGN.md` (delivery-based recognition).

## 1. Decision this design implements

- D-471 P1-1 A (2026-12-07): in separate mode with BOTH document types invoice-based, the INVOICE carries the single revenue event and the delivery carries none ("shape 2").
- D-527 ODP-02 = A (owner, 2026-12-09; recorded in `docs/DECISIONS.md`, branch `docs/owner-decisions-odp-2026-12-09`, PR 697, at the time of writing): revenue is recognised at TRANSFER OF CONTROL (IFRS 15.31 and 15.38); the related cost of sales follows IAS 2.34; which document carries the entry must not dictate the recognition date; duplicate revenue is forbidden; closed-period safeguards stay intact; cross-period cases without an approved design remain Pending (fail-closed). Alternative not chosen: B (invoice date).
- Limits stated by the owner decision and the references: IFRS applicability to a non-IFRS Syrian entity is PENDING-EVIDENCE (request R-01 in `docs/ACCOUNTING-EXTERNAL-RESEARCH-REQUESTS.md`; F-1); this design is the product rule for an entity that applies IFRS and accepted professional practice otherwise, and claims no Syrian legal or tax conclusion and no full IFRS compliance. No professional sign-off exists.

## 2. Scope and non-scope

IN scope (design, later implemented in one code slice, see section 11):
1. The date of the revenue journal and of the cost-of-sales reclass journal of a shape-2 invoice (separate mode, invoice-based revenue on both types).
2. The same-period case (control date and invoice approval in the same fiscal period): designed.
3. The mutual exclusion that makes duplicate revenue impossible between delivery-revenue and invoice-revenue.
4. The change of the S4b derivation from "document date" to "control date" for shape 2 (technical, D-327).

NOT in scope:
- Direct mode (one document executes the issue and carries the revenue; no change, see 3.1).
- Delivery-based revenue (S4d-5b/6a/6d, merged; unchanged, see 3.2).
- Tax (D-322, S4d-7; taxed documents stay Pending; nothing here selects a tax point or date).
- Returns of recognised goods (S4d3-6, blocked on O-3 and S3f); credit-note and reversal behaviour is only stated as a constraint (section 8).
- The 5k guard replacement (separate slice, see section 10).
- Rounding activation (S4d-8); only the consequence for 5i is stated (section 9).
- Any Syrian legal, tax or cash-basis treatment (R-01 to R-08).

## 3. The exact rule

Definitions (as built, read in `CommercialRevenueAccountingEffect.cs` step 5, `CommercialDeliveryRevenueEffect.cs`, `CommercialCogsReclassEffect.cs`): today every effect posts its journal dated with the APPROVING document's `DocumentDate` and runs `FiscalPeriodGate.CheckAsync` on that date. The delivery document's own `DocumentDate` is the issue document date already read by the COGS judge (`IssueDocumentDate`, refusal `cogs_revenue_before_issue` when the revenue document date is earlier than the delivery date of an attributed link).

Control date (this design's term) = the `DocumentDate` of the APPROVED delivery document that issued the goods, because the product records the physical delivery by that document (D-272: one delivery document per shipment, one physical event and one stock issue per delivered quantity). It is the product's operational proxy for the date control passes (IFRS 15.38 indicators: physical possession, present right to payment, legal title; no indicator is evaluated by the product). Where a company's facts mean control passes at another time (for example on acceptance), the product has no field for it: PENDING, see Q-1.

### 3.1 Direct mode (unchanged)
One document carries the issue and the revenue; the journal date stays the document date (as built). Control date equals the issue date of the same approval; no reading of another document. Not changed by 5i.

### 3.2 Separate mode, delivery-based revenue (unchanged)
The delivery carries the revenue (unbilled receivable) on its own date; the invoice reconciles (Dr receivable / Cr unbilled), never revenue again (AR-13, D-350, S4d-6d). Not changed by 5i.

### 3.3 Separate mode, invoice-based on both types (shape 2; this slice)
- Event owner: the invoice (D-471). The delivery posts NO revenue journal and carries no revenue event (as built: the judge returns Pending `accounting_delivery_revenue_disabled` for an invoice-based delivery; S4b reports it as `accounting_trigger_unresolved` until 5i).
- Journal date of the revenue journal AND of the COGS reclass journal: the control date, not the invoice date, when all linked deliveries share one control date within the same fiscal period as the invoice (section 3.5).
- What the invoice date does: it is the moment the revenue journal is CREATED and approved (the invoice carries and triggers the event, the approver, the audit event, the number); it is the document the customer is billed on; it bounds the control date from above (invoice date earlier than the delivery date stays refused: `cogs_revenue_before_issue`, the 5i test "invoice date before delivery date refused"). It does NOT set the journal date, does not choose the period of the revenue, and does not decide which document owns the event beyond D-471.
- What the invoice date still decides: the invoice's own period gate (the approval itself runs the gate on the invoice date and holds the period row FOR SHARE, lock order of `docs/PHASE-3.13-S4D-6-DESIGN.md`), and the sub-ledger or receivable aging date if a later design says so (nothing here changes it).
- Receivable at control date: Dr receivable / Cr revenue (AR-12, OR-1 example). Whether the right to payment is unconditional at control date (IFRS 15.105-108: receivable) or conditional (contract asset) is NOT decided by 5i: the approved mapping line of the type names the receivable account (D-350 wording); a shape-2 type posts to its mapped receivable account as the direct-mode path does. Any company policy that needs a contract-asset account for shape 2 is PENDING (Q-2). This design does not rename approved accounts.
- Cost of sales (IAS 2.34): the reclass `Dr C / Cr KC` is dated with the revenue (same control date, same period). The cost therefore lands in the period of the related revenue. The issue journal stays dated at the delivery (it is the stock movement, `Dr KC / Cr inventory`); in the same-period case issue, revenue and COGS reclass all fall in one period, so KC is zero at the period end for the invoiced quantity.
- Worked example (OR-1, same period): 10 x 100.00, cost 60.00 per unit; delivered 2026-03-30, invoice approved 2026-03-31, March open. Issue journal (dated 03-30): Dr KC 600.00 / Cr Inventory 600.00. Invoice approval creates (both dated 03-30): Dr Receivable 1,000.00 / Cr Sales revenue 1,000.00; Dr Cost of sales 600.00 / Cr KC 600.00. March: revenue 1,000.00, cost of sales 600.00, margin 400.00. Tax excluded. (The OR-1 example with delivery on 03-30 and invoice on 04-02 is the CROSS-PERIOD case: PENDING in Release 1, section 5.)

### 3.4 Interaction with D-272 and the S4d-5b/6a planner (merged)
- D-272 invariant "each physically delivered quantity generates exactly one inventory movement": unchanged. 5i writes no stock movement and no physical event; the delivery's own approval still executes its ONE event and ONE stock Issue (key `commdoc:<id>:physical:1`). The invoice in separate mode gets `PhysicalEffectResult.None`. 5i only reads delivered quantities and issue dates (derived, never stored).
- Planner (S4d-5b, `CommercialRevenuePlanner`) and the per-source-line recognition records of S4d-5b/6a: they are keyed by DELIVERY source line for delivery-based revenue. Shape 2 must NOT write those delivery recognition records (they mean "this delivery already carried revenue"); otherwise a later switch of the delivery type to delivery-based could reconcile the same quantity twice. The revenue amounts of the shape-2 invoice are the ORIGINAL source order-line terms (P1-3, D-471), allocated per link by the planner's cumulative rule (rounding: section 9). Whether the invoice-side recognition needs its own per-link record is a migration question (section 10), not decided here.
- S4d-6 pairing: the shape-2 invoice requires executing source delivery documents (links of kind 2); an invoice without an executing source stays refused (plan scope sentence of 5i). The invoice approval lock order is unchanged (invoice row, period gate, then source deliveries FOR SHARE, lines, then the COGS step takes its own account locks, COGS clearing design L5/M4).

### 3.5 Which dates and when the designed path applies
Let D = the set of linked delivery documents of the invoice approval (kind-2 links), c = each delivery's `DocumentDate`, p(x) = the fiscal period containing date x, i = the invoice `DocumentDate`.
- DESIGNED (posts): all links in D have the same date c, p(c) = p(i), and the period gate on c allows (open; Soft Closed only with the existing permission, section 4). Journal date = c.
- PENDING, fail closed (nothing posts, the approval continues, S4b keeps reporting the document pending): any link with p(c) different from p(i) (section 5); links with DIFFERENT dates c1 != c2 even inside one period (one journal has one date and one event key; splitting an invoice event into several dated journals needs a reviewed event-key design, Q-3); a missing or unreadable control date.
- REFUSED (as already designed): i earlier than any c (`cogs_revenue_before_issue`); invoice exceeding the unrecognised quantity (`cogs_invoice_exceeds_unrecognised`); shape-2 invoice without an executing source.
New stable codes follow the existing naming (for example `accounting_control_date_cross_period`, `accounting_control_date_split`); the exact strings are fixed at implementation and pinned in the refusal table test.

## 4. Period behaviour (all outcomes fail closed)

Per `docs/PHASE-3.13-S4D3-COGS-CLEARING-DESIGN.md` Periods bullet, and D-472 P1-6 (closed periods are respected):
- Final Closed period at the control date: no journal, `accounting_period_closed`, document Pending. Never posts into a Final Closed period, never reopens one, never moves the date to a later period to "make it fit" (that would be the invoice-date option B and breaks ODP-02).
- Soft Closed: posting only through the existing gate behaviour and the existing permission; 5i adds no new bypass and no new permission.
- Open: posts.
- Gate points: the invoice's own approval gate (on the invoice date, existing) AND a second gate on the control date inside the effect (as today's step 5, now on c), both with the period row FOR SHARE taken in the approval's lock order; the control-date period row is locked before any COGS account lock (a lock-order addition to be pinned by the deadlock test of S4d3-5 plus the 5i concurrency test).
- Revenue and COGS use ONE period decision: the revenue journal and the reclass are created in the same transaction and dated c; if the gate refuses either, neither exists (atomic, the approval does not post half an event).
- Close probe: the period close requirement for the pending event is computed on the CONTROL date for a shape-2 invoice (S4b currently uses the document date, D-327): derivation change, one SQL definition shared by the reconciliation section and the probe (D-327 rule), PostgreSQL parity test. Delivered-not-invoiced goods at a period end (cost still in KC, no revenue yet) is not a 5i case; the KC balance check of plan section 4 item 5 is the existing guard and 5i does not weaken it (whether that check blocks the close in every such case is NOT RE-VERIFIED here).

## 5. Cross-period cases

Delivery in period P, invoice in P+1 (the OR-1 example, delivered 03-30, invoiced 04-02):
- IFRS-consistent substance (IFRS 15.31/38, IAS 2.34; recorded in OR-1): revenue and cost belong to P. Posting them needs a journal dated in P by an invoice approved in P+1, i.e. back-dating into a period that is already past; the owner's policy is that closed-period safeguards stay intact and that no approved design exists for cross-period posting.
- DECISION for Release 1 (ODP-02 A as recommended in OR-1 "with the cross-period case kept Pending in Release 1"): every cross-period shape-2 invoice stays PENDING, fail closed, EVEN IF P is still open. No journal is posted, the approval is not blocked (S4b reports `accounting_control_date_cross_period`), the cost stays in KC, and the effect is never silently moved to P+1.
- Alternatives recorded, NOT designed (would need an approved design and independent review): (a) back-dating into an open or soft-closed P under the existing gate; (b) the delivery-based route (unbilled receivable at delivery, AR-13), which is the IFRS-consistent route and already exists for companies that deliver before invoicing: a company with routinely lagging invoices uses delivery-based types. 5i adds a user-visible explanation of the pending state pointing to that configuration (message catalogs AR and EN, no hard-coded text).
- Invoice in P, delivery in P+1 (the reverse): impossible as a valid state: the invoice date earlier than the delivery date is refused (`cogs_revenue_before_issue`), and a shape-2 invoice needs an executing (approved) source. Credit before delivery is not modelled.
- Recovery of a Pending cross-period document uses the S4d-8 recovery design (`docs/PHASE-3.13-S4D-8-RECOVERY-DESIGN.md`, step R7 for shape 2); R7 depends on this design and stays undefined for the cross-period case until a design for it is approved.

## 6. Idempotency, source keys and no duplicate revenue

- Revenue event key (as built): `commdoc:<invoice id>:accounting:revenue`; COGS event key: `commdoc:<invoice id>:accounting:cogs`; a Cancelled journal frees its key, a Reversed one keeps it (D-327). Replay of the same approval returns the same journal and creates nothing. Unchanged by 5i; no new key is needed for the designed single-date case.
- Mutual exclusion by construction, not by convention: (1) the event OWNER is derived from the two effective type mappings (carrier table, D-471): revenue triggers (1,1) means the invoice owns it and the delivery effect is judged `accounting_delivery_revenue_disabled` (cannot post); (2) delivery-based (2,2) means the delivery owns it and the invoice only reconciles. The two are disjoint because the derivation reads the same effective mapping version of BOTH types in the approval transaction (locked FOR SHARE, as the effect-time re-check in the COGS design); a mapping approved between delivery and invoice cannot flip the owner for documents already approved: an asymmetric or changed pair stays Pending `accounting_trigger_unresolved` (existing fail-closed behaviour, S4b M1), never posts a second revenue.
- Guard against a delivery that already carried delivery-based revenue (a recognition record or a journal under `commdoc:<delivery id>:accounting:revenue`) being invoiced as shape 2: the invoice effect refuses (new code to be fixed at implementation, same family as `cogs_invoice_exceeds_unrecognised`) and reports Pending, never posting. The reverse (an invoice-carried quantity later delivery-recognised) cannot occur because the delivery effect is disabled for invoice-based delivery types.
- Cumulative guard: per delivery line, the invoiced (kind-2 linked) quantity over all approved invoices never exceeds the executed quantity (existing `cogs_invoice_exceeds_unrecognised`), so one delivered quantity is carried by at most one revenue amount.
- Concurrency: two invoices approving against the same delivery line serialise on the delivery lines FOR SHARE plus the per-line quantity re-read under the approval's locks (S4d-6 lock order); the second sees the first's links. Pinned by a two-session PostgreSQL test (section 12).

## 7. COGS timing and the reclass (IAS 2.34)

- The carrying amount of sold inventory is an expense in the period in which the related revenue is recognised (IAS 2.34, read; `docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md` OR-1 and S-2). Therefore the reclass journal is dated with the revenue journal, c, and in the designed case both fall in p(i).
- The reclass amount is the per-link attributed cost, cumulative, residual to the finalizing event (COGS clearing design, unchanged), `Dr C / Cr KC` (or the recorded holder of each issued line; `issue_on_company_k` legacy lines record without reclass). The header names the single (K, C) pair per PR 430 review L-2 as the plan already requires.
- If the revenue journal is Pending (cross-period, split dates, closed period) the reclass is Pending too: never revenue without cost or cost without revenue (test: revenue and COGS in the same period or both absent).
- The pending state of the reclass uses the S4b required event `cogs` (D-383, `accounting_cogs_inconsistent` where applicable).

## 8. Reversal, credit note, return

- Reversal of the revenue journal by the existing journal reversal keeps the key (Reversed keeps it, so no automatic re-posting and no second revenue); re-creation after a Cancelled journal is the permissioned S4d3-5j operation (`company.commercialaccounting.recreate`, D-471 P1-2, ODP-05 separation), which must re-run the control-date derivation and all of section 3.5 at that time and may re-date only to the control date, never to the re-creation date.
- A closed control-date period at re-creation time: Pending again (fail closed); no re-dating.
- Credit notes and returns of shape-2 goods: designed in the COGS clearing design (return rows, not-yet-recognised first, return document date) and BLOCKED on O-3 and S3f (S4d3-6). Nothing in 5i posts a revenue reversal, credit or return; a return recognised before any invoice has no revenue to reverse (cost returns Dr R / Cr KC). The date rule for a return's revenue reversal is NOT designed here: PENDING (OR-3 and S4d3-6 own it; fail closed).

## 9. Rounding

ODP-08 = B (D-528, recorded): cumulative rounding on gross and discount; every measured unsupported composition stays Pending; ACTIVATION (S4d-8) only after the recovery gates pass. 5i: per-link amounts use the cumulative allocation the planner defines (each part is the difference of two cumulative amounts, the residual lands in the finalizing event); 5i does not change the planner, adds no rounding rule and, until S4d-8 activates cumulative rounding, a shape-2 invoice whose composition is unsupported stays Pending (`accounting_snapshot_not_representable` as today). Rounding does not affect the DATE rule, only amounts; the test (three 1-unit links of cost 0.02 over 4) is in the plan.

## 10. Migrations and protected files

- Plan says no migration for 5i. This design identifies two places where a migration MIGHT be needed, both NOT AUTHORISED and no number allocated (numbers are allocated in `docs/INTEGRATION-STATUS.md` only after authorisation): (1) a per-link or per-invoice-line record of the shape-2 recognition (control date and amount) if the derived-from-journals approach cannot give the planner its cumulative prior amounts (the same gap S4d-5b/6a closed for delivery-based revenue with its own record); classification under ODP-01 B: an additive record table is Class A (non-accounting-function, additive, independent review); (2) any new trigger or guard function enforcing "no second revenue for a delivery line" at database level is Class B (accounting/guard function: individual authorisation under D-354, independent database-safety review). The implementing slice states which, if any, it needs; the preferred reading is to use the existing records and refuse (Pending) where they cannot answer, which needs none.
- Protected files: this design is docs only and touches none (not `CLAUDE.md`, `docs/CLAUDE-OPERATIONS-REFERENCE.md`, `tools/verify/**`, `.github/**`). The implementation slice 5i touches none either by design.
- The protected guard function `f_8b49ace7` (the 0049 line guard whose COGS refusal is lifted by S4d3-5k, OR-11) is NOT part of 5i; it belongs to slice 5k, which needs the owner's explicit guard-replacement authorisation. 5i does not replace, call differently or depend on a changed `f_8b49ace7`. Whether shape-2 types can be configured depends on 5k (types stay refused by `cogs_revenue_timing_unproven` while it is not merged: plan section 4 condition 3); 5i code stays inert behind `ClearingEnabled=false` and the unregistered production effect until S4d-8.

## 11. Implementation outline (for a later code PR; not authorised by this document)

1. Control-date derivation (read-only SQL/service over the links and the delivery documents' `DocumentDate`), one definition used by the effect and by S4b (single SQL definition rule of D-327).
2. Shape-2 branch in the revenue effect: judge (existing carrier table), control-date derivation and section 3.5 classification, gate on c, planner with per-link original terms, Draft journal dated c under the existing key; then the COGS reclass effect dated c with the same decision.
3. S4b derivation and the close probe use c for shape 2.
4. Messages (AR and EN catalogs) for the new Pending reasons; the pending explanation; no UI change beyond existing reason display unless a UI task is registered in `docs/COORDINATION.md`.
5. Behind the existing flags; nothing registered in production.

## 12. Test plan (invariants; every test has a mutation proof)

Invariant tests (table-driven where noted; PostgreSQL integration on the isolated 5433 cluster only):
1. No duplicate revenue: shape-2 invoice twice (replay) one journal; two invoices on one delivery line never exceed the executed quantity; delivery (delivery-based) then invoice (shape 2) refused; switching a type mapping between delivery and invoice never produces a second revenue; exactly one revenue journal per delivery-line quantity across the whole chain (`Shape2_ExactlyOneRevenueJournalPerDocumentChain`).
2. Date: `Shape2_RevenueJournalDatedAtControlDate_NotInvoiceApproval` (same period, different days); revenue and reclass journals carry the same date (`Shape2_CogsReclassDatedWithRevenue`); direct mode and delivery-based dates unchanged (regression).
3. Periods: Final Closed control date no journal, no approval abort; Soft Closed with and without the permission; cross-period Pending even when P is open (`Shape2_ControlDateInClosedPeriod_StaysPending`, plus the open-P cross-period case); split dates Pending; invoice date before delivery refused; control date unknown Pending (`Shape2_ControlDateUnknown_StaysPending`); revenue and COGS never in different periods and never one without the other.
4. Table-driven judgement table (mode, trigger pair, delivery and invoice period relation, link dates single or split, period status) to {no journal, designed journal, Pending code, refusal code}, pinned so a new combination cannot pass silently.
5. S4b parity: derived pending state and close probe use the control date; PostgreSQL parity test against the service.
6. Mutation proofs: replacing the control date by the invoice date fails tests 2 and 3; removing the same-period check fails the cross-period test; dropping the exclusivity guard fails test 1; removing the Final Closed gate fails test 3; every mutation is shown failing, not only described.
7. Concurrency (two sessions): two invoices over one delivery line; invoice approval against a period close or period status change on the control date; invoice approval against a mapping approval; no deadlock in the documented lock order including the control-date period lock; replay under concurrency.
8. Rounding: three 1-unit links of cost 0.02 over 4; cumulative residual lands in the finalizing invoice.
9. Idempotency of Cancelled-key re-creation re-derives the control date (S4d3-5j); a Reversed journal is not re-created.
10. Bilingual messages and the check-qa language gate for any new reason strings; no hard-coded text.

## 13. Open questions that remain for the owner

Only genuinely unresolved ones (ODP-02, ODP-08, ODP-01 are answered and not re-asked):
- Q-1 Control date source: is the delivery document date the accepted operational proxy of the transfer of control, or does the business need a separate recorded control (acceptance) date for some customers? Default until answered: the delivery document date; a sale with acceptance conditions is outside Release 1 (Pending by configuration). PENDING-EVIDENCE for Syrian practice (R-01, R-09).
- Q-2 Receivable or contract asset between control and unconditional right for shape 2 (IFRS 15.105-108): default = the mapped receivable account of the type as in direct mode; a contract-asset account for shape 2 needs the owner's chart policy (D-350 uses "unbilled receivable" for delivery-based).
- Q-3 Split of one invoice over several delivery dates (and, later, the cross-period back-dating alternatives of section 5): do you want a reviewed design (one journal and event key per control date) in a later slice, or does the delivery-based configuration remain the answer for businesses with lagging invoices? Default: Pending (this document) until answered.
- Syrian legal and tax applicability of any of this stays PENDING-EVIDENCE (R-01 to R-08); no owner question is created for it here.

## 14. Status and handoff

- Design only; no decision of the owner is invented; the rule is a direct application of D-527 ODP-02 A and OR-1 evidence (IFRS 15.31, 15.38, 15.105-108, IAS 2.34, read 2026-12-08), with everything the references do not state marked PENDING and fail-closed.
- NOT VERIFIED: independent accounting review of this document; any behaviour not read in the code cited above; no test was run (docs only).
- Dependencies for the code slice: S4d-6 pairing and S4d3-5a to 5j merged (plan section 4); 5k for configuring differing C; S4d-8 for activation. This design unblocks OR-1 in `docs/OWNER-DECISION-REPORT-3.13-2026-12-08.md` and the shape-2 part of recovery step R7 only for the same-period case.
