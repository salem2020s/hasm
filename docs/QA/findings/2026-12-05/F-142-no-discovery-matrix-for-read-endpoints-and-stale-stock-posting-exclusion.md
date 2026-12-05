# F-142 - Permission matrix discovers only mutating routes; read routes and two stock routes rely on ad hoc tests

- **Finding ID:** F-142
- **Severity:** Low
- **Classification:** Improvement opportunity
- **Area:** 2 - missing integration coverage (RBAC)
- **Source commit:** 3dfb0f15bc244dc202b387bff3e3d8ab585c56a0
- **Affected components:** `tests/integration/Hasm.Database.IntegrationTests/EndpointPermissionMatrixTests.cs:28-42, 167-172, 339-342`; `src/backend/Hasm.Api/Company/StockPostingEndpoints.cs:46-49`

## Evidence
1. The matrix is explicitly limited: `EndpointPermissionMatrixTests.cs:29` "every MUTATING company endpoint (POST/PUT/PATCH/DELETE ...)" and `:40` "A mutating company endpoint that is not listed here fails `Every_mutating_company_endpoint_is_in_the_matrix`". There is no equivalent route-table discovery for GET. `src/backend/Hasm.Api` contains about 144 `MapGet` registrations (grep `MapGet(` in `Company/*.cs`). `EndpointAuthorizationInventoryTests` proves only 401 for anonymous callers, not 403 for an authenticated member without the view permission, and not branch/warehouse/cost-center scoping on reads. Read authorization is checked in per-feature tests (e.g. `MinStockTests.cs:346-350`, `AttachmentApiTests.cs:298-300`, `NegativeStockTests.cs:795-796`) and at service level (`LedgerReportTests.cs:170-174`); I spot-checked about 15 sensitive GETs and found each referenced, but no test forces a NEW GET route to be covered.
2. `EndpointPermissionMatrixTests.cs:167-172` excludes the two highest-risk mutating routes with the reason "stock posting: PR #107 in flight" / "stock posting reversal: PR #107 in flight" (`POST /api/v1/company/stock-documents/{id:guid}/posting/` and `/reversal`). Both routes exist on this base (`StockPostingEndpoints.cs:46,49`) and have their own tests (`StockPostingTests.cs:224-227,272`, `StockReversalTests.cs:185,214`), so the comment is stale, but they are therefore not covered by the matrix's "no permission => 403", "read-only => 403" and "refused request writes nothing (business audit, access audit, role assignments unchanged)" assertions.

## Impact
A future GET endpoint (export, report, list) added with a missing or wrong permission code would pass CI if its author forgets a feature test (read leak between members of one company / between branches). Low because services enforce permissions centrally and no leak was found.

## Recommended action
Add `Every_GET_company_endpoint_is_in_the_read_matrix` (same discovery and `Excluded` mechanics): a member with no permission gets 403 on every GET; a member with only an unrelated view permission gets 403; the owner of the matching view permission gets non-403. Remove the two stock rows from `Excluded` and add them to the matrix (or replace the stale reason with a pointer to the covering tests).

## Owner approval required
No (tests only).

## Confidence
Medium-high (existence of the matrix limits verified by reading its header and guard test; read-route coverage verified by sample, not exhaustively).

## Proposed verification tests
- `Every_GET_company_endpoint_is_in_the_read_matrix` (route-table discovery, fails on an unlisted route).
- `A_member_without_view_permission_is_refused_403_on_every_GET_and_nothing_is_written` (audit counters unchanged).
- `Stock_posting_and_reversal_are_refused_403_for_no_permission_read_only_and_one_of_two_warehouses_and_write_nothing`.

## Duplicate check
Grepped the five docs for "permission matrix", "PR #107", "GET" matrix; no record of a read matrix or of the stale exclusion.
