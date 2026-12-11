using System.Net;
using System.Text.Json.Nodes;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Attachments;
using Hasm.Infrastructure.Cash;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CommercialAccounting;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.FlowMode;
using Hasm.Infrastructure.Identity;
using Hasm.Infrastructure.Imports;
using Hasm.Infrastructure.Inbox;
using Hasm.Infrastructure.Inventory;
using Hasm.Infrastructure.SystemDatabase;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Review M-1 of NC S1-S3 (D-576, AC-1/AC-3 "per adapter"): one PostgreSQL test per approval adapter that the journal and stock-document tests do not cover. Each proves, against the source's real services, that
/// (1) an eligible approver is offered the pending item, (2) the creator/submitter (or drafter/requester) is not, even when holding the approve permission, (3) the inbox's refusal code is EXACTLY the decide path's
/// code for the same caller, and (4) the item carries only fields the source shows (no amount where the source has none, the requester hidden where the source hides it). The cash sources additionally prove that
/// nothing is offered and the code is <c>cash_posting_not_enabled</c> while the D-214 gate is closed.
/// </summary>
internal static class NcAdapterTest
{
    internal static InboxService Inbox(AccessService rbac, TimeProvider clock, IApprovalInboxSource source) => new(rbac, [source], [], null, clock);

    internal static async Task<IReadOnlyList<Guid>> Offered(InboxService inbox, Guid user, Guid company) => [.. (await inbox.WaitingForAsync(user, company)).Items.Select(i => i.Id)];

    /// <summary>Grants <paramref name="permissions"/> through a role written directly in the system database (test infrastructure: approve codes no administrator preset may grant).</summary>
    internal static async Task GrantDirect(string systemAdminConnection, AccessService rbac, Guid adminId, Guid companyId, UserRecord user, string roleName, string[] permissions)
    {
        var role = await rbac.CreateRoleAsync(adminId, companyId, roleName, [PermissionCatalog.Codes.ConfigView]);
        Assert.True(role.IsOk, role.Code);
        await using var conn = new NpgsqlConnection(systemAdminConnection);
        await conn.OpenAsync();
        foreach (var code in permissions)
        {
            await using var rp = new NpgsqlCommand($"INSERT INTO {SystemSchema.RolePermission.Table} ({SystemSchema.RolePermission.RoleId}, {SystemSchema.RolePermission.Permission}) VALUES (@r, @p)", conn);
            rp.Parameters.AddWithValue("r", role.Value!.Id); rp.Parameters.AddWithValue("p", code);
            await rp.ExecuteNonQueryAsync();
        }
        var A = SystemSchema.RoleAssignment.Table;
        await using var ins = new NpgsqlCommand(
            $"INSERT INTO {A} ({SystemSchema.RoleAssignment.Id}, {SystemSchema.RoleAssignment.UserId}, {SystemSchema.RoleAssignment.CompanyId}, {SystemSchema.RoleAssignment.RoleId}, {SystemSchema.RoleAssignment.ScopeKind}, {SystemSchema.RoleAssignment.ScopeId}, " +
            $"{SystemSchema.RoleAssignment.ScopeEpoch}, {SystemSchema.RoleAssignment.GrantedAtUtc}, {SystemSchema.RoleAssignment.GrantedBy}) VALUES (@i, @u, @c, @r, 0, NULL, NULL, now(), @g)", conn);
        ins.Parameters.AddWithValue("i", Guid.NewGuid()); ins.Parameters.AddWithValue("u", user.Id); ins.Parameters.AddWithValue("c", companyId); ins.Parameters.AddWithValue("r", role.Value!.Id); ins.Parameters.AddWithValue("g", adminId);
        await ins.ExecuteNonQueryAsync();
    }
}

