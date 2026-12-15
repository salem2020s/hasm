# Cost-centre policies (`/api/v1/company/cost-center-policies`)

Status: WIRED. Shared behaviour: [CONVENTIONS](../CONVENTIONS.md). Which accounts REQUIRE a cost centre and which branches a cost centre is eligible for. Company from the server session only; authorized inside `CostCenterPolicyManagementService` with the company-wide `company.costcenterpolicies.view` and `company.costcenterpolicies.configure` (named in the endpoint comment, `src/backend/Hasm.Api/Company/CostCenterPolicyEndpoints.cs:9-12`; the service is `CostCenterPolicyManagementService`, `src/backend/Hasm.Infrastructure/Ledger/CostCenterPolicyService.cs:251-280`, which re-reads the company-wide permission on every call: view for the reads, configure for both PUTs, otherwise `403 forbidden`). Changes use `If-Match` with the rule revision (0 = never configured). Body limit 64 KiB (`:15`). No DELETE route.

## Routes
| METHOD | Path | Permission and scope | Success | Errors | Notes |
|---|---|---|---|---|---|
| GET | /api/v1/company/cost-center-policies/accounts | `company.costcenterpolicies.view` (company) | 200 `{accounts[],can}` | 403 | `can.configure` from `company.costcenterpolicies.configure` (`:31-39`) |
| GET | /api/v1/company/cost-center-policies/accounts/{accountId} | `company.costcenterpolicies.view` | 200 rule + ETag | 403, 404 | `:41-46` |
| PUT | /api/v1/company/cost-center-policies/accounts/{accountId} | `company.costcenterpolicies.configure` | 200 rule + ETag | 400, 403, 404, 409, 412, 428 | body `{required}` (`AccountCostCenterRuleInput`, `CostCenterPolicyService.cs:22`) (`:48-54`) |
| GET | /api/v1/company/cost-center-policies/branches | `company.costcenterpolicies.view` | 200 `{costCenters[],can}` | 403 | lists the restricted cost centres (`:56-64`) |
| GET | /api/v1/company/cost-center-policies/branches/{costCenterId} | `company.costcenterpolicies.view` | 200 rule + ETag | 403, 404 | `:66-71` |
| PUT | /api/v1/company/cost-center-policies/branches/{costCenterId} | `company.costcenterpolicies.configure` | 200 rule + ETag | 400, 403, 404, 409, 412, 428 | body `CostCenterBranchRuleInput` (`restricted`, `branchIds` in the response) (`:73-79`) |

## Request fields (service `CostCenterPolicyService.cs`; field errors answer `400 validation_failed` with `fields[{field,code}]`)
| Route and body | Field | Rule and codes |
|---|---|---|
| PUT accounts/{accountId}, `{required}` (`SetAccountRuleAsync`, `:137-165`) | `If-Match` | the rule revision the caller saw, 0 = never configured; absent gives `428 precondition_required` (`:139`); a different revision gives `412 revision_conflict` |
| | `required` | required boolean (`required`, `:140`). The account must exist (`404 account_not_found`) and must not be a group account (`409 account_is_group`). The same value as stored changes nothing (answered as unchanged, no revision bump, `:147`) |
| PUT branches/{costCenterId}, `{restricted,branchIds}` (`SetBranchRuleAsync`, `:169-196`) | `If-Match` | as above (`:171`) |
| | `restricted` | required boolean (`required`, `:172`) |
| | `branchIds` | array of GUIDs, duplicates removed; at most 500 (`too_many`); at least one when `restricted` is true (`branches_required`); each must exist (`branch_not_found`) and a newly added one must be active (`branch_inactive`) (`:175-193`). The cost centre must exist (`404 cost_center_not_found`) and be a leaf (`409 cost_center_is_group`). An identical set changes nothing (`:196`) |

## Notes
Account rule body: `accountId,code,nameAr,nameEn,required,revision`. Branch rule body: `costCenterId,restricted,branchIds,revision` (`:28-29`).

## Sources
- `src/backend/Hasm.Api/Company/CostCenterPolicyEndpoints.cs:9-80`
- `src/backend/Hasm.Infrastructure/Ledger/CostCenterPolicyService.cs:22-26`, `:137-196`, `:248-280`
- `src/backend/Hasm.Infrastructure/Access/PermissionCatalog.cs:421-422`
