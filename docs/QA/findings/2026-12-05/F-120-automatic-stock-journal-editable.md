# F-120: Automatic stock journals can be edited through the generic journal update path

- **Finding ID:** F-120
- **Title:** The draft journal entry that a stock posting, stock adjustment or negative-stock settlement creates can be freely edited (accounts, amounts, date, branch) through the ordinary journal update, so stock valuation and the General Ledger can diverge while the stock posting still reports "Posted"
- **Severity:** Medium
- **Classification:** Confirmed defect (missing guard; behavior verified by reading code, not by a running test)
- **Area:** 1, accounting and inventory integrity
- **Source commit:** 3dfb0f15bc244dc202b387bff3e3d8ab585c56a0

## Affected components
- `src/backend/Hasm.Infrastructure/Ledger/JournalService.cs:267-293` (`UpdateDraftAsync`)
- `src/backend/Hasm.Infrastructure/Ledger/JournalManagementService.cs:140-148` (`UpdateAsync`, the API entry point)
- Producers of draft automatic entries: `Inventory/StockPosting.cs:352`, `Inventory/StockAdjustment.cs:334`, `Inventory/StockPosting.Negative.cs:199`
- Detection that only partly covers it: `Inventory/InventoryValuationProbe.cs:1-27`

## Evidence
Stock posting creates the journal as a draft with `DocumentSource.Automatic` and the key `stock_document:<id>`, which then "follows the ordinary approval and posting workflow" (`StockPosting.cs:352`):
```csharp
var entry = await journal.CreateInWorkAsync(work, actor, new JournalInput(date, $"Stock {(...)} {doc.Number}", doc.BranchId, plan.Lines, null), false, DocumentSource.Automatic, key, ct);
```
The generic update refuses only non-drafts and reversal entries. It does not check the source or the source key, so it does not refuse automatic entries (`JournalService.cs:273-278`):
```csharp
var cur = await RequireAsync(work, id, expectedRevision.Value, ct);
await RevenueJournalProtection.GuardMutationAsync(work, cur, ct);   // only commercial revenue keys
if (cur.Status != JournalStatus.Draft) throw new Abort(ConfigStatus.Conflict, "entry_not_draft");
if (cur.Type == JournalType.Reversal) throw new Abort(ConfigStatus.Conflict, "reversal_not_editable");
var ctx = await PrepareHeaderAsync(work, input, ct);
var lines = await ComputeLinesAsync(work, ctx, input.Lines, input.EntryDate!.Value, mayOverrideRate, ct);
```
`WriteLinesAsync` then replaces every line. `JournalManagementService.UpdateAsync` (`:140-147`) checks only the `JournalUpdate` permission and branch coverage. It applies no other condition before delegating.

The derived stock accounting state (`StockPosting.cs:30-34`) is "Failed" only when the entry is *cancelled or reversed* outside the stock reversal. An edited entry that is later posted makes the posting show state 3 "Posted".

The close probe compares only the **sum** of the costing ledger with the **balance of the inventory accounts** (`InventoryValuationProbe.cs` summary). Grep of the company migrations 0008, 0009, 0016 and 0017 found no trigger that ties journal lines to `stock_posting_line` amounts.

## Impact
A user with journal-update permission can edit the draft automatic entry before approval:
- **Counter-account change.** The user can change the COGS/expense/issue-counter side, for example by moving a stock issue cost to another expense or equity account. The inventory side is unchanged, so no probe detects it. COGS and the P&L are misstated permanently, and the stock posting reports "Posted".
- **Inventory accounts swapped between item groups** with the same total. The probe compares only the sum, so it does not detect this. Per-account inventory balances no longer match the item-group mapping.
- **Amount or date change.** At period close this shows only as a generic "valuation difference", with no link to the posting that caused it.

The posting design (SRS 7.4/19.7 and PHASE-3.7B/3.7C: "never a quantity-only posting", "accounting state derived from facts") assumes the journal reflects the costed movement exactly. That assumption does not hold. A later stock reversal mirrors the *edited* journal, so the misstatement is never corrected automatically.

## Recommended action
Refuse edits to automatic entries that a stock-module record owns (key prefixes `stock_document:`, the stock-adjustment and negative-settlement keys), or to every `DocumentSource.Automatic` entry. Refuse them in `UpdateDraftAsync` the same way `reversal_not_editable` is refused, and ideally also in a company-DB trigger on the journal line table. A correction should go through the stock reversal plus a new document. Add a test for each automatic producer. Whether automatic entries of other modules (year-end closing, commercial) may be edited is a policy question. Year-end closing has `IsYearEndAsync` handling only at approval.

## Owner approval required
No for the stock-owned keys: this restores the approved invariant and is not a new accounting policy. A blanket rule for **all** automatic entries, or a DB trigger in a new company migration, needs the usual migration allocation. If the owner intended manual correction of automatic drafts, this becomes a policy question to record.

## Confidence
High that the code path allows the edit. Medium on reachability from the UI: not checked whether the web editor hides Save for automatic entries, but the API path has no guard.

## Proposed verification tests
1. PostgreSQL test: post a stock issue, then `PUT` the draft journal with a different debit account. Expect a 409 `automatic_entry_not_editable` (or similar). Today the update is expected to succeed.
2. Same test for the stock adjustment journal and the negative-stock settlement journal.
3. Regression: after the edit is refused, approving and posting the untouched entry still moves the stock posting state to "Posted".

## Duplicate check
Searched `docs/DECISIONS.md`, `docs/INTEGRATION-STATUS.md`, `docs/OWNER-DECISION-PACKAGE-2026-12-05.md`, `docs/ROADMAP.md` and `docs/RESTART-HANDOFF.md` for "automatic … edit/editable", "UpdateDraft" and "stock journal edit". Also searched `docs/PHASE-3.7B.md` and `docs/PHASE-3.7C.md` for "edit/draft". The only known limitation found is the probe's opening-balance limitation (InventoryValuationProbe.cs:24, Phase 3.27), which is different. `docs/QA/findings/2026-12-05/` held only AUDIT-SUMMARY.md.