public class NotificationCenterCommercialTests : CommercialTestBase
{
    [PostgresFact]
    public async Task NC_T_01_commercial_documents_follow_the_independence_rule_and_the_refusal_equals_the_decide_path()
    {
        await Prepare();
        var branch = await NewBranchId("NB"); var party = await NewCustomerId("NC1"); var (item, unit) = await NewItemAndUnit("NCI");
        var approver = await NewApproverUser();
        var (submitter, _) = await Member([PermissionCatalog.Codes.CommercialView, PermissionCatalog.Codes.CommercialSubmit], ScopeKind.Company, null);
        Assert.Equal(AccessService.FiscalApproverStatus.Granted, await Rbac.GrantCommercialApproverUnapprovedAsync(submitter.Login, Company.Id));   // holds approve, yet submitted it
        var d = await NewDraft(branch, party, item, unit, "nc-commercial-01");
        var s = Ok(await Docs.SubmitAsync(submitter.Id, Company.Id, d.Id, d.Revision));
        var inbox = NcAdapterTest.Inbox(Rbac, Clock, new CommercialInboxSource(DocMgmt));

        var item1 = Assert.Single((await inbox.WaitingForAsync(approver.Id, Company.Id)).Items);
        Assert.Equal((InboxSources.Commercial, s.Id, s.DocType, "pending", submitter.Id, s.Revision), (item1.Source, item1.Id, item1.Kind, item1.State, item1.RequestedBy, item1.Revision));
        Assert.Equal((s.Currency, s.TotalGross?.ToString(System.Globalization.CultureInfo.InvariantCulture), (string?)null), (item1.Currency, item1.Amount, item1.Number));   // the list's own gross total; no number before approval
        foreach (var notOffered in new[] { submitter.Id, Admin.Id })
            Assert.DoesNotContain(s.Id, await NcAdapterTest.Offered(inbox, notOffered, Company.Id));
        foreach (var caller in new[] { submitter.Id, Admin.Id })
            Assert.Equal((await DocMgmt.ApproveAsync(caller, Company.Id, s.Id, s.Revision)).Code, await DocMgmt.DecisionRefusalAsync(caller, Company.Id, s.Id));
        Assert.Equal("approver_not_independent", await DocMgmt.DecisionRefusalAsync(submitter.Id, Company.Id, s.Id));
        Assert.Equal("forbidden", await DocMgmt.DecisionRefusalAsync(Admin.Id, Company.Id, s.Id));                       // the administrator preset holds no approve

        Ok(await DocMgmt.ApproveAsync(approver.Id, Company.Id, s.Id, s.Revision));
        Assert.Empty(await NcAdapterTest.Offered(inbox, approver.Id, Company.Id));
        Assert.Equal("approved", Assert.Single((await inbox.MyRequestsAsync(submitter.Id, Company.Id)).Items).State);
    }
}

public class NotificationCenterStocktakeTests : StocktakeTestBase
{
    [PostgresFact]
    public async Task NC_T_01_stocktakes_are_never_offered_to_their_submitter_and_the_refusal_equals_the_decide_path()
    {
        await PrepareStocktake();
        var approver = await TakeApprover();
        var submitter = await TakeApprover();                                                                             // holds approve on the warehouse, yet submits
        var s = await SubmittedTake(submitter);
        var inbox = NcAdapterTest.Inbox(Rbac, Clock, new StocktakeInboxSource(TakeMgmt));

        var i = Assert.Single((await inbox.WaitingForAsync(approver.Id, Company.Id)).Items);
        Assert.Equal((InboxSources.Stocktake, s.Id, "stocktake", submitter.Id, (string?)null, (string?)null), (i.Source, i.Id, i.Kind, i.RequestedBy, i.Amount, i.Currency));
        Assert.Equal(s.CountDate, i.DocumentDate);
        Assert.Empty(await NcAdapterTest.Offered(inbox, submitter.Id, Company.Id));
        Assert.Equal("self_approval_not_allowed", await TakeMgmt.DecisionRefusalAsync(submitter.Id, Company.Id, s.Id));
        Assert.Equal((await TakeMgmt.ApproveAsync(submitter.Id, Company.Id, s.Id, s.Revision)).Code, await TakeMgmt.DecisionRefusalAsync(submitter.Id, Company.Id, s.Id));
        Assert.Null(await TakeMgmt.DecisionRefusalAsync(Admin.Id, Company.Id, s.Id));                                   // the administrator preset holds stocktake approval and did not submit: eligible
        Assert.Contains(s.Id, await NcAdapterTest.Offered(inbox, Admin.Id, Company.Id));

        Ok(await TakeMgmt.RejectAsync(approver.Id, Company.Id, s.Id, s.Revision, "recount aisle 3"));
        Assert.Empty(await NcAdapterTest.Offered(inbox, approver.Id, Company.Id));
        var mine = Assert.Single((await inbox.MyRequestsAsync(submitter.Id, Company.Id)).Items);
        Assert.Equal(("rejected", "recount aisle 3"), (mine.State, mine.Note));
    }
}

