# Entity lookup (N-4)

Status: MAPPED (N-4b). Read-only. Full behaviour and kind table: `docs/review-records/n4-entity-lookup-report-2026-12-15.md`.

| Route | Purpose |
|---|---|
| `GET /api/v1/company/lookup/{kind}?q=&limit=&cursor=&scope=&lang=` | searchable page of `{ id, label }` the caller may see: `200 { items[], nextCursor, scope }` |
| `GET /api/v1/company/lookup/{kind}/labels?ids=&scope=&lang=` | labels of at most 100 ids: `200 { labels[{ id, label }] }`; a hidden id is absent exactly like an unknown id |

## Rules
* Authenticated session required (`401` otherwise, before any database access); the company comes ONLY from the session (a company id in `scope` must equal it); `Cache-Control: no-store`; no new permission code: each kind reuses the existing view permission of its own list (per branch where that list is per branch).
* Every refusal (no permission, unknown, unsupported or wrong-case kind, malformed or foreign scope, no grant on the scope branch, non-existent branch) is the SAME `403 { "error": "forbidden" }`, decided before any input (text, limit, cursor, language) is judged: no existence oracle. A non-member of the company never reaches the service (company selection is refused).
* `400 validation_failed` only for transport shape, judged for EVERY caller before authorization and independent of kind and permission (unknown or repeated parameter, non-numeric `limit`, and for `labels` an invalid `ids`: malformed or empty GUID, more than 100; `Lw14Http.TryGuids`), which reveals nothing; and, for an authorized caller only, an invalid `q`, `lang` or `cursor`.
* Read-only: no write route exists (pinned by `EntityLookupRouteTests`).

## Wiring and tests
`builder.Services.AddHasmEntityLookup();` and `app.MapEntityLookupEndpoints();` in `Program.cs`. Pins: `EntityLookupRouteTests` (Api.Tests, no database), `EndpointAuthorizationInventoryTests` (every route protected, 401), `EndpointReadPermissionMatrixTests` (PostgreSQL project: 401, 403 for a member without permission, non-member) with the two routes asserted as discovered.
