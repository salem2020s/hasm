using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.Ledger.Fx;
using Hasm.Infrastructure.Ledger.FxRates;
using Ac = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Account;
using CLS = Hasm.Infrastructure.CompanyDatabase.CompanySchema.FxAccountClassification;
using JE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;
using JL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalLine;
using RATE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.FxSourcedRate;
using SRC = Hasm.Infrastructure.CompanyDatabase.CompanySchema.FxRateSource;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// M2-FXS-05 LOCAL EVIDENCE (real PostgreSQL, company migration 0081 in disposable company databases): the Part B Master2FxPeriodEndPreflight over the REAL SqlFxRateSourceStore (through the runtime role), the real
/// MasterFxClosingRateReadService and MasterFxClassificationService. The actor-authority seam is a TEST DOUBLE declared here (Cloud wires the real adapter). Positions are test values, never read from the ledger (OA-23 stays undecided).
/// Estimated, missing, unconfirmed, unclassified and wrong-company rates refuse before any calculation; no earlier or later date is substituted; nothing is written.
/// </summary>
public class Master2FxRateCompositionPgTests : ChainPgTestBase
{
    private const string Ccy = "USD";
    private static readonly DateOnly Day = new(2026, 3, 31);
    private readonly Guid maker = Guid.NewGuid(), checker = Guid.NewGuid(), actor = Guid.NewGuid();
    private static readonly HashSet<string> None = [];

    private sealed class Authority(bool yes = true) : IFxClosingRateReadAuthority
    {
        public int Calls;
        public Task<bool> MayReadClosingRatesAsync(Guid a, Guid c, CancellationToken ct) { Interlocked.Increment(ref Calls); return Task.FromResult(yes); }
    }

    private async Task<(SqlFxRateSourceStore Store, FxRateDecisionService Decisions, Guid Source)> Build()
    {
        await PrepareInventory();
        await using (await AsRuntime()) { }
        var s = new SqlFxRateSourceStore(Company.Id, RealResolver());
        var src = Guid.NewGuid();
        Assert.True(await s.AddSourceAsync(new FxRateSource(src, "CBJ", "مصدر", "Source", null, true, 1, Guid.NewGuid(), DateTimeOffset.UtcNow, DateTimeOffset.UtcNow), default));
        return (s, new FxRateDecisionService(s), src);
    }

    private async Task<FxRateRecord> Rate(FxRateDecisionService svc, Guid src, string cur, decimal rate, DateOnly? day = null, FxRateKind kind = FxRateKind.Closing, bool confirm = true)
    {
        var p = await svc.ProposeAsync(Company.Id, maker, cur, kind, rate, day ?? Day, src, "REF", "EV-" + cur, kind == FxRateKind.Estimated ? "method note" : null, default);
        Assert.True(p.Ok, p.Code);
        if (confirm) await svc.ConfirmAsync(Company.Id, p.Rate!.Id, checker, true, null, default);
        return p.Rate!;
    }

    private Master2FxPeriodEndPreflight Pre(SqlFxRateSourceStore s, Authority? a = null) => new(new MasterFxRemeasurementPreparation(new MasterFxClosingRateReadService(s, null, a ?? new Authority())));

    private static Master2FxPosition P(Guid company, Guid acc, string cur = Ccy, decimal foreign = 100m, decimal carrying = 5000m, string party = "cust-1", FxScopeFacts? scope = null, DateOnly? day = null) =>
        new(new FxRemeasurementInput(company, "EGP", day ?? Day, cur, acc, party, FxItemSide.Asset, foreign, carrying, 2), scope ?? new FxScopeFacts());

    private async Task<long> Writes() =>
        await Sql<long>($"SELECT (SELECT count(*) FROM {RATE.Table}) + (SELECT count(*) FROM {SRC.Table}) + (SELECT count(*) FROM {CLS.Table}) + (SELECT count(*) FROM {JE.Table}) + (SELECT count(*) FROM {JL.Table})");

