# Queue Cloud requests (Local, branch local/q-l3-linux-validation)

| # | Item | What | Exact file / line | Why |
|---|---|---|---|---|
| Q-L3-1 | T-LNX-006 | Run the real-API part of the Linux validation where a sanctioned throwaway PostgreSQL exists (Cloud VM wrapper or the owner's real Linux host): install the built package as root, `check-postgres.sh` against the throwaway server, start `hasm-api.service`, run `scripts/linux/V3-health-smoke.sh` and `curl /api/v1/health/ready`, `nginx -t` on the filled template | `docs/runbooks/linux/INSTALL.md` steps 2-7 | Local has no sanctioned entry that starts the API against a throwaway cluster (local-pg-test.sh runs test classes only; root and hand-started clusters are forbidden), and nginx is absent |

## Q-L2 (Local, branch local/q-l2-recurring-requeue)
| Item | What | File / line | Why |
| Q-L2 | DI/hosting registration of `RecurringTickDriver` (hosted loop calling `RunAsync`) and `PgAdvisoryRecurringLeaseStore` (connection factory returning an open dedicated connection per lease) | Program.cs / Add* wiring | Local must not edit wiring |
| Q-L2 | Optional H-1: enable the retry handler to call `RecurringRunEngine.RequeueAsync(actor, company, templateState, runId, revision)` and flip the 501 pin tests | `src/backend/Hasm.Api/Company/RecurringEndpoints.cs` Retry (line ~60), `RecurringEndpointTests.cs` lines 108/154 | Route stays 501 in Q-L2 |
| Q-L2 | PG registry lines: `PgAdvisoryRecurringLeaseTests` (4), `RecurringRequeuePgTests` (3) | `.github/workflows/backend.yml` registry | Registry is Cloud's (DP-02) |