public class NotificationCenterCashVoucherTests : CashVoucherPostingTestBase
{
    [PostgresFact]
    public async Task NC_T_01_cash_vouchers_offer_nothing_while_the_gate_is_closed_and_then_follow_the_independence_rule()
    {
        await StartP();
        var mgmt = factory!.Services.GetRequiredService<CashVoucherManagementService>();
        var inbox = NcAdapterTest.Inbox(Rbac, Clock, new CashVoucherInboxSource(mgmt));
        var makerUser = await Holder([.. Clerk, PermissionCatalog.Codes.CashVouchersApprove]);                          // may approve, yet creates and submits
        var maker = await SignIn(makerUser);
        var created = await Post(maker, new { kind = "receipt", cashAccountId = Box, voucherDate = "2026-03-10", idempotencyKey = "nc-voucher-0001", lines = new[] { Line(Sales, 10m) } });
        var id = IdOf(created);
        var rev = Rev(await Act(maker, id, "submit", Rev(created)));
        var approverUser = await Holder(Approvers);
        var approver = await SignIn(approverUser);

        // D-214 gate closed: nothing is offered, and the inbox's code is the decide path's code
        Assert.Empty(await NcAdapterTest.Offered(inbox, approverUser.Id, Company.Id));
        Assert.Equal(CashVoucherPostingCodes.NotEnabled, await mgmt.DecisionRefusalAsync(approverUser.Id, Company.Id, id));
        Assert.Equal((HttpStatusCode.Conflict, CashVoucherPostingCodes.NotEnabled), Refusal(await Approve(approver, id, rev)));

        await OpenGate();
        var i = Assert.Single((await inbox.WaitingForAsync(approverUser.Id, Company.Id)).Items);
        Assert.Equal((InboxSources.CashVoucher, id, "receipt", makerUser.Id, (string?)null), (i.Source, i.Id, i.Kind, i.RequestedBy, i.Number));
        Assert.Equal(10m, decimal.Parse(i.Amount!, System.Globalization.CultureInfo.InvariantCulture));
        Assert.Empty(await NcAdapterTest.Offered(inbox, makerUser.Id, Company.Id));
        Assert.Equal(CashVoucherPostingCodes.ApproverNotIndependent, await mgmt.DecisionRefusalAsync(makerUser.Id, Company.Id, id));
        Assert.Equal((HttpStatusCode.Conflict, CashVoucherPostingCodes.ApproverNotIndependent), Refusal(await Approve(maker, id, rev)));

        Assert.Equal(HttpStatusCode.OK, (await Approve(approver, id, rev)).Status);
        Assert.Empty(await NcAdapterTest.Offered(inbox, approverUser.Id, Company.Id));
        Assert.Equal(CashVoucherPostingCodes.AlreadyApproved, await mgmt.DecisionRefusalAsync(approverUser.Id, Company.Id, id));
        var mine = Assert.Single((await inbox.MyRequestsAsync(makerUser.Id, Company.Id)).Items);
        Assert.Equal("approved", mine.State);
        Assert.NotNull(mine.Number);                                                                                      // the official number, as the voucher's approval shows it
    }
}

