using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Ledger.Fx;
using Hasm.Infrastructure.Ledger.FxRates;
using Ac = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Account;
using RATE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.FxSourcedRate;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// M-FX-01/02/04 LOCAL EVIDENCE (real PostgreSQL, company migration 0081 in a disposable company database): SqlFxRateSourceStore through the REAL per-company runtime role and the real FxRateDecisionService / FxRateSupersedeService / classification
/// store. Proposal, maker-checker confirmation, one confirmed rate per currency, kind and date, atomic supersede with the deferred constraint, immutable content, company isolation, no stale fallback, write-once classification. No source and no rate is seeded by the store.
/// </summary>
public class MasterFxRateSourceSqlTests : ChainPgTestBase
{
    private const string Ccy = "USD";
    private static readonly DateOnly Day = new(2026, 3, 31);
    private readonly Guid maker = Guid.NewGuid(), checker = Guid.NewGuid();

    private async Task<SqlFxRateSourceStore> Store()
    {
        await PrepareInventory();
        await using (await AsRuntime()) { }
        return new SqlFxRateSourceStore(Company.Id, RealResolver());
    }

    private static async Task<Guid> Source(SqlFxRateSourceStore s, string code = "CBJ")
    {
        var id = Guid.NewGuid();
        Assert.True(await s.AddSourceAsync(new FxRateSource(id, code, "مصدر", "Source", null, true, 1, Guid.NewGuid(), DateTimeOffset.UtcNow, DateTimeOffset.UtcNow), default));
        return id;
    }

    private async Task<FxRateRecord> Propose(FxRateDecisionService svc, Guid source, string rate = "0.71", DateOnly? day = null)
    {
        var r = await svc.ProposeAsync(Company.Id, maker, Ccy, FxRateKind.Closing, decimal.Parse(rate, System.Globalization.CultureInfo.InvariantCulture), day ?? Day, source, "REF-1", "EV-1", null, default);
        Assert.True(r.Ok, r.Code);
        return r.Rate!;
    }

    [PostgresFact]
    public async Task X01_a_source_is_created_once_by_code_and_read_back_and_an_invalid_code_is_refused()
    {
        var s = await Store();
        var id = await Source(s);
        var read = (await s.GetSourceAsync(id, default))!;
        Assert.Equal(("CBJ", true, 1L), (read.Code, read.Active, read.Revision));
        Assert.False(await s.AddSourceAsync(new FxRateSource(Guid.NewGuid(), "CBJ", "م", "S", null, true, 1, Guid.NewGuid(), DateTimeOffset.UtcNow, DateTimeOffset.UtcNow), default));
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {CompanySchema.FxRateSource.Table}"));
        await Assert.ThrowsAsync<FxRuleViolationException>(() => s.AddSourceAsync(new FxRateSource(Guid.NewGuid(), "bad code", "م", "S", null, true, 1, Guid.NewGuid(), DateTimeOffset.UtcNow, DateTimeOffset.UtcNow), default));
        Assert.Null(await s.GetSourceAsync(Guid.NewGuid(), default));
    }

    [PostgresFact]
    public async Task X02_propose_then_an_independent_confirmation_stores_the_decision_and_a_second_confirmed_rate_for_the_same_day_is_refused()
    {
        var s = await Store();
        var svc = new FxRateDecisionService(s);
        var src = await Source(s);
        var a = await Propose(svc, src); var b = await Propose(svc, src, "0.72");
        var self = await svc.ConfirmAsync(Company.Id, a.Id, maker, true, null, default);
        Assert.Equal(FxRateCodes.SelfDecision, self.Code);
        var ok = await svc.ConfirmAsync(Company.Id, a.Id, checker, true, null, default);
        Assert.True(ok.Ok, ok.Code);
        var read = (await s.GetAsync(Company.Id, a.Id, default))!;
        Assert.Equal((FxRateStatus.Confirmed, checker, 2L, 0.71m), (read.Status, read.DecidedBy, read.Revision, read.Rate));
        var dup = await svc.ConfirmAsync(Company.Id, b.Id, checker, true, null, default);
        Assert.Equal(FxRateCodes.DuplicateConfirmed, dup.Code);
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {RATE.Table} WHERE {RATE.Status} = 2"));
        Assert.Equal(FxRateStatus.Proposed, (await s.GetAsync(Company.Id, b.Id, default))!.Status);
        // the duplicate refusal above is the database's partial unique index (the service has no duplicate check of its own); a decided rate cannot be confirmed again
        var replay = await svc.ConfirmAsync(Company.Id, a.Id, checker, true, null, default);
        Assert.Equal(FxRateCodes.NotProposed, replay.Code);
    }

