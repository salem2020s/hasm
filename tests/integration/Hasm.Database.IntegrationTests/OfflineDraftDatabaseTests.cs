using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.OfflineDrafts;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// LB-3 S5: backend invariants of the offline-draft dry run against real PostgreSQL. The dry run persists NOTHING (every table of the company database has the same row count before and after), replays are answered from the
/// existing idempotency of the online path, and company/user isolation holds. LOCAL EVIDENCE only; the licence-expired rule is a unit-tested pure function (not wired).
/// </summary>
public class OfflineDraftDatabaseTests : CommercialTestBase
{
    private OfflineDraftService Offline() => new(Rbac, Resolver, TestRegistry());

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
    public async Task Dry_run_writes_no_row_anywhere_for_every_verdict()
    {
        var (b, p, i, u) = await Fixture();
        var svc = Offline();
        var existing = await NewDraft(b, p, i, u, "off-key-existing");
        var before = await Snapshot();

        var ok = await svc.ValidateAsync(Admin.Id, Company.Id, new OfflineDraftRequest(Doc(b, p, i, u, "off-key-new-0001")));
        Assert.True(ok.Accepted); Assert.Equal(OfflineDraftCodes.Ok, ok.Code);
        var again = await svc.ValidateAsync(Admin.Id, Company.Id, new OfflineDraftRequest(Doc(b, p, i, u, "off-key-existing")));
        Assert.Equal(OfflineDraftCodes.KeyExists, again.Code); Assert.Equal(existing.Id, again.ReplayOfDocumentId);
        var stale = await svc.ValidateAsync(Admin.Id, Company.Id, new OfflineDraftRequest(Doc(b, p, i, u, "off-key-edit-0001"), existing.Id, existing.Revision + 5));
        Assert.Equal(OfflineDraftCodes.Conflict, stale.Code); Assert.Equal(existing.Revision, stale.CurrentRevision);
        var fresh = await svc.ValidateAsync(Admin.Id, Company.Id, new OfflineDraftRequest(Doc(b, p, i, u, "off-key-edit-0001"), existing.Id, existing.Revision));
        Assert.Equal(OfflineDraftCodes.Ok, fresh.Code);
        var gone = await svc.ValidateAsync(Admin.Id, Company.Id, new OfflineDraftRequest(Doc(b, p, i, u, "off-key-edit-0001"), Guid.NewGuid(), 1));
        Assert.Equal(OfflineDraftCodes.NotFound, gone.Code);
        var badBranch = await svc.ValidateAsync(Admin.Id, Company.Id, new OfflineDraftRequest(Doc(Guid.NewGuid(), p, i, u, "off-key-bad-0001")));
        Assert.Equal(OfflineDraftCodes.NeedsReview, badBranch.Code);

        Assert.Equal(before, await Snapshot());
    }

    [PostgresFact]
    public async Task An_offline_path_draft_creates_no_ledger_stock_counter_or_trial_row()
    {
        var (b, p, i, u) = await Fixture();
        // the offline path ends in the ordinary online create of a DRAFT; the dry run precedes it
        var input = Doc(b, p, i, u, "off-key-draft-01");
        Assert.Equal(OfflineDraftCodes.Ok, (await Offline().ValidateAsync(Admin.Id, Company.Id, new OfflineDraftRequest(input))).Code);
        Ok(await DocMgmt.CreateAsync(Admin.Id, Company.Id, input));
        var snap = await Snapshot();
        foreach (var line in snap.Split(','))
        {
            var (name, count) = (line.Split('=')[0], line.Split('=')[1]);
            if (name.Contains("migration_journal", StringComparison.Ordinal)) continue;   // schema migration bookkeeping, not a ledger
            if (new[] { "journal", "stock", "counter", "sequence", "trial", "ledger" }.Any(w => name.Contains(w, StringComparison.OrdinalIgnoreCase)))
                Assert.True(count == "0", $"{name} has {count} rows after a draft create");
        }
    }