public class NotificationCenterCashTransferTests : CashTransferPostingTestBase
{
    [PostgresFact]
    public async Task NC_T_01_cash_transfers_offer_nothing_while_the_gate_is_closed_and_then_follow_the_independence_rule()
    {
        await StartP();
        var mgmt = factory!.Services.GetRequiredService<CashTransferManagementService>();
        var inbox = NcAdapterTest.Inbox(Rbac, Clock, new CashTransferInboxSource(mgmt));
        var makerUser = await Holder([.. Teller, PermissionCatalog.Codes.CashTransfersApprove]);
        var maker = await SignIn(makerUser);
        var created = await PostT(maker, Tb(BoxA, BoxB, "nc-transfer-01", 7m));
        var id = IdOf(created);
        var rev = Rev(await ActT(maker, id, "submit", Rev(created)));
        var approverUser = await Holder(Approvers);
        var approver = await SignIn(approverUser);

        Assert.Empty(await NcAdapterTest.Offered(inbox, approverUser.Id, Company.Id));
        Assert.Equal(CashVoucherPostingCodes.NotEnabled, await mgmt.DecisionRefusalAsync(approverUser.Id, Company.Id, id));
        Assert.Equal((HttpStatusCode.Conflict, CashVoucherPostingCodes.NotEnabled), Refusal(await ApproveT(approver, id, rev)));

        await OpenGate();
        var i = Assert.Single((await inbox.WaitingForAsync(approverUser.Id, Company.Id)).Items);
        Assert.Equal((InboxSources.CashTransfer, id, "transfer", makerUser.Id, (string?)null), (i.Source, i.Id, i.Kind, i.RequestedBy, i.Number));
        Assert.Equal(7m, decimal.Parse(i.Amount!, System.Globalization.CultureInfo.InvariantCulture));
        Assert.Empty(await NcAdapterTest.Offered(inbox, makerUser.Id, Company.Id));
        Assert.Equal(CashTransferPostingCodes.ApproverNotIndependent, await mgmt.DecisionRefusalAsync(makerUser.Id, Company.Id, id));
        Assert.Equal((HttpStatusCode.Conflict, CashTransferPostingCodes.ApproverNotIndependent), Refusal(await ApproveT(maker, id, rev)));
        Assert.Equal("pending", Assert.Single((await inbox.MyRequestsAsync(makerUser.Id, Company.Id)).Items).State);
    }
}

public class NotificationCenterFiscalReopenTests : FiscalAccessTestBase
{
    [PostgresFact]
    public async Task NC_T_01_fiscal_reopen_requests_hide_the_requester_exclude_the_requester_and_a_requester_who_lost_the_right()
    {
        await PrepareCalendar();
        var y = Ok(await FMgmt.CreateYearAsync(Admin.Id, Company.Id, Year("FY2026", 2026)));
        var p = await FinalClosed(y, Admin.Id);
        var (requester, requesterRole) = await Holder(PermissionCatalog.Codes.FiscalReopenRequest, PermissionCatalog.Codes.FiscalReopenView);
        Assert.Equal(AccessService.FiscalApproverStatus.Granted, await Rbac.GrantFiscalApproverUnapprovedAsync(requester.Login, Company.Id));   // also an approver, yet the requester
        var request = Ok(await FMgmt.RequestPeriodReopenAsync(requester.Id, Company.Id, p.Id, p.Revision, new ReasonInput(Why)));
        var approver = await NewApprover();
        var inbox = NcAdapterTest.Inbox(Rbac, Clock, new FiscalReopenInboxSource(FMgmt));

        var i = Assert.Single((await inbox.WaitingForAsync(approver.Id, Company.Id)).Items);
        Assert.Equal((InboxSources.FiscalReopen, request.Id, "period", (Guid?)null, (string?)null), (i.Source, i.Id, i.Kind, i.RequestedBy, i.Amount));   // the source list exposes no user id
        Assert.Empty(await NcAdapterTest.Offered(inbox, requester.Id, Company.Id));
        Assert.Equal("self_approval_forbidden", await FMgmt.DecisionRefusalAsync(requester.Id, Company.Id, request.Id));
        Assert.Equal((await FMgmt.ApproveRequestAsync(requester.Id, Company.Id, request.Id, request.Revision)).Code, await FMgmt.DecisionRefusalAsync(requester.Id, Company.Id, request.Id));
        Assert.Equal((await FMgmt.ApproveRequestAsync(Admin.Id, Company.Id, request.Id, request.Revision)).Code, await FMgmt.DecisionRefusalAsync(Admin.Id, Company.Id, request.Id));

        // the requester loses the right to request: the decide path refuses the approval, so the inbox no longer offers it
        await Exec($"UPDATE {SystemSchema.RoleAssignment.Table} SET {SystemSchema.RoleAssignment.RevokedAtUtc} = now() WHERE {SystemSchema.RoleAssignment.UserId} = @u AND {SystemSchema.RoleAssignment.RoleId} = @r", ("u", requester.Id), ("r", requesterRole));
        Assert.Empty(await NcAdapterTest.Offered(inbox, approver.Id, Company.Id));
        Assert.Equal("request_requester_not_authorized", await FMgmt.DecisionRefusalAsync(approver.Id, Company.Id, request.Id));
        Assert.Equal("request_requester_not_authorized", (await FMgmt.ApproveRequestAsync(approver.Id, Company.Id, request.Id, request.Revision)).Code);
    }
}

