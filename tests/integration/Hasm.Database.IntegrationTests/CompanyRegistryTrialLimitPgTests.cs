using Hasm.Infrastructure.Companies;
using Hasm.Infrastructure.Licensing;
using Co = Hasm.Infrastructure.SystemDatabase.SystemSchema.Company;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// QA-004 against real PostgreSQL: the Trial maximum of ONE company (D-036) is enforced where companies are registered, atomically (concurrent attempts), without ever deleting or changing an existing company.
/// A second company is possible only through the explicit, caller-supplied fixture limit. Disposable cluster only.
/// </summary>
public class CompanyRegistryTrialLimitPgTests : IdentityTestBase
{
    private CompanyRegistry Registry => registry!;
    private CompanyRegistry? registry;

    private async Task Setup()
    {
        await Start();
        registry = new CompanyRegistry(Options.BuildSystemConnectionString(admin: true), NewTestName);
    }

    private Task<long> Count() => Scalar<long>($"SELECT count(*) FROM {Co.Table}");

    [PostgresFact]
    public async Task The_first_company_registers_and_the_second_is_refused_at_the_Trial_limit_without_touching_the_first()
    {
        await Setup();
        var first = await Registry.RegisterPendingWithinLimitAsync(TrialLimits.Companies);
        Assert.True(first.Registered);
        Assert.Equal(0, first.ExistingBefore);
        var second = await Registry.RegisterPendingWithinLimitAsync(TrialLimits.Companies);
        Assert.False(second.Registered);
        Assert.Null(second.Record);
        Assert.Equal(1, second.ExistingBefore);
        Assert.Equal(1L, await Count());
        var kept = (await Registry.GetAsync(first.Record!.Id))!;                                    // the legitimate company is unchanged
        Assert.Equal(ProvisioningState.Pending, kept.State);
        Assert.Equal(first.Record.PhysicalDatabaseName, kept.PhysicalDatabaseName);
    }

    [PostgresFact]
    public async Task Concurrent_attempts_register_exactly_one_company()
    {
        await Setup();
        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() => Registry.RegisterPendingWithinLimitAsync(TrialLimits.Companies))));
        Assert.Equal(1, results.Count(r => r.Registered));
        Assert.Equal(7, results.Count(r => !r.Registered));
        Assert.Equal(1L, await Count());
    }

    [PostgresFact]
    public async Task A_failed_or_pending_registration_still_holds_its_slot_and_a_larger_fixture_limit_is_exactly_that_limit()
    {
        await Setup();
        var a = await Registry.RegisterPendingWithinLimitAsync(2);
        Assert.True(await Registry.TransitionAsync(a.Record!.Id, ProvisioningState.Provisioning));
        Assert.True(await Registry.TransitionAsync(a.Record.Id, ProvisioningState.Failed));
        Assert.True((await Registry.RegisterPendingWithinLimitAsync(2)).Registered);              // 2nd of an explicit fixture limit of 2
        Assert.False((await Registry.RegisterPendingWithinLimitAsync(2)).Registered);             // never a 3rd
        Assert.False((await Registry.RegisterPendingWithinLimitAsync(TrialLimits.Companies)).Registered);   // a Trial caller sees both existing companies
        Assert.Equal(2L, await Count());
    }

    [PostgresFact]
    public async Task A_limit_below_one_is_a_programming_error_and_an_existing_pre_limit_fixture_of_two_is_never_deleted()
    {
        await Setup();
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => Registry.RegisterPendingWithinLimitAsync(0));
        await Registry.RegisterPendingAsync();                                                       // legacy fixtures created before the limit existed
        await Registry.RegisterPendingAsync();
        Assert.False((await Registry.RegisterPendingWithinLimitAsync(TrialLimits.Companies)).Registered);
        Assert.Equal(2L, await Count());                                                             // nothing was deleted or altered
    }
}
