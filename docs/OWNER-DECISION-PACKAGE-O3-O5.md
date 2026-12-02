# Owner decision package: return valuation (O-3) and direct-mode purchase receipt valuation (O-5)

Status: **ANSWERED by the owner 2026-12-02: "O3-A, O5-A and O2-yes" (D-336 section 3, reconciled by D-357); the text below is the original TEAM PROPOSAL, kept as written. Difference for O3-A: row O3-A of section 2 says HASM applies no statutory treatment of its own (the company's approval of the return is the evidence), while D-336 section 3 (`docs/OWNER-DECISIONS-2026-12-02.md`) requires an explicit, audited company policy confirming that the applicable statutory treatment is supported; D-336's wording governs.** Original status line: **TEAM PROPOSAL for the owner. Nothing here is decided.** Written 2026-12-01 on `origin/main` `e29ef7c5`. This is the ONE consolidated package for the open accounting items of `docs/PHASE-3.13.md` section 7 that `docs/PHASE-3.13-S4-ACCOUNTING-DESIGN.md` (U6) depends on: O-3, O-5 and the confirmation of how O-2 stands after D-313 (section 4). It asks three short questions and nothing else. Until they are answered the affected actions stay refused (fail-closed) and no accounting is activated.

**How to answer:** reply "O3-A, O5-A, O2-yes" (or other letters). The decision sheet at the end lists all three.

**Words used.** *Provenance*: the recorded link from a return back to the original stock posting and the cost HASM used then. *Fail-closed*: the action is refused with a stable error code instead of guessing. *Direct mode*: one supplier invoice both receives the goods and records the debt. *Net purchase cost*: the invoice line price after line discounts and after the documented discount allocation already decided in D-218 and D-258 LQ-1 to LQ-3.

## 1. What is already decided (not asked again)

* **D-203 (owner text):** returns need an original document and respect the remaining returnable quantity; use the original approved price, tax and discount snapshots with proportional allocation and controlled rounding; prefer the original inventory-cost provenance; where exact cost reconstruction or statutory treatment cannot be proven, REFUSE rather than use the current selling price or an invented cost. D-204 (owner text) covers partial INVOICING only; it is cited as the pattern the proposal below follows, not as a decision about returns.
* **D-313 P4-a1/b1/c1 (owner, 2026-12-01), as read by the team:** the receipt's independent approver (never creator, last editor or submitter) who also holds the valuation permission approves the per-line valuation in the same step; a PO-linked receipt takes the proportional share of the order snapshot, residual on the completing receipt; without a usable order snapshot an explicit per-line base-currency amount entered by the creator with at least one source attachment, approved as above. D-313 P13-a-A / P13-c-A: invoice-level discounts are allocated by the approved landed-cost split and a rounding difference is refused (`invoice_level_adjustment_not_supported`).
* **D-205 (owner text):** in SEPARATE mode a receipt needs an explicit, approved per-line valuation supported by the purchase-order snapshot or verified receipt information; missing or ambiguous values are refused. D-218 and D-258 LQ-1 to LQ-3: landed cost and documented discounts are allocated deterministically by value; D-258 LQ-12: non-recoverable tax is never silently assumed recoverable.

## 2. O-3: when is a return's stock value "provable"? (question O3)

**Why it is open.** D-203 refuses a return where cost reconstruction or "statutory treatment" cannot be proven, but no rule says what counts as sufficient provenance, and `main` contains no statutory rule. Without a boundary every return stock effect stays refused (`return_cost_unprovable`).

**Practical example (base currency SYP, 0 decimals).** Item "Rice 25 kg bag", moving average. 10 bags are sold at 70,000 each; HASM issued them at the average cost of that day, 40,000, so the original issue cost was 400,000. Later the average cost has moved to 45,000. The customer returns 4 bags.
* Original-cost rule: stock-in = 4 x 40,000 = **160,000** (the cost the original issue used).
* Rejected by D-203: 4 x 45,000 = 180,000 (today's cost) and 4 x 70,000 = 280,000 (selling price).
* Rounding (the PROPOSAL of O3-A): 3 bags issued for a total of 100,000 (33,333.33 each). Returning 1 bag, then 1 bag, then the last bag gives 33,333 + 33,333 + 33,334; the final return takes the residual, so the three returns equal the original 100,000 exactly.

| Option | Meaning | Consequence |
|---|---|---|
| **O3-A (recommended)** | A return is provable ONLY when all hold: (i) it names the original delivery or invoice line; (ii) that line's stock effect was posted through the HASM costing ledger and its cost entry (amount per base quantity) is readable; (iii) that posting is not reversed; (iv) the return does not exceed the remaining returnable quantity; (v) the period of the return is open. The stock-in uses the original unit cost. PROPOSAL (team arithmetic choice under D-048, not owner text; D-203 says only "controlled rounding" and D-204 covers invoicing only): the final return of a line takes the rounding residual, so the returns add up exactly to the original cost. HASM applies NO jurisdiction-specific statutory treatment of its own; a company with such a rule keeps refusing by not approving the return. Anything else is refused with `return_cost_unprovable` and a reason. | No invented cost. Relies on an INTERPRETATION of D-203 that the owner must accept knowingly: D-203 refuses a return where "statutory treatment cannot be proven", and A treats that treatment as the company's responsibility, evidenced by the company approving the return (HASM enforces none of its own). If you do not accept that reading, an alternative is an explicit, audited company policy acknowledgement that no statutory return rule applies before any return can be approved; say so in the answer. Returns of goods sold before HASM (opening balances without a costing entry) stay refused until handled by the 3.27 migration phase. |
| O3-B | As A, plus: where provenance is missing, an independently approved manual cost may be entered for the return. | Practical for legacy goods but IS an invented cost, which D-203 forbids; would need an owner exception and its own audit trail. Not recommended. |
| O3-C | As A, plus returns are also refused when the return falls in a later fiscal year than the original sale. | More conservative; cross-year returns are common in practice and would be blocked until an accountant intervenes. Not recommended unless your statutory treatment requires it. |

## 3. O-5: where does the stock value of a DIRECT-mode purchase invoice come from? (question O5)

**Why it is open.** In direct mode the purchase invoice itself moves the goods, but D-205 covers separate mode only. HASM must put a per-line value on the stock-in (it feeds the moving average) and today refuses it (`receipt_amount_required`), so direct-mode purchasing of stock items is blocked.

**Practical example.** Purchase order PO-100: 100 bags at 50,000 (5,000,000). The supplier's direct invoice arrives: 100 bags at 52,000 (5,200,000), line discount 2% = 104,000, so net 5,096,000; no tax applies to this line (so D-258 LQ-12 is not triggered).
* Invoice-price rule (A): stock-in = **5,096,000** (50,960 per bag); the moving average moves accordingly; the supplier payable is 5,096,000. The difference to the order price (960 per bag after the 2% discount, 96,000 in total) is not hidden and no price-variance account is invented (a proper price-variance mechanism is the future enhancement FE-1 of D-313); the invoice approver sees the amount before approving.
* Receiver-input rule (B): the receiver types 5,000,000 on the receiving screen, then the invoice says 5,096,000: the stock value and the payable disagree by 96,000 and an unexplained difference needs an account that has not been decided.
* Refuse rule (C): the invoice cannot be approved at all for stock items; only service items work in direct mode.

| Option | Meaning | Consequence |
|---|---|---|
| **O5-A (recommended)** | The per-line stock value is the invoice line's NET PURCHASE COST taken from the invoice's own price snapshot (line discounts applied; documented invoice-level discounts and rebates allocated by the approved landed-cost split (D-313 P13-a-A, D-218, D-258 LQ-1 to LQ-3; a rounding difference is refused, P13-c-A); landed cost stays a separate contract). It is approved by the invoice's own independent approval (the approver is never the creator, editor or submitter, D-206) and the invoice approver must ALSO hold the same valuation permission that D-313 P4-a1 requires of a receipt approver, so the valuation is never approved with less authority in direct mode than in separate mode. A linked order is shown as information; a difference to the order snapshot is displayed, not corrected. A missing or non-positive net amount, or non-recoverable tax with no model, is refused. | Stock value equals the debt to the supplier by construction; no new account or approval step; same arithmetic as separate mode afterwards. Does not depend on the O-2 confirmation below for its own rule. |
| O5-B | A separate receiver input, verified, decides the stock value; the invoice reconciles to it. | Needs a difference account and a second approval path that are not decided; more work for the user. Not recommended. |
| O5-C | Direct mode is allowed for non-stock items only; stock items must use separate mode. | Safest, but removes the simplest purchasing flow for small shops. Choose only if you do not want direct-mode stock purchasing in Release 1. |

## 4. What each answer unlocks (and what does not)

* **O3-A** unblocks the plan of slice S3f2 (and S4f return credit snapshots) once the build verifies that the costing ledger exposes the original line amount per base quantity (a code fact, checked in that slice's plan). **O5-A** unblocks direct-mode purchase receipts (S3e, S4e).
* **O-2 after D-313 (question O2, confirmation only).** O-2 asked what "approved" and "verified receipt information" mean in D-205. D-313 P4-a1/b1/c1 answers the substance for separate-mode receipts: "approved" = the receipt's independent approver who also holds the valuation permission, in the same step; "verified" = the explicit per-line amount entered by the creator with at least one source attachment (no order snapshot), or the proportional PO share. The team therefore READS O-2 AS ANSWERED by P4 (the earlier "still open" wording in `docs/PHASE-3.13.md` predates D-313 and is to be updated once you confirm). Confirm (O2-yes) or say what of O-2 remains open (O2-no: one sentence). Nothing is built on this reading until you confirm.
* Nothing is activated by these answers: each slice still needs its migration, tests, independent review and the D-214-style activation gate for posting.
* Not in this package: O-1 (informational), O-4 (4.2), and the S4 questions Q-S4-1 to Q-S4-3, which the owner answered on 2026-12-01 (see the S4 design document).

## 5. Decision sheet

| Id | Question | Options | Recommendation |
|---|---|---|---|
| O3 | When is a return's stock value provable? | O3-A / O3-B / O3-C | **O3-A** |
| O5 | Source of the stock value of a direct-mode purchase invoice | O5-A / O5-B / O5-C | **O5-A** |
| O2 | Is O-2 answered by D-313 P4-a1/b1/c1 (section 4)? | O2-yes / O2-no (state what remains) | **O2-yes** |