public class NotificationCenterImportTests : ImportTestBase
{
    private static readonly JsonObject Map = JsonNode.Parse("""{"fields":{"code":{"column":0},"name":{"column":1}}}""")!.AsObject();

    [PostgresFact]
    public async Task NC_T_01_import_batches_follow_the_creator_submitter_rule_and_the_refusal_equals_the_decide_path()
    {
        await PrepareImports(adapters: [new CostCenterTestAdapter()]);
        var (submitter, _) = await Member([PermissionCatalog.Codes.ImportsView, PermissionCatalog.Codes.ImportsUpload, PermissionCatalog.Codes.ImportsSubmit, PermissionCatalog.Codes.AccountsCreate, PermissionCatalog.Codes.AccountsView], ScopeKind.Company, null);
        Assert.Equal(AccessService.FiscalApproverStatus.Granted, await Rbac.GrantImportApproverUnapprovedAsync(submitter.Login, Company.Id));
        var u = Ok(await Imports.UploadAsync(submitter.Id, Company.Id, "ccenters", "cc.csv", Bytes("code,name\nCC1,One\nCC2,Two\n"), null));
        var st = Ok(await Imports.StageAsync(submitter.Id, Company.Id, u.Id, u.Revision, new StageInput(0, 1, null, null)));
        var m = Ok(await Imports.SetMappingAsync(submitter.Id, Company.Id, st.Id, st.Revision, Map));
        var v = Ok(await Imports.DryRunAsync(submitter.Id, Company.Id, m.Id, m.Revision));
        var sub = Ok(await IMg.SubmitAsync(submitter.Id, Company.Id, v.Id, v.Revision));
        var (approver, _) = await Member([PermissionCatalog.Codes.AccountsView], ScopeKind.Company, null);
        Assert.Equal(AccessService.FiscalApproverStatus.Granted, await Rbac.GrantImportApproverUnapprovedAsync(approver.Login, Company.Id));
        var inbox = NcAdapterTest.Inbox(Rbac, Clock, new ImportInboxSource(IMg));

        var i = Assert.Single((await inbox.WaitingForAsync(approver.Id, Company.Id)).Items);
        Assert.Equal((InboxSources.Import, sub.Id, "ccenters", submitter.Id, (string?)null, sub.Revision), (i.Source, i.Id, i.Kind, i.RequestedBy, i.Amount, i.Revision));
        Assert.Empty(await NcAdapterTest.Offered(inbox, submitter.Id, Company.Id));
        Assert.Equal("separation_of_duties", await IMg.DecisionRefusalAsync(submitter.Id, Company.Id, sub.Id));
        Assert.Equal((await IMg.DecideAsync(submitter.Id, Company.Id, sub.Id, sub.Revision, true, null)).Code, await IMg.DecisionRefusalAsync(submitter.Id, Company.Id, sub.Id));
        Assert.Equal((await IMg.DecideAsync(Admin.Id, Company.Id, sub.Id, sub.Revision, true, null)).Code, await IMg.DecisionRefusalAsync(Admin.Id, Company.Id, sub.Id));

        Ok(await IMg.DecideAsync(approver.Id, Company.Id, sub.Id, sub.Revision, false, "wrong file"));
        Assert.Empty(await NcAdapterTest.Offered(inbox, approver.Id, Company.Id));
        Assert.Equal("batch_not_submitted", await IMg.DecisionRefusalAsync(approver.Id, Company.Id, sub.Id));
        var mine = Assert.Single((await inbox.MyRequestsAsync(submitter.Id, Company.Id)).Items);
        Assert.Equal(("rejected", "wrong file"), (mine.State, mine.Note));
    }
}

