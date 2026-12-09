# Phase 3.13 S5b: margin and cost control, and the same-purchase bonus allocation (design)

Status: DESIGN PROPOSAL (team, 2026-12-09), docs only. No code, no test, no migration file, nothing activated, no decision row. Backlog item A-11 (`docs/ROADMAP-BACKLOG-2026-12-08.md`). Nothing here is an owner decision. Part A designs S5b (OR-12, OR-13); Part B designs the allocation of a same-purchase bonus (OR-18, owner direction P1-5). The choices the sources leave open are in section 9 ("Questions for the owner") and are marked OPEN, each with a fail-closed recommended default.

Sources read: OR-12, OR-13, OR-18 in `docs/OWNER-DECISION-REPORT-3.13-2026-12-08.md` and the entries of the same name in `docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md`; D-207 (Q18) in `docs/DECISIONS.md`; AR-16 and AR-23 in `docs/ACCOUNTING-REFERENCE-PLAYBOOK.md`; the 3.13 plan (`docs/PHASE-3.13.md`: Q9, Q18, Q19, S1b, S5a rows); the pattern document `docs/PHASE-3.13-S4D-5B-DESIGN.md`. Code read to verify every claim about existing behaviour (paths under `src/backend/Hasm.Infrastructure/`): `Pricing/PricingEngine.cs`, `Pricing/PricingModel.cs`, `Pricing/PricingSnapshot.cs`, `Pricing/PricingConfigService.cs`, `Commercial/CommercialDocumentService.cs`, `Commercial/CommercialInboundEffect.cs`, `Costing/CostingMath.cs`, `Costing/InventoryCostingService.cs`, `Purchasing/PurchaseSealedPrices.cs`, `CompanyDatabase/Migrations/0028`, `0029`, `0046`, and `CompanySchema.CommercialApproval.cs`. Status marks: VERIFIED = read in the file named; NOT VERIFIED = not read or not run (nothing was executed for this document).

Standards status (from the standards register): IAS 2 paras 10, 11 and 25 and IFRS for SMEs 13.6 and 13.18 were read on `www.ifrs.org` (EVIDENCE READ); whether IFRS applies to an unlisted Syrian entity stays UNRESOLVED (F-1), so every IFRS-based statement holds for entities that apply IFRS and otherwise as accepted professional practice. Margin itself is management information outside IFRS measurement (OR-13 entry). Nothing here is independently reviewed or professionally validated (V-13).

## 1. Conclusions

1. **Cost source (OR-13, team default A).** The cost used for margin is the costing engine's own cost of the item in the line's warehouse (the same FIFO or moving-average formula that values the stock), so margin is consistent with the official valuation (IAS 2 para 25: one formula for inventories of a similar nature and use; IFRS for SMEs 13.18). The cost is read on the server, never taken from the client (`docs/PHASE-3.13.md` obligation 5(d), `docs/PHASE-3.11.md` line 62), and is kept as a historical snapshot (SRS line 77, as quoted in OR-13).
2. **Does it fit without a migration?** The DERIVATION and CONTROL fit without a migration. The SEALING of the cost AT APPROVAL does not: the lines of a non-draft document are immutable in PostgreSQL (section 4), so there is no column in which an approval-time cost can be stored. This confirms the OR-13 classification "ESCALATE for the migration only". A no-migration variant exists (cost sealed at submit, section 4.3); it is a different reading of the owner-visible default A and is offered as question Q-S5b-1, not adopted.
3. **OR-12 (below-minimum margin forces approval?)** is an owner business-workflow question; no standard governs it. The design supports both readings behind one switch and is built so the answer changes one branch (section 6). It stays OPEN; the recommended default A (yes) is the plan's recommendation (`docs/PHASE-3.13.md` Q9) and is not an owner decision.
4. **Bonus allocation (OR-18, Part B).** The total purchase cost of the same purchase is spread over the total units received, bonus units included: 1,000.00 over 110 units is 9.0909... per unit, never rounded before multiplying (owner direction P1-5; inference from IAS 2 paras 10 and 11, EVIDENCE READ; no text read names bonus units). It fits WITHOUT a migration (section 8). Gifts and genuinely zero-value goods stay refused (`receipt_amount_required`), PENDING-EVIDENCE (V-13).
5. **A precision problem found by reading the code** (section 5): the pricing engine accepts a unit cost only with at most 6 decimals (`PricingEngine.cs` line 35), but the cost of the OR-13 example (1,000.00 / 110) has infinitely many. A rule for that boundary is needed (Q-S5b-2).

