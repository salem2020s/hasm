# CLOUD-REQUESTS (Q-L2 rows)

| Item | What | File / line | Why |
|---|---|---|---|
| Q-L2 | DI/hosting registration of `RecurringTickDriver` (hosted loop calling `RunAsync`) and `PgAdvisoryRecurringLeaseStore` (connection factory returning an open dedicated connection per lease) | Program.cs / Add* wiring | Local must not edit wiring |
| Q-L2 | Optional H-1: enable the retry handler to call `RecurringRunEngine.RequeueAsync(actor, company, templateState, runId, revision)` and flip the 501 pin tests | `src/backend/Hasm.Api/Company/RecurringEndpoints.cs` Retry (line ~60), `RecurringEndpointTests.cs` lines 108/154 | Route stays 501 in Q-L2 |
| Q-L2 | PG registry lines: `PgAdvisoryRecurringLeaseTests` (4), `RecurringRequeuePgTests` (3) | `.github/workflows/backend.yml` registry | Registry is Cloud's (DP-02) |