    [PostgresFact]
    public async Task X03_reject_needs_a_note_and_an_independent_decider_and_a_decided_rate_never_changes()
    {
        var s = await Store();
        var svc = new FxRateDecisionService(s);
        var a = await Propose(svc, await Source(s));
        Assert.Equal(FxRateCodes.DecisionNoteRequired, (await svc.RejectAsync(Company.Id, a.Id, checker, true, null, default)).Code);
        Assert.Equal(FxRateCodes.SelfDecision, (await svc.RejectAsync(Company.Id, a.Id, maker, true, "no", default)).Code);
        Assert.True((await svc.RejectAsync(Company.Id, a.Id, checker, true, "wrong date", default)).Ok);
        var read = (await s.GetAsync(Company.Id, a.Id, default))!;
        Assert.Equal((FxRateStatus.Rejected, "wrong date"), (read.Status, read.DecisionNote));
        // a database-level maker-checker refusal even when the service is bypassed
        var b = await Propose(svc, await Source(s, "OTHER"), "0.80");
        var ex = await Assert.ThrowsAsync<FxRuleViolationException>(() => s.UpdateAsync(b with { Status = FxRateStatus.Confirmed, DecidedBy = maker, DecidedAtUtc = DateTimeOffset.UtcNow, Revision = 2 }, default));
        Assert.Equal("decision_shape_check", ex.Rule);
        // content never changes; a stale revision is refused
        await Assert.ThrowsAsync<FxRuleViolationException>(() => s.UpdateAsync(b with { Rate = 9m, Status = FxRateStatus.Confirmed, DecidedBy = checker, DecidedAtUtc = DateTimeOffset.UtcNow, Revision = 2 }, default));
        var stale = await Assert.ThrowsAsync<FxRuleViolationException>(() => s.UpdateAsync(b with { Status = FxRateStatus.Confirmed, DecidedBy = checker, DecidedAtUtc = DateTimeOffset.UtcNow, Revision = 5 }, default));
        Assert.Equal("revision_advances_by_one", stale.Rule);
        Assert.Equal(FxRateStatus.Proposed, (await s.GetAsync(Company.Id, b.Id, default))!.Status);
    }

    [PostgresFact]
    public async Task X04_supersede_is_atomic_and_a_half_done_supersede_rolls_back_at_commit()
    {
        var s = await Store();
        var svc = new FxRateDecisionService(s);
        var sup = new FxRateSupersedeService(s);
        var src = await Source(s);
        var old = await Propose(svc, src); Assert.True((await svc.ConfirmAsync(Company.Id, old.Id, checker, true, null, default)).Ok);
        var nw = await Propose(svc, src, "0.75");
        var done = await sup.SupersedeAsync(Company.Id, old.Id, nw.Id, checker, true, null, default);
        Assert.True(done.Ok, done.Code);
        Assert.Equal((FxRateStatus.Superseded, nw.Id), ((await s.GetAsync(Company.Id, old.Id, default))!.Status, (await s.GetAsync(Company.Id, old.Id, default))!.SupersededBy));
        Assert.Equal(FxRateStatus.Confirmed, (await s.GetAsync(Company.Id, nw.Id, default))!.Status);
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {RATE.Table} WHERE {RATE.Status} = 2"));
        // half done: the old confirmed rate marked superseded by a rate that stays proposed; the deferred constraint refuses at commit and everything rolls back
        var third = await Propose(svc, src, "0.76");
        var cur = (await s.GetAsync(Company.Id, nw.Id, default))!;
        var ex = await Assert.ThrowsAsync<FxRuleViolationException>(() => s.InTransactionAsync(async () =>
        {
            await s.UpdateAsync(cur with { Status = FxRateStatus.Superseded, SupersededBy = third.Id, Revision = cur.Revision + 1 }, default);
            return 0;
        }, default));
        Assert.Equal("superseded_needs_confirmed_superseding_rate_same_currency_kind_date", ex.Rule);
        Assert.Equal(FxRateStatus.Confirmed, (await s.GetAsync(Company.Id, nw.Id, default))!.Status);
        Assert.Equal(FxRateStatus.Proposed, (await s.GetAsync(Company.Id, third.Id, default))!.Status);
    }

