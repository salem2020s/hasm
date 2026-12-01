# Owner decision package: Phase 3.15 purchasing (consolidated)

Status: **ANSWERED by the owner on 2026-12-01 (D-313; answers in the decision sheet below). The text that follows is kept as the team's proposal and options for the record.** Original status: TEAM PROPOSAL for the owner. Nothing here is decided. Written 2026-11-30 on `origin/main` `88415cb6` at the owner's instruction of 2026-11-30 (P5: one consolidated package; P6: G7 / OQ-3 reconciliation). It replaces the Owner-review package of [PHASE-3.15.md](PHASE-3.15.md) and the open items SHORT-CLOSE-READINGS and PURCHASING-WRITE-PERMISSIONS of the owner-decision register in [INTEGRATION-STATUS.md](INTEGRATION-STATUS.md) as the place where the owner answers. Recommendations are the team's; every rule below stays fail-closed until the owner answers, and the answer is recorded once in the register and in [DECISIONS.md](DECISIONS.md).

**How to answer:** reply with the question id and a letter, for example "P1-A, P3-A, P4-A, ...". The decision sheet at the end lists every question on one page.

**Words used in this package (short glossary).**
* *Separate mode*: goods are received on a goods receipt, and the supplier invoice follows as a separate document. *Direct mode*: one supplier invoice both receives the goods and records the debt.
* *GRNI* (goods received, not invoiced): a temporary liability account that holds the value of goods received but not yet invoiced; the supplier invoice empties it.
* *Mapping*: the company's own choice of which ledger account each kind of amount goes to, approved by two different people and kept as numbered versions.
* *Fail-closed*: while a question is open, the affected action is refused rather than guessed; nothing else is blocked.
* *Preset*: a ready-made role (a set of permissions) that an administrator can give to a user.
* *Slices* (the build steps of Phase 3.15): S4a purchase mapping; S5 goods receipt posting; S6 supplier invoice in separate mode; S7 supplier invoice in direct mode; S8 purchase returns; S11 purchasing screens.
* *Guard*: a database rule that refuses an action that would break an inventory or accounting invariant.

