using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CommercialAccounting;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using AER = Hasm.Infrastructure.CompanyDatabase.CompanySchema.AccountingEventRecord;
using AERL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.AccountingEventRecordLine;
using JE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;
using JL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalLine;
using RP = Hasm.Infrastructure.SystemDatabase.SystemSchema.RolePermission;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Phase 3.13 S4d3-5j (D-473, owner decision P1-2 of D-471; no migration): the manual re-creation of a CANCELLED cost of goods sold reclassification journal against real PostgreSQL. The issued lines are REAL (as in <see cref="CogsReclassEffectTests"/>); the facts of the differing C
/// come through the facts seam (the database cannot hold such a mapping before 5k). Each guard has its own mutation test that leaves the state byte-identical; the permission is proved through the authorized entry point; the race proves one journal. Disposable cluster only.
/// </summary>
public class CogsReclassRecreateTests : CogsReclassBase
{
    private async Task<CogsReclassRecreateService> Service(bool clearing = true, Func<CogsReclassFacts, CogsReclassFacts>? change = null) =>
        new(new CompanyAuditedTransactions(Resolver, Audit, Clock), Journal, new Facts(f => f) { Base = await BaseFacts(change) }, new CommercialClearingOptions(clearing));

    private async Task<Guid> Reclass()
    {
        await Issue();
        var (r, _) = await Run();
        Assert.False(r.IsRefused);
        return await Sql<Guid>($"SELECT {JE.Id} FROM {JE.Table} WHERE {JE.SourceKey} = '{KeyOf(F.Doc.Id)}'");
    }

    private async Task<(string, string)> Fingerprint() => (await State(), await Sql<string>($"SELECT COALESCE(md5(string_agg(r::text, ',' ORDER BY r::text)), '-') FROM {JE.Table} r") + await Sql<long>($"SELECT count(*) FROM {CompanySchema.BusinessAudit.Table}"));

    private Task<ConfigResult<CogsReclassRecreateView>> Recreate(CogsReclassRecreateService s, long? expected) => s.RecreateAsync(Admin.Id, Company.Id, F.Doc.Id, expected);

    private async Task<CogsReclassRecreateService> Cancelled()
    {
        var first = await Reclass();
        await CancelJournal(first);
        return await Service();
    }

    private async Task Refused(CogsReclassRecreateService s, long? expected, ConfigStatus status, string code)
    {
        var before = await Fingerprint();
        var r = await Recreate(s, expected);
        Assert.Equal((status, code), (r.Status, r.Code));
        Assert.Equal(before, await Fingerprint());
    }

    [PostgresFact]
    public async Task A_cancelled_reclass_is_recreated_as_attempt_two_with_a_new_draft_journal_the_same_amounts_and_an_audit_event_and_the_commit_check_passes()
    {
        var first = await Reclass();
        var amount = await Sql<decimal>($"SELECT COALESCE(sum({JL.BaseDebit}), 0) FROM {JL.Table} WHERE {JL.Entry} = '{first}'");
        await CancelJournal(first);
        var r = await Recreate(await Service(), 1);
        Assert.True(r.IsOk, r.Code);
        Assert.Equal((F.Doc.Id, 2, first), (r.Value!.DocumentId, r.Value.Attempt, r.Value.PreviousJournalEntryId));
        Assert.NotEqual(first, r.Value.JournalEntryId);
        Assert.Equal((short)1, await Sql<short>($"SELECT {JE.Status} FROM {JE.Table} WHERE {JE.Id} = '{r.Value.JournalEntryId}'"));
        Assert.Equal(KeyOf(F.Doc.Id), await Sql<string>($"SELECT {JE.SourceKey} FROM {JE.Table} WHERE {JE.Id} = '{r.Value.JournalEntryId}'"));
        Assert.Equal(amount, await Sql<decimal>($"SELECT COALESCE(sum({JL.BaseDebit}), 0) FROM {JL.Table} WHERE {JL.Entry} = '{r.Value.JournalEntryId}' AND {JL.Account} = '{C}'"));
        Assert.Equal((2L, 4L), (await Headers(), await Lines()));
        Assert.Equal(r.Value.JournalEntryId, await Sql<Guid>($"SELECT {AER.JournalEntryId} FROM {AER.Table} WHERE {AER.Attempt} = 2"));
        Assert.Equal(amount, await Sql<decimal>($"SELECT sum({AERL.KAmount} + {AERL.OtherAmount}) FROM {AERL.Table} WHERE {AERL.Attempt} = 2"));
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {CompanySchema.BusinessAudit.Table} WHERE {CompanySchema.BusinessAudit.EventType} = {CommercialAccountingAuditEvents.CogsReclassRecreated}"));
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {JE.Table} WHERE {JE.SourceKey} = '{KeyOf(F.Doc.Id)}' AND {JE.Status} <> 6"));        // exactly one live journal under the key
    }