    [PostgresFact]
    public async Task Replay_with_the_same_key_returns_the_original_and_the_dry_run_agrees()
    {
        var (b, p, i, u) = await Fixture();
        var input = Doc(b, p, i, u, "off-key-replay-1");
        var first = Ok(await DocMgmt.CreateAsync(Admin.Id, Company.Id, input));
        var replay = Ok(await DocMgmt.CreateAsync(Admin.Id, Company.Id, input));
        Assert.True(replay.Replayed); Assert.Equal(first.Id, replay.Id);
        Assert.Equal(1, await DocCount());
        var verdict = await Offline().ValidateAsync(Admin.Id, Company.Id, new OfflineDraftRequest(input));
        Assert.Equal(OfflineDraftCodes.KeyExists, verdict.Code); Assert.Equal(first.Id, verdict.ReplayOfDocumentId);
        Assert.Equal(1, await DocCount());
    }

    [PostgresFact]
    public async Task A_draft_that_left_draft_status_needs_review()
    {
        var (b, p, i, u) = await Fixture();
        var d = await NewDraft(b, p, i, u, "off-key-submit-1");
        var s = Ok(await Docs.SubmitAsync(Admin.Id, Company.Id, d.Id, d.Revision));
        var v = await Offline().ValidateAsync(Admin.Id, Company.Id, new OfflineDraftRequest(Doc(b, p, i, u, "off-key-submit-1"), s.Id, s.Revision));
        Assert.Equal(OfflineDraftCodes.NeedsReview, v.Code);
    }

    [PostgresFact]
    public async Task Eligible_types_equal_the_registered_set_for_a_permitted_caller_and_are_forbidden_otherwise()
    {
        await Fixture();
        var list = Ok(await Offline().EligibleTypesAsync(Admin.Id, Company.Id));
        Assert.Equal([.. TestRegistry().Types.Order(StringComparer.Ordinal)], list.Select(t => t.DocType));
        var (viewer, _) = await Member([PermissionCatalog.Codes.CommercialView], ScopeKind.Company, null);
        Assert.True((await Offline().EligibleTypesAsync(viewer.Id, Company.Id)).IsOk);
        var outsider = await NewUser("offline-outsider");
        var denied = await Offline().EligibleTypesAsync(outsider.Id, Company.Id);
        Assert.False(denied.IsOk); Assert.Equal(OfflineDraftCodes.Forbidden, denied.Code);
    }

    [PostgresFact]
    public async Task Cross_user_and_cross_company_isolation()
    {
        var (b, p, i, u) = await Fixture();
        var svc = Offline();
        var doc = await NewDraft(b, p, i, u, "off-key-owner-01");
        // a user holding only view (no create/update) is forbidden and learns nothing about the key or the document
        var (viewer, _) = await Member([PermissionCatalog.Codes.CommercialView], ScopeKind.Company, null);
        var asViewerNew = await svc.ValidateAsync(viewer.Id, Company.Id, new OfflineDraftRequest(Doc(b, p, i, u, "off-key-owner-01")));
        Assert.Equal(OfflineDraftCodes.Forbidden, asViewerNew.Code); Assert.Null(asViewerNew.ReplayOfDocumentId);
        var asViewerEdit = await svc.ValidateAsync(viewer.Id, Company.Id, new OfflineDraftRequest(Doc(b, p, i, u, "off-key-owner-02"), doc.Id, doc.Revision + 9));
        Assert.Equal(OfflineDraftCodes.Forbidden, asViewerEdit.Code); Assert.Null(asViewerEdit.CurrentRevision);
        // another creator with the permission: the same key is NOT theirs (keys are per creator)
        var (writer, _) = await Member([PermissionCatalog.Codes.CommercialCreate], ScopeKind.Company, null);
        var asWriter = await svc.ValidateAsync(writer.Id, Company.Id, new OfflineDraftRequest(Doc(b, p, i, u, "off-key-owner-01")));
        Assert.Equal(OfflineDraftCodes.Ok, asWriter.Code); Assert.Null(asWriter.ReplayOfDocumentId);
        // an administrator of company A holds nothing in another real company
        var other = await ReadyCompany();
        var crossCompany = await svc.ValidateAsync(Admin.Id, other.Id, new OfflineDraftRequest(Doc(b, p, i, u, "off-key-cross-01")));
        Assert.Equal(OfflineDraftCodes.Forbidden, crossCompany.Code);
        var crossEligible = await svc.EligibleTypesAsync(Admin.Id, other.Id);
        Assert.False(crossEligible.IsOk);
    }
}
