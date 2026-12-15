using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Cheques;
using Hasm.Infrastructure.Cheques.Register;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Ledger;
using C = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Cheque;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// LW-M23 M-C behavioural facts of the inert cheque write seam (service level: no route exists). Order: 403 (code held nowhere), branch not covered (404-class, no leak), gate closed (PreconditionFailed, nothing written), and with a TEST-ONLY open gate the unchanged
/// service registers and transitions. Disposable cluster only.
/// </summary>
public class ChequeWriteSeamTests : Lw14TestBase
{
    private AuthorizedChequeService Seam(bool open) => new(Rbac, new ChequeRegisterService(Resolver, new CompanyAuditedTransactions(Resolver, Audit, Clock), Clock), new FixedChequeWriteGate(open));

    private static ChequeInput Input(Guid branch, string number) => new(ChequeDirection.Incoming, branch, "Bank A", number, null, "JOD", 100m, new DateOnly(2026, 6, 1), new DateOnly(2026, 7, 1), $"seam-{number}-key");

    [PostgresFact]
    public async Task Gate_and_branch_checks_come_before_any_write_and_an_open_test_gate_reaches_the_unchanged_service()
    {
        await StartLw14Async(_ => { }, _ => { });
        var a = await NewBranchId("CA"); var b = await NewBranchId("CB");
        var nobody = await Holder([PermissionCatalog.Codes.CommercialView], ScopeKind.Company, null);
        var regA = await Holder([AuthorizedChequeService.RegisterCode], ScopeKind.Branch, a);
        var trA = await Holder([AuthorizedChequeService.TransitionCode], ScopeKind.Branch, a);
        var trB = await Holder([AuthorizedChequeService.TransitionCode], ScopeKind.Branch, b);
        var closed = Seam(false); var open = Seam(true);
        var before = await Sql<long>($"SELECT count(*) FROM {C.Table}");

        Assert.Equal(ConfigStatus.Forbidden, (await closed.RegisterAsync(nobody.Id, Company.Id, Input(a, "CHQ-1"))).Status);
        var other = await closed.RegisterAsync(regA.Id, Company.Id, Input(b, "CHQ-1"));
        Assert.Equal(ConfigStatus.NotFound, other.Status);
        var shut = await closed.RegisterAsync(regA.Id, Company.Id, Input(a, "CHQ-1"));
        Assert.Equal(ConfigStatus.PreconditionFailed, shut.Status);
        Assert.Equal(AuthorizedChequeService.GateClosedCode, shut.Code);
        Assert.Equal(before, await Sql<long>($"SELECT count(*) FROM {C.Table}"));

        var made = await open.RegisterAsync(regA.Id, Company.Id, Input(a, "CHQ-1"));
        Assert.True(made.IsOk, made.Code);
        Assert.Equal(before + 1, await Sql<long>($"SELECT count(*) FROM {C.Table}"));
        var id = made.Value!.Id;

        var move = new ChequeTransitionInput(ChequeState.Deposited, "deposit", "seam-move-key-1");
        Assert.Equal(ConfigStatus.Forbidden, (await closed.TransitionAsync(nobody.Id, Company.Id, id, made.Value.Revision, move)).Status);
        Assert.Equal(ConfigStatus.NotFound, (await closed.TransitionAsync(trB.Id, Company.Id, id, made.Value.Revision, move)).Status);
        var blocked = await closed.TransitionAsync(trA.Id, Company.Id, id, made.Value.Revision, move);
        Assert.Equal(ConfigStatus.PreconditionFailed, blocked.Status);
        Assert.Equal(ChequeState.Portfolio, (await new ChequeRegisterService(Resolver, new CompanyAuditedTransactions(Resolver, Audit, Clock), Clock).GetAsync(Company.Id, id))!.State);
        var moved = await open.TransitionAsync(trA.Id, Company.Id, id, made.Value.Revision, move);
        Assert.True(moved.IsOk, moved.Code);
        Assert.Equal(ChequeState.Deposited, moved.Value!.Cheque.State);
    }
}
