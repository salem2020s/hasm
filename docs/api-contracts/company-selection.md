# Contract: licensed company selection (Phase 4.2, D-595 option A, D-677; Q-L42), IMPLEMENTED BUT INERT

Status: the routes, the service and the licence-gate adapter exist; **nothing registers the service in any host** (D-569: licensing activation stays closed), so both routes answer `503 {"error":"company_selection_unavailable"}` in a real host today. Persistence is a port (`ICompanySelectionStore`) implemented only by a test double; the system tables are a migration request (`docs/evidence/queue/Q-L42-MIGRATION-REQUEST.md`).

Rule (D-595): when a LICENSED installation holds more companies than `maxCompanies`, the customer explicitly selects which companies stay writable. Nothing is selected automatically; until a valid selection is confirmed NOTHING is writable (fail closed, `OverLimitSelection`). Every company stays readable, reportable, exportable and backupable; no data is deleted or hidden. Trial and licence read-only states are decided by the licence policy, not by this selection (`state: "not_applicable"`).

Authorization: installation administrators (the existing identity-administrator policy, MFA-verified session). `system.license.manage` is not a catalogue permission and none is invented. The PUT additionally needs a fresh second-factor proof (step-up) where MFA applies. Responses are `Cache-Control: no-store`; the PUT passes the anti-CSRF header rule like every mutating route.

## `GET /api/v1/admin/license/company-selection`
200, `ETag: "<revision>"`:
```
{ state: "not_applicable"|"within_limit"|"selection_required"|"selection_active"|"selection_invalid",
  selectionRequired: bool,       // true for selection_required and selection_invalid
  limit: int|null, existing: int, revision: long, selectedBy: guid|null, selectedAtUtc: string|null,
  companies: [ { id: guid, writable: bool } ] }
```
`selection_invalid` = the stored selection names more companies than the (lowered) limit: nothing is writable until the customer selects again. Companies that no longer exist are ignored. Errors: 503 `company_selection_unavailable` (no registered service, or the licence state or registry cannot be read).

## `PUT /api/v1/admin/license/company-selection`
Headers: `If-Match: "<revision>"` (the revision read; absent = 428 `precondition_required`), `Idempotency-Key: <8..64 of A-Za-z0-9._:->` (else 400 `idempotency_key_invalid`). Body: `{ "companyIds": [guid...], "confirmed": true }`.
* `confirmed` must be `true` (400 `selection_confirmation_required`): the explicit confirmation of the customer.
* The set must be non-empty, without duplicates, contain only existing companies and at most `limit` entries (400 `over_limit_selection_invalid`).
* No selection is required (not licensed, or within the limit): 409 `company_selection_not_required`.
* Stale revision: 409 `revision_conflict` (the current revision is in `ETag`). The same key with the same body replays the first result (200, nothing changes, nothing audited again); the same key with another body is 409 `idempotency_key_reused`.
* 200 with the same body as GET and the new `ETag`. One audit record `company_selection_set` (actor, from and to revision, before and after ids, limit, existing count) is written in the SAME transaction as the selection (store contract).
Body limit 16 KiB.

## Licence write gate
`CompanySelectionGateSource` (Licensing/Gate, unwired) feeds `IOverLimitSelectionSource` from the published selection snapshot, so `LicenceWriteScopeGate` refuses a write to a non-selected company with `company_not_writable_over_limit` (existing code) and admits reads, reports, exports and backups of every company. With no snapshot it throws and the gate refuses (`license_read_only`, fail closed). The seat (user) dimension stays with its own source.
