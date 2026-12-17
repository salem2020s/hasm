# API contract: multi-company aggregation (Phase 3.24 (a), D-217)

Aggregation, NOT consolidation: no elimination, no translation, no cross-company account mapping. Read-only. Backend only; the screen belongs to the frontend track.

## GET /api/v1/aggregation/trial-balance?from=YYYY-MM-DD&to=YYYY-MM-DD

- Authentication: session cookie / bearer like every `/api/v1` route (401 `unauthenticated` otherwise). No company needs to be selected; a selected company only matters for the pipeline's MFA check (a selected company whose MFA policy is not satisfied refuses the whole request, see the MFA bullet).
- Parameters: `from`, `to` (both required). NO company parameter: any other query key is `400 invalid_request` (a client-supplied company list is never authority, existing or not).
- The company list is resolved server-side on EVERY call from the caller's own active memberships, minus every company whose MFA policy the session does not satisfy. Each company is then read one company database at a time through the caller's own per-company ledger-report authorization (`company.ledgerreports.view`, company-wide or branch/cost-centre scoped). A company the caller may not report on is simply absent: byte-identical to a company that does not exist or that the caller does not belong to.
- Order of answers: 401 `unauthenticated`; then (before any permission check, a validation-first route like the other report routes) `400 invalid_request` (unknown query key), then `501 aggregation_export_not_enabled` (see the Export bullet), and `400 invalid_range` with NO `fields` (from or to missing); then the pipeline's MFA answer for the SELECTED company, if one is selected and its policy is not satisfied: `403 mfa_enrolment_required` (user without an authenticator) or `401 mfa_step_up_required` (user with one) before any number is produced; then `403 forbidden` when no accessible company remains; then the admission gate: `429 export_busy` / `429 export_rate_limited` with `Retry-After` (checked before any company database is read, so it also precedes the per-company answers below; it shares the export budget of the user and its wording "Too many exports", an accepted reuse recorded in D-631); then, per company: `403 forbidden` when the caller may report on none, `400 validation_failed` with `fields[0] = {field: "to", code: "invalid_range"}` (reversed or over-long range, judged by an authorized company so 403 precedes it), `400 invalid_selection` (plain `{error}`; more than 50 companies the caller may REPORT on, the cap is applied after the per-company permission filter, V-26; more than 500 candidate memberships is also refused), `503 company_database_unavailable` (a company database could not be read: connectivity-class failures only; nothing partial is returned; other exceptions stay 500), `409 mixed_base_currency` (authorized companies with different base currencies) or `409 base_currency_not_set`: nothing is summed and no company is named.
- Export: the query keys `format`, `columns` and `lang` are accepted by the key check but the export of the aggregation is NOT enabled (it needs an export permission code the catalogue does not have and a decision on the audit company of a multi-company file; `docs/evidence/cloud-night-1/PERMISSION-REQUEST-DATA04-AGGREGATION-EXPORT.md`). A request carrying any of them is answered `501 {"error":"aggregation_export_not_enabled"}` (`AggregationEndpoints.ExportNotEnabledCode`), fail closed: decided after the 401 and the unknown-key check and BEFORE the range, MFA or permission checks, so no company is read and no file is produced. A gated answer, never a success.
- MFA: a NON-selected company whose MFA policy requires MFA of this user while the session carries no second-factor proof is omitted like any company the caller may not see (the answer is byte-identical to that of a caller without that company). The MFA decision is made on the same single membership read as the company list.
- Licensing: when licence enforcement is wired for report routes this route must map to `LicensedOperation.Report`; it is not mapped yet (nothing is enforced for any report route today).
- Response 200 (`Cache-Control: no-store`, also on every error):

```json
{ "from": "2026-01-01", "to": "2026-12-31", "baseCurrency": "JOD", "hasPartialScope": false,
  "totals": { "opening": "0.0000", "debit": "140.3750", "credit": "140.3750", "closing": "0.0000" },
  "companies": [ { "companyId": "...", "baseCurrency": "JOD", "isPartialScope": false,
                   "totals": { "opening": "0.0000", "debit": "100.1250", "credit": "100.1250", "closing": "0.0000" } } ] }
```

- Amounts are exact decimal strings with four decimals (never JSON numbers). `isPartialScope`/`hasPartialScope` is true when a company is visible only for some branches or cost centres: such a total is not a group total and must not be presented as one.
- Error shape: `{ "error": "<code>" }` (400 range errors add `fields`). No company id, name or amount ever appears in an error.
- Bounded work: at most 50 companies, one trial-balance query per company.
- Not wired to any UI, export or report definition yet (UI/export belong to the frontend track).
