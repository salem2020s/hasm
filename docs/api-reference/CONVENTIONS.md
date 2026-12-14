# Shared endpoint conventions

Each statement cites the code that implements it. Group files refer here instead of repeating.

## C-1 Company and actor come only from the server session
Company-scoped endpoints call `AccessEndpoints.ResolveActor` (`src/backend/Hasm.Api/Access/AccessEndpoints.cs:119`): the user and company are read from the database for the live session, never from claims or the request. No session: `401 {"error":"unauthenticated"}` (`:121-123`). Company changed since the MFA evaluation: `409 company_selection_changed` (`:126-127`). No company selected: `409 company_not_selected` (`:128`).

## C-2 Authorization
Groups are mapped with `MapGroup("/api/v1/...").RequireAuthorization()` (example `src/backend/Hasm.Api/Company/MinStockEndpoints.cs:33`). Anonymous routes exist only on the allowlist justified in `tests/integration/Hasm.Api.Tests/EndpointAuthorizationInventoryTests.cs:21-31`. Routes under `/api/v1/admin/` require the policy `AuthDefaults.AdministratorPolicy` (`EndpointAuthorizationInventoryTests.cs:94-100`). Fine-grained permission codes are checked inside the service; a missing permission is `403 forbidden` (`CompanyConfigurationEndpoints.cs:74`; `AccessEndpoints.cs:107`).

## C-3 Error shapes
- Plain error: `{"error":"<code>"}` with the status (`AccessEndpoints.cs:101`).
- Validation: `400 {"error":"validation_failed"|"invalid_request","fields":[{"field","code"}]}` (`MinStockEndpoints.cs:41`; `CompanyConfigurationEndpoints.cs:75`; `ListParameters.cs:22`).
- Conflict: `409 {"error":"<code>"}`, optionally with `fields` (`CompanyConfigurationEndpoints.cs:82-83`).
- Entitlement: `403 entitlement_denied` (`CompanyConfigurationEndpoints.cs:78`). Unknown or out-of-scope resource: `404 <code or not_found>` (`:79`).

## C-4 Optimistic concurrency
Responses of revisioned resources carry the revision as a strong `ETag: "<n>"` (`CompanyConfigurationEndpoints.cs:88-95`). Changing requests send `If-Match: "<n>"`; the header is parsed by `TryReadIfMatch` (`:98-107`): absent = the service answers `428 precondition_required` (`:76`), malformed = `400 invalid_if_match` (`MinStockEndpoints.cs:83`), stale = `412 {"error":"revision_conflict","currentRevision":n}` (`:77`). Routes that do not use it say so in their notes.

## C-5 Anti-CSRF
State-changing (non-safe method, i.e. not GET, HEAD or OPTIONS) requests under `/api` must carry the header `X-Hasm-Request` (`src/backend/Hasm.Api/Auth/HasmAuthentication.cs:24`, enforced `:159-170`); without it the answer is `403 {"error":"missing_request_header"}` (`:165-166`), before any endpoint runs. Group files do not repeat this. Session credential: bearer token or `__Host-hasm_session` cookie (`:21`, `:40-43`).

## C-6 Caching
Response middleware `UseHasmResponseHardening` sets `Cache-Control: no-store` on every response whose path starts with `/api/v1/auth`, `/api/v1/admin`, `/api/v1/access`, `/api/v1/session`, `/api/v1/companies`, `/api/v1/company` or `/api/v1/me` (`HasmAuthentication.cs:144-156`), plus `X-Content-Type-Options: nosniff` and `Referrer-Policy: no-referrer`. The generic exception handler also sets it (`:208`) and maps unhandled errors to `{"error":"bad_request"|"invalid_request"|"audit_unavailable"|"encryption_unavailable"|"company_unavailable"|"service_unavailable"|"internal_error"}` with status 400, 400, 503, 503, 503, 503, 500 (`:194-211`; `service_unavailable` carries `Retry-After: 5` for a database error). Some endpoints also set the header themselves (for example `AttachmentEndpoints.cs:194`). Group files do not repeat this; a route outside those prefixes says so.

## C-7 Request size limits
Action routes (state transitions without a document payload) are limited to 16 KiB through `RequestLimits.Action` (`src/backend/Hasm.Api/Hosting/RequestLimits.cs:12-18`). Other routes attach their own `IRequestSizeLimitMetadata` (example `MinStockEndpoints.cs:29`, 4 KiB). The rule is pinned by `RequestSizeLimitTests`.

## C-8 Paging
`offset` and `limit` are parsed strictly (digits only; no sign), `limit` above the endpoint maximum is refused, never clamped (`src/backend/Hasm.Api/Company/ListParameters.cs:38-56`): `400 {"error":"invalid_request","fields":[{"field":"offset|limit","code":"invalid_value"}]}` (`:22`). Defaults and maxima (`src/backend/Hasm.Infrastructure/CompanyConfiguration/ListPaging.cs`): default 50, server max 500, stock reports and min-stock lists 200, stock ledger 500, general ledger 5000, audit trail 200. Search text: at most 100 characters, no control characters, literal substring match (`:23`, `:31-42`). Repeated `ids`: at most 100 GUIDs (`:25`, `ListParameters.cs:95-104`). Individual endpoints may name other maxima (for example `ChequeReadService.cs:32`, `ReceivablesReadService.cs:33`: default 50, max 200, max offset 100000); their group files say so.

## C-9 Amounts
Amount and quantity fields are as the specific body states (JSON string or number); group files say which, per field, and never infer.
