# LW-V3 needs (owner actions / blockers)

| ID | Need | Exact request | Affects |
|---|---|---|---|
| N-1 (CLEARED: owner restored; backend filters pass, see METRICS) | Restored build outputs absent: no obj/ under tests or src/backend; `dotnet test --no-restore --filter FullyQualifiedName~LinuxDeploymentFilesTests tests/unit/Hasm.Infrastructure.Tests/Hasm.Infrastructure.Tests.csproj` ran no tests (no test count printed). Local cannot restore (network). | Owner: `/run dotnet restore src/backend/Hasm.slnx` (or restore the test project) then I rerun the filters | I01 C# tests, I02, I03 validation |
| N-2 | Guard refuses `bash scripts/linux/tests/test-linux-package.sh` | Owner: `/run bash scripts/linux/tests/test-linux-package.sh` and report passed/failed counts | I01 shell validation (external) |
| N-3 (CLEARED by owner npm ci) | Frontend dependencies absent (no src/frontend/node_modules; typecheck: `tsc: not found`, exit 127). Local has no network. | Owner: `/run npm ci --prefix src/frontend` (or equivalent), then I rerun `npm --prefix src/frontend run typecheck`, `run test`, `run build`. Expect to fix compile/test errors in I04 files, since written blind. | I04 validation |
| N-5 | Human Arabic review of DRAFT-V3-OPERATIONS-AR.md; native/real-host evidence for install, licence, update, backup recovery chapters | Owner | I05 |
| N-4 | Cloud contract gaps for I04: (a) authorized, bounded/paged lookup routes + adapter per entity kind (bankAccount, bankSession, party, branch, warehouse, item, itemGroup, account, costCenter, fiscalYear, document, recurringTemplate) implementing `EntityLookup`; (b) authorized display labels in row DTOs (flow edges, workbench flags, allocations, clearing byBranch); (c) transport must set `lookupScope`. | Cloud/owner | I04 production use |