**Common example used throughout** (base currency SYP; the examples assume 0 decimal places for SYP, the real minor unit comes from the company's currency setting): supplier "Al-Nour Trading"; item "Rice 25 kg bag" valued by moving weighted average; purchase order **PO-100**: 100 bags at 50,000 SYP less 2% line discount = **4,900,000 SYP** net (49,000 SYP per bag); purchase tax 10%, declared fully recoverable by the company. Users: Ahmad (purchasing clerk), Sami (approver), Rana (storekeeper).

## 1. Already decided: dropped from the package

| Old item | Answered by | What remains |
|---|---|---|
| **Q-P5** purchase tax scope (only fully recoverable, zero or exempt tax; non-recoverable or partly recoverable refused until a model exists) | **D-258 LQ-12** (owner, 2026-11-22): "Do not silently assume non-recoverable taxes are recoverable or omit them from required acquisition cost. Until tax recoverability is modeled and independently reviewed, refuse unsupported capitalization rather than misstate inventory valuation." The old package itself called Q-P5 "the direct application of D-258 LQ-12". | Nothing for the owner. The company's per-tax recoverability declaration is part of the purchase mapping (question P1 below). Fail-closed as built: an order carries no tax unless the company configures a `purchase` tax rule (D-287); the invoice slices refuse an undeclared, non-recoverable or partly recoverable tax. |
| GRNI needs approved company mappings (part of Q-P1) | **D-205** ("GRNI postings require approved company-specific accounting mappings and subsequent invoice reconciliation") and **D-258 LQ-9** (versioned clearing and late-cost accounts, refuse missing mappings) | Only the extension of the D-202 pattern to the other purchase accounts and the posting pattern (P1). |
| Allocation method for discounts handled as landed cost | **D-218** and **D-258 LQ-1 to LQ-3** (deterministic, value-based allocation of documented purchase discounts and rebates); **LQ-19**: early-payment discounts belong to payables, not inventory | Only invoice-level discounts printed on the supplier invoice itself, and rounding (P13). |
| Receipt without an order, sales side | **D-273 OQ-2** allows a sales delivery without an order and says "purchase-specific requirements unchanged" | The purchase side stays open (P8). |
| Over-receipt | **D-201**: tolerance 0, partial fulfilment allowed | Nothing. |

Q-P2, Q-P6, Q-P9 and Q-P10 were team choices and are not owner questions. Conflict C1 (D-075 against D-205) is a team and reviewer matter.

## 2. Open questions

### P1 (Q-P1). Purchase accounting mapping and posting pattern

**Question.** Does the D-202 pattern (versioned, company-specific, independently approved mappings; no seeded accounts; explicit accounting-pending state that blocks period close; no false "posted" status), approved for sales, also govern purchasing for ALL purchase accounts (GRNI, input tax with the recoverability declaration, supplier control account, purchase return clearing), and are the posting patterns below the approved ones? References: D-202, D-205, D-258 LQ-9 and LQ-12, SRS 7.4 and 7.5, plan section 7.

**Example.** Rana receives 60 bags against PO-100 (receipt GR-1, valued 60 x 49,000 = 2,940,000). Later Al-Nour invoices the 60 bags (SI-77): net 2,940,000, tax 294,000, total 3,234,000.

| Option | Receipt GR-1 | Invoice SI-77 | Effect |
|---|---|---|---|
| **A (recommended)** D-202 pattern for every purchase account, GRNI pattern | Dr Inventory 2,940,000 / Cr GRNI 2,940,000 | Dr GRNI 2,940,000; Dr Input tax 294,000 / Cr Supplier control 3,234,000 | Inventory is in the ledger from the day the goods arrive; GRNI shows "received, not invoiced"; GRNI clears exactly when invoiced. A direct-mode invoice (no receipt) posts Dr Inventory, Dr Input tax / Cr Supplier control in one transaction. |
| B Mapping pattern as in A, but no GRNI: receipt stays accounting-pending until the invoice | stock +60 bags, journal pending | Dr Inventory 2,940,000; Dr Input tax 294,000 / Cr Supplier control 3,234,000 | Simpler ledger, but stock exists with no ledger value between receipt and invoice; every such receipt blocks period close (D-202); contradicts the GRNI support of SRS 7.5 and D-205. |
| C Seeded default accounts | | | Not offered: seeded accounts contradict D-202 ("Do not seed invented financial accounts"). |

**Recommendation: A.** It is the pattern the owner already approved for sales and for GRNI (D-205), it keeps each account a company choice, and GRNI is the reconciliation the roadmap's acceptance test asks for.

**Implications.** Accounting: A makes the GRNI balance equal the value of received-not-invoiced goods (tested by the S9 identity); B leaves inventory unrecorded in the ledger between receipt and invoice. Inventory: none between options (the stock movement is the same). Security: the mapping is configured and approved by two different people with a privileged permission (`company.purchasemappings`, team name), assigned to no preset until reviewed (D-254).

**Fail-closed until answered:** no purchase mapping exists, so no purchase journal can be created; receipts and invoices with an accounting effect are not built (slices S4a, S4 to S8 inactive).
**Unblocks:** S4a (mapping) and, with P4, S5 (receipt posting); with P3, S6 and S8; with P13, S7. Block B also needs 3.13 S3 and S4 on `main` (register OWNER-REVIEW-3.15).

### P3 (Q-P3). Value differences between invoice (or supplier credit) and the received valuation

**Question.** When a supplier invoice differs in value from what was received into GRNI, or a supplier's credit on a return differs from the carrying cost of the returned goods: refuse, post the difference to a price-variance account, or revalue inventory? References: D-205, D-203, D-051, D-258 LQ-8, SRS 9.5 and 9.6.

**Example.** GR-1 put 60 bags at 49,000 = 2,940,000 into GRNI. SI-77 charges 50,000 per bag = 3,000,000 (difference 60,000). 20 of the 60 bags were already sold.

| Option | Posting of the 60,000 difference | Effect |
|---|---|---|
| **A (recommended)** Refuse (`invoice_value_differs_from_receipt`, team name) | none; the invoice cannot be approved | The supplier re-issues the invoice at 2,940,000, or the receipt is corrected by the path chosen in P11, then the invoice is approved. Same for returns: 10 bags returned at a carrying cost of 490,000 with a supplier credit of 500,000 is refused (`purchase_return_credit_differs_from_cost`). |
| B Price-variance account | Dr GRNI 2,940,000; Dr Purchase price variance 60,000 / Cr Supplier 3,000,000 | Works immediately, but the whole 60,000 is expensed now. The 40 bags still on hand stay at 49,000 although they cost 50,000, so inventory is understated by 40,000. This period's expense is 980,000 (cost of the 20 sold bags) + 60,000 (variance) = 1,040,000 instead of the correct 20 x 50,000 = 1,000,000: profit is UNDERSTATED by 40,000 now, and OVERSTATED by 40,000 later when the 40 remaining bags are sold at a cost of 1,960,000 instead of 2,000,000. Only the gross margin shown before the variance line is overstated (by 20,000). A new accounting rule. |
| C Revalue inventory | Dr GRNI 2,940,000; Dr Inventory 40,000 (on-hand part); Dr Cost of goods sold or variance 20,000 (sold part) / Cr Supplier 3,000,000 | Correct: this period's expense is 980,000 + 20,000 = 1,000,000 and the 40 bags on hand carry 2,000,000. But it needs the late-capitalization / revaluation mechanism that D-258 LQ-8 says "may not be enabled early". |

**Recommendation: A** for the first release; B or C later as an explicit owner-defined policy (C after LQ-8 is built). A is the only option that invents no accounting rule and never misstates cost.

**Implications.** Accounting: A keeps GRNI exact; B and C need new accounts and rules. Inventory: B misstates moving-average cost; C needs the unbuilt mechanism. Security: none. Operationally A is strict: every price dispute must be settled with the supplier before posting.

**Fail-closed until answered:** A applies (refuse). Matched invoices and returns at exact cost work once built.
**Unblocks:** S6 and S8 can be built and tested with the refusal either way; the answer decides whether a variance slice is added later.

### P4 (Q-P4). Receipt valuation under D-205: who approves, how it derives from the order, what "verified" means

**Question.** D-205 requires "an explicit, approved per-line receipt valuation supported by the linked purchase-order snapshot or verified receipt information" but does not say (a) who approves it, (b) how a PO-linked amount is derived, (c) what counts as verified information for a receipt without a usable order snapshot. References: D-205, D-204, D-201, D-206, SRS 4.3.

**Example.** PO line: 7 boxes of spare parts, sealed net 1,000,000 SYP. Received in three receipts: 3, 3, 1 boxes. Ahmad creates and submits each receipt; Sami approves.

| Part | Option | Result in the example |
|---|---|---|
| (a) approver | **a1 (recommended)** the receipt's independent approver (never creator, last editor or submitter) who also holds the valuation permission approves the valuation in the same approval step | Sami approves receipt and valuation together; Ahmad never can. |
| | a2 a second approver, different from the receipt approver | Sami approves the receipt, a third person approves the value: stronger separation, slower. |
| (b) PO-linked amount | **b1 (recommended)** sealed PO line net x received quantity / ordered quantity, rounded to the minor unit, residual to the receipt that completes the line (the D-204 pattern) | 428,571 + 428,571 + **142,858** = 1,000,000 exactly; GRNI later clears to the last SYP. |
| | b2 unit price x quantity, rounded per receipt, no residual | 428,571 + 428,571 + 142,857 = 999,999: a 1 SYP difference that P3-A would refuse at invoice. |
| | b3 amount typed per receipt and checked against the order within a tolerance | needs a tolerance rule that no source gives (would be invented). |
| (c) receipt without a usable order snapshot | **c1 (recommended)** an explicit per-line base-currency amount entered by the creator, at least one source attachment (supplier delivery note, pro-forma), approved as in (a) | Rana receives 5 cartons with a delivery note stating 250,000; Ahmad enters 250,000 and attaches the note; Sami approves. |
| | c2 not allowed (only PO-derived values) | such receipts are refused. |

An order snapshot with an unallocated document-level discount or tax, another currency or rate, or a line without a sealed amount is "ambiguous" under D-205 and refused in every option.

**Recommendation: a1 + b1 + c1.** a1 keeps the independent approval of D-206 without a second queue; b1 reconciles exactly with the invoice (D-204 already applies the same rule to invoices); c1 needs P8 to matter at all.

**Implications.** Accounting: b1 makes GRNI clear exactly; b2 leaves rounding residues. Inventory: the receipt value becomes the moving-average cost; a different rule changes item cost by the rounding amounts. Security: the valuation permission is privileged (team reading of D-096), in no preset until reviewed (D-254).

**Fail-closed until answered:** NO separate-mode receipt is approved, linked to an order or not (`receipt_valuation_not_approved`); no amount is derived implicitly.
**Unblocks:** S5 (receipt posting), and with it S6 and S8; c1 is used only if P8 allows receipts without an order.

### P7 (Q-P7). Cash, credit and mixed purchases

**Question.** SRS 7.1 lists cash, credit and mixed. May 3.15 treat every supplier invoice as a credit purchase (posted to the supplier control account only, no payment effect), leaving payment, allocation and cash purchases to Phase 3.17? References: SRS 7.1, 10.1 and 10.2, D-214 (cash and bank posting stays closed until independently reviewed).

**Example.** Ahmad buys 10 bags at 50,000 = 500,000 SYP plus 10% tax 50,000 = 550,000 SYP and pays the driver in cash.

| Option | Recording | Effect |
|---|---|---|
| **A (recommended)** every invoice is credit in 3.15 | SI-80: Dr Inventory 500,000; Dr Input tax 50,000 / Cr Supplier 550,000; in 3.17 a payment voucher: Dr Supplier 550,000 / Cr Cash 550,000 | Two documents, but no cash posting before the D-214 review; the supplier statement shows the purchase and the payment. |
| B cash and mixed invoices in 3.15 | SI-80: Dr Inventory 500,000; Dr Input tax 50,000 / Cr Cash 550,000 (mixed: part to cash, part to the supplier) | One step for the user, but it posts to cash before the D-214 review and is a new business workflow inside 3.15. |

**Recommendation: A**, the smallest supported case; cash and mixed purchases are delivered as a workflow of 3.17 on top of the payment voucher.

**Implications.** Accounting: A never touches cash or bank accounts in 3.15. Inventory: none. Security: A keeps the closed cash-posting gate (D-214) closed.
**Fail-closed until answered:** invoices post to the supplier control account only; no payment effect exists in 3.15.
**Unblocks:** S6 and S7 posting design (the credit side of the invoice journal).

### P8 (Q-P8). Goods receipt without a purchase order

**Question.** May a goods receipt (separate mode) be approved without a purchase order? References: D-205 ("or verified receipt information"), D-273 OQ-2 (sales only), SRS 7.1 and 7.2.

**Example.** Al-Nour delivers 5 cartons of oil that were ordered by phone; no PO exists.

| Option | Effect |
|---|---|
| A always refuse | Ahmad must first create and approve a PO (any amount), then receive against it. Strongest control, extra step for unplanned purchases. |
| **B (recommended)** allow, separate mode only, valued by verified information (P4 c1) | Rana's receipt is approved with the delivery-note value and attachment, independently approved; no PO needed. |
| C allow freely, including without attachment | Weakens D-205 ("verified receipt information"); not recommended. |

**Recommendation: B**, because D-205 itself foresees "verified receipt information" as an alternative to the order snapshot; B depends on P4 c1. If the owner prefers tighter purchasing control, A is acceptable and simpler.

**Implications.** Accounting and inventory: identical postings to a PO-linked receipt. Security: B relies on independent approval plus attachment; A relies on the order approval.
**Fail-closed until answered:** receipts without an order are refused.
**Unblocks:** the unlinked-receipt path of S5.

### P11 (Q-P11). Correcting a wrong approved receipt

**Question.** How is an approved receipt that is wrong corrected, given D-051 (cancel only before any stock or ledger effect; a receipt has both at approval) and D-075 (no cancel or re-approval of a linked document)? SRS 4.4 says a posted document is never edited or deleted and is corrected "by a reversal document or an independent adjustment document".

**Example.** GR-2 was approved for 40 bags at 49,000 = 1,960,000. (i) Only 38 bags actually arrived (quantity error, 98,000); or (ii) the right value was 48,000 per bag (value error, 40,000).

| Option | (i) quantity error | (ii) value error | Effect |
|---|---|---|---|
| 1 purchase return only (S8) | return 2 bags: Dr GRNI 98,000 / Cr Inventory 98,000 (only if their cost is provable, D-203) | cannot be fixed | No new document type; value errors stay as a known limitation. |
| **2 (recommended)** a "receipt correction" document: own number, own independent approval, linked to GR-2, never editing it | correction -2 bags: Dr GRNI 98,000 / Cr Inventory 98,000 | correction -40,000: Dr GRNI 40,000 / Cr Inventory 40,000 (if bags were already issued, refused until the revaluation mechanism exists, LQ-8) | Matches SRS 4.4 "independent adjustment document"; full audit trail. A new document type and workflow, so the owner's decision. |
| 3 reverse GR-2's stock document (3.7C) without cancelling the commercial receipt | full reversal of 40 bags, then a new receipt of 38 | full reversal, then a new receipt at 48,000 | Uses an existing mechanism, but leaves an approved receipt whose stock movement is reversed: the relation must be defined. It also conflicts with the merged 3.13 guard G6, which refuses reversing any stock movement that a physical event names; every approved receipt in this scenario has such an event, so the reversal would be refused (D-274 item 8: G6 is not tied to document roles). |

**Recommendation: 2.** History is never edited, the correction carries its own approval, number, journal and audit, and it is the "independent adjustment document" of SRS 4.4. Option 3 would be refused by the merged guard G6 (D-274), because the receipt's stock movement is named by its physical event.

**Implications.** Accounting: 2 posts only the difference; 1 cannot correct value. Inventory: a correction reduces moving-average cost on hand; where goods were already issued it waits for LQ-8. Security: correction approval is independent and privileged like the receipt valuation.
**Fail-closed until answered:** option 1 only; value errors stay uncorrected and are reported as a known limitation.
**Unblocks:** a new correction slice (after S5 and S8). Does not block enabling purchasing if the owner accepts the limit.

### P13 (Q-P13). Invoice-level discounts and rounding on a direct-mode invoice

**Question.** A supplier invoice in direct mode sometimes shows a discount for the whole invoice, not per line, or a total that differs by a few SYP from the sum of its lines. Three points: (a) how is an invoice-level discount split over the lines (this sets each item's cost); (b) does the discount reduce the tax base; (c) what happens to a small rounding difference between the supplier's printed total and the computed total? References: D-218, D-258 LQ-1 to LQ-3 and LQ-19, section 6 of [PHASE-3.15-LANDED-COST-CONTRACT.md](PHASE-3.15-LANDED-COST-CONTRACT.md), D-204, SRS 6.2, 6.3 and 8.4.

**Example.** Direct invoice SI-90: three lines of 100,000 each (300,000), invoice discount 10,000, tax 10%. Exact discount share 3,333.33 per line.

**(a) Splitting the discount over the lines**

| Option | Line shares | Effect |
|---|---|---|
| **a-A (recommended)** reuse the landed-cost allocation the owner approved for purchase discounts (D-218; D-258 LQ-3 "by value", with the procedure of section 6 of the landed-cost contract: each line gets the whole-unit part of its share, the remaining units go to the lines with the largest fraction, the lower line number first on a tie; a discount may never reduce a line below zero, otherwise the invoice is refused, `reduction_exceeds_line_amount`) | 3,334 / 3,333 / 3,333 | ONE allocation rule for every purchase discount in the company, already approved for landed costs. |
| a-B remainder to the last line (the D-204 pattern) | 3,333 / 3,333 / 3,334 | Also exact and repeatable, but a second rule that gives different item costs than a-A for the same discount. |
| a-C refuse invoice-level discounts in the first release | invoice refused | The supplier must state discounts per line; no allocation rule needed. |

**Change from the earlier package:** the old Q-P13 recommendation was a-B (remainder to the last line). The team now recommends a-A, because after that package the owner approved the landed-cost contract (D-258), which already fixes an allocation for purchase discounts; a-B would give the company two different rules for the same kind of amount.

**(b) Tax base**

| Option | Tax in the example | Effect |
|---|---|---|
| **b-A (recommended)** follow the company's configured tax rule (SRS 6.2 makes the calculation base and the rounding configurable per document type and operation): both whether the discount reduces the base and whether tax is rounded per line or on the document total come from that rule | discount reduces the base. Rounding on the document total: 10% of 290,000 = 29,000. Rounding per line (nets 96,666 / 96,667 / 96,667 after a-A): 9,667 + 9,667 + 9,667 = 29,001 | No tax rule is fixed in the program; the company's tax configuration decides, as for every other tax. |
| b-B fixed rule: the discount always reduces the tax base | 29,000 (document-total rounding) or 29,001 (per-line rounding) | Simple, but a fixed tax rule that may be wrong for some taxes or countries. |
| b-C fixed rule: the discount never reduces the tax base | 10% of 300,000 = 30,000 | Simple, same objection as b-B. |

**(c) Rounding difference between the supplier's printed total and the computed total**

| Option | Example (b-A with rounding on the document total: 290,000 + 29,000 = 319,000 computed): the supplier prints 318,999 | Effect |
|---|---|---|
| **c-A (recommended)** refuse; the invoice is re-entered or the supplier re-issues it | refused | No amount enters inventory cost or the ledger without a rule. |
| c-B accept within a company-configured tolerance, the difference posted to an approved rounding account in the purchase mapping | accepted, 1 SYP to the rounding account | Practical for supplier systems that round differently; needs a tolerance and an account the company configures and approves. |

Early-payment discounts are out of scope (D-258 LQ-19: payables).

**Recommendation: a-A, b-A, c-A.** a-A reuses an approved rule; b-A leaves tax to the company's tax configuration; c-A invents no amount (c-B can be added later as a company setting).

**Implications.** Accounting: the tax base per line follows the allocation under b-A when the tax rule reduces the base. Inventory: the allocation fixes each item's cost (one SYP differences between a-A and a-B). Security: none.
**Fail-closed until answered:** an invoice with an invoice-level discount or rounding adjustment is refused (`invoice_level_adjustment_not_supported`); invoices with line-level amounts work.
**Unblocks:** the full S7 (direct-mode invoice) scope.

### SC (SHORT-CLOSE-READINGS). Short close of orders: partial close and segregation of duties

**Question.** D-201 allows "an explicitly authorised short-close action [to] close the remaining quantity with a reason and audit"; D-254 asks for strict RBAC and segregation of duties. The team read them in D-267 (built in PR 244). Two readings need the owner:

**SC-Q1, partial close. Example:** PO-100, 60 of 100 bags received; Al-Nour says it can deliver 20 more but never the last 20.
* **A (recommended)** close only the whole remainder of the document (strict reading of "the remaining quantity"): Ahmad waits for the 20, then closes the last 20; or closes all 40 and orders the 20 on a new PO.
* B named quantities (some lines, or part of a line): close 20 now, keep 20 open. More flexible; the API supports it today, the screen does not.

**SC-Q2, segregation of duties. Example:** Ahmad created and submitted PO-100, Sami approved it. Today nothing stops Sami (or Ahmad) from closing it short once given the Commercial Document Closer preset.
* **A (recommended)** the closer must differ from the document's submitter and approver (mirrors the independent-approver rule; service and tests, no accounting effect).
* B separation by role only (current behaviour).

**SC-Q3 (information only):** after a close, delivering up to an already invoiced quantity and invoicing up to an already delivered quantity remain possible; nothing delivered or invoiced is ever closed. No answer needed unless the owner disagrees.

**Implications.** Accounting and inventory: none (a short close never creates stock, ledger or links, D-201). Security: SC-Q2 A closes the self-closing gap found by the second review of PR 244.
**Fail-closed until answered:** no production type is closable (`short_close_not_allowed_for_type`, pinned by `ShortCloseProductionGateTests`).
**Unblocks:** registering the purchase order (3.15) and the sales order (3.16) as closable.

### PW (PURCHASING-WRITE-PERMISSIONS). Purchasing permission split (confirmation only)

**Status.** Recorded as a team follow-up, not an owner question (D-287); included here so the owner can object in the same reply. As built: every purchase-document write goes through the single privileged `company.purchasing.update`, held by no preset role, so no role can create, submit or approve a purchase order in production; the generic `approver_not_independent` rule applies.

**Example.** Ahmad should create and submit PO-100; Sami should approve it; neither should administer the company.
* **A (recommended)** split into create/update/submit/cancel (ordinary) and approve (privileged) codes; a "Purchasing Clerk" preset (create, submit) and a "Purchase Approver" preset (approve) added by the D-254 paired-trigger preset migration with its own review; Company Administrator not widened; presets assigned to nobody automatically. Ahmad gets the clerk preset, Sami the approver preset.
* B keep the single privileged update code (every purchasing user is privileged; least practical).
* C add the approve code to Company Administrator (widens a privileged preset; contradicts the "not widened" readings of D-254).

**Recommendation: A.** Conditions that stay in force whatever the answer (D-287, D-254, D-096): the new purchasing presets are added only by the D-254 preset-migration pattern, with that migration's own independent review; no existing user is granted them automatically (D-254: "Do not automatically grant privileged roles to existing users"); Company Administrator is not widened; and the owner is asked again if the split would change separation of duties already decided (D-096, D-254). The team prepares A in the slice that first needs a working approver (S3 or S11); the owner's silence is not taken as approval of anything beyond these conditions. Accounting and inventory: none. **Fail-closed meanwhile:** no purchase order can be created in production.

## 3. G7 / OQ-3 reconciliation

**In short:** your decision of 2026-11-29 (D-273) already answers this. Each company uses one way of working per flow (either "invoice receives the goods" or "separate receipt, then invoice"), and both ways only through an explicit, audited company setting. The remaining work is a technical design the team records itself. You need to answer only if you wanted the program to impose a fixed way per flow for every company.

**What the terms mean.** OQ-3 is question 3 of the D-272 invariant design ([PHASE-3.13-D272-INVARIANT-DESIGN.md](PHASE-3.13-D272-INVARIANT-DESIGN.md) section 7): may one company use both direct-mode invoices and separate-mode deliveries or receipts for the same flow. G7 is the optional guard of that design (section 6.1): an append-only, versioned company mode policy per flow (sales outbound, purchase inbound) checked at approval. It exists to contain residual risk RR-1 (a direct-mode invoice and an unrelated delivery for the same goods, which no link can detect).

**What D-273 already settles (owner, 2026-11-29).** OQ-3 was approved as recommended: "one mode per business flow by default, both modes only by an explicit audited company setting with every inventory-integrity safeguard enforced". The approved recommendation also says how: a company mode policy per flow (direct only, separate only, or both), **chosen and audited when the flow is activated**, the mode staying chosen per document within the allowed set (D-052 unchanged). OQ-5 adds that delivery notes and goods receipts are always separate-mode. This is not re-asked.

**How G7 relates.** D-274 (team, 2026-11-29) excluded G7 from migration 0045 and called it "an OPEN owner question", following the BLOCKER section of [PHASE-3.13-S3G-IMPLEMENTATION-PLAN.md](PHASE-3.13-S3G-IMPLEMENTATION-PLAN.md), which listed four points. Read against the approved text:
1. *Which mode is the default per flow?* Answered by D-273: there is no system-wide default mode; the company chooses ONE mode when it activates the flow ("one mode by default" = a single mode unless the audited "both" setting is chosen).
2. *Seeded or implied default?* Follows from 1: no seeded row; a flow without an approved policy row is not activated (fail closed), so existing databases need no back-fill. Implementation detail.
3. *Which audited setting mechanism, which permission, change rule?* Routine design under D-048: an append-only, versioned policy table with independent approval and audit (the same pattern as the approved mappings), a privileged permission in no preset until reviewed (D-254), and a fail-closed change rule (no change to a flow's mode while receipts, deliveries or invoices of that flow that move stock are still open). None of this changes an accounting rule or a business workflow.
4. *Enforcement at approval only, and documents approved earlier?* Routine: enforced at approval by the guard (submit may check early for the user), and documents approved before a change stay as they are (history is never edited).

Separately, the "no production type before S3h" sentence in D-274 (7) is a different gate (a type must have a declared physical role before registration); D-287 narrowed it only for `purchase_order`, which has no physical effect and is unaffected by the mode policy. A document type that moves stock (delivery, receipt, direct-mode invoice) needs both S3h roles and, under D-273, an approved mode policy for its flow before activation.

**What remained for the owner (ANSWERED 2026-12-01, D-313: no fixed system default; each company chooses per flow at activation).** The G7 mode policy needs only a team implementation decision (D-048), recorded in [DECISIONS.md](DECISIONS.md) with the additive migration that adds G7 (design RR-8), before any document type that moves stock is activated. The register wording "G7 stays an OPEN owner item" (D-274) is superseded by this reading once the lead records it. If the owner meant a fixed system default mode per flow (for example "separate for purchases") rather than a per-company choice at activation, that single point is the only thing to state; otherwise no answer is needed.

## 4. Decision sheet

**Answered by the owner on 2026-12-01 (D-313).** The last column records each answer. G7 / OQ-3: the owner clarified that each company chooses its own mode per business flow at activation, with no fixed system-wide default, both modes needing an explicit audited company setting and all integrity safeguards; this supersedes the conditional caveat of section 3. Nothing is activated by these answers; Phase 3.15 Block B stays blocked until Phase 3.13 S3 and S4 are on `main`, safe and independently reviewed.

| Id | Question | Recommended | One-line effect of the recommendation | Owner answer |
|---|---|---|---|---|
| P1 | Purchase mappings and posting pattern | **A** D-202 pattern for all purchase accounts; receipt Dr Inventory / Cr GRNI; invoice Dr GRNI, Dr Input tax / Cr Supplier | unblocks S4a; GRNI reconciles; no seeded accounts | **ANSWERED 2026-12-01: A** (D-313) |
| P3 | Invoice or supplier credit differs from received value | **A** refuse (B variance account, C revalue later) | GRNI stays exact; price disputes settled before posting | **ANSWERED 2026-12-01: A for Release 1 initially; variance and revaluation = FUTURE ENHANCEMENT FE-1** (D-313) |
| P4 | Receipt valuation (D-205) | **a1 + b1 + c1** independent approver in the same step; proportional with residual to the completing receipt; entered amount + attachment when no order | unblocks S5 receipts; GRNI clears to the last SYP | **ANSWERED 2026-12-01: a1 + b1 + c1** (D-313) |
| P7 | Cash, credit, mixed purchases | **A** all invoices credit in 3.15; cash and mixed in 3.17 | no cash posting before the D-214 review | **ANSWERED 2026-12-01: A** (D-313) |
| P8 | Receipt without a PO | **B** allowed in separate mode with verified information (A refuse is acceptable) | unplanned deliveries can be received under control | **ANSWERED 2026-12-01: B** (D-313) |
| P11 | Correcting a wrong approved receipt | **2** separately approved, numbered receipt-correction document | quantity and value errors correctable without editing history | **ANSWERED 2026-12-01: 2** (D-313) |
| P13 | Invoice-level discount, tax base, rounding | **a-A, b-A, c-A** approved landed-cost split; tax base per the company tax rule; rounding differences refused | one allocation rule for every purchase discount; unblocks full S7 | **ANSWERED 2026-12-01: a-A, b-A, c-A; configurable rounding handling = FUTURE ENHANCEMENT FE-2** (D-313) |
| SC-Q1 | Partial short close | **A** whole remainder only | strict D-201 reading; API restricted | **ANSWERED 2026-12-01: A** (D-313) |
| SC-Q2 | Closer independence | **A** closer differs from submitter and approver | closes the self-closing gap; then orders can be closable | **ANSWERED 2026-12-01: A** (D-313) |
| PW | Purchasing permission split | **A** clerk and approver presets (D-254 pattern); team proceeds unless the owner objects (within the D-254/D-287 conditions) | purchase orders usable in production with separation of duties | **ANSWERED 2026-12-01: A** (D-313) |
| OQ-3 / G7 | Mode policy | nothing to answer (D-273 settles it), with ONE conditional point: answer only if you meant a fixed system default mode per flow (for example "separate for purchases") rather than each company choosing one mode when it starts using the flow | team records the G7 implementation decision before any receipt, delivery or invoice type is activated | **ANSWERED 2026-12-01: no fixed system default; each company chooses its mode per flow at activation (audited); design D-314** (D-313) |

Dropped as already decided: Q-P5 (D-258 LQ-12), the GRNI-mapping part of Q-P1 (D-205, D-258 LQ-9).