    [PostgresFact]
    public async Task X05_reads_are_company_scoped_exact_date_only_and_nothing_is_seeded()
    {
        var s = await Store();
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {CompanySchema.FxRateSource.Table}"));
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {RATE.Table}"));
        var svc = new FxRateDecisionService(s);
        var a = await Propose(svc, await Source(s));
        Assert.Single(await s.ListForDateAsync(Company.Id, Ccy, Day, default));
        Assert.Empty(await s.ListForDateAsync(Company.Id, Ccy, Day.AddDays(1), default));      // no stale fallback: only the exact effective date
        Assert.Empty(await s.ListForDateAsync(Guid.NewGuid(), Ccy, Day, default));             // another company id sees nothing
        Assert.Null(await s.GetAsync(Guid.NewGuid(), a.Id, default));
        // a second company has its own database: the first company's rate never appears there
        var b = await ReadyCompany();
        await new CompanyRuntimeProvisioner(Configured(useRoleAdmin: true), Registry).GrantAsync(b.Id);
        var other = new SqlFxRateSourceStore(b.Id, RealResolver());
        Assert.Empty(await other.ListForDateAsync(b.Id, Ccy, Day, default));
        Assert.Null(await other.GetAsync(b.Id, a.Id, default));
    }

    [PostgresFact]
    public async Task X06_classification_is_write_once_independently_approved_and_read_as_of_a_date()
    {
        var s = await Store();
        await Sql($"INSERT INTO {Ac.Table} ({Ac.Code}, {Ac.NameEn}, {Ac.ParentId}, {Ac.Type}, {Ac.Nature}, {Ac.Statement}, {Ac.IsGroup}, {Ac.IsActive}, {Ac.Revision}, {Ac.CreatedAtUtc}, {Ac.UpdatedAtUtc}) VALUES ('CLSX', 'x', NULL, 1, 1, 1, false, true, 1, now(), now())");
        var account = await Sql<Guid>($"SELECT {Ac.Id} FROM {Ac.Table} WHERE {Ac.Code} = 'CLSX'");
        var row = new FxClassificationRow(account, Day, FxClassificationValue.Monetary, "policy", maker, checker, DateTimeOffset.UtcNow);
        Assert.True(await s.TryAddAsync(row, default));
        Assert.False(await s.TryAddAsync(row with { Class = FxClassificationValue.NonMonetary }, default));      // write once
        await Assert.ThrowsAsync<FxRuleViolationException>(() => s.TryAddAsync(row with { EffectiveFrom = Day.AddDays(5), ApprovedBy = maker }, default));   // self approval
        Assert.Null(await s.EffectiveAsync(account, Day.AddDays(-1), default));
        var eff = (await s.EffectiveAsync(account, Day.AddDays(30), default))!;
        Assert.Equal((FxClassificationValue.Monetary, checker), (eff.Class, eff.ApprovedBy));
        Assert.Null(await s.EffectiveAsync(Guid.NewGuid(), Day, default));                                   // unclassified stays unclassified
    }
}
