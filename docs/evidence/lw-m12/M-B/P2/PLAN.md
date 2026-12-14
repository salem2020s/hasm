# M-B P2 PLAN: 3.21 recurring run management API

Files: `Recurring/Api/RecurringApiModel.cs` (permissions, principal, pure preview, bodies), `Hasm.Api/Company/RecurringApiSetup.cs`, `RecurringEndpoints.cs`; contract `docs/api-contracts/recurring-documents.md`.
Routes: GET templates/{id}/runs, GET runs/{id}, POST runs/{id}/retry (If-Match), POST templates/{id}/preview (pure). No claim/produce/skip/list-schedules (no table, no operation).
Tests: unit `RecurringApiTests` (5), PG `RecurringEndpointTests` (6).
