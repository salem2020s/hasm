# Q-L1 STATUS

- Work item: Q-L1 (acceptance-scenario PostgreSQL tests, T-QA-002/003/006)
- Implementation owner: Claude Local (CLI)
- Responsible agent: Q-L1 implementer agent under the Local lead
- Working branch: local/q-l1-acceptance-pg
- Starting commit: 9251c12a212f1858dffc96963adb0c34e17c9a7a
- Functional scope (A1 groups): G-1 cross-company receivables read matrix; G-2 / 21.7 / 19.5 recurring vs period and approval; 21.6 retry matrix (cash voucher, cash transfer, allocation). 21.5 and mutation probes to follow.
- Shared-file reservations: only NEW files under tests/integration/Hasm.Database.IntegrationTests/Acceptance/; none shared
- Start time UTC: 2026-12-17T00:14Z
- Status: ACTIVE

## Duplicate check
Existing equivalents referenced, gap-only coverage: EndpointReadPermissionMatrixTests and CrossModuleIsolationScenarioTests (ledger, stock, journal, commercial, attachments already covered; new class covers receivables family only); AggregationEndpointTests (aggregation covered); Master2RecurringLifecyclePgTests (no closed-period/approval fact); CashVoucherPostingTests (parallel approvals covered; new: abandoned-request, create-key matrix, transfer).

## Executed
Nothing executed yet (build waiting on machine lock).