## 2. Scope

In (Part A): the server derives the unit cost of each priced line of a document whose margin policy is active; the pricing engine's existing margin decision (Warn, RequireApproval, Block, `cost_unavailable`, D-207) is evaluated with that cost; the margin flag feeds the approval round according to OR-12; the cost used is kept as an immutable snapshot of the approved document.

In (Part B): how the amount of a same-purchase bonus unit is derived so that the stock Receipt carries the exact total over all units.

Out: significant financing (AR-16 says financing income is not sales margin and "no automatic financing feature outside scope"); landed cost (3.15); gifts and zero-value goods (OR-18, refused); tax; the policy configuration screen; UI (S6); activation of anything in production (the physical and accounting effects stay unregistered in production, see section 7).

## 3. Current state (VERIFIED by reading)

- **The pricing engine already contains the whole margin decision.** `PricingEngine.cs` lines 177 to 196: with `MinMarginPercent` set, a missing cost is refused `cost_unavailable` under Block or RequireApproval and is recorded as "not_evaluated:cost_unavailable" under Warn (this is D-207, Q18); with a cost, `margin = (net - cost) / net * 100` rounded to 4 decimals, a zero net price with a non-zero cost gives -100 and with zero cost gives 0; below the minimum the result is `BelowMinimum`, Block refuses `margin_below_minimum`, RequireApproval sets `RequiresApproval = true`, Warn only traces. Margin is computed per UNIT on the net unit price. The sample policy fields are in `PricingModel.cs` lines 28 to 31; the result record carries `MarginPercent`, `Margin` and `RequiresApproval` (line 64).
- **The caller supplies the cost; no document path supplies one.** `PricingRequest.UnitCost` is optional input (`PricingModel.cs` line 53). The commercial document quote builds `new PricingRequest(doc.DocumentDate, doc.Currency, line.ItemId, null, line.UnitId, line.Quantity, doc.PartyId)` with no cost (`CommercialDocumentService.cs` line 482). Consequence, stated precisely: with a stored margin policy whose action is Block or RequireApproval, today every sale-path document submit refuses (`cost_unavailable`, fail closed); under Warn the margin is recorded NOT COMPUTED. Whether any company has such a policy stored is NOT VERIFIED (data, not read).
- **A purchase document never goes through the margin path.** A purchase type is priced from its sealed entered prices (`CommercialDocumentService.cs` lines 458 to 468; `Purchasing/PurchaseSealedPrices.cs`); margin applies to the sale path only.
- **The quote is produced at submit and re-checked at approval.** `SubmitAsync` calls `QuoteDocumentAsync` and `WriteQuoteAsync` (lines 542 and 543), which stores per line the pricing snapshot JSON, its hash and the line net, and stores the fingerprint; `ApproveAsync` re-quotes and refuses `pricing_changed` on any difference (line 581). The fingerprint covers every pricing hash (`QuoteDocumentAsync`, fingerprint line). `PricingSnapshot.Request` serializes `UnitCost` (`PricingSnapshot.cs` line 48), so a cost inside the request IS part of the hash and therefore of the fingerprint.
- **Order inside the approval transaction** (`ApproveAsync`): independence, period gate, re-quote and fingerprint check (line 581), then `LockExecutionAsync` (line 583, which locks the sources and the physical effect's pre-lock phase including cost positions FOR UPDATE for inbound; the outbound pre-lock is the same pattern, NOT VERIFIED for the outbound file), then the approval-policy plan (line 586), then the status update, links, physical effect, accounting effect.
- **Lines of a non-draft document cannot change.** The line guard `f_46efd57c` (migration 0028 lines 91 to 100) refuses any INSERT, UPDATE or DELETE on a line unless the document status is 1 (draft); migration 0029 does not replace it (`grep` for the function name finds it only in 0028). The document-level quote columns are frozen at decision (0029 guard text: "the quote of a submitted document is frozen when it is decided").
- **Cost is available from the ledger, as value and quantity.** `CostPosition` holds Quantity and Value (`InventoryCostingService.GetPositionAsync`, line 555 onward; the displayed unit cost is `CostingMath.UnitCost`, rounded to 10 decimals and documented "display-only; never stored and never used to compute a cost", `CostingMath.cs` line 113). `LockPositionsInWorkAsync` (line 242) locks positions in a caller's transaction and returns `LockedPosition(Quantity, Value, ...)`. The engine's own issue cost is exact-then-rounded once: `PlanAverage` (average) and `PlanFifo` (layers) in `CostingMath.cs` (used at `InventoryCostingService.cs` lines 381 and 391).
- **Inbound valuation.** `CommercialInboundEffect` takes ONE amount per commercial line from `IReceiptValuationSource` and refuses `receipt_amount_required` for a missing, duplicated, unknown or non-positive amount (`CommercialInboundEffect.cs` lines 130 to 135). Production registers no source and no effect (the production gate test `PhysicalTrackProductionGateTests.cs` lines 55 to 59 pins that). A purchase line may carry a sealed price of 0 (`0046_company_purchase_foundation.sql` CHECK: `c_cedebf66 BETWEEN 0 AND ...`, `c_3f234c31 >= 0`) while its quantity must be positive, so a bonus line can exist as a priced-at-zero purchase line and is today refused at receipt.

## 4. Part A: does sealing the cost need a migration? Evidence

### 4.1 What is needed

Per document line: the cost (and the margin result) that applied when the document was approved, immutable afterwards and auditable.

### 4.2 Where it could be stored, and the verdict

| Place | Verdict | Evidence |
|---|---|---|
| New columns on the line (or a new table) written at approval | needs a migration (new columns) and a guard change: the line guard allows writes only in draft | 0028 lines 91 to 100; OR-13 "Risks": columns are reversible only by adding more |
| The existing line pricing snapshot (`c_e9275526`), rewritten at approval | NOT possible: the line guard refuses the UPDATE after submit | same |
| The existing line pricing snapshot, written at SUBMIT with `Request.UnitCost` set | possible without a migration, but the cost is then sealed at SUBMIT, not at approval, and is part of the fingerprint | section 4.3 |
| The audit event text of the approval | no migration, but not a structured, queryable snapshot; does not satisfy "historical cost snapshot kept on issued invoices" in a verifiable form | `CommercialDocumentService.cs` `AppendEventAsync` detail is free text |

### 4.3 The no-migration variant (Q-S5b-1)

Pass the server-derived unit cost into `PricingRequest.UnitCost` at SUBMIT (`CommercialDocumentService.cs` line 482). The existing `PricingSnapshot` then holds the cost, the margin percent, the margin status and `RequiresApproval`, hashed (`PricingSnapshot.cs` lines 48 and 51), and the existing columns store it. At approval the re-quote must NOT read a fresh cost, because the cost is in the hash and any stock movement between submit and approval would give `pricing_changed` (line 581): the approval must re-quote with the cost already sealed in the submit snapshot. Consequence: the margin reflects the cost at submit, not at approval; for a long-pending document it can be stale, and the cost "at approval" of default A is not literally delivered. Withdraw and resubmit re-derives it (`WithdrawAsync` drops the quote). This variant adds only an input to the existing pricing path and needs no schema change. It is a reading the owner can choose; the team does not adopt it silently because default A of OR-13 says "at approval".

### 4.4 Verdict

Default A (cost read AT approval and sealed AT approval) needs a company migration for the storage and a guard adjustment (additive columns on the approved document line or a small table keyed by document and line, immutable once written, written only by the approval transition). Under OR-9 this is Class B (OR-9 is OPEN, backlog row 5): the migration is NOT authorized by this document and nothing here starts it; it follows the migration-authorization path the owner sets (D-354 authorizes only its listed migrations). Everything else in Part A (derivation, margin evaluation, approval flag) is code only. Until the migration is authorized the design stays fail-closed: with a margin policy whose action is Block or RequireApproval nothing changes from today (submit refuses `cost_unavailable`); under Warn the margin stays NOT COMPUTED.

## 5. Part A: design

### 5.1 Cost definition (default A, IAS 2 para 25)

- Item and warehouse: the line's item and the line's warehouse (`CommercialLineView.WarehouseId`, `CommercialDocumentModel.cs` line 147). A line without a warehouse, a service or non-stocked item, or a tracked item whose cost path is not defined has no cost: `cost_unavailable` (D-207 then decides refuse versus NOT COMPUTED). Which item types are costed is read from the existing item type used by the physical mapping; NOT VERIFIED here for every type, so unknown means no cost (fail closed).
- Formula: the cost of the line quantity as the costing engine would issue it now. For moving average: `CostingMath.PlanAverage(onHand, value, quantity, moneyDecimals)`; for FIFO: `CostingMath.PlanFifo(layers, quantity, moneyDecimals)` summed over the planned layers (both pure and exact, rounded once to the company money decimals, remainder to the last unit). The unit cost is that line cost divided by the line quantity in the line's unit. Quantity in a non-base unit is converted by the existing unit conversion before the plan; NOT VERIFIED which helper does it, the implementation PR must reuse the issue path's conversion, never a second one.
- Direct mode: the actual issue cost known in the same transaction (the physical effect's cost operation) may be used instead of the plan, because it is the realized value; this is the OR-13 default A wording ("in direct mode, the actual issue cost known in the same transaction"). The two must agree when the plan is computed under the same locks; the implementation compares them and refuses on a difference (`cost_changed`, defence in depth).
- Insufficient stock: a plan that cannot cover the quantity has no cost: `cost_unavailable`. It never uses a stale or last-purchase price (option B of OR-13 depends on undecided P1-14 and is not adopted).
- No cost equals zero ever: a missing cost is never read as 0 (AR-16 test list, D-207).

### 5.2 Where in the transaction

The cost must be read under the cost-position locks, so it is computed AFTER `LockExecutionAsync` (which takes the pre-lock phase) and BEFORE the status update, in the same transaction. The margin evaluation therefore is a new step after line 583 of `ApproveAsync`, not part of `QuoteDocumentAsync` (which runs before any cost lock). This keeps the 0045/0030 lock order untouched. Because the cost is not in the submit fingerprint under default A, `pricing_changed` is unaffected. A refusal (`cost_unavailable`, `margin_below_minimum`) aborts the approval, exactly as D-207 requires ("refuse final approval").

### 5.3 Margin computation and the 6-decimal limit (Q-S5b-2)

The engine takes `UnitCost` with at most 6 decimals and refuses a larger scale with `invalid_cost` (`PricingEngine.cs` line 35). The OR-13 example is 1,000.00 / 110 = 9.0909... per unit, price 12.00, margin 2.91 per unit (24.24 percent) "computed from the unrounded cost" (OR-13 entry). Two ways to honour the unrounded cost:

- (a) Extend the engine's margin step to accept a LINE cost (exact amount from the plan) and compute the margin from `lineNet` and the line cost, with one rounding to 4 decimals at the end. A code change in the pricing engine, no migration.
- (b) Pass the unit cost rounded to 6 decimals. Its margin differs from the exact one by less than 5e-7 / net x 100 percent, which can only change the outcome when the margin lies within that distance of the minimum.

Recommended default (fail-closed): (a); until (a) exists, use (b) rounded UP (away from zero), which can only lower the margin and so can never wrongly pass a Block or RequireApproval control. This is a technical choice inside the team's authority (D-048), not accounting policy; it is listed so the owner can see it. The 5b implementation PR pins it with a test at the boundary.

### 5.4 Margin per line, flag per document

The engine returns the result per line. The document-level consequence: Block refuses the whole approval if any line breaches; RequireApproval records which lines breached (section 6); Warn records the margin and the status on the snapshot only. A line quantity of 0 does not exist (the line check requires positive quantity, same constraint as 0046 for purchase lines; sale lines NOT VERIFIED). Zero net price is handled by the engine (-100 or 0, AR-16 "test denominator zero").

### 5.5 Snapshot content (when the storage exists)

Per line: item, warehouse, quantity, unit, the line cost amount, the unit cost used (as stored value and quantity, so it can be re-divided exactly), the cost method (FIFO or moving average, from the position), the margin percent, the margin status, the policy minimum and action in force, the approver, the time. Immutable once written. A document approved while the margin control is off (`MinMarginPercent` null) writes nothing for margin (engine returns NotEvaluated).

### 5.6 Override audit

AR-16 requires an "override audit". The existing override of price or discount is already permission-gated with a reason (`docs/PHASE-3.13.md` obligation 5(a)); S5b adds: an approval of a flagged line records the margin figures in the approval record and the audit event (section 6). Nothing in S5b lets a user override a Block.

## 6. Part A: the OR-12 branch (approval round for a flagged line)

The 3.13 plan recommends (Q9, `docs/PHASE-3.13.md` line 123, an agent default recorded as D-057, never an owner decision): a document with a line flagged `RequiresApproval` cannot be approved without an explicit approval record whose reason cites the margin flag, never auto-approved, even when no approval policy matches. The SRS wording ("minimum limits or an exceptional approval according to policy") allows the other reading: only the configured approval policies decide (OR-12: no standard governs this; ESCALATE).

Design (one switch, both readings; the implementation does not guess):

- Today `ApproveAsync` builds the approval plan from the policies (`PlanAsync`, line 586); with no matching policy the plan is empty and the single independent approval is the approval. S5a's policy engine is merged (`docs/PHASE-3.13.md` line 295, which also says margin-flag approval is NOT in S5a).
- Reading A (recommended default): when any line carries `RequiresApproval = true` and the plan is empty, the approval requires an extra explicit decision by a holder of a margin-exception permission (a permission code is a catalog-only addition with no system migration, per the S4d3 blockers entry in `docs/INTEGRATION-STATUS.md` line 433, whose fact was corrected 2026-12-05; the code name is for the implementation PR and is NOT decided here), with the reason mandatory (1 to 500 characters, same as `RejectAsync`'s reason rule) and recorded in the approval record and audit. The approver stays independent of creator, last editor and submitter (existing rule). A non-empty plan is unchanged: the policy stages decide, and the flag only adds the recorded reason to the stage decision.
- Reading B: the flag is recorded on the snapshot and the audit event but never adds a round; the configured policies alone decide. A below-minimum sale then passes when no policy matches (OR-12 "Implications").
- Where an approval round needs a separate permission or a record shape not available in the existing approval tables, that is a code and possibly a migration question for the implementation PR; this document does not assume either. NOT VERIFIED: whether the existing `DocumentApprovals` record can carry a reason for a policy-less round (not read in detail).

## 7. Inertness, dependencies, ordering

- S5b is the last slice of 3.13 (OR-12 text: "S5b is the last slice"; `docs/INTEGRATION-STATUS.md` line 393: needs S3 first). It needs the costing ledger and the physical effects only in test composition; production registers no physical or accounting effect (production gate tests). The margin evaluation is itself inert in production until the owner activates pricing margin policies; with no `MinMarginPercent` the engine returns NotEvaluated and S5b changes nothing.
- Dependencies: OR-9 (migration classification) for the snapshot storage; OR-12 for the approval-round reading; Q-S5b-1 and Q-S5b-2 as above. D-207 is decided and implemented in the engine already.
- Interaction with the sale-path today (fail-closed behaviour, section 3) is preserved until S5b is activated.

## 8. Part B: same-purchase bonus allocation (OR-18)

### 8.1 Rule (owner direction P1-5; inference from IAS 2 paras 10 and 11)

The cost of purchase of the inventories is the price paid plus directly attributable costs, with trade discounts and rebates deducted (IAS 2 para 11, IFRS for SMEs 13.6). For bonus units received in the same acquisition the amount paid is the cost of all units received: total cost over total quantity. AR-23 example (identical units): 100 units at 10 plus 10 identical bonus units: total 1,000 over 110 units = 9.090909...; Dr inventory 1,000 / Cr payable 1,000; no revenue is invented. Sentence status: the allocation over bonus units is an INFERENCE from the paragraph text, because no paragraph read names bonus units (OR-18 entry); it rests on the owner's direction P1-5.

Checked arithmetic (OR-18 entry): receive 110 units for 1,000.00; issue 55 units: cost of sales 500.00, 500.00 remains. Rounding the unit cost first (9.09 x 110 = 999.90) would lose 0.10.

### 8.2 Design: where the allocation happens

The receipt effect needs exactly one positive amount per commercial line (`CommercialInboundEffect.cs` lines 130 to 135), and a bonus line priced at 0 is refused today. Design (no change to the refusal of gifts):

1. A bonus is a purchase line of the SAME document, for the SAME item, the same unit and the same warehouse as a paid line, with sealed price 0 (allowed by 0046), that the document marks as a bonus of that paid line. How the marker is stored is the open point Q-S5b-3 (section 9): there is no bonus marker in any table read.
2. The per-line amounts handed to `IReceiptValuationSource` are derived from the group: group total = the sum of the paid lines' sealed `LineNet` of the group (tax and landed cost handled exactly as for any purchase line, unchanged); group quantity = paid plus bonus quantity (same unit, base-unit converted if needed).
3. Each line of the group receives `total x lineQuantity / groupQuantity`, computed EXACTLY (integer units, as `CostingMath.Proportion` does) and rounded once half away from zero to the company money decimals; the LAST line of the group (highest line number) takes the remainder so the group sum equals the total exactly. This is the one rounding rule the costing engine already uses ("the only place cost is rounded", `CostingMath.cs` class comment; remainder to the last unit) and is applied here to the split, not to a unit cost. The unit cost of 9.0909... is never computed, stored or rounded; no step multiplies a rounded unit cost.
4. Example, money decimals 2: paid line 100 units, bonus line 10 units, total 1,000.00. Paid share 1,000.00 x 100 / 110 = 909.0909... rounded 909.09; bonus line takes the remainder 90.91; sum 1,000.00 exactly. The two stock lines then have slightly different unit costs (9.0909 and 9.0910); under moving average the position value is the exact total 1,000.00 over 110 units (identical to the single-line result), under FIFO the layers differ by at most one minor unit in total; issued cost uses the engine's own rule. Option V1 (a single stock line of 110 units for 1,000.00) removes even that difference but requires the physical effect to map several commercial lines to one stock line and event line, a code change to the S3e mapping and event structure; this is Q-S5b-4.
5. A zero total (all lines priced 0), a group without any paid line, a bonus line of a different item or unit, or two paid lines of the group with different prices: refused `receipt_amount_required` (fail closed). A bonus of a DIFFERENT item than the one purchased has no allocation basis in any source read (IAS 2 para 11 names no basis): refused, listed in Q-S5b-5 as OPEN.
6. Totals and tax: the document's gross, tax and payable are unchanged (the bonus line has net 0 and tax 0 for the sealed price of 0); the journal is Dr inventory (total) / Cr payable (total), no revenue and no discount income is booked (AR-23). The tax treatment of free goods is NOT READ (OR-18: Syrian tax view of free goods NOT read); the design adds no tax rule, and a bonus line with a non-zero tax component is refused.

### 8.3 Migration: none needed (evidence)

- The paid lines' sealed amounts exist in `PurchaseDocumentLine` (`CompanySchema.PurchaseFoundation.cs`, `LineNet` `c_3f234c31`); the zero price is allowed by the 0046 CHECK.
- The valuation source interface already hands one amount per line (`IReceiptValuationSource`), and the costing receive takes the line total with an exactness check (`CostingMath.cs` class comment: "Receipts are never rounded: the caller states the total amount and the engine refuses one with more decimals than the currency allows"). The allocation produces amounts already at the money decimals.
- The one thing that may need storage is the bonus marker (Q-S5b-3): without a marker, a bonus line cannot be told from a mispriced zero line. Options in section 9: infer from the existing data (same item, unit and warehouse as a paid line in the same document, price 0), or an explicit marker. The inference needs no migration and is the default; an explicit marker column would be a migration under OR-9 and is not assumed.
- The source implementation is a normal code class registered only in test composition, as `IReceiptValuationSource` is today (production registers none, pinned by `PhysicalTrackProductionGateTests.cs`). Activation stays closed.

### 8.4 What stays refused

Gifts, donations, free samples without a purchase, and any zero-value receipt that is not a bonus of a paid line of the same purchase: `receipt_amount_required` stays (S3e, D-422; PENDING-EVIDENCE, request R-08, V-13). A missing price is never read as 0 (OR-18 test `MissingPrice_NotReadAsZero`).

## 9. Questions for the owner (each asked once; all OPEN; defaults fail closed)

| # | Question | Status and recommended default | Owner needed |
|---|---|---|---|
| OR-12 | Does a line below the minimum margin (margin action RequireApproval) force an approval round even when no approval policy matches? | OPEN (owner business workflow; no standard governs it). Recommended default A: yes, with an explicit, reasoned approval record, never auto-approved (`docs/PHASE-3.13.md` Q9). Until answered: S5b stays unbuilt; today's behaviour is unchanged (section 3). | YES |
| OR-13 (migration) | May a company migration store the approval-time cost snapshot? | OPEN, classified with OR-9. Default: no migration; S5b is not activated for approval-time sealing and the margin under Block or RequireApproval stays refused `cost_unavailable` (fail closed). The cost definition (default A) is the team default, recorded once in `docs/DECISIONS.md` when S5b is implemented. | Per OR-9 |
| Q-S5b-1 | Is cost sealed at SUBMIT (no migration, section 4.3) acceptable instead of at approval? | OPEN. Default: no (default A says at approval). Offered because it removes the migration at the price of a possibly stale cost. | YES |
| Q-S5b-2 | The pricing engine accepts only a 6-decimal unit cost. Extend the engine to take an exact line cost (a), or pass a 6-decimal cost rounded up (b)? | Team technical choice (D-048), recorded here so it is not asked as a business question. Default: (a); interim (b) rounded up, which can never wrongly pass a control. | NO (reported) |
| Q-S5b-3 | How is a same-purchase bonus line identified: inferred (same item, unit and warehouse as a paid line, price 0) or an explicit marker (migration)? | OPEN. Default: inferred only when unambiguous, else refused; no marker, no migration. | Only if a marker is wanted (OR-9) |
| Q-S5b-4 | Bonus split: separate stock lines with the remainder on the last line (default) or one merged stock line (V1)? | Team technical choice. Default: the split with remainder (no event-structure change); V1 only if the owner wants identical layer unit costs. | NO unless V1 wanted |
| Q-S5b-5 | A bonus of a DIFFERENT item than the one bought, mixed baskets, and bonus tax treatment: what allocation basis applies? | OPEN, PENDING-EVIDENCE (no source read names a basis; the Syrian tax view of free goods NOT read; V-13). Default: refuse (`receipt_amount_required`). | After evidence |
| Q-S5b-6 | Margin on a service or a non-stocked line, and on a returned or credit line: not computed (fail closed), or a defined cost? | OPEN. Default: not computed (`cost_unavailable`, D-207 decides refuse versus NOT COMPUTED); returns and credit notes are S4f/3.16 and are not margin-controlled in S5b. | Yes if a cost is wanted |

## 10. Mandatory tests when implemented

Pure and unit (no database): engine margin with an exact line cost at the boundary of the minimum (equal, one minor unit below, the 6-decimal rounding case 1,000.00 / 110 with price 12.00 giving 24.24 percent); zero net price; missing cost under Warn (NOT COMPUTED), RequireApproval and Block (refused), never zero (D-207); AR-16 example (price 100, cost 70, margin 30 percent); `Margin_UsesCostingEngineUnitCost_ForLineWarehouse`; bonus allocation: `BonusUnits_SamePurchase_CostSpreadOverTotalQuantity`, `BonusUnits_UnitCostNotRoundedBeforeMultiply` (110 units for 1,000.00, issue 55 gives 500.00, 500.00 remains, not 999.90), remainder on the last line, sum exact for random splits and several money decimals, refusals (no paid line, different unit, different item, non-zero tax, ambiguous group, all-zero group).

PostgreSQL integration on the isolated 5433 cluster only (CLAUDE.md database safety): `Margin_CostSealedInSnapshotAtApproval` (the stored cost equals the plan at approval and never changes afterwards; line and snapshot immutable); `Margin_CostUnavailable_BlockOrRequireApproval_Refused` and the whole approval rolled back (no number, stock, cost operation, journal or approval record survives); cost read under the locks, with a two-session test of a concurrent stock movement and an approval (the margin is computed on the locked, committed position, and direct mode agrees with the realized issue cost or the approval is refused); FIFO and moving-average items both; non-base unit conversion; a document without a margin policy is unchanged byte for byte; `BelowMinimumMargin_NoMatchingPolicy_<A: approval round | B: policies decide>` (OR-12), SoD preserved; margin flag with a non-empty plan adds the reason only; zero-amount receipt refusal `ZeroAmountReceiptLine_Refused_receipt_amount_required` and `MissingPrice_NotReadAsZero` still hold; production gate: no `IReceiptValuationSource`, no effect registered in production (existing `PhysicalTrackProductionGateTests`, expected counts never lowered).

Independent accounting and security review of the full diff before merge (CLAUDE.md Autonomous merge policy); a migration, if authorized, also needs its own approval entry, contiguous numbering from `docs/INTEGRATION-STATUS.md`, and the 5433-cluster migration tests.

## 11. Risks and limits

- The cost used for margin is a plan of the engine at the moment of approval; stock may move afterwards; the snapshot is a point-in-time record, not a restated cost (AR-16: historical cost snapshot).
- The cost read adds a read per costed line inside the approval transaction; the positions are already locked by the pre-lock phase in physical documents, so no new lock order is introduced; for a non-physical document (a quote or an order) the cost lock itself is a new lock use and must follow the existing position lock order (NOT VERIFIED here; the implementation PR must show it).
- Reading B of OR-12 allows a below-minimum sale to pass without a round; this is a control weakness the owner accepts only by choosing B.
- Nothing in this document proves a Syrian-law or tax conclusion; bonus tax and gifts are PENDING-EVIDENCE.
- Not executed for this document: no build, no test, no database run (docs only); every code statement above was read, none was run.
