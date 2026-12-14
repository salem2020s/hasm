# LW-BATCH1 NEEDS

| # | milestone | blocker | detail | done instead |
|---|---|---|---|---|
| N-1 | all code milestones | P-10 NuGet packages not restored in this clone | `dotnet build tests/integration/Hasm.Api.Tests --no-restore -c Release -v q` fails: NETSDK1004 `obj/project.assets.json` not found (re-tried after the M-F, M-G, M-H, M-I and M-J work; same result). OWNER ACTION REQUESTED: `/run dotnet restore src/backend/Hasm.slnx` (offline cache) and, for UI milestones, `/run npm --prefix src/frontend ci --offline` | documents, generators and test sources are written but NOT compiled or run; no test result is claimed |

Information-only findings for Cloud or the owner are in `docs/evidence/lw-batch1/lw-m15/CLOUD-REQUESTS.md`.