    [PostgresRoleFact]
    public async Task F01_an_exact_confirmed_rate_passes_and_drives_the_delta_and_nothing_is_written()
    {
        var (s, svc, src) = await Build();
        await Rate(svc, src, Ccy, 52m);
        var before = await Writes();
        var auth = new Authority();
        var r = await Pre(s, auth).RunAsync(actor, Company.Id, Day, [P(Company.Id, Guid.NewGuid())], None);
        Assert.True(r.Positions[0].Accepted, string.Join(",", r.Positions[0].Codes));
        Assert.Equal(200m, r.Positions[0].Preparation!.Delta.Delta);   // 100 x 52 - 5000
        Assert.Equal(52m, r.Positions[0].Preparation!.Rate.Resolved.Rate);
        Assert.Null(r.PostingRefusalCode);
        Assert.Equal(1, auth.Calls);
        Assert.Equal(before, await Writes());
    }

    [PostgresRoleFact]
    public async Task F02_a_missing_rate_fails_and_an_earlier_or_later_date_is_never_substituted()
    {
        var (s, svc, src) = await Build();
        await Rate(svc, src, Ccy, 40m, Day.AddDays(-1));
        await Rate(svc, src, Ccy, 60m, Day.AddDays(1));
        var r = await Pre(s).RunAsync(actor, Company.Id, Day, [P(Company.Id, Guid.NewGuid())], None);
        Assert.False(r.Positions[0].Accepted);
        Assert.Equal([FxClosingRateResolver.Missing], r.Positions[0].Codes);
        Assert.Null(r.Positions[0].Preparation);
    }

    [PostgresRoleFact]
    public async Task F03_an_unconfirmed_proposal_and_an_estimated_rate_refuse_before_any_calculation()
    {
        var (s, svc, src) = await Build();
        await Rate(svc, src, "EUR", 55m, confirm: false);                       // proposed only
        await Rate(svc, src, "GBP", 65m, kind: FxRateKind.Estimated);           // estimated: refused (FXQ-6 code unregistered)
        var r = await Pre(s).RunAsync(actor, Company.Id, Day, [P(Company.Id, Guid.NewGuid(), "EUR"), P(Company.Id, Guid.NewGuid(), "GBP")], None);
        Assert.All(r.Positions, p => { Assert.False(p.Accepted); Assert.Null(p.Preparation); Assert.Single(p.Codes); });
    }

    [PostgresRoleFact]
    public async Task F04_an_unauthorized_actor_is_refused_before_any_rate_is_read()
    {
        var (s, svc, src) = await Build();
        await Rate(svc, src, Ccy, 52m);
        var r = await Pre(s, new Authority(false)).RunAsync(actor, Company.Id, Day, [P(Company.Id, Guid.NewGuid())], None);
        Assert.Equal([MasterFxClosingRateReadService.ReadNotAuthorized], r.Positions[0].Codes);
        var none = await new MasterFxRemeasurementPreparation(new MasterFxClosingRateReadService(s)).PrepareForActorAsync(actor, P(Company.Id, Guid.NewGuid()).Input, new FxScopeFacts(), None, default);
        Assert.Equal([MasterFxClosingRateReadService.ReadNotAuthorized], none.Codes);   // no authority configured = not allowed
    }

