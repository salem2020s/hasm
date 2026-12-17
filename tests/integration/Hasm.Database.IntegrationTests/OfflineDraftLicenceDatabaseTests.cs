using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.Licensing;
using Hasm.Infrastructure.Licensing.State;
using Hasm.Infrastructure.OfflineDrafts;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Q-L43 (D-577): the offline-draft dry run in a licence read-only company, against real PostgreSQL. A new draft and an edit are refused with the existing code, authorization stays first, reads and existing drafts are
/// untouched, the Trial limit still allows drafts, a missing state is a refusal, and the refusals write nothing. The licence side is the REAL pure policy behind the neutral seam (no mock of the rule). LOCAL EVIDENCE only.
/// </summary>
public class OfflineDraftLicenceDatabaseTests : CommercialTestBase
{
    private OfflineDraftService Offline(IDraftWriteLicence? gate = null) => new(Rbac, Resolver, TestRegistry(), gate);

    /// <summary>The real pure licence policy over a fixed state (no mock of the rule itself).</summary>
    private sealed class PolicyGate(LicenceSnapshot? state, UsageSnapshot? usage) : IDraftWriteLicence
    {
        public bool IsDraftWriteAllowed() => LicenceEnforcementPolicy.Decide(state, usage, new EnforcementRequest(LicensedOperation.DraftCreateOrEdit)).Allowed;
    }
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 0, 0, 0, TimeSpan.Zero);
    private static readonly UsageSnapshot Low = new(1, 1, 1, 1, 0);
    private static PolicyGate ReadOnlyGate() => new(LicenceStateDerivation.Trial("license_absent", Low, Now) with { Capability = Capability.ReadOnly }, Low);

    /// <summary>"schema.table=count" for every base table of the company database (exact counts, one statement).</summary>
    private async Task<string> Snapshot() => await Sql<string>(
        "SELECT string_agg(table_schema || '.' || table_name || '=' || (xpath('/row/c/text()', query_to_xml(format('select count(*) as c from %I.%I', table_schema, table_name), false, true, '')))[1]::text, ',' ORDER BY table_schema, table_name) " +
        "FROM information_schema.tables WHERE table_schema NOT IN ('pg_catalog', 'information_schema') AND table_type = 'BASE TABLE'");

    private async Task<(Guid Branch, Guid Party, Guid Item, Guid Unit)> Fixture()
    {
        await Prepare();
        var branch = await NewBranchId("OB1"); var party = await NewCustomerId("OC1"); var (item, unit) = await NewItemAndUnit("OI1");
        return (branch, party, item, unit);
    }

    [PostgresFact]
    public async Task Licence_read_only_refuses_the_dry_run_of_a_new_draft_and_an_edit_keeps_reads_and_existing_drafts_and_writes_nothing()
    {
        var (b, p, i, u) = await Fixture();
        var existing = await NewDraft(b, p, i, u, "off-key-ro-existing");
        var before = await Snapshot();
        var svc = Offline(ReadOnlyGate());
        var create = await svc.ValidateAsync(Admin.Id, Company.Id, new OfflineDraftRequest(Doc(b, p, i, u, "off-key-ro-new-0001")));
        Assert.False(create.Accepted); Assert.Equal(OfflineDraftCodes.LicenseReadOnly, create.Code);
        var edit = await svc.ValidateAsync(Admin.Id, Company.Id, new OfflineDraftRequest(Doc(b, p, i, u, "off-key-ro-edit-0001"), existing.Id, existing.Revision));
        Assert.Equal(OfflineDraftCodes.LicenseReadOnly, edit.Code);
        // authorization first: a caller without the permission learns nothing about the licence state
        var (viewer, _) = await Member([PermissionCatalog.Codes.CommercialView], ScopeKind.Company, null);
        Assert.Equal(OfflineDraftCodes.Forbidden, (await svc.ValidateAsync(viewer.Id, Company.Id, new OfflineDraftRequest(Doc(b, p, i, u, "off-key-ro-new-0002")))).Code);
        // read and pull stay available: the eligible types, and the existing draft itself is still stored and readable
        Assert.True((await svc.EligibleTypesAsync(Admin.Id, Company.Id)).IsOk);
        Assert.Equal(existing.Id, Ok(await DocMgmt.GetAsync(Admin.Id, Company.Id, existing.Id)).Id);
        Assert.Equal(before, await Snapshot());   // no document, audit, counter, stock, ledger or trial row from the refusals
    }

    [PostgresFact]
    public async Task Trial_limit_still_allows_drafts_and_a_failing_licence_gate_is_a_refusal()
    {
        var (b, p, i, u) = await Fixture();
        var atLimit = new UsageSnapshot(1, 1, 1, 1, 100);
        var limitState = LicenceStateDerivation.Trial("license_absent", atLimit, Now);
        Assert.Equal(LicenceStateKind.TrialLimitReached, limitState.Kind);
        var allowed = await Offline(new PolicyGate(limitState, atLimit)).ValidateAsync(Admin.Id, Company.Id, new OfflineDraftRequest(Doc(b, p, i, u, "off-key-lim-0001")));
        Assert.True(allowed.Accepted); Assert.Equal(OfflineDraftCodes.Ok, allowed.Code);       // D-577 mode 1: drafts stay allowed at the Trial limit
        var noGate = await Offline().ValidateAsync(Admin.Id, Company.Id, new OfflineDraftRequest(Doc(b, p, i, u, "off-key-lim-0002")));
        Assert.Equal(OfflineDraftCodes.Ok, noGate.Code);                                         // gate not registered (D-569): unchanged behaviour
        var broken = await Offline(new PolicyGate(null, null)).ValidateAsync(Admin.Id, Company.Id, new OfflineDraftRequest(Doc(b, p, i, u, "off-key-lim-0003")));
        Assert.Equal(OfflineDraftCodes.LicenseReadOnly, broken.Code);                            // no state: fail closed
    }
}
