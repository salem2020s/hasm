# API contract: multi-company aggregation (Phase 3.24 (a), D-217)

Aggregation, NOT consolidation: no elimination, no translation, no cross-company account mapping. Read-only. Backend only; the screen belongs to the frontend track.

## GET /api/v1/aggregation/trial-balance?from=YYYY-MM-DD&to=YYYY-MM-DD

- Authentication: session cookie / bearer like every `/api/v1` route (401 `unauthenticated` otherwise). No company needs to be selected; the selected company does not matter.
- Parameters: `from`, `to` (both required). NO company parameter: any other query key is `400 invalid_request` (a client-supplied company list is never authority, existing or not).
- The company list is resolved server-side on EVERY call from the caller's own active memberships, minus every company whose MFA policy the session does not satisfy. Each company is then read one company database at a time through the caller's own per-company ledger-report authorization (`company.ledgerreports.view`, company-wide or branch/cost-centre scoped). A company the caller may not report on is simply absent: byte-identical to a company that does not exist or that the caller does not belong to.
- Order of answers: 401, then `400 invalid_request` (unknown key) / `400 invalid_range` (missing from/to), then `403 forbidden` when the caller may report on no company (also for a reversed range: 403 precedes the 400 for a reversed or over-long range), then `400 invalid_range` (reversed or over-long range, judged by an authorized company), `400 invalid_selection` (more than 50 accessible companies), `409 mixed_base_currency` (authorized companies with different base currencies; nothing is summed, no company named).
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
