# F-121: Changing an item's group, or the group-to-inventory-account mapping, while stock is on hand splits the item's value across GL accounts without a reclassification

- **Finding ID:** F-121
- **Title:** When an item's group changes, or a new inventory-accounting version remaps a group's inventory account, while the item holds stock, nothing is reclassified. Later issues credit the NEW inventory account for value that was debited to the OLD one.
- **Severity:** Medium
- **Classification:** Confirmed defect (verified by reading the code; no test run)
- **Area:** 1, accounting and inventory integrity
- **Source commit:** 3dfb0f15bc244dc202b387bff3e3d8ab585c56a0

## Affected components
- `src/backend/Hasm.Infrastructure/Inventory/CompanyInventoryService.cs:699-729` (`UpdateItemAsync`) and `:592-607` (`ValidateItemRefs`)
- `src/backend/Hasm.Infrastructure/Inventory/CompanyInventoryService.cs:108-109` (the only DB guard on a group change: an open negative-stock obligation)
- `src/backend/Hasm.Infrastructure/Inventory/StockPosting.cs:283, 318, 350` (journal accounts resolved from the item's CURRENT group and the CURRENT configuration version)
- `src/backend/Hasm.Infrastructure/Inventory/InventoryAccounting.cs` (versioned mapping save; `docs/PHASE-3.7A.md:6`)
- `src/backend/Hasm.Infrastructure/Inventory/InventoryValuationProbe.cs` (close probe compares only totals)

## Evidence
`UpdateItemAsync` accepts a new `GroupId`. `ValidateItemRefs` checks only that the group exists, is active and resolves a valuation method:
```csharp
if (!groups.TryGetValue(d.GroupId, out var group)) throw Invalid("groupId", "group_not_found");
if (!group.IsActive && (existing is null || existing.GroupId != d.GroupId)) throw new Abort(ConfigStatus.Conflict, "group_inactive");
...
if (d.Type == ItemType.Goods && Effective(groups, d.GroupId, def) is null) throw Invalid("groupId", "valuation_method_unresolved");
```
The tracking flags get a "has stock" check (`TrackingFlagRules.CheckSwitchOnAsync`, `ChangeItemHasStock`). A group change has none. The only refusal comes from PostgreSQL while a negative-stock obligation is open (`CompanyInventoryService.cs:108`; `0020_company_negative_stock.sql:22`, "guarded changes while an obligation is open (R12): ... group").

The stock posting resolves the inventory account at posting time from the item's current group and the live configuration:
```csharp
var groups = await ItemGroupsAsync(work, doc.Lines.Select(l => l.ItemId), ct);          // StockPosting.cs:283
config = await EnsureConfiguredAsync(work, groups.Values.Distinct(), false, ct);         // :318
var plan = PlanJournal(doc, type, groups, config!, bookable, ...);                        // :350
```
The cost position keeps the item's value regardless of group. A mapping save creates a new version, and "a later posting records the version it used" (PHASE-3.7A.md:6). No transfer of the existing balance is generated.

## Impact
For example: receive item X in group A (inventory account 1131, debit 1,000). Then move X to group B (account 1132), or save a version that maps A to 1132. Issue the stock: the journal credits 1132 by 1,000. Account 1131 keeps a 1,000 debit with no stock behind it, and 1132 shows a credit balance (negative inventory).
- The balance sheet's per-account inventory figures and any group-level valuation reconciliation are wrong. Total inventory is unaffected.
- The `inventory_valuation_differences` close probe compares only the costing-ledger total with the inventory-accounts total, so it does not detect this. The period closes with the misstatement.
- No approved decision describes a transition rule. PHASE-3.7A covers only "history is never reinterpreted" for past postings.

## Recommended action
Choose one, as an owner or accounting-policy choice:
- (a) Refuse a group change, or a mapping change that alters an item's resolved inventory account, while any cost position of an affected item is non-zero. This mirrors `tracking_change_item_has_stock`.
- (b) Generate a balanced reclassification journal (old account to new account, for the position value) in the same transaction.

Option (a) is the conservative, fail-closed default and needs no new accounting rule. Option (b) is a new accounting workflow. Also consider a per-account probe: costing value per resolved inventory account versus the GL balance per account.

## Owner approval required
Yes for option (b), which is a new accounting workflow (automatic reclassification). Option (a) is a validation tightening that fails closed. It changes user-visible behavior of the item master and the accounting configuration, so record it as a decision (D-048 routine, or escalate if the owner prefers a reclassification).

## Confidence
High that the code allows it. Not verified by an executed test.

## Proposed verification tests
1. PostgreSQL: create item X in group A (mapped to 1131). Receive 10 at 1,000. Change X to group B (mapped to 1132). Issue 10, then post the journal. Assert today: 1131 = +1,000 and 1132 = -1,000. After the fix, assert either a refusal (`group_change_item_has_stock`) or a reclassification entry.
2. Same scenario via a new inventory-accounting version that remaps A to 1132.
3. Assert that the close probe flags the per-account mismatch, if a per-account probe is added.

## Duplicate check
Grepped `docs/DECISIONS.md`, `docs/INTEGRATION-STATUS.md`, `docs/ROADMAP.md`, `docs/RESTART-HANDOFF.md` and `docs/OWNER-DECISION-PACKAGE-2026-12-05.md` for "group change", "inventory account … change/reclass", "existing stock" and "mapping change". Also read `docs/PHASE-3.7A/B/C.md`. The only related items are D-364, the COGS-clearing design (KC/C version changes for commercial COGS, not inventory accounts) and the negative-obligation R12 guard. None covers inventory-account remapping with stock on hand. Not a duplicate of F-120.
