# Inventory accounting configuration (`/api/v1/company/inventory/accounting`)

Status: WIRED (`MapInventoryAccountingEndpoints`, `src/backend/Hasm.Api/Company/InventoryAccountingEndpoints.cs:32-38`). Shared behaviour: [CONVENTIONS](../CONVENTIONS.md). Saving creates a new immutable version; nothing is posted by this API (`:23-26`). `If-Match` is the current VERSION NUMBER (0 while nothing is configured).

## Routes
| METHOD | Path | Permission and scope | Success | Errors | Notes |
|---|---|---|---|---|---|
| GET | /api/v1/company/inventory/accounting | `company.inventoryaccounting.view` (company) | 200 `{configuration,canConfigure,clearingEnabled,accounts[],groups[]}` + ETag (version number) | 403 | `:49-66` |
| GET | /api/v1/company/inventory/accounting/versions | `company.inventoryaccounting.view` (company) | 200 `{versions[]{id,versionNo,createdAtUtc,createdBy,note,groupCount,contentHash}}` | 403 | `:68-74` |
| PUT | /api/v1/company/inventory/accounting | `company.inventoryaccounting.configure` (company) | 200 configuration body + ETag | 400 invalid_if_match, 400 validation, 403, 409, 412, 428 | body limit 256 KiB; new version (`:30`, `:76-82`) |

## Configuration body (`:40-47`)
`version{...}`, `versionNo`, `defaultInventoryAccountId`, `receiptCounterAccountId`, `issueCounterAccountId`, `adjustmentCounterAccountId`, `obligationAccountId`, `varianceAccountId`, `commercialIssueCounterAccountId`, `groups[]{groupId,accountId}`.

## Request fields (PUT; record `InventoryAccountingInput`, `InventoryAccounting.cs:30-31`; `SaveAsync`, `:155-245`; errors answer `400 validation_failed` with `fields[{field,code}]`)
Every save is a FULL, immutable version: an omitted account means "not configured", nothing can be posted for it. `If-Match` is the current version number (0 while nothing is configured); absent gives `428 precondition_required`; a different number gives `412 accounting_version_conflict`. A missing body gives `body` `required`.

| Field | Rule and codes |
|---|---|
| `defaultInventoryAccountId` | optional GUID; the account must exist (`account_not_found`), not be a group (`account_not_postable`), be active (`account_inactive`), be an asset account (`inventory_account_must_be_asset`) and, if limited to one currency, that must be the base currency (`account_currency_not_base`) |
| `receiptCounterAccountId`, `issueCounterAccountId`, `adjustmentCounterAccountId` | optional; same checks except the asset rule; none may equal an inventory account (default or any group account): `counter_equals_inventory_account`. Nothing with value can be adjusted until the adjustment counter is set |
| `obligationAccountId` | optional; must be a liability account (`obligation_account_must_be_liability`); not an inventory account (`counter_equals_inventory_account`); not equal to the issue or receipt counter (`obligation_equals_counter_account`). It holds negative-stock obligations |
| `varianceAccountId` | optional (default the issue counter account); not an inventory account (`counter_equals_inventory_account`), not the obligation account (`variance_equals_obligation_account`), not the receipt counter (`variance_equals_receipt_counter_account`). It takes settlement differences |
| `receiptCounterAccountId` and open obligations | an account that is an open obligation account is refused as the receipt counter (`receipt_counter_equals_open_obligation_account`, `:235`) |
| `commercialIssueCounterAccountId` | optional; while the COGS clearing is not activated (`ClearingEnabled` false, as in production) the service refuses to set it: `cogs_clearing_not_supported` (`InventoryAccounting.cs:29`; the exact refusal line was NOT re-read) |
| `groups[]` | each `{groupId, accountId}`: both required (`groups[i].groupId` / `groups[i].accountId` `required`); a repeated group gives `duplicate_group`; an unknown item group gives `group_not_found`; the account follows the inventory-account checks above |
| `note` | optional; trimmed; at most 500 characters (`too_long`) |
| policy impact | a change that would alter the effective policy of existing stock is refused as a conflict by `InventoryPolicyImpact.Evaluate` (`:245`; its codes were NOT enumerated here) |

## Notes
The permission codes are those declared by the catalog (`PermissionCatalog.cs:323-324`); the per-method mapping inside `InventoryAccountingManagementService` was NOT RE-VERIFIED line by line (GET and versions use view, PUT uses configure according to the names and `canConfigure`). `clearingEnabled` reports `svc.ClearingEnabled` (`:62`); what enables it is NOT DETERMINABLE from this file.

## Sources
- `src/backend/Hasm.Api/Company/InventoryAccountingEndpoints.cs:23-83`
- `src/backend/Hasm.Infrastructure/Access/PermissionCatalog.cs:323-324`
