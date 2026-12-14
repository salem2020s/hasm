# LW-BATCH1 VALIDATION

## LW-M15 (documentation and conformance tests; no PostgreSQL class, no UI: steps 4 and 5 not applicable)

Base SHA: c0f0b6facb042c3aa3a07bd2d130217794754334
Date: 2026-12-14 (clock command not available to the console; date taken from the session)

| step | command | result |
|---|---|---|
| 1 | `dotnet build src/backend/Hasm.slnx --no-restore -c Release -v q` | Build succeeded, 0 warnings, 0 errors (reported by the incremental re-run) |
| 2 | `dotnet test tests/unit/Hasm.Infrastructure.Tests --no-restore --no-build -c Release` | total 5933, passed 5933, failed 0, skipped 0 |
| 3 | `dotnet test tests/integration/Hasm.Api.Tests --no-restore --no-build -c Release` | total 449, passed 449, failed 0, skipped 0 |
| 4 | PostgreSQL | not applicable (documentation-only milestone) |
| 5 | frontend | not applicable |

Lw15 filtered runs: Hasm.Api.Tests `FullyQualifiedName~ReferenceConformance` 5 passed; Hasm.Infrastructure.Tests `FullyQualifiedName~Reference` 183 passed.

Validated HEAD: 494f99b2d9f819d9c7b737507f42b61b4044dd09
