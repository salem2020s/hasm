# LW-M21 / LW-M23 PG-REGISTRY-REQUEST (Cloud keeps the registry; LOCAL EVIDENCE only)

Run through `bash scripts/test-pg/local-pg-test.sh --class <Class> --expect <Class>=<N>` on the disposable one-shot cluster (127.0.0.1:5433): PASS, executed == expected, skipped 0, failed 0. The gate prints "SUBSET PASSED ... no per-class registry check": the classes are not in the registry yet.

| Class | File | Executed | Passed | Failed | Skipped |
|---|---|---|---|---|---|
| AllocationWriteSeamTests | tests/integration/Hasm.Database.IntegrationTests/Lw21/AllocationWriteSeamTests.cs | 1 | 1 | 0 | 0 |
| ChequeWriteSeamTests | tests/integration/Hasm.Database.IntegrationTests/Lw23/ChequeWriteSeamTests.cs | 1 | 1 | 0 | 0 |

AllocationWriteSeamTests mounts the inert routes only in its own test host (401, 403, 404 without leak, 501 while the gate is closed, no row written). ChequeWriteSeamTests drives the cheque seam at service level (403, branch not covered, closed gate writes nothing, a test-only open gate reaches the unchanged service for register and transition).
