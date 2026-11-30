# QA-24: permission denied on the Stocktaking page for the company administrator

Source: `docs/MANUAL-QA-2026-11-29.md` (branch `docs/manual-qa-2026-11-29`), item QA-24, P1. Investigation only; no permission, role or migration changed.

## Classification

Primary: **(e) authorization/navigation defect in the user-facing behavior**, with the permission model itself correct. Not (a), (b), (c) or (d).

## Evidence

- (b)/(c) ruled out. System migration `0021_stocktake_access.sql` adds all six codes (`company.stocktake.view|create|update|submit|approve|cancel`) to the preset Company Administrator role. `Hasm.Admin grant-company-admin` calls `AccessService.BootstrapCompanyAdministratorAsync`, which assigns that preset company-wide. The new test provisions an administrator exactly this way and asserts `HasCompanyWide` for all six codes.
- (a) ruled out. Separation of duties is only "approver is not the submitter" (`self_approval_not_allowed`, service and PostgreSQL), applied on approve, never on viewing. The administrator holds view.
- (d) ruled out. Stocktakes are always available (`AddHasmStocktakes`, `MapStocktakeEndpoints` are unconditional).
- Menu and route use the same key as the API (`company.stocktake.view`, `App.tsx` `anyScope`), so there is no key mismatch.
- Root cause. The permission is warehouse-scoped, and `StocktakeManagementService.CapabilitiesAsync` intersects it with the list of EXISTING warehouses. In a company with no warehouse (a fresh company, such as a new test company) every capability list is empty, so `ListAsync` and `WarehousesAsync` return `forbidden` although the administrator holds the permission company-wide. The page showed the bare "You do not have permission for this action", which reads as a missing grant. (Same pattern exists in stock documents; not changed here.)
- Reproduction: `StocktakeTests.QA24_a_provisioned_company_administrator_holds_the_stocktake_permissions_but_a_company_without_warehouses_answers_forbidden` (PostgreSQL, isolated 5433 cluster): passes, showing the permission is held, capability lists are empty and list/warehouses answer forbidden in a company without warehouses, while an administrator of a company with warehouses sees them and can list.
- Not verified: the owner's actual test company state (whether it had zero warehouses, or the administrator was assigned a non-preset role). This is the most likely cause from the code but was not observed on the owner's database.

## Change made (explanation only, no authorization change)

When the Stocktakes page gets a 403 while loading, it now shows a localized AR/EN message: no warehouse is available for stocktaking; permissions are per warehouse; create a warehouse if none exists, or ask a company administrator for a stocktake permission on a warehouse (the Company Administrator role holds it on every warehouse); no permission is granted automatically (`stk.error.no_warehouse_access`). The API response and RBAC are unchanged.

## Decision for the owner/lead (not implemented)

Optional: make `GET /stocktakes` return an empty list instead of 403 when the caller holds the permission company-wide but no warehouse exists (and the same for stock documents). That changes API behavior, so it is left to the lead. Hiding the menu item until a warehouse exists is a smaller alternative.
