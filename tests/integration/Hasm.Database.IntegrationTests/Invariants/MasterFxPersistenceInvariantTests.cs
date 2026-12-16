using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Ledger.Fx;
using Hasm.Infrastructure.Ledger.FxRates;
using RATE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.FxSourcedRate;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// M-QA-04 LOCAL EVIDENCE (real PostgreSQL, 0081 installed): FX rate persistence invariants of SqlFxRateSourceStore through the real runtime role: at most one confirmed rate per currency, kind and date even when confirmations race, no decision by the enterer, a decided
/// record is immutable (database level, with a mutant proving the guard is what refuses), no stale-rate fallback and no cross-company read.
/// </summary>
public class MasterFxPersistenceInvariantTests : ChainPgTestBase
{
    private const string Ccy = "USD";
    private static readonly DateOnly Day = new(2026, 3, 31);
    private readonly Guid maker = Guid.NewGuid(), checker = Guid.NewGuid(), checker2 = Guid.NewGuid();

    private async Task<(SqlFxRateSourceStore Store, FxRateDecisionService Svc, Guid Source)> Build()
    {
        await PrepareInventory();
        await using (await AsRuntime()) { }
        var s = new SqlFxRateSourceStore(Company.Id, RealResolver());
        var src = Guid.NewGuid();
        Assert.True(await s.AddSourceAsync(new FxRateSource(src, "CBJ", "مصدر", "Source", null, true, 1, Guid.NewGuid(), DateTimeOffset.UtcNow, DateTimeOffset.UtcNow), default));
        return (s, new FxRateDecisionService(s), src);
    }

    private async Task<FxRateRecord> Propose(FxRateDecisionService svc, Guid src, decimal rate, DateOnly? day = null)
    {
        var r = await svc.ProposeAsync(Company.Id, maker, Ccy, FxRateKind.Closing, rate, day ?? Day, src, "REF", "EV-1", null, default);
        Assert.True(r.Ok, r.Code);
        return r.Rate!;
    }

    [PostgresFact]
    public async Task Q01_racing_confirmations_for_the_same_currency_kind_and_date_leave_exactly_one_confirmed_rate()
    {
        var (s, svc, src) = await Build();
        var proposals = new List<FxRateRecord>();
        for (var i = 0; i < 4; i++) proposals.Add(await Propose(svc, src, 0.70m + i / 100m));
        var results = await Task.WhenAll(proposals.Select((p, i) => Task.Run(() => svc.ConfirmAsync(Company.Id, p.Id, i % 2 == 0 ? checker : checker2, true, null, default))));
        Assert.Equal(1, results.Count(r => r.Ok));
        Assert.All(results.Where(r => !r.Ok), r => Assert.Equal(FxRateCodes.DuplicateConfirmed, r.Code));
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {RATE.Table} WHERE {RATE.Status} = 2"));
        Assert.Equal(3L, await Sql<long>($"SELECT count(*) FROM {RATE.Table} WHERE {RATE.Status} = 1"));      // the losers stay proposed, untouched
    }

    [PostgresFact]
    public async Task Q02_the_enterer_never_decides_and_a_decided_record_never_changes()
    {
        var (s, svc, src) = await Build();
        var a = await Propose(svc, src, 0.71m);
        Assert.Equal("decision_shape_check", (await Assert.ThrowsAsync<FxRuleViolationException>(() => s.UpdateAsync(a with { Status = FxRateStatus.Confirmed, DecidedBy = maker, DecidedAtUtc = DateTimeOffset.UtcNow, Revision = 2 }, default))).Rule);
        Assert.True((await svc.ConfirmAsync(Company.Id, a.Id, checker, true, null, default)).Ok);
        // the decision evidence of a decided rate is immutable at the database (raw owner statement), and so is its status path
        var tamper = $"UPDATE {RATE.Table} SET {RATE.DecidedBy} = '{checker2}', {RATE.Revision} = 3 WHERE {RATE.Id} = '{a.Id}'";
        Assert.NotNull(await InTx(tamper));
        Assert.Equal(checker, await Sql<Guid>($"SELECT {RATE.DecidedBy} FROM {RATE.Table} WHERE {RATE.Id} = '{a.Id}'"));
        // mutant (disposable database): with the sourced-rate row guard switched off the tampering commits, so the refusal above came from the database
        Assert.Null(await InTx($"ALTER TABLE {RATE.Table} DISABLE TRIGGER {RATE.TrRow}", tamper, $"ALTER TABLE {RATE.Table} ENABLE TRIGGER {RATE.TrRow}"));
        Assert.Equal(checker2, await Sql<Guid>($"SELECT {RATE.DecidedBy} FROM {RATE.Table} WHERE {RATE.Id} = '{a.Id}'"));
    }

    [PostgresFact]
    public async Task Q03_there_is_no_stale_rate_fallback_and_another_company_sees_nothing()
    {
        var (s, svc, src) = await Build();
        var a = await Propose(svc, src, 0.71m);
        Assert.True((await svc.ConfirmAsync(Company.Id, a.Id, checker, true, null, default)).Ok);
        Assert.Single(await s.ListForDateAsync(Company.Id, Ccy, Day, default));
        Assert.Empty(await s.ListForDateAsync(Company.Id, Ccy, Day.AddDays(1), default));      // the next day has no rate: never the previous day's
        Assert.Empty(await s.ListForDateAsync(Company.Id, Ccy, Day.AddDays(-1), default));
        var other = await ReadyCompany();
        await new CompanyRuntimeProvisioner(Configured(useRoleAdmin: true), Registry).GrantAsync(other.Id);
        var theirs = new SqlFxRateSourceStore(other.Id, RealResolver());
        Assert.Empty(await theirs.ListForDateAsync(other.Id, Ccy, Day, default));
        Assert.Null(await theirs.GetAsync(other.Id, a.Id, default));
        Assert.Null(await theirs.GetSourceAsync(src, default));
    }
}
