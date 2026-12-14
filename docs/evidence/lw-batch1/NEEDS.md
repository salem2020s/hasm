# LW-BATCH1 NEEDS

| # | milestone | blocker | detail | done instead |
|---|---|---|---|---|
| N-1 | all code milestones | P-10 NuGet packages not restored in this clone | `dotnet build tests/integration/Hasm.Api.Tests --no-restore -c Release -v q` fails: NETSDK1004 `obj/project.assets.json` not found. OWNER ACTION REQUESTED: `/run dotnet restore src/backend/Hasm.slnx` (offline cache) and, for UI milestones, `/run npm --prefix src/frontend ci --offline` | documents and test sources are written but NOT compiled or run; no test result is claimed |
