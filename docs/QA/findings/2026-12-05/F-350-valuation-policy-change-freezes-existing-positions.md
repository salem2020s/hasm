# F-350: Changing a valuation policy is accepted without any check, and then every later movement of an existing item x warehouse position fails, including reversals and positions that are already empty

- **Finding ID:** F-350
- **Title:** A change to the company default valuation method, a group's valuation method, a group's parent, or an item's group is saved without checking for existing cost positions. After that, every receipt, issue, transfer, stocktake adjustment and reversal on a position created under the old method is refused with `valuation_method_changed`. This also applies to positions whose quantity is zero.
- **Severity:** Medium
- **Classification:** Confirmed defect (missing guard at the point of change; verified by reading code, not by a running test)
- **Area:** Inventory valuation (FIFO / moving weighted average policy, D-017/D-018)
- **Source commit:** 3dfb0f15bc244dc202b387bff3e3d8ab585c56a0

## Affected components
- `src/backend/Hasm.Infrastructure/Inventory/CompanyInventoryService.cs:136-162` (`SaveSettingsAsync`: the company default valuation changes with only a revision check)
- `src/backend/Hasm.Infrastructure/Inventory/CompanyInventoryService.cs:412-440` (`UpdateGroupAsync`: the group valuation or parent changes with no position check)
- `src/backend/Hasm.Infrastructure/Costing/InventoryCostingService.cs:195-224` (`LockPositionsAsync` / `LoadPositionAsync`: refuses whenever the stored method differs from the current resolution, whatever the quantity)
- `src/backend/Hasm.Infrastructure/Costing/InventoryCostingService.cs:482` (`ReverseAsync` uses the same lock, so reversals are refused too)
- `src/frontend/apps/web/src/messages.errors.ts:71,194` (the user is told to "reload and try again")
- Migration `0020_company_negative_stock.sql:22` (the only database guard on a policy change applies while a negative-stock obligation is OPEN)

## Evidence
`InventoryCostingService.cs:206-224`
```csharp
var resolved = await inventory.ResolveValuationInWorkAsync(cx.Work, item, ct) ?? throw new CostingException("valuation_method_unresolved", item.ToString());
...
var method = (CostMethod)r.GetInt16(1);
var wanted = resolved == ValuationMethod.Fifo ? CostMethod.Fifo : CostMethod.MovingAverage;
if (method != wanted) throw new CostingException("valuation_method_changed", $"{item}/{wh}");
```
The check does not look at the position's quantity, so it applies to an empty position too.

`CompanyInventoryService.cs:154-158` (company default) and `:423-434` (group): the only conditions are the revision and "unchanged". Nothing reads `CostPosition`:
```csharp
if (current.DefaultValuation == input.DefaultValuation) throw new Unchanged(current);
await using var upd = new NpgsqlCommand($"UPDATE {S.Table} SET {S.DefaultValuation} = @v, ...
```
Clearing the default (null) is also accepted, and every inheriting item then fails with `valuation_method_unresolved`.

`docs/PHASE-3.6.md:28` documents the engine's refusal ("a later policy change is never applied silently"). D-193/D-199 keep method conversion disabled. Neither says that the master-data change itself is accepted with no warning.

## Worked example
1. Company default = FIFO. Group G inherits it. Item X is in G. Warehouse W1: receive 10 @ 5.00 and then 10 @ 7.00. Position X/W1 has method FIFO, quantity 20, value 120.00.
2. Issue 15 (FIFO): 10 x 5.00 + 5 x 7.00 = 85.00. The position holds 5 units worth 35.00.
3. An administrator sets the company default to moving average. The save succeeds and is audited.
4. Issue 5 from W1 is refused with `valuation_method_changed`. Reversing the issue from step 2 (to correct a mistake) is refused the same way. A stocktake adjustment on W1 is refused too. Five units worth 35.00 are stuck. The GL still carries 35.00, and the close probe stays balanced, so nothing points to the problem.
5. Variant: first issue the last 5 (position 0 / 0.00), then change the policy. A new purchase receipt into W1 is refused, so W1 can never stock X again. A new warehouse W2 gets an average position, and any transfer between W1 and W2 is refused with `valuation_method_mismatch` (`InventoryCostingService.cs:431`).
6. The only way out is to set the policy back, which an ordinary user would not know.

## Impact
An allowed, routine-looking master-data edit stops all stock work on every affected item and warehouse, including corrections by reversal. The error message ("reload and try again") gives no hint of the cause. Valuation figures are not corrupted, so financial integrity holds (fail-closed). The damage is operational, and it is easy to trigger by mistake.

## Recommended action
The fix needs no new accounting rule. When a policy change (default, group valuation, group parent, item group) would change the resolved method of an item that has any `CostPosition` row, refuse the change with a stable code such as `valuation_policy_in_use`, and list the affected items and warehouses. Do the same when clearing the default would leave such an item undecided. Enforce the check in PostgreSQL as well, the same way 0020 does for open obligations. Map `valuation_method_changed` to a message that names the cause. The real conversion stays gated by D-193/D-199.

## Owner approval required
No for the refusal and the message, because they are fail-closed and change no accounting. A database trigger needs a new company migration under the normal migration review. Yes for any conversion path (D-193/D-199).

## Confidence
High. The control flow is direct, and both save paths have no position query.

## Proposed verification tests
- PostgreSQL: receive 10@5 and 10@7 (FIFO), issue 15, change the default to average, then assert that the save is refused (after the fix). Before the fix, assert that issue, reversal and receipt fail with `valuation_method_changed`.
- The same for a group valuation change, a group re-parent, and an item move to a group with another method.
- An empty-position variant (quantity 0) must also refuse the policy change.

## Duplicate check
Searched AUDIT-SUMMARY and F-100..F-240 (F-121 covers a group change remapping the GL account, not the valuation method). Searched DECISIONS (D-017, D-018, D-045, D-193, D-199), PHASE-3.6.md, ROADMAP/INTEGRATION-STATUS/OWNER-DECISION-PACKAGE/RESTART-HANDOFF for `valuation_method_changed` and "policy change". The engine's refusal is documented. The unguarded save, and the freeze it causes, is not recorded.
