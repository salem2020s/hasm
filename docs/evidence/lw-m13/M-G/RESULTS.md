# M-G RESULTS

Delivered: WIRING-REQUEST, ENDPOINT-MATRIX-REQUEST, PG-REGISTRY-REQUEST, ERRORCODES-REQUEST, PERMISSION-NOTES, FINAL, and `Lw13/Lw13RouteHardeningTests.cs` (plain `Lw13RouteHardeningNoDatabaseTests`: 2 passed; PG `Lw13RouteHardeningTests`: 1 fact authored, not executable, N-1).

A harness limit found and fixed: the test host throws on `%00` in a PATH (Kestrel would answer 400), so that path was removed from the tests.

Regression: unit project 5323 passed, 2 failed (NEEDS N-3, by design). All earlier PG classes: not executable (N-1).
