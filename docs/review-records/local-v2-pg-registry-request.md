# Local V2: PostgreSQL expected-count registry request (DP-02, NOT applied)

Prepared 2026-12-15 by the integration agent for `.github/workflows/backend.yml` (protected path: this file is a REQUEST only; the workflow was not edited). Apply separately under DP-02 (raise-only bookkeeping, independently reviewed, validated against actual discovery) after the lead runs `scripts/test-pg/cloud-validate.sh` on the integration head. No PostgreSQL test was run by the preparing agent.

## Counts (verified by source discovery on branch `claude/local-v2-integrate`)

Method: for each class file, `grep -c '\[PostgresFact'` and `grep -c '\[PostgresTheory'` and a check that no plain `[Fact]`/`[Theory]` exists in the file. All six classes: namespace `Hasm.Database.IntegrationTests`, assembly `tests/integration/Hasm.Database.IntegrationTests`, theories 0, plain facts 0.

| Class | File | PostgresFact | Source |
|---|---|---|---|
| ControlConfigurationReaderTests | tests/integration/Hasm.Database.IntegrationTests/Lw19/ControlConfigurationReaderTests.cs | 3 | Lw19 |
| MigrationReferenceDataReaderTests | .../Lw19/MigrationReferenceDataReaderTests.cs | 3 | Lw19 (Local handover V2-HANDOVER.md says 2/2: the source says 3, use 3) |
| AllocationOpenGateTests | .../Lw21/AllocationOpenGateTests.cs | 1 | Lw21 (missing from lw-m21/PG-REGISTRY-REQUEST.md) |
| AllocationWriteSeamTests | .../Lw21/AllocationWriteSeamTests.cs | 1 | Lw21 |
| ChequeWriteSeamTests | .../Lw23/ChequeWriteSeamTests.cs | 1 | Lw23 |
| CashPostingD214QaTests | .../Lw28/CashPostingD214QaTests.cs | 4 | Lw28 (missing from any PG-REGISTRY-REQUEST) |
| **Total** | | **13** | |

## Exact registry lines to add (raise-only, inside the EXPECTED per-class block next to the LW-M14 line; also raise the registry header total by 13)

```
                # Local V2 integration (raise-only DP-02 registry bookkeeping): six new PostgreSQL classes under Lw19/Lw21/Lw23/Lw28, counts from source ([PostgresFact], no theories) = 13. NOT YET EXECUTED on PostgreSQL by the integration: the lead runs them via cloud-validate.sh and corrects a line if discovery or execution differs.
                "ControlConfigurationReaderTests": 3, "MigrationReferenceDataReaderTests": 3, "AllocationOpenGateTests": 1, "AllocationWriteSeamTests": 1, "ChequeWriteSeamTests": 1, "CashPostingD214QaTests": 4,
```

Check before applying: `dotnet test tests/integration/Hasm.Database.IntegrationTests --no-build --list-tests` (through the sanctioned entry) must name exactly these six classes with these counts; the "Whole-assembly discovery equals the registry" step (`backend.yml:285-335`) is the gate.

## Follow-up for the PostgreSQL classes (not part of this request)

Opus intake M-1 asked for a PostgreSQL case with a hidden SOURCE voucher in `AllocationWriteSeamTests` or `AllocationOpenGateTests`. This integration adds only unit tests (`Lw21/AllocationSourceScopeTests.cs`), because no PostgreSQL test may be run by the integrating agent. The PostgreSQL case remains a follow-up for Local V3 (+1 fact would then raise the AllocationOpenGateTests or AllocationWriteSeamTests count; recount from source at that time).

## Optional +1 (design stub only, not written, not run)

One PostgresFact in `AllocationOpenGateTests`: open test gate, holder of `company.allocations.allocate` at branch A, cash voucher at branch B, valid target at branch A; expect `sourceId/allocation_source_not_found`, no allocation row and no audit event, and the identical answer for a random unknown voucher id. If written, the class count is 2 (registry line `"AllocationOpenGateTests": 2`, header total +1 more); recount from source then. The unit-level behaviour is covered by `Lw21/AllocationSourceScopeTests.cs` (mutation-checked).
