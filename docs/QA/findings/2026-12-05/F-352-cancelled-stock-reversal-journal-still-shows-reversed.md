# F-352: Cancelling the draft reversal journal of a stock reversal leaves the stock posting shown as "Reversed" while the GL still carries the original value

- **Finding ID:** F-352
- **Title:** For a stock document whose journal was already Posted, the stock reversal takes the stock out of the costing ledger at once and creates a DRAFT reversal journal. If that draft is then cancelled through the ordinary journal cancel, the posting still shows the "Reversed" accounting state, and the "failed accounting" close check does not fire. The only remaining signal is the unexplained difference in the inventory close probe.
- **Severity:** Low
- **Classification:** Confirmed defect (state derivation and close-check gap; verified by reading code, no test run)
- **Area:** Inventory valuation: consistency between the subledger and the GL, reversals
- **Source commit:** 3dfb0f15bc244dc202b387bff3e3d8ab585c56a0

## Affected components
- `src/backend/Hasm.Infrastructure/Inventory/StockPosting.Reversal.cs:87-90` (Posted: draft reversal entry, JournalAction 2)
- `src/backend/Hasm.Infrastructure/Inventory/StockPosting.cs:109-112` (`DeriveState`: reversal row first, without looking at the reversal journal)
- `src/backend/Hasm.Infrastructure/Ledger/JournalService.cs:332-337` (`CancelInWorkAsync`: any Draft/Pending/Approved entry can be cancelled; only revenue journals are protected)
- `src/backend/Hasm.Infrastructure/Inventory/InventoryValuationProbe.cs:43-48` (the "failed" check looks only at the ORIGINAL journal's status)
- The same pattern in `src/backend/Hasm.Infrastructure/Inventory/StockAdjustment.cs:459-462`

## Evidence
`StockPosting.cs:109-112`
```csharp
public static StockAccountingState DeriveState(bool hasJournal, short? journalStatus, bool reversed) =>
    reversed ? StockAccountingState.Reversed
    : !hasJournal ? StockAccountingState.NotRequired
    : journalStatus switch { 4 => StockAccountingState.Posted, 5 or 6 => StockAccountingState.Failed, _ => StockAccountingState.Pending };
```
`JournalService.cs:336` accepts a cancel of any non-posted entry:
```csharp
if (cur.Status is not (JournalStatus.Draft or JournalStatus.PendingApproval or JournalStatus.Approved)) throw new Abort(ConfigStatus.Conflict, "entry_not_cancellable");
```
`InventoryValuationProbe.cs:44-45` flags a posting only when its own journal is 5/6 and no reversal row exists. Here the original journal stays Posted (4) and a reversal row exists.

## Worked example
1. Issue of 15 units from a FIFO position holding 10 @ 5.00 and 10 @ 7.00: cost 85.00. Journal J1 (Dr issue counter 85 / Cr Inventory 85) is posted.
2. Stock reversal on the same day: the costing engine restores the layers (10 @ 5.00 and 5 @ 7.00 back into their layers), so costing value +85.00. Draft J2 (Dr Inventory 85 / Cr issue counter 85) is created. JournalAction = 2, state = Reversed.
3. A user cancels draft J2 from the journal list (allowed). J1 stays Posted.
4. Result: costing value = 120.00 (20 units), and the GL inventory account = 120 - 85 = 35.00. The stock document still says "Reversed". The posting is not "Failed". The close probe reports only a company-wide difference of 85.00, with nothing pointing at this document.
5. Repair is possible (J1 can be reversed again by hand, because `already_reversed` ignores cancelled reversals: `JournalService.cs:457`). But the user has to find the cause from the difference figure alone.

## Impact
COGS stays overstated by 85.00 and inventory understated in the GL until someone investigates. Period close is blocked by the generic difference (fail-closed), so no period closes with the misstatement. The cost is diagnosis effort plus a misleading state on the stock document.

## Recommended action
Choose one:
- (a) Refuse a generic cancel of a journal that a `StockPostingReversal` or `StockAdjustmentReversal` row names, as is already done for revenue journals (`RevenueJournalProtection`). This needs no migration if done in the service. A database guard would need one.
- (b) Derive the state from the reversal journal too. JournalAction 2 with a cancelled reversal journal should be "Failed" (or "Reversal pending" while it is a draft). Extend the probe's "failed" query to the reversal journal's status.

## Owner approval required
No. It is a fail-closed guard or a diagnostic state, with no accounting-policy change.

## Confidence
High for the code path. Medium that users reach it in practice (it needs a deliberate cancel of an automatic draft).

## Proposed verification tests
- PostgreSQL: post an issue, post J1, reverse the stock, cancel J2, then assert (after the fix) that the cancel is refused, or that the state is Failed and the probe's failed check is true.
- The same for a stocktake adjustment reversal.

## Duplicate check
F-120 covers EDITING automatic stock journals through the generic update, not cancelling the reversal journal, and not the state derivation. Searched AUDIT-SUMMARY, DECISIONS, PHASE-3.7C.md (accounting state E3), PHASE-3.8D-TRANSITION-MATRIX-DECISIONS.md, ROADMAP, INTEGRATION-STATUS, OWNER-DECISION-PACKAGE and RESTART-HANDOFF for "reversal journal cancel" and "DeriveState". Not recorded.
