# Cost-centre policies (`/api/v1/company/cost-center-policies`)

Status: WIRED. Shared behaviour: [CONVENTIONS](../CONVENTIONS.md). Which accounts REQUIRE a cost centre and which branches a cost centre is eligible for. Company from the server session only; authorized inside `CostCenterPolicyManagementService` with the company-wide `company.costcenterpolicies.view` and `company.costcenterpolicies.configure` (named in the endpoint comment, `src/backend/Hasm.Api/Company/CostCenterPolicyEndpoints.cs:9-12`; the service file was NOT located or re-read, so the per-route mapping below follows that comment and the `can.configure` flag at `:38`, `:63`). Changes use `If-Match` with the rule revision (0 = never configured). Body limit 64 KiB (`:15`). No DELETE route.

## Routes
| METHOD | Path | Permission and scope | Success | Errors | Notes |
|---|---|---|---|---|---|
| GET | /api/v1/company/cost-center-policies/accounts | `company.costcenterpolicies.view` (company) | 200 `{accounts[],can}` | 403 | `can.configure` from `company.costcenterpolicies.configure` (`:31-39`) |
| GET | /api/v1/company/cost-center-policies/accounts/{accountId} | `company.costcenterpolicies.view` | 200 rule + ETag | 403, 404 | `:41-46` |
| PUT | /api/v1/company/cost-center-policies/accounts/{accountId} | `company.costcenterpolicies.configure` | 200 rule + ETag | 400, 403, 404, 409, 412, 428 | body `AccountCostCenterRuleInput` (field names NOT RE-VERIFIED; the body shows `required`) (`:48-54`) |
| GET | /api/v1/company/cost-center-policies/branches | `company.costcenterpolicies.view` | 200 `{costCenters[],can}` | 403 | lists the restricted cost centres (`:56-64`) |
| GET | /api/v1/company/cost-center-policies/branches/{costCenterId} | `company.costcenterpolicies.view` | 200 rule + ETag | 403, 404 | `:66-71` |
| PUT | /api/v1/company/cost-center-policies/branches/{costCenterId} | `company.costcenterpolicies.configure` | 200 rule + ETag | 400, 403, 404, 409, 412, 428 | body `CostCenterBranchRuleInput` (`restricted`, `branchIds` in the response) (`:73-79`) |

## Notes
Account rule body: `accountId,code,nameAr,nameEn,required,revision`. Branch rule body: `costCenterId,restricted,branchIds,revision` (`:28-29`).

## Sources
- `src/backend/Hasm.Api/Company/CostCenterPolicyEndpoints.cs:9-80`
- `src/backend/Hasm.Infrastructure/Access/PermissionCatalog.cs:421-422`