public class NotificationCenterFlowModeTests : FlowModeTestBase
{
    [PostgresFact]
    public async Task NC_T_01_flow_mode_drafts_follow_the_independence_rule_and_the_refusal_equals_the_decide_path()
    {
        await PrepareFlowMode();
        var maker = await FHolder([PermissionCatalog.Codes.FlowModeView, PermissionCatalog.Codes.FlowModeConfigure, PermissionCatalog.Codes.FlowModeApprove], ScopeKind.Company, null);
        var approver = await FHolder([PermissionCatalog.Codes.FlowModeView, PermissionCatalog.Codes.FlowModeApprove], ScopeKind.Company, null);
        var d = V(await PolicyMgmt.CreateDraftAsync(maker.Id, Company.Id, new FlowModeDraftInput(Sales, true, false, "reason", null)));
        var s = V(await PolicyMgmt.SubmitAsync(maker.Id, Company.Id, d.Id, d.Revision));
        var inbox = NcAdapterTest.Inbox(Rbac, Clock, new FlowModeInboxSource(PolicyMgmt));

        var i = Assert.Single((await inbox.WaitingForAsync(approver.Id, Company.Id)).Items);
        Assert.Equal((InboxSources.FlowMode, s.Id, Sales, maker.Id, (string?)null), (i.Source, i.Id, i.Kind, i.RequestedBy, i.Amount));
        Assert.Empty(await NcAdapterTest.Offered(inbox, maker.Id, Company.Id));
        Assert.Equal("approver_not_independent", await PolicyMgmt.DecisionRefusalAsync(maker.Id, Company.Id, s.Id));
        Assert.Equal((await PolicyMgmt.ApproveAsync(maker.Id, Company.Id, s.Id, s.Revision)).Code, await PolicyMgmt.DecisionRefusalAsync(maker.Id, Company.Id, s.Id));
        Assert.Equal((await PolicyMgmt.ApproveAsync(Admin.Id, Company.Id, s.Id, s.Revision)).Code, await PolicyMgmt.DecisionRefusalAsync(Admin.Id, Company.Id, s.Id));

        V(await PolicyMgmt.ApproveAsync(approver.Id, Company.Id, s.Id, s.Revision));
        Assert.Empty(await NcAdapterTest.Offered(inbox, approver.Id, Company.Id));
        Assert.Equal("approved", Assert.Single((await inbox.MyRequestsAsync(maker.Id, Company.Id)).Items).State);
    }
}

public class NotificationCenterCommercialAccountingTests : CommercialAccountingTestBase
{
    private int people;

    private async Task<UserRecord> Holder(params string[] permissions)
    {
        var user = await NewUser($"ncca{Interlocked.Increment(ref people)}");
        Assert.True((await Rbac.GrantMembershipAsync(Admin.Id, Company.Id, user.Login)).IsOk);
        await NcAdapterTest.GrantDirect(Options.BuildSystemConnectionString(admin: true), Rbac, Admin.Id, Company.Id, user, $"ncca-role-{people}", permissions);
        return user;
    }

    [PostgresFact]
    public async Task NC_T_01_commercial_accounting_drafts_follow_the_independence_rule_and_the_refusal_equals_the_decide_path()
    {
        await PrepareCa();
        var maker = await Holder(PermissionCatalog.Codes.CommercialAccountingView, PermissionCatalog.Codes.CommercialAccountingConfigure, PermissionCatalog.Codes.CommercialAccountingApprove);
        var approver = await Holder(PermissionCatalog.Codes.CommercialAccountingView, PermissionCatalog.Codes.CommercialAccountingApprove);
        var d = V(await Mgmt.CreateDraftAsync(maker.Id, Company.Id, Input(Line())));
        var s = V(await Mgmt.SubmitAsync(maker.Id, Company.Id, d.Id, d.Revision));
        var inbox = NcAdapterTest.Inbox(Rbac, Clock, new CommercialAccountingInboxSource(Mgmt));

        var i = Assert.Single((await inbox.WaitingForAsync(approver.Id, Company.Id)).Items);
        Assert.Equal((InboxSources.CommercialAccounting, s.Id, "mapping", maker.Id, (string?)null), (i.Source, i.Id, i.Kind, i.RequestedBy, i.Amount));
        Assert.Empty(await NcAdapterTest.Offered(inbox, maker.Id, Company.Id));
        Assert.Equal("approver_not_independent", await Mgmt.DecisionRefusalAsync(maker.Id, Company.Id, s.Id));
        Assert.Equal((await Mgmt.ApproveAsync(maker.Id, Company.Id, s.Id, s.Revision)).Code, await Mgmt.DecisionRefusalAsync(maker.Id, Company.Id, s.Id));
        Assert.Equal((await Mgmt.ApproveAsync(Admin.Id, Company.Id, s.Id, s.Revision)).Code, await Mgmt.DecisionRefusalAsync(Admin.Id, Company.Id, s.Id));

        V(await Mgmt.RejectAsync(approver.Id, Company.Id, s.Id, s.Revision, "wrong revenue account"));
        Assert.Empty(await NcAdapterTest.Offered(inbox, approver.Id, Company.Id));
        var mine = Assert.Single((await inbox.MyRequestsAsync(maker.Id, Company.Id)).Items);
        Assert.Equal(("rejected", "wrong revenue account"), (mine.State, mine.Note));
    }
}

