# DP-02 registry request: LB-NEXT Batch 1 invariant classes

Status: REQUEST (Cloud applies it in `.github/workflows/backend.yml`, which is protected and not edited here). No migration. Review finding M-2 of the Batch 1 Opus review. Registry-only increase under owner decision DP-02 (`docs/CLAUDE-OPERATIONS-REFERENCE.md` section 7); each count below was read from source at head 64384f986 (counts of `[PostgresFact]` and `[Fact]` methods, no theories), not from an execution.

## Lines to add to `EXPECTED_REGISTRY` (existing line format, one entry per class)

```
"RecurringRunLedgerInvariantTests": 5, "ReservationResolutionInvariantTests": 5,
```

* `RecurringRunLedgerInvariantTests` (`tests/integration/Hasm.Database.IntegrationTests/Invariants/`): 5 `[PostgresFact]`, real PostgreSQL.
* `ReservationResolutionInvariantTests` (same folder): 5 plain `[Fact]`. Today it runs against the in-memory contract fake (0078 is not installed in any test base); it is discovered by the whole-assembly step, so it must be registered. Its executed count in the shard TRX must equal 5 (skipped zero).

## Header total

The step title reads `Registry of the expected PostgreSQL test counts (3772 tests, ...)`. Recompute: 3772 + 5 + 5 = **3782 tests** (verify against the actual registry sum when applying; ci-guard allows raising, never lowering).

## Validation before merge

Only through `scripts/test-pg/cloud-validate.sh` (lead, `--trusted-ref`) or hosted CI: the "Whole-assembly discovery equals the registry" step must pass and the shard that receives each class must report exactly 5 executed, 0 skipped. Confirm the true counts from that discovery; if it differs from the source read above, use the executed figure.