    [PostgresFact]
    public async Task A_second_call_is_idempotent_stale_with_the_old_attempt_and_refused_with_the_new_one_and_never_creates_a_second_journal()
    {
        var s = await Cancelled();
        Assert.True((await Recreate(s, 1)).IsOk);
        var before = await Fingerprint();
        var again = await Recreate(s, 1);
        Assert.Equal((ConfigStatus.PreconditionFailed, "stale_attempt", 2L), (again.Status, again.Code, again.CurrentRevision));
        var next = await Recreate(s, 2);
        Assert.Equal((ConfigStatus.Conflict, "reclass_not_cancelled"), (next.Status, next.Code));
        Assert.Equal(before, await Fingerprint());
    }

    [PostgresFact]
    public async Task A_recreated_reclass_can_be_cancelled_and_recreated_again_as_attempt_three()
    {
        var s = await Cancelled();
        var second = (await Recreate(s, 1)).Value!.JournalEntryId;
        await CancelJournal(second);
        var third = await Recreate(s, 2);
        Assert.True(third.IsOk, third.Code);
        Assert.Equal((3, 3L), (third.Value!.Attempt, await Headers()));
    }

    [PostgresFact]
    public async Task Every_guard_refuses_and_leaves_the_state_unchanged()
    {
        var first = await Reclass();
        var live = await Service();
        await Refused(live, null, ConfigStatus.PreconditionRequired, "if_match_required");
        await Refused(live, 1, ConfigStatus.Conflict, "reclass_not_cancelled");                                                                // a Draft reclass needs no re-creation
        await Refused(live, 7, ConfigStatus.PreconditionFailed, "stale_attempt");
        await CancelJournal(first);
        await Refused(await Service(clearing: false), 1, ConfigStatus.Conflict, "clearing_not_enabled");                                        // fail closed (production)
        var other = await Recreate(live, 1);                                                                                                   // sanity: the same call succeeds when no guard fires
        Assert.True(other.IsOk);
        var missing = await Service().Result.RecreateAsync(Admin.Id, Company.Id, Guid.NewGuid(), 1);
        Assert.Equal((ConfigStatus.NotFound, "document_not_found"), (missing.Status, missing.Code));
    }

    [PostgresFact]
    public async Task The_checks_of_the_original_reclass_are_rerun_an_issue_journal_cancelled_since_refuses_the_recreation()
    {
        var first = await Reclass();
        await CancelJournal(first);
        var s = await Service(change: f => f with { Lines = [.. f.Lines.Select(l => l with { IssueJournalCancelledOrReversed = true })] });
        var before = await Fingerprint();
        var r = await Recreate(s, 1);
        Assert.True(r.Status == ConfigStatus.Conflict && r.Code is not null, r.Code);
        Assert.Equal(before, await Fingerprint());
    }

    [PostgresFact]
    public async Task A_reversed_reclass_is_never_recreated()
    {
        var first = await Reclass();
        await PostJournal(F.Stock.JournalEntryId!.Value);
        await ReverseJournal(first);
        await Refused(await Service(), 1, ConfigStatus.Conflict, "reclass_reversed");
    }

    [PostgresFact]
    public async Task A_document_without_a_reclass_record_has_nothing_to_recreate()
    {
        await Issue();
        await Refused(await Service(), 1, ConfigStatus.Conflict, "no_reclass_record");
    }

