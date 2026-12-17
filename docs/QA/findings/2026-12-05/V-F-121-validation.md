# V-F-121: Validation of F-121 (an item group or inventory-account mapping change while stock is on hand)

- **Finding validated:** F-121: changing an item's group, or the group-to-inventory-account mapping, while stock is on hand splits the item's value across GL accounts without any reclassification
- **Verdict:** Confirmed defect. F-121 understated it: there is a **third trigger** (reparenting an item group). No known limitation, owner decision or roadmap item covers it.
- **Source commit:** audit branch 7aba3b18ec1e95a5be2cc9775012788702b655e2; code 3dfb0f15bc244dc202b387bff3e3d8ab585c56a0
- **Validator:** independent re-examination (code, migrations, docs). No test was executed.

## Evidence (re-read)
1. **Item group change has no stock check.** `Inventory/CompanyInventoryService.cs:699-729` (`UpdateItemAsync`) writes `{I.GroupId} = @g` after `ValidateItemRefs` (`:594-607`), which checks only that the group exists and is active and that a valuation method is resolved. The only stock-dependent check is for the tracking flags (`TrackingFlagRules.CheckSwitchOnAsync`, `tracking_change_item_has_stock`). The only database refusal is R12, while a negative-stock obligation is open (`:108-109`; `0020_company_negative_stock.sql`, trigger `r_b3836cf7`). Permission: `company.items.update` (`InventoryManagementService.cs:94-95`). Route: `PUT /api/v1/company/inventory/items/{id}`.
2. **Group reparent (new trigger).** `UpdateGroupAsync` (`CompanyInventoryService.cs:412-438`) updates `{G.ParentId}` after only `RequireActiveParent` and the cycle and depth checks. The account resolver walks the parent chain: `InventoryAccounting.cs:45-48`, `foreach (var g in chain) if (groupAccounts.TryGetValue(g, out var account)) return account; return companyDefault;`. Moving an unmapped subgroup under a different mapped parent therefore changes the resolved inventory account of every item in it. Permission: `company.itemgroups.update` (`InventoryManagementService.cs:71`). Route: `PUT /api/v1/company/inventory/groups/{id}`.
3. **Mapping save has no stock check.** `InventoryAccounting.cs:180-250` (`SaveAsync`) validates account suitability and the distinctness of the counter, obligation and variance accounts. It reads no cost positions and generates no transfer. Permission: `company.inventoryaccounting.configure` (`:404`). Route: `PUT /api/v1/company/inventory/accounting`.
4. **Postings resolve accounts live.** `StockPosting.cs:283` (`ItemGroupsAsync`: the current group) → `:318/330` (`EnsureConfiguredAsync`: the current version) → `:465-491` (`PlanJournal`: `perAccount[r.InventoryAccountId] += l.Amount`). Stock adjustments do the same (`StockAdjustment.cs:297-300, 381-391`). The cost position, and with it the cost of the stock on hand, is keyed by item and warehouse, not by account.
5. **The probe is blind to it.** `InventoryValuationProbe.cs:41-42` sums the GL over `IN (SELECT default FROM versions UNION SELECT account FROM group mappings)`, which covers ALL accounts of ALL versions. Both the old and the new account are in the set, so the total still agrees.
6. **The valuation method is handled, the account is not.** The costing engine refuses a silent method change (`InventoryCostingService.cs:224`, `valuation_method_changed`). That shows the design protects the item's costing basis against group changes but not its accounting placement.
7. **Docs.** `docs/PHASE-3.7A.md:6`: "A later posting records the version it used, so history is never reinterpreted". This covers only past journals, not the balances still carried. No decision, owner-package entry, roadmap row or handoff entry covers a transition rule. Searched for: "group change", "inventory account ... chang", "reclassif", "regroup".

## Reproduction scenario (API; ordinary roles; no malicious intent needed)
Roles: a master-data clerk with `company.items.update`, OR `company.itemgroups.update` (trigger B), OR `company.inventoryaccounting.configure` (trigger C); a storekeeper with `company.stockdocs.create/submit/post` and an approver with `company.stockdocs.approve`; an accountant with `company.journal.submit/post` (plus `approve` under a policy).

