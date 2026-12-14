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

## Notes
The permission codes are those declared by the catalog (`PermissionCatalog.cs:323-324`); the per-method mapping inside `InventoryAccountingManagementService` was NOT RE-VERIFIED line by line (GET and versions use view, PUT uses configure according to the names and `canConfigure`). `clearingEnabled` reports `svc.ClearingEnabled` (`:62`); what enables it is NOT DETERMINABLE from this file.

## Sources
- `src/backend/Hasm.Api/Company/InventoryAccountingEndpoints.cs:23-83`
- `src/backend/Hasm.Infrastructure/Access/PermissionCatalog.cs:323-324`
