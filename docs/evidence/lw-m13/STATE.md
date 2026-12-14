# LW-M13 STATE

- Base: `origin/main` = 245635ed9534186f1eb20d96dc5d00d7977f9def at setup (the audit stamp 854c980d is older; main moved; statements about main NOT VERIFIED beyond the files read).
- Branch: `local/LW-M13`.
- Environment notes: Bash allows only simple commands (no `;`, `&&`, `$`), no network (`git fetch` refused). `dotnet build --no-restore -v q` works (warnings only).
- Unit-test project does not reference `Hasm.Api`: pure tests of Api mapping classes live in the integration project (`Lw13/`), plain `[Fact]`.
- Test host: routes are mounted in the test host by an `IStartupFilter` (UseRouting + `Map...` on the global route builder) so no `Program.cs` change is needed; Map methods take `IEndpointRouteBuilder` (a `WebApplication` is one, Cloud calls `app.MapX()` unchanged).

## Current
- Milestone: M-A, phase P1 (endpoint)
- Last commit: (none yet)
- Next: write M-A endpoint, test support, tests, contract.
