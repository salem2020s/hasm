# LW-V3 needs (owner actions / blockers)

| ID | Need | Exact request | Affects |
|---|---|---|---|
| N-1 | Restored build outputs absent: no obj/ under tests or src/backend; `dotnet test --no-restore --filter FullyQualifiedName~LinuxDeploymentFilesTests tests/unit/Hasm.Infrastructure.Tests/Hasm.Infrastructure.Tests.csproj` ran no tests (no test count printed). Local cannot restore (network). | Owner: `/run dotnet restore src/backend/Hasm.slnx` (or restore the test project) then I rerun the filters | I01 C# tests, I02, I03 validation |
| N-2 | Guard refuses `bash scripts/linux/tests/test-linux-package.sh` | Owner: `/run bash scripts/linux/tests/test-linux-package.sh` and report passed/failed counts | I01 shell validation (external) |
| N-3 | Frontend dependencies: to be checked at I04 | pending | I04 |