    [PostgresRoleFact]
    public async Task F05_an_unclassified_account_refuses_and_a_stored_approved_classification_is_accepted()
    {
        var (s, svc, src) = await Build();
        await Rate(svc, src, Ccy, 52m);
        await Sql($"INSERT INTO {Ac.Table} ({Ac.Code}, {Ac.NameEn}, {Ac.ParentId}, {Ac.Type}, {Ac.Nature}, {Ac.Statement}, {Ac.IsGroup}, {Ac.IsActive}, {Ac.Revision}, {Ac.CreatedAtUtc}, {Ac.UpdatedAtUtc}) VALUES ('CLSY', 'y', NULL, 1, 1, 1, false, true, 1, now(), now())");
        var account = await Sql<Guid>($"SELECT {Ac.Id} FROM {Ac.Table} WHERE {Ac.Code} = 'CLSY'");
        var classifier = new MasterFxClassificationService(s);
        var first = await classifier.ClassifyAsync(account, Day, null, default);
        Assert.False(first.Ok);
        var refused = await Pre(s).RunAsync(actor, Company.Id, Day, [P(Company.Id, account, scope: new FxScopeFacts(UnclassifiedAccountRemeasurement: !first.Ok))], None);
        Assert.Equal([FxUnsupportedScopeGuard.Unclassified], refused.Positions[0].Codes);
        Assert.True(await s.TryAddAsync(new FxClassificationRow(account, Day, FxClassificationValue.Monetary, "policy", maker, checker, DateTimeOffset.UtcNow), default));
        var second = await classifier.ClassifyAsync(account, Day, null, default);
        Assert.True(second.Ok);
        var ok = await Pre(s).RunAsync(actor, Company.Id, Day, [P(Company.Id, account, scope: new FxScopeFacts(UnclassifiedAccountRemeasurement: !second.Ok))], None);
        Assert.True(ok.Positions[0].Accepted);
    }

    [PostgresRoleFact]
    public async Task F06_a_wrong_company_position_and_another_companys_store_never_use_the_first_companys_rate()
    {
        var (s, svc, src) = await Build();
        await Rate(svc, src, Ccy, 52m);
        var wrong = await Pre(s).RunAsync(actor, Company.Id, Day, [P(Guid.NewGuid(), Guid.NewGuid())], None);
        Assert.Equal([Master2FxPeriodEndPreflight.WrongCompany], wrong.Positions[0].Codes);
        var b = await ReadyCompany();
        await new CompanyRuntimeProvisioner(Configured(useRoleAdmin: true), Registry).GrantAsync(b.Id);
        var other = new SqlFxRateSourceStore(b.Id, RealResolver());
        var r = await Pre(other).RunAsync(actor, b.Id, Day, [P(b.Id, Guid.NewGuid())], None);
        Assert.False(r.Positions[0].Accepted);
        Assert.Equal([FxClosingRateResolver.Missing], r.Positions[0].Codes);
        var misdated = await Pre(s).RunAsync(actor, Company.Id, Day, [P(Company.Id, Guid.NewGuid(), day: Day.AddDays(1))], None);
        Assert.Equal([Master2FxPeriodEndPreflight.WrongPeriodEnd], misdated.Positions[0].Codes);
    }

    [PostgresRoleFact]
    public async Task F07_positions_stay_isolated_and_the_rounding_residual_is_typed_with_the_posting_refusal_and_no_total()
    {
        var (s, svc, src) = await Build();
        await Rate(svc, src, Ccy, 52m);
        var before = await Writes();
        var r = await Pre(s).RunAsync(actor, Company.Id, Day,
            [P(Company.Id, Guid.NewGuid()), P(Company.Id, Guid.NewGuid(), "EUR"), P(Company.Id, Guid.NewGuid(), foreign: 0m, carrying: 0.02m, party: "cust-2")], None);
        Assert.True(r.Positions[0].Accepted);
        Assert.Equal([FxClosingRateResolver.Missing], r.Positions[1].Codes);
        var res = r.Positions[2];
        Assert.True(res.HasRoundingResidual);
        Assert.Equal((FxRemainderClass.RoundingResidual, -0.02m, 0m), (res.Preparation!.ResidualClass, res.Preparation.RoundingResidual, res.Preparation.Delta.Gain));
        Assert.Equal("fx_residual_treatment_not_decided", r.PostingRefusalCode);
        Assert.Null(typeof(Master2FxPreflightReport).GetProperty("Total"));
        Assert.Equal(200m, r.Positions[0].Preparation!.Delta.Delta);   // unchanged by its neighbours
        Assert.Equal(before, await Writes());
    }
}
