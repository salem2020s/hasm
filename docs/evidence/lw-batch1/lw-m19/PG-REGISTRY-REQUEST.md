# LW-M19 PG-REGISTRY-REQUEST (Cloud keeps the registry; LOCAL EVIDENCE only)

Run through `bash scripts/test-pg/local-pg-test.sh --class <Class> --expect <Class>=<N>` on the disposable one-shot cluster (127.0.0.1:5433). Verdict of the strict gate for the final runs: PASS, executed equals expected, skipped 0, failed 0.

| Class | File | Executed | Passed | Failed | Skipped |
|---|---|---|---|---|---|
| ControlConfigurationReaderTests | tests/integration/Hasm.Database.IntegrationTests/Lw19/ControlConfigurationReaderTests.cs | 3 | 3 | 0 | 0 |
| MigrationReferenceDataReaderTests | tests/integration/Hasm.Database.IntegrationTests/Lw19/MigrationReferenceDataReaderTests.cs | 3 | 3 | 0 | 0 |

History: the first run of ControlConfigurationReaderTests failed 2 of 3 (the test expected an empty party-role list but the shared fixture already holds customer `C1`); the test was corrected, not the reader.
The gate prints "SUBSET PASSED ... no per-class registry check": the classes are not in the registry yet (Cloud adds them).
