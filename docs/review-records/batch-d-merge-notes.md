# Batch D merge notes (integration branch claude/batch-d)

Base origin/main 1ecefbaa. Merge order: claude/lw-m2-integration (7f0ead53), claude/324-refresh (e46272c6), claude/lw-m3-integration (56618044), docs/roadmap-reconciliation-2026-12-13 (c86ee44f, docs only, last). All `git merge --no-ff`; no rebase, no force.

## Conflict-resolution hunks (all resolved by keeping both sides)
- `.github/workflows/backend.yml`: (1) registry header name line, each source set its own stale total; resolved by a placeholder and then recomputed in the separate `protected(registry)` commit as the exact class-count sum 3316. (2) adjacent class lines (LW-M2 `ReceivableCreditLimitEnforcementTests` 3 and LW-M3 three classes 6+5+5): both kept. The 324 branch's `AggregationEndpointTests` 8 merged without conflict.
- `src/frontend/apps/web/src/errorCodes.test.ts`: `INTERNAL_API_TRIPWIRE` alternation line: union (main + LW-M2 additions, then the LW-M3 additions); asserted programmatically that every alternative of both sides is present. `NOT_A_CLIENT_CODE` / `INTERNAL_SERVICE_CODES` merged automatically.
- `docs/PHASE-3.23.md`, `Program.cs`: auto-merged (Program.cs only adds `app.MapAggregationEndpoints();`).
Files that differ from a source branch's own version: backend.yml and errorCodes.test.ts (other sources' additions), PHASE-3.23.md (auto-merged with another source). Nothing else.

## Registry
main: 555 classes / 3289. Combined: 560 classes / 3316 = 3289 + 3 (LW-M2) + 8 (324) + 16 (LW-M3). No class or count lowered or missing relative to main or any source (script-checked). ci-guard against origin/main: no weakening.

## Verification
errorCodes vitest 22/22; Hasm.Infrastructure.Tests 5226 passed; integration test project builds (0 errors); check-qa, check-docs, scan-secrets pass. PostgreSQL not run (hosted CI / cloud-validate).

## Observations
No DI, permission-code or registration duplicates found. Test class name `StockValuationReportTests` exists in both unit and integration projects on main already (pre-existing, not from this batch).
