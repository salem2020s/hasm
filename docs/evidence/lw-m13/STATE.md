# LW-M13 STATE

- Base: `origin/main` = 245635ed9534186f1eb20d96dc5d00d7977f9def at setup (the audit stamp 854c980d is older; main moved).
- Branch: `local/LW-M13`.
- Environment notes: Bash allows only simple commands (no `;`, `&&`, `$`, heredocs; pipes to grep/tail work), no network. `dotnet build --no-restore -v q` works. `git commit` needs one-line `-m` args.
- Unit-test project does not reference `Hasm.Api`: pure tests of Api mapping classes live in the integration project (`Lw13/`), plain `[Fact]`, run with `dotnet test --no-build --filter FullyQualifiedName~<Class>`.
- Test host: routes are mounted in the test host by an `IStartupFilter` (UseRouting + `Map...` on the global route builder); Map methods take `IEndpointRouteBuilder`.
- BLOCKER N-1 (NEEDS.md): the local PG gate does not discover classes under `Lw13/`; all PG classes are authored, compiled, NOT executed.

## Done
- M-A 8001cbe7, M-B 82e394c7, M-C f16b930a, M-D 10526f29, M-E (see git log).

## Current
- Milestone: M-F (sales documents header endpoints), then M-G consolidation.
