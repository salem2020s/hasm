# M-G METRICS

> RECONCILED by Cloud (review record aeeab58f, M-1) to the final state: final local head 6f11d606, code commit 826b7794; Infra 5327 passed, Api 443 passed, non-PG 204 passed, PG 29/29 LOCAL EVIDENCE only (uncommitted gate overlay; not a Cloud validation), foundation guards 24/24. Statements below marked SUPERSEDED describe an earlier state; git history is the truth for later edits.

Final state (see `docs/evidence/lw-m13/VALIDATION.md`, validated code commit `826b7794fc50ed1d9f120aef231a9c2e052e1fb8`):
- Unit `Hasm.Infrastructure.Tests`: 5327 passed, 0 failed. `Hasm.Api.Tests`: 443 passed, 0 failed. `Hasm.Database.IntegrationTests` non-PostgreSQL: 204 passed, 0 failed, 3199 PostgreSQL facts skipped by design.
- Ten Lw13 PostgreSQL classes: 29 of 29 executed and passed through `local-pg-test.sh`, gate PASS.
- Defects found and fixed: %00 path harness limit in 3 test files; the two foundation guards (endpoint files had to hold exactly one type: `StrictJson` moved to `CommercialReconciliationEndpoints.cs`, the `AddHasm...` helpers merged into the endpoint classes).
- Blockers: N-1, N-3 (see NEEDS.md). Owner interventions: none.
- Tokens and cost: not shown to this session (NOT VERIFIED).