Setup: group A maps to 1131 "Inventory - Raw materials". Group B maps to 1132 "Inventory - Finished goods". The issue counter (COGS) is 5101 and the receipt counter (GRNI) is 2105. Item X is in group A, uses AVG and is untracked.
1. Receipt: 10 units of X at 100. `POST /api/v1/company/stock-documents/{R}/posting` creates the journal Dr 1131 1,000 / Cr 2105 1,000. Post it.
2. Trigger A: `PUT /api/v1/company/inventory/items/{X}` with `groupId = B` returns 200. There is no refusal and no reclassification entry. The audit text says only "group changed".
   (Trigger B: X sits in an unmapped subgroup A1 under A; `PUT .../groups/{A1}` with `parentId = B`. Trigger C: `PUT /api/v1/company/inventory/accounting` mapping A to 1132.)
3. Issue: 6 units of X. The cost is 600. The journal is Dr 5101 600 / **Cr 1132 600**. Post it.
4. GL after step 3: 1131 = **+1,000**, 1132 = **-600**. The total is 400, the costing ledger is 400, and the probe passes. Item X's 4 remaining units (400) are physically "finished goods", but 1131 holds 1,000 with nothing behind it and 1132 has a credit balance.
5. Issue the remaining 4 units (400). 1131 = +1,000 and 1132 = -1,000. Stock is zero and the total GL is 0, but the balance sheet still shows two offsetting balances of 1,000 forever. The period closes cleanly.
6. Reverse the original receipt R (`POST .../stock-documents/{R}/reversal`): the mirrored journal credits 1131 correctly. This shows the split only for movements posted *after* the change. Reversals mirror the old account, so the drift is path-dependent.

## Business impact
- The per-account inventory balances on the balance sheet (raw materials vs finished goods, or different branches' or lines' inventory accounts) are wrong, including a negative (credit) inventory account. Any group-level stock-valuation-to-GL reconciliation fails without a traceable cause.
- Total assets and P&L are unaffected. So are COGS and the counter accounts, provided the counter accounts are not remapped.
- It happens through routine master-data maintenance: reorganising groups or correcting a mapping. That makes it likely in real use, not only adversarial.

## Severity re-assessment
**Medium, unchanged.** It is a classification misstatement, not a valuation or P&L error, and the total is preserved. It is silent, though: no probe, finding or audit link detects it. Trigger B widens the exposure to a third permission and to whole subtrees of items at once.

## Recommended action
- Fail-closed default (option a of F-121, extended): refuse with `group_change_item_has_stock` / `inventory_account_change_item_has_stock` (a) an item group change, (b) a group reparent, or (c) a mapping save, whenever any affected item, meaning one whose *resolved* inventory account would change, has a non-zero cost position. Compute (b) and (c) by resolving the old and new account per item. This is a validation tightening, but it blocks today-allowed reorganisations, so record it as a decision.
- Alternative (b): a balanced reclassification journal (old account to new account, at position value) in the same transaction. This is a new accounting workflow and needs the owner.
- In addition, add a per-account probe: costing value per resolved inventory account vs the GL balance per account, as a close finding or at least a report.

## Recommended regression tests (PostgreSQL, isolated 5433 cluster)
1. `ItemGroupChange_WithStockOnHand`: steps 1-3. Assert a refusal, or a reclassification that makes 1131 = 0 and 1132 = 400 after the issue.
2. `GroupReparent_ChangesResolvedAccount_WithStock`: trigger B with the same assertions. Also test a reparent that does NOT change the resolved account, for example when the subgroup has its own mapping; it must still be allowed.
3. `InventoryAccountingSave_RemapGroupWithStock`: trigger C. Also test a remap of a group with zero stock; it must still be allowed.
4. `ItemGroupChange_ZeroStock_Allowed`: no regression for items without stock.
5. If a per-account probe is added: run the current behavior (seeded by bypassing the new guard through direct SQL) and assert that the probe reports the account pair and the amount.
6. The existing negative-obligation R12 test still returns `negative_obligation_open` first, which locks in the order of the checks.

## Owner approval required
Yes, in part. The refusal (option a) can be adopted under D-048 as a fail-closed validation, but it should be recorded in `docs/DECISIONS.md` because it removes a reorganisation ability. An automatic reclassification journal (option b) is a new accounting workflow and needs the owner.

## Duplicate check
Grepped DECISIONS.md, INTEGRATION-STATUS.md, ROADMAP.md, RESTART-HANDOFF.md, OWNER-DECISION-PACKAGE-2026-12-05.md, PHASE-3.7A/C.md and the SRS for "group change", "inventory account ... chang", "reclassif", "regroup", "per-account" and "stock on hand". Only unrelated hits: customer-group regrouping (PHASE-3.11), cost-center per-account policy (ROADMAP.md:595) and the probe's opening-balance limitation (Phase 3.27). The original F-121 does not mention trigger B. It is not a duplicate of F-120 or of any other finding in this folder.
