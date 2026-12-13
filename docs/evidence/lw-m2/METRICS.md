# LW-M2 METRICS

Console token/cost figures are not visible to me in this session: NOT AVAILABLE. Owner interventions: 0. Elapsed turns: not counted by the tool.

| Phase | Tests added | Results | Defects found/fixed | Blockers |
|---|---|---|---|---|
| P1 3.17 R4/R5 | 57 unit, 3 PostgreSQL written (not run) | all 57 passed; whole unit project 4859 passed, 0 failed (at P1) | 0 in existing code; 1 own compile slip | NEEDS 3.17 items 1-4 |
| P2 3.8C S2.0 | 5 unit | 5 passed | 0 (S2.0 already on main) | NEEDS 3.8C item 0 (stale premise) |
| P3 4.2 L4b/L4c | 43 unit | 43 passed | 0 in existing code; 2 own test slips | NEEDS 4.2 items 1-4 (3 existing pins fail by design) |

Final whole `tests/unit/Hasm.Infrastructure.Tests` run: Total 4907, Passed 4904, Failed 3 (the three existing licensing architecture pins, see NEEDS 4.2 item 1).
Commands: `dotnet build <project> --no-restore -v q` (Infrastructure, unit tests and integration tests projects built, exit 0) and `dotnet test tests/unit/Hasm.Infrastructure.Tests --no-restore --no-build -v m`.