    [PostgresFact]
    public async Task Two_concurrent_recreations_create_exactly_one_journal_and_never_deadlock()
    {
        var s = await Cancelled();
        var go = new TaskCompletionSource();
        var calls = Enumerable.Range(0, 2).Select(_ => Task.Run(async () => { await go.Task; return await Recreate(s, 1); })).ToArray();
        go.SetResult();
        var done = await Task.WhenAny(Task.WhenAll(calls), Task.Delay(TimeSpan.FromSeconds(60)));
        Assert.True(done == Task.WhenAll(calls) || calls.All(c => c.IsCompleted), "no result within 60 seconds");
        var results = await Task.WhenAll(calls);
        Assert.Equal(1, results.Count(r => r.IsOk));
        Assert.Equal((ConfigStatus.PreconditionFailed, "stale_attempt"), results.Where(r => !r.IsOk).Select(r => (r.Status, r.Code)).Single());
        Assert.Equal((2L, 1L), (await Headers(), await Sql<long>($"SELECT count(*) FROM {JE.Table} WHERE {JE.SourceKey} = '{KeyOf(F.Doc.Id)}' AND {JE.Status} <> 6")));
    }

    [PostgresFact]
    public async Task The_recreated_journal_is_posted_through_the_ordinary_workflow_and_its_posting_guard_still_refuses_when_the_issue_journal_is_not_posted()
    {
        var s = await Cancelled();
        var second = (await Recreate(s, 1)).Value!.JournalEntryId;
        var poster = (await Member([PermissionCatalog.Codes.JournalView, PermissionCatalog.Codes.JournalPost], ScopeKind.Company, null)).User;
        var d = (await Journal.GetAsync(Company.Id, second))!.Header;
        var submitted = Ok(await Journal.SubmitAsync(Admin.Id, Company.Id, second, d.Revision));
        var refused = await Journal.PostAsync(poster.Id, Company.Id, second, submitted.Header.Revision, false);
        Assert.Equal((ConfigStatus.Conflict, CogsReclassProtectionCodes.IssueJournalNotPosted), (refused.Status, refused.Code));       // the issue journal is still a Draft
        await PostJournal(F.Stock.JournalEntryId!.Value);
        var ok = await Journal.PostAsync(poster.Id, Company.Id, second, submitted.Header.Revision, false);
        Assert.True(ok.IsOk, ok.Code);
    }

    [PostgresFact]
    public async Task Only_the_independent_recreate_permission_authorizes_the_operation_not_the_administrator_and_not_the_neighbouring_codes()
    {
        var s = await Cancelled();
        var mgmt = new CogsReclassRecreateManagementService(Rbac, s);
        var before = await Fingerprint();
        // the Company Administrator preset does not hold the code
        var admin = await mgmt.RecreateAsync(Admin.Id, Company.Id, F.Doc.Id, 1);
        Assert.Equal((ConfigStatus.Forbidden, "forbidden"), (admin.Status, admin.Code));
        // a role that holds every neighbouring code (privileged codes added directly, as the owner of the system database would) is refused too
        var (neighbour, neighbourRole) = await Member([PermissionCatalog.Codes.JournalView, PermissionCatalog.Codes.JournalPost, PermissionCatalog.Codes.JournalCreate], ScopeKind.Company, null);
        foreach (var c in new[] { PermissionCatalog.Codes.CommercialAccountingView, PermissionCatalog.Codes.CommercialAccountingConfigure, PermissionCatalog.Codes.CommercialAccountingApprove })
            await Exec($"INSERT INTO {RP.Table} ({RP.RoleId}, {RP.Permission}) VALUES (@r, @p)", ("r", neighbourRole), ("p", c));
        Assert.Equal((ConfigStatus.Forbidden, "forbidden"), ((await mgmt.RecreateAsync(neighbour.Id, Company.Id, F.Doc.Id, 1)).Status, "forbidden"));
        Assert.Equal(before, await Fingerprint());
        // a holder of the recreate code (and nothing else) succeeds
        var (holder, holderRole) = await Member([PermissionCatalog.Codes.JournalView], ScopeKind.Company, null);
        await Exec($"INSERT INTO {RP.Table} ({RP.RoleId}, {RP.Permission}) VALUES (@r, @p)", ("r", holderRole), ("p", PermissionCatalog.Codes.CommercialAccountingRecreate));
        var ok = await mgmt.RecreateAsync(holder.Id, Company.Id, F.Doc.Id, 1);
        Assert.True(ok.IsOk, ok.Code);
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {CompanySchema.BusinessAudit.Table} WHERE {CompanySchema.BusinessAudit.EventType} = {CommercialAccountingAuditEvents.CogsReclassRecreated} AND {CompanySchema.BusinessAudit.ActorUserId} = '{holder.Id}'"));
    }
}
