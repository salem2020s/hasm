# F-351: Repairing a stock posting whose journal was reversed outside the stock reversal accepts any date, so the periods between the two dates can never be closed

- **Finding ID:** F-351
- **Title:** When the automatic stock journal is already Reversed through the generic journal reversal, the stock reversal ("repair", JournalAction 1) is exempt from the same-period rule. The stock reversal and the GL reversal can then land in different fiscal periods. The close probe then sees a costing-ledger versus GL difference for every period end between the two dates, and no documented action can remove it.
- **Severity:** Low
- **Classification:** Confirmed defect (verified by reading code and tracing the close-probe SQL; no test run)
- **Area:** Inventory valuation: consistency between the subledger and the GL, period close
- **Source commit:** 3dfb0f15bc244dc202b387bff3e3d8ab585c56a0

## Affected components
- `src/backend/Hasm.Infrastructure/Inventory/StockPosting.Reversal.cs:77-93`
- `src/backend/Hasm.Infrastructure/Inventory/StockAdjustment.cs:450-465` (the same logic for stocktake adjustments)
- `src/backend/Hasm.Infrastructure/Inventory/InventoryValuationProbe.cs:43-51` ("failed" check, with no date condition on the reversal row) and `:67-73` (cumulative difference)

## Evidence
`StockPosting.Reversal.cs:79-93`
```csharp
if (view.Header.Status is not (JournalStatus.Posted or JournalStatus.Reversed) && await PeriodOfAsync(work, postedOn, ct) != await PeriodOfAsync(work, date, ct))
    throw StockDocumentService.Invalid("effectiveDate", "must_stay_in_posting_period");
...
case JournalStatus.Cancelled or JournalStatus.Reversed:
    action = 1; journalRef = jid;   // already cancelled or reversed outside the stock reversal: there is no accounting effect left to undo
```
For `Reversed`, the GL effect was removed on the date of the reversing journal (date R). The stock effect is removed on the user-supplied `date` (date S). The only rules are `date >= postedOn` and an open period. Nothing ties S to R.

`InventoryValuationProbe.cs:44-45`: once the `StockPostingReversal` row exists, the posting is no longer "failed", whatever its date:
```sql
... AND NOT EXISTS (SELECT 1 FROM RV rv WHERE rv.PostingId = p.Id)
```
The difference check (`:67-71`) compares `SUM(direction*amount)` of cost entries `<= period end` with posted and reversed GL lines on inventory accounts `<= period end`.

## Worked example (monthly periods, all open)
1. 10 Jan: receipt of 10 units @ 7.00 = 70.00. The automatic journal (Dr Inventory 70 / Cr receipt counter 70) is posted in January.
2. 5 Feb: an accountant reverses that journal through the ordinary journal reversal (dated 5 Feb). The posting shows "Failed", and closing February is blocked. This is the designed signal (PHASE-3.7C).
3. 3 Mar: the storekeeper repairs it with the stock reversal, effective date 3 Mar. This is allowed because the journal status is Reversed, so the period rule is skipped. Costing gets -10 / -70.00 on 3 Mar. JournalAction = 1.
4. Closing February: the "failed" check passes (a reversal row exists). The difference check gives costing up to 28 Feb = +70.00 and GL up to 28 Feb = 70 - 70 = 0, so the difference is 70.00 and the close is blocked.
5. Nothing can remove this. The posting is reversed once and its row is append-only (PHASE-3.7C). The journal is already Reversed. Stock back-dating is refused. The only way out is a pair of manual entries on the inventory account (Dr 70 in February, Cr 70 in March). The probe comment says manual entries are themselves a "difference" source, and they misstate both periods.
6. The mirror case: the journal reversal is dated in March (5 Mar) and the stock reversal in February (20 Feb). Then costing up to 28 Feb = 0 and GL = 70, so February is again blocked.

The same applies to a stocktake adjustment (`StockAdjustment.cs:451-465`).

## Impact
A legitimate repair path that is documented in PHASE-3.7C ("lets a posting whose accounting failed be repaired") can leave the company unable to close one or more periods. The only workaround is manual inventory-account journals, which defeat the reconciliation. No money is misstated permanently, because the cumulative figures agree once both dates have passed. But period-end inventory differs from the GL, and the period close is blocked.

## Recommended action
For `JournalStatus.Reversed`, require the stock reversal's effective date to fall in the same fiscal period as the reversing journal entry's date (ideally the same date), and refuse otherwise with a stable code such as `must_match_journal_reversal_period`. A simpler option is to default the date to the reversing entry's date. For `Cancelled`, keep the existing posting-period rule. Add the same rule to `StockAdjustment.cs`.

## Owner approval required
No. It tightens validation, is fail-closed, and changes no accounting policy.

## Confidence
Medium-high. The code paths are clear. Whether the generic journal reversal may target an automatic stock journal was taken from PHASE-3.7C/3.8D (the "reversed outside" state exists by design).

## Proposed verification tests
- PostgreSQL: post a receipt in January, post its journal, reverse the journal on 5 Feb, then call the stock reversal dated 3 Mar. After the fix, expect a refusal. Before the fix, assert that `InventoryValuationPeriodCloseProbe.HasBlockersAsync` for February returns true permanently.
- The mirror case (journal reversal in March, stock reversal in February).
- The same two cases for a stocktake adjustment reversal.

## Duplicate check
Searched AUDIT-SUMMARY and F-100..F-240 (F-120 covers editing of automatic journals, not reversal dating). Searched DECISIONS, PHASE-3.7C.md, PHASE-3.8D-TRANSITION-MATRIX-DECISIONS.md (E2/E3/M9) and ROADMAP/INTEGRATION-STATUS/OWNER-DECISION-PACKAGE/RESTART-HANDOFF for "reversed outside" and "must_stay_in_posting_period". The same-period rule is documented only for entries that are not posted. The Reversed-outside dating gap is not recorded.
