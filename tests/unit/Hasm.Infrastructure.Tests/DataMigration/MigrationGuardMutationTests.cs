using Hasm.Infrastructure.DataMigration;
using Hasm.Infrastructure.DataMigration.Analysis;
using Hasm.Infrastructure.DataMigration.Apply;
using static Hasm.Infrastructure.Tests.MigrationTestData;

namespace Hasm.Infrastructure.Tests;

/// <summary>CLOUD-NIGHT-DATA mutation follow-up: guards whose removal survived the first mutation run (a mutant that changed no test result) are pinned here. Each fact was mutation-checked: the guard disabled makes the fact fail.</summary>
public sealed class MigrationGuardMutationTests
{
    private static readonly Guid CompanyA = Guid.NewGuid(), CompanyB = Guid.NewGuid(), Maker = Guid.NewGuid();

    private sealed class LeakyStore(FakeStageStore inner) : IMigrationStageStore
    {
        public Task<MigrationStageRecord?> GetAsync(Guid companyId, Guid stageId, CancellationToken ct = default) => Task.FromResult(inner.Stages.GetValueOrDefault(stageId));   // a store that forgets the company scope
        public Task<IReadOnlyList<MigrationStageState>> OpeningStageStatesAsync(Guid companyId, CancellationToken ct = default) => inner.OpeningStageStatesAsync(companyId, ct);
        public Task<bool> TryCreateAsync(MigrationStageRecord stage, MigrationStageEvent created, CancellationToken ct = default) => inner.TryCreateAsync(stage, created, ct);
        public Task<bool> TryCommitAsync(MigrationStageRecord updated, long expectedRevision, MigrationStageEvent evt, CancellationToken ct = default) => inner.TryCommitAsync(updated, expectedRevision, evt, ct);
    }

    [Fact]
    public async Task The_stage_service_never_acts_on_a_stage_of_another_company_even_when_the_store_forgets_the_scope()
    {
        var store = new FakeStageStore();
        var perms = new FakePermissions().Grant(Maker, MigrationPermissions.Prepare);
        var profile = new FakeProfile(MigrationDutyProfile.FourPerson);
        var honest = new MigrationStageService(store, perms, profile, new FakeClock());
        var stage = (await honest.CreateDraftAsync(CompanyA, Maker, new DateOnly(2027, 1, 1), "Asia/Damascus")).Stage!;
        var leaky = new MigrationStageService(new LeakyStore(store), perms, profile, new FakeClock());
        var r = await leaky.TransitionAsync(CompanyB, stage.Id, Maker, MigrationAction.Prepare, stage.Revision, new MigrationTransitionEvidence("p", "d", ReconciliationPassed: true));
        Assert.False(r.IsOk);
        Assert.Equal(["stage_not_found"], r.Refusals);
        Assert.Equal(MigrationStageState.Draft, store.Stages[stage.Id].State);
        Assert.Equal(stage.Revision, store.Stages[stage.Id].Revision);
    }

    [Fact]
    public void An_analysis_that_did_not_pass_prepares_nothing_even_when_it_still_carries_its_hashes()
    {
        var ar = Ar(); var ap = Ap(); var st = St();
        var passed = Analyze(Tb(), ar, ap, st);
        Assert.True(passed.Passed);
        var tampered = passed with { Passed = false };   // hashes present, verdict false
        var r = OpeningPlanBuilder.Build(tampered, Config(), ar, ap, st, new Dictionary<string, OpeningItemFacts> { ["IT1"] = new("PCS", false, false, false, 1) });
        Assert.Null(r.Plan);
        Assert.Equal("analysis_not_passed", r.Issues.Single().Code);
    }

    [Fact]
    public void A_repeated_source_ref_inside_one_open_item_kind_is_refused_at_preparation()
    {
        var ar = Ar(); var ap = Ap(); var st = St();
        var a = Analyze(Tb(), ar, ap, st);
        Assert.True(a.Passed);
        var doubled = ar with { Lines = [ar.Lines[0], ar.Lines[0]] };   // same bytes hash and template as the analysed file, lines repeated
        var r = OpeningPlanBuilder.Build(a, Config(), doubled, ap, st, new Dictionary<string, OpeningItemFacts> { ["IT1"] = new("PCS", false, false, false, 1) });
        Assert.Null(r.Plan);
        Assert.Contains(r.Issues, i => i.Code == "duplicate_source_ref");
    }
}
