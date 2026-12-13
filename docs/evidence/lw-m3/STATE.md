# LW-M3 STATE (read first after any recovery)

Branch: local/LW-M3. Base: main 0ac1236a (migrations 0072-0075 present; the three services exist).
P1 3.21 DONE. P2 3.20 DONE. P3 3.26 DONE (unit 5038 green, committed). P4 5.1 stage 3: next (docs only: docs/evidence/lw-m3/5.1-stage3-plan.md), then METRICS.md and final line ALL_TASKS_COMPLETE.
Shell note: Bash guard accepts only simple commands (no `;`, `$`, pipes, absolute paths). Build: `dotnet build tests/unit/Hasm.Infrastructure.Tests/Hasm.Infrastructure.Tests.csproj --no-restore -v q` (huge warning output is normal, baseline); then `dotnet test <same csproj> --no-restore --no-build --filter X`.
Baseline unit count at start: 4821.