public class NotificationCenterRetentionTests : InventoryTestBase
{
    [PostgresFact]
    public async Task NC_T_01_retention_policy_drafts_are_never_offered_to_their_drafter_and_the_refusal_equals_the_decide_path()
    {
        await PrepareInventory();
        var store = new AttachmentRetentionService(Resolver, new CompanyAuditedTransactions(Resolver, Audit, Clock), Clock);
        var mgmt = new AttachmentRetentionManagementService(Rbac, store);
        var (drafter, _) = await Member([PermissionCatalog.Codes.RetentionView, PermissionCatalog.Codes.RetentionConfigure], ScopeKind.Company, null);
        Assert.Equal(AccessService.FiscalApproverStatus.Granted, await Rbac.GrantRetentionApproverUnapprovedAsync(drafter.Login, Company.Id));   // may approve, yet drafted it
        var (approver, _) = await Member([PermissionCatalog.Codes.RetentionView], ScopeKind.Company, null);
        Assert.Equal(AccessService.FiscalApproverStatus.Granted, await Rbac.GrantRetentionApproverUnapprovedAsync(approver.Login, Company.Id));
        var today = DateOnly.FromDateTime(Clock.GetUtcNow().UtcDateTime);
        var draft = Ok(await mgmt.DraftPolicyAsync(drafter.Id, Company.Id, new RetentionPolicyInput(today, "nc", [new RetentionRule("*", 0, 60, false)])));
        var inbox = NcAdapterTest.Inbox(Rbac, Clock, new RetentionPolicyInboxSource(mgmt));

        var i = Assert.Single((await inbox.WaitingForAsync(approver.Id, Company.Id)).Items);
        Assert.Equal((InboxSources.RetentionPolicy, draft.Id, InboxSources.RetentionPolicy, drafter.Id, (string?)null), (i.Source, i.Id, i.Kind, i.RequestedBy, i.Amount));
        Assert.Equal(today.ToString("yyyy-MM-dd"), i.DocumentDate);                                                          // the effective date, as the source lists it
        Assert.Empty(await NcAdapterTest.Offered(inbox, drafter.Id, Company.Id));
        Assert.Equal("approver_must_differ", await mgmt.DecisionRefusalAsync(drafter.Id, Company.Id, draft.Id));
        Assert.Equal((await mgmt.ApprovePolicyAsync(drafter.Id, Company.Id, draft.Id, draft.Revision, null)).Code, await mgmt.DecisionRefusalAsync(drafter.Id, Company.Id, draft.Id));
        Assert.Equal((await mgmt.ApprovePolicyAsync(Admin.Id, Company.Id, draft.Id, draft.Revision, null)).Code, await mgmt.DecisionRefusalAsync(Admin.Id, Company.Id, draft.Id));

        Ok(await mgmt.ApprovePolicyAsync(approver.Id, Company.Id, draft.Id, draft.Revision, null));
        Assert.Empty(await NcAdapterTest.Offered(inbox, approver.Id, Company.Id));
        Assert.Equal("not_a_draft", await mgmt.DecisionRefusalAsync(approver.Id, Company.Id, draft.Id));
        Assert.Equal("approved", Assert.Single((await inbox.MyRequestsAsync(drafter.Id, Company.Id)).Items).State);
    }
}
