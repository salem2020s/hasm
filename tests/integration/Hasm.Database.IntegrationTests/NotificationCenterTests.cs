using System.Net;
using System.Text.Json;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Identity;
using Hasm.Infrastructure.Inbox;
using Hasm.Infrastructure.Ledger;
using Br = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Branch;
using Cc = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CompanyCurrency;
using Mp = Hasm.Infrastructure.SystemDatabase.SystemSchema.MfaPolicy;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Notification Center (D-576, docs/PHASE-NOTIFICATION-CENTER.md) slices S1-S3 over the REAL API on the disposable cluster: the approval inbox follows the source's own eligibility (permission, separation of duties,
/// stage role), my requests, the ETag summary with its 304 path, the per-user per-company preferences, company isolation and the cross-company counts, decisions only through the source's route, and the document
/// activity with the source's own refusals. Test ids NC-T-01 .. NC-T-13 of the plan (NC-T-11 belongs to S4 / Phase 4.1 S5 and is not here).
/// </summary>
public class NotificationCenterTests : JournalTestBase
{
    private const string Inbox = "/api/v1/company/inbox";

    /// <summary>The fields an inbox item may carry (NC-T-05): exactly these, never more (FR-NC-2).</summary>
    private static readonly string[] ItemFields = ["amount", "atUtc", "branchId", "currency", "documentDate", "id", "kind", "link", "note", "number", "requestedBy", "revision", "source", "stage", "state"];

    private async Task PrepareLedger(int requiredApprovals = 1)
    {
        await StartApi();
        BuildChartFacade();
        BuildJournalFacade();
        Ok(await Svc.PutSettingsAsync(Admin.Id, Company.Id, 0, new SettingsInput("en", "yyyy-MM-dd", "latin", "UTC")));
        await InCompany(Company.PhysicalDatabaseName, $"INSERT INTO {Cc.Table} ({Cc.Code}, {Cc.IsBase}, {Cc.Enabled}, {Cc.Revision}, {Cc.UpdatedAtUtc}) VALUES ('JOD', true, true, 1, now())");
        Year = Ok(await Cal.CreateYearAsync(Admin.Id, Company.Id, new FiscalYearInput("FY2026", new DateOnly(2026, 1, 1), "monthly")));
        Cash = await NewAccount("1101", "asset");
        Sales = await NewAccount("4101", "revenue");
        Main = await MainBranch();
        B2 = Guid.NewGuid();
        await Sql($"INSERT INTO {Br.Table} ({Br.Id}, {Br.Code}, {Br.NameEn}, {Br.IsActive}, {Br.IsMain}, {Br.ActivationEpoch}, {Br.Revision}, {Br.CreatedAtUtc}, {Br.UpdatedAtUtc}) VALUES ('{B2}', 'B2', 'Second', true, false, 1, 1, now(), now())");
        if (requiredApprovals > 0) Ok(await Policies.CreateAsync(Admin.Id, Company.Id, new ApprovalPolicyInput(DocumentTypes.JournalEntry, "any", null, 0m, requiredApprovals, "سياسة", "Policy")));
    }

    private static readonly string[] MakerCodes = [PermissionCatalog.Codes.JournalView, PermissionCatalog.Codes.JournalCreate, PermissionCatalog.Codes.JournalSubmit];
    private static readonly string[] CheckerCodes = [PermissionCatalog.Codes.JournalView, PermissionCatalog.Codes.JournalApprove];

    private UserRecord? delegate_;
    private int approvers;

    /// <summary>
    /// A user holding <paramref name="codes"/> through a role created and assigned by a delegate who holds journal approval (offline grant) and may manage roles: the only way a role with the approve permission
    /// comes to exist inside a company (the administrator preset cannot grant what it does not hold). <paramref name="existing"/> adds the role to an existing member instead.
    /// </summary>
    private async Task<UserRecord> Approver(string[] codes, ScopeKind scope = ScopeKind.Company, Guid? scopeId = null, UserRecord? existing = null)
    {
        if (delegate_ is null)
        {
            (delegate_, _) = await Holder(PermissionCatalog.Codes.RolesView, PermissionCatalog.Codes.RolesCreate, PermissionCatalog.Codes.AssignmentsView, PermissionCatalog.Codes.AssignmentsCreate, PermissionCatalog.Codes.JournalView);
            Assert.Equal(AccessService.FiscalApproverStatus.Granted, await Rbac.GrantJournalApproverUnapprovedAsync(delegate_.Login, Company.Id));
        }
        var user = existing;
        if (user is null)
        {
            user = await NewUser($"ncappr{Interlocked.Increment(ref approvers)}");
            Assert.True((await Rbac.GrantMembershipAsync(Admin.Id, Company.Id, user.Login)).IsOk);
        }
        var role = await Rbac.CreateRoleAsync(delegate_.Id, Company.Id, $"nc-approvers-{Interlocked.Increment(ref approvers)}", codes);
        Assert.True(role.IsOk, role.Code);
        var assigned = await Rbac.AssignRoleAsync(delegate_.Id, Company.Id, user.Id, role.Value!.Id, scope, scopeId);
        Assert.True(assigned.IsOk, assigned.Code);
        return user;
    }

    private async Task<JournalEntryView> SubmittedBy(UserRecord maker, Guid? branch = null, decimal amount = 100m)
    {
        var d = Ok(await JMg.CreateAsync(maker.Id, Company.Id, new JournalInput(DateOnly.Parse("2026-03-10"), "nc entry", branch ?? Main, [Dr(Cash.Id, amount), Cr(Sales.Id, amount)], null)));
        return Ok(await JMg.SubmitAsync(maker.Id, Company.Id, d.Header.Id, d.Header.Revision));
    }

    private async Task<ApiResponse> Get(string path, string cookie, string? ifNoneMatch = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Add("X-Hasm-Request", "1");
        request.Headers.Add("Cookie", $"{CookieName}={cookie}");
        if (ifNoneMatch is not null) request.Headers.TryAddWithoutValidation("If-None-Match", ifNoneMatch);
        using var response = await client.SendAsync(request);
        return new ApiResponse(response.StatusCode, response.Headers, await response.Content.ReadAsStringAsync());
    }

    private static List<JsonElement> Items(ApiResponse r) { Assert.Equal(HttpStatusCode.OK, r.Status); return [.. r.Json.GetProperty("items").EnumerateArray()]; }
    private static IEnumerable<Guid> Ids(ApiResponse r) => Items(r).Select(i => i.GetProperty("id").GetGuid());

    [PostgresFact]
    public async Task NC_T_01_02_05_06_07_the_inbox_offers_a_pending_entry_only_to_an_eligible_approver_and_the_decision_goes_through_the_source_route()
    {
        await PrepareLedger();
        var (maker, _) = await Holder(MakerCodes);
        var checker = await Approver(CheckerCodes);
        var (viewer, _) = await Holder(PermissionCatalog.Codes.JournalView);
        var blindApprover = await Approver([PermissionCatalog.Codes.JournalApprove]);           // may decide by id but may not list: never offered (SR-NC-2)
        var (makerApproverBase, _) = await Holder(MakerCodes);
        var makerApprover = await Approver(CheckerCodes, existing: makerApproverBase);
        var e = await SubmittedBy(maker);
        var own = await SubmittedBy(makerApprover);
        var (makerC, checkerC, viewerC, blindC, selfC) = (await SignIn(maker), await SignIn(checker), await SignIn(viewer), await SignIn(blindApprover), await SignIn(makerApprover));

        // NC-T-01: the approver sees both pending entries; viewers, approvers without view and the maker see none of them as decidable
        var forChecker = await Get(Inbox, checkerC);
        Assert.Equal(new[] { e.Header.Id, own.Header.Id }.Order(), Ids(forChecker).Order());
        Assert.Empty(forChecker.Json.GetProperty("unavailable").EnumerateArray());
        Assert.Empty(Ids(await Get(Inbox, viewerC)));
        Assert.Empty(Ids(await Get(Inbox, blindC)));
        Assert.Empty(Ids(await Get(Inbox, makerC)));
        // NC-T-02: a maker who also holds approve is offered the OTHER entry, never their own (the source's SoD rule)
        Assert.Equal([e.Header.Id], Ids(await Get(Inbox, selfC)));
        Assert.Equal("separation_of_duties", await JMg.DecisionRefusalAsync(makerApprover.Id, Company.Id, own.Header.Id));

        // NC-T-05: the item carries exactly the agreed fields and the values of the source list
        var item = Items(forChecker).Single(i => i.GetProperty("id").GetGuid() == e.Header.Id);
        Assert.Equal(ItemFields, item.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.Equal(("journal", "pending", "normal", "JOD"), (item.GetProperty("source").GetString(), item.GetProperty("state").GetString(), item.GetProperty("kind").GetString(), item.GetProperty("currency").GetString()));
        Assert.Equal(100m, decimal.Parse(item.GetProperty("amount").GetString()!, System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(maker.Id, item.GetProperty("requestedBy").GetGuid());
        Assert.Equal(e.Header.Revision, item.GetProperty("revision").GetInt64());
        Assert.Equal($"/accounting/journal/{e.Header.Id}", item.GetProperty("link").GetString());
        Assert.DoesNotContain("nc entry", forChecker.Body);                                                       // no description, no lines

        // the source filter and the strict paging
        Assert.Equal(2, Items(await Get(Inbox + "?source=journal", checkerC)).Count);
        Assert.Empty(Items(await Get(Inbox + "?source=commercial", checkerC)));
        Assert.Single(Items(await Get(Inbox + "?limit=1", checkerC)));
        Assert.Equal(HttpStatusCode.BadRequest, (await Get(Inbox + "?source=nope", checkerC)).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Get(Inbox + "?limit=0", checkerC)).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Get(Inbox + "?userId=" + maker.Id, checkerC)).Status);   // the user is never a parameter (SR-NC-7)

        // NC-T-04 (my requests, FR-NC-4): the maker sees the pending own request; the checker has none
        var mine = await Get(Inbox + "/my-requests", makerC);
        Assert.Equal([e.Header.Id], Ids(mine));
        Assert.Equal("pending", Items(mine).Single().GetProperty("state").GetString());
        Assert.Empty(Ids(await Get(Inbox + "/my-requests", checkerC)));

        // NC-T-07: deciding is the SOURCE's route with its If-Match; a stale revision is the source's 412 and nothing changes
        var stale = await Send(HttpMethod.Post, $"/api/v1/company/journal/{e.Header.Id}/decision", new { approve = true }, checkerC, ifMatch: $"\"{e.Header.Revision + 7}\"");
        Assert.Equal(HttpStatusCode.PreconditionFailed, stale.Status);
        Assert.Contains(e.Header.Id, Ids(await Get(Inbox, checkerC)));
        var decided = await Send(HttpMethod.Post, $"/api/v1/company/journal/{e.Header.Id}/decision", new { approve = true }, checkerC, ifMatch: $"\"{item.GetProperty("revision").GetInt64()}\"");
        Assert.Equal(HttpStatusCode.OK, decided.Status);
        Assert.DoesNotContain(e.Header.Id, Ids(await Get(Inbox, checkerC)));                                     // no longer waiting
        var after = Items(await Get(Inbox + "/my-requests", makerC)).Single(i => i.GetProperty("id").GetGuid() == e.Header.Id);
        Assert.Equal("approved", after.GetProperty("state").GetString());

        // a rejection is shown to the requester with the source's note
        var rejected = await Send(HttpMethod.Post, $"/api/v1/company/journal/{own.Header.Id}/decision", new { approve = false, comment = "wrong account" }, checkerC, ifMatch: $"\"{own.Header.Revision}\"");
        Assert.Equal(HttpStatusCode.OK, rejected.Status);
        var back = Items(await Get(Inbox + "/my-requests", selfC)).Single(i => i.GetProperty("id").GetGuid() == own.Header.Id);
        Assert.Equal(("rejected", "wrong account"), (back.GetProperty("state").GetString(), back.GetProperty("note").GetString()));
    }

    [PostgresFact]
    public async Task NC_T_01_a_branch_scoped_approver_is_offered_only_the_entries_of_their_branch()
    {
        await PrepareLedger();
        var (maker, _) = await Holder(MakerCodes);
        var branchChecker = await Approver(CheckerCodes, ScopeKind.Branch, Main);
        var inMain = await SubmittedBy(maker, Main);
        var inB2 = await SubmittedBy(maker, B2);
        var ids = Ids(await Get(Inbox, await SignIn(branchChecker))).ToList();
        Assert.Contains(inMain.Header.Id, ids);
        Assert.DoesNotContain(inB2.Header.Id, ids);
    }

    [PostgresFact]
    public async Task NC_T_03_a_role_bound_stage_is_offered_only_to_holders_of_that_role()
    {
        await PrepareLedger(requiredApprovals: 0);
        Ok(await PMg.CreateAsync(Admin.Id, Company.Id, new ApprovalPolicyInput(DocumentTypes.JournalEntry, "any", null, 0m, null, "سياسة", "Role stage", Stages: [new(1, PresetRoles.JournalApproverId)])));
        var (maker, _) = await Holder(MakerCodes);
        var plainChecker = await Approver(CheckerCodes);                                                         // holds approve, not the stage role
        var presetHolder = await NewUser("ncpreset");
        Assert.True((await Rbac.GrantMembershipAsync(Admin.Id, Company.Id, presetHolder.Login)).IsOk);
        Assert.Equal(AccessService.FiscalApproverStatus.Granted, await Rbac.GrantJournalApproverUnapprovedAsync(presetHolder.Login, Company.Id));
        var e = await SubmittedBy(maker);
        Assert.Empty(Ids(await Get(Inbox, await SignIn(plainChecker))));
        Assert.Equal("approver_role_required", await JMg.DecisionRefusalAsync(plainChecker.Id, Company.Id, e.Header.Id));
        var offered = Items(await Get(Inbox, await SignIn(presetHolder))).Single();
        Assert.Equal((e.Header.Id, 1), (offered.GetProperty("id").GetGuid(), offered.GetProperty("stage").GetInt32()));
        // the decide path agrees with the inbox (shared predicate): the plain checker is refused, the preset holder decides
        Assert.Equal("approver_role_required", (await JMg.DecideAsync(plainChecker.Id, Company.Id, e.Header.Id, e.Header.Revision, new ApprovalDecisionInput(true, null))).Code);
        Ok(await JMg.DecideAsync(presetHolder.Id, Company.Id, e.Header.Id, e.Header.Revision, new ApprovalDecisionInput(true, null)));
    }

    [PostgresFact]
    public async Task NC_T_08_09_the_summary_answers_304_while_nothing_changes_and_the_watermark_is_per_user_and_company()
    {
        await PrepareLedger();
        var (maker, _) = await Holder(MakerCodes);
        var checker = await Approver(CheckerCodes);
        var checker2 = await Approver(CheckerCodes);
        await SubmittedBy(maker);
        var c = await SignIn(checker);
        var s1 = await Get(Inbox + "/summary", c);
        Assert.Equal(HttpStatusCode.OK, s1.Status);
        Assert.Equal((1, 1, 1), (s1.Json.GetProperty("approvals").GetProperty("total").GetInt32(), s1.Json.GetProperty("approvals").GetProperty("unread").GetInt32(), s1.Json.GetProperty("unread").GetInt32()));
        Assert.Equal(Company.Id, s1.Json.GetProperty("companyId").GetGuid());
        var tag = s1.Headers.ETag!.Tag;
        Assert.Equal(tag, (await Get(Inbox + "/summary", c)).Headers.ETag!.Tag);                                // stable while nothing changes
        var notModified = await Get(Inbox + "/summary", c, tag);
        Assert.Equal(HttpStatusCode.NotModified, notModified.Status);
        Assert.Equal("", notModified.Body);
        Assert.Equal(HttpStatusCode.BadRequest, (await Get(Inbox + "/summary?companyId=" + Guid.NewGuid(), c)).Status);   // the company is never a parameter

        // a new submission changes the summary and the tag
        await SubmittedBy(maker);
        var s2 = await Get(Inbox + "/summary", c, tag);
        Assert.Equal(HttpStatusCode.OK, s2.Status);
        Assert.NotEqual(tag, s2.Headers.ETag!.Tag);
        Assert.Equal(2, s2.Json.GetProperty("approvals").GetProperty("total").GetInt32());

        // the watermark through the existing preference route: per user and per company (the company is mandatory)
        var seenAt = Clock.GetUtcNow().AddMinutes(5).ToString("yyyy-MM-dd'T'HH:mm:ss'Z'");
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Put, "/api/v1/me/preferences/notificationsSeen", new { value = new { seenAtUtc = seenAt } }, c, ifMatch: "\"0\"")).Status);
        Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Put, $"/api/v1/me/preferences/notificationsSeen?companyId={Company.Id}", new { value = new { seenAtUtc = seenAt } }, c, ifMatch: "\"0\"")).Status);
        var s3 = await Get(Inbox + "/summary", c);
        Assert.Equal((2, 0), (s3.Json.GetProperty("approvals").GetProperty("total").GetInt32(), s3.Json.GetProperty("approvals").GetProperty("unread").GetInt32()));
        Assert.NotEqual(s2.Headers.ETag!.Tag, s3.Headers.ETag!.Tag);
        // another user: their own counts, the checker's watermark is neither applied nor readable
        var c2 = await SignIn(checker2);
        var other = await Get(Inbox + "/summary", c2);
        Assert.Equal(2, other.Json.GetProperty("approvals").GetProperty("unread").GetInt32());
        Assert.Equal(HttpStatusCode.NotFound, (await Get($"/api/v1/me/preferences/notificationsSeen?companyId={Company.Id}", c2)).Status);
        // mute hides the indicator, never the list
        Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Put, $"/api/v1/me/preferences/notificationsMute?companyId={Company.Id}", new { value = new { categories = new[] { "approvals" } } }, c2, ifMatch: "\"0\"")).Status);
        var muted = await Get(Inbox + "/summary", c2);
        Assert.Equal((2, 0), (muted.Json.GetProperty("approvals").GetProperty("total").GetInt32(), muted.Json.GetProperty("approvals").GetProperty("unread").GetInt32()));
        Assert.Equal(2, Items(await Get(Inbox, c2)).Count);
    }

    [PostgresFact]
    public async Task NC_T_04_10_no_item_or_count_crosses_companies_and_the_cross_company_counts_cover_only_own_memberships_and_honour_the_mfa_policy()
    {
        await PrepareLedger();
        var (maker, _) = await Holder(MakerCodes);
        var checker = await Approver(CheckerCodes);
        var e = await SubmittedBy(maker);
        var other = await ReadyCompany();
        SinglePrincipalResolver(other);
        var otherAdmin = await NewAdminOf(other);
        var otherCookie = await SignIn(otherAdmin, selectCompany: false);
        Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Post, "/api/v1/session/company", new { companyId = other.Id }, otherCookie)).Status);

        // company B's administrator: no item, no count of company A
        foreach (var path in new[] { Inbox, Inbox + "/my-requests", Inbox + "/summary", Inbox + "/alerts", "/api/v1/me/inbox/companies" })
            Assert.DoesNotContain(e.Header.Id.ToString(), (await Get(path, otherCookie)).Body);
        Assert.Equal(0, (await Get(Inbox + "/summary", otherCookie)).Json.GetProperty("approvals").GetProperty("total").GetInt32());
        var bCompanies = (await Get("/api/v1/me/inbox/companies", otherCookie)).Json.GetProperty("companies").EnumerateArray().Select(x => x.GetProperty("companyId").GetGuid()).ToList();
        Assert.Equal([other.Id], bCompanies);                                                                     // only own memberships
        // the source refuses B's reading of A's document id like an unknown id (the activity route uses the source's own answer)
        Assert.NotEqual(HttpStatusCode.OK, (await Get($"/api/v1/company/documents/journal/{e.Header.Id}/activity", otherCookie)).Status);

        // the checker, member of A only, then also of B: counts per company, never item data
        var c = await SignIn(checker);
        var onlyA = (await Get("/api/v1/me/inbox/companies", c)).Json.GetProperty("companies").EnumerateArray().ToList();
        Assert.Equal(Company.Id, onlyA.Single().GetProperty("companyId").GetGuid());
        Assert.Equal(("ok", 1), (onlyA.Single().GetProperty("status").GetString(), onlyA.Single().GetProperty("approvals").GetProperty("total").GetInt32()));
        Assert.True((await Rbac.GrantMembershipAsync(otherAdmin.Id, other.Id, checker.Login)).IsOk);
        var both = await Get("/api/v1/me/inbox/companies", c);
        Assert.DoesNotContain(e.Header.Id.ToString(), both.Body);
        var rows = both.Json.GetProperty("companies").EnumerateArray().ToDictionary(x => x.GetProperty("companyId").GetGuid());
        Assert.Equal(2, rows.Count);
        Assert.Equal(1, rows[Company.Id].GetProperty("approvals").GetProperty("total").GetInt32());
        Assert.Equal(0, rows[other.Id].GetProperty("approvals").GetProperty("total").GetInt32());

        // NC-T-10: company B now requires MFA of everyone; this session has no second factor: B is reported mfa_required, without counts
        await Exec($"INSERT INTO {Mp.Table} ({Mp.CompanyId}, {Mp.Policy}, {Mp.Revision}, {Mp.UpdatedAtUtc}, {Mp.UpdatedBy}) VALUES (@c, 2, 1, now(), @u)", ("c", other.Id), ("u", otherAdmin.Id));
        var guarded = (await Get("/api/v1/me/inbox/companies", c)).Json.GetProperty("companies").EnumerateArray().ToDictionary(x => x.GetProperty("companyId").GetGuid());
        Assert.Equal("mfa_required", guarded[other.Id].GetProperty("status").GetString());
        Assert.False(guarded[other.Id].TryGetProperty("approvals", out _));
        Assert.Equal("ok", guarded[Company.Id].GetProperty("status").GetString());
    }

    [PostgresFact]
    public async Task A_member_without_any_permission_gets_empty_lists_and_zero_counts_never_data()
    {
        await PrepareLedger();
        var (maker, _) = await Holder(MakerCodes);
        var e = await SubmittedBy(maker);
        var nobody = await NewUser("ncnobody");
        Assert.True((await Rbac.GrantMembershipAsync(Admin.Id, Company.Id, nobody.Login)).IsOk);
        var c = await SignIn(nobody);
        foreach (var path in new[] { Inbox, Inbox + "/my-requests", Inbox + "/alerts" })
        {
            var r = await Get(path, c);
            Assert.Empty(Items(r));
            Assert.Equal(0, r.Json.GetProperty("total").GetInt32());
            Assert.DoesNotContain(e.Header.Id.ToString(), r.Body);
        }
        var s = (await Get(Inbox + "/summary", c)).Json;
        Assert.Equal((0, 0, 0, 0), (s.GetProperty("approvals").GetProperty("total").GetInt32(), s.GetProperty("myRequests").GetProperty("total").GetInt32(), s.GetProperty("alerts").GetProperty("total").GetInt32(), s.GetProperty("unread").GetInt32()));
    }

    [PostgresFact]
    public async Task NC_T_13_the_activity_panel_answers_with_the_sources_own_authorization_and_carries_plan_decisions_and_events()
    {
        await PrepareLedger();
        var (maker, _) = await Holder(MakerCodes);
        var checker = await Approver(CheckerCodes);
        var (b2Viewer, _) = await Member([PermissionCatalog.Codes.JournalView], ScopeKind.Branch, B2);
        var e = await SubmittedBy(maker);
        Ok(await JMg.DecideAsync(checker.Id, Company.Id, e.Header.Id, e.Header.Revision, new ApprovalDecisionInput(true, "fine")));
        var ok = await Get($"/api/v1/company/documents/journal/{e.Header.Id}/activity", await SignIn(maker));
        Assert.Equal(HttpStatusCode.OK, ok.Status);
        Assert.Equal(("journal", "approved", false), (ok.Json.GetProperty("docType").GetString(), ok.Json.GetProperty("status").GetString(), ok.Json.GetProperty("attachmentsSupported").GetBoolean()));
        var decision = ok.Json.GetProperty("decisions").EnumerateArray().Single();
        Assert.Equal((checker.Id, true, "fine"), (decision.GetProperty("approver").GetGuid(), decision.GetProperty("approved").GetBoolean(), decision.GetProperty("comment").GetString()));
        Assert.Contains(ok.Json.GetProperty("events").EnumerateArray(), x => x.GetProperty("kind").GetString() == "submitted");
        Assert.Single(ok.Json.GetProperty("plan").EnumerateArray());

        // a viewer of another branch: the source's refusal, identical to an unknown id, and no data
        var b2c = await SignIn(b2Viewer);
        var denied = await Get($"/api/v1/company/documents/journal/{e.Header.Id}/activity", b2c);
        var unknown = await Get($"/api/v1/company/documents/journal/{Guid.NewGuid()}/activity", b2c);
        Assert.Equal((HttpStatusCode.Forbidden, "forbidden"), (denied.Status, EndpointPermissionMatrixTests.ErrorOf(denied)));
        Assert.Equal((denied.Status, EndpointPermissionMatrixTests.ErrorOf(denied)), (unknown.Status, EndpointPermissionMatrixTests.ErrorOf(unknown)));
        Assert.DoesNotContain(e.Header.Id.ToString(), denied.Body);
        Assert.Equal(HttpStatusCode.NotFound, (await Get($"/api/v1/company/documents/nope/{e.Header.Id}/activity", b2c)).Status);
    }
}

/// <summary>
/// NC-T-01/02 for a WAREHOUSE-scoped source (stock documents, service level): the adapter offers a submitted document only to an approver holding view and approve on every warehouse it involves, never to the submitter,
/// and the inbox's eligibility equals the decide path's answer; my requests carry the outcome and the source's rejection note.
/// </summary>
public class NotificationCenterStockTests : StockTestBase
{
    private InboxService Inbox(params IApprovalInboxSource[] sources) => new(Rbac, sources, [], null, Clock);

    [PostgresFact]
    public async Task NC_T_01_02_stock_documents_are_offered_per_warehouse_never_to_the_submitter_and_agree_with_the_decide_path()
    {
        await Prepare();
        var source = new StockDocumentInboxSource(DocMgmt);
        var inbox = Inbox(source);
        var submitter = (await Member([PermissionCatalog.Codes.StockDocsView, PermissionCatalog.Codes.StockDocsCreate, PermissionCatalog.Codes.StockDocsSubmit, PermissionCatalog.Codes.StockDocsApprove], ScopeKind.Company, null)).User;
        var w1Approver = (await Member([PermissionCatalog.Codes.StockDocsView, PermissionCatalog.Codes.StockDocsApprove], ScopeKind.Warehouse, W1.Id)).User;
        var anyApprover = await Approver();
        var (_, inW1) = await Submitted(submitter, Receipt(W1));
        var (_, inW2) = await Submitted(submitter, Receipt(W2));
        var (_, transfer) = await Submitted(submitter, Transfer(W1, W2));                                                // involves both warehouses

        Assert.Equal([inW1.Id], (await inbox.WaitingForAsync(w1Approver.Id, Company.Id)).Items.Select(i => i.Id));       // W2 and the W1->W2 transfer need W2 as well
        Assert.Equal(new[] { inW1.Id, inW2.Id, transfer.Id }.Order(), (await inbox.WaitingForAsync(anyApprover.Id, Company.Id)).Items.Select(i => i.Id).Order());
        Assert.Empty((await inbox.WaitingForAsync(submitter.Id, Company.Id)).Items);                                     // holds approve everywhere, but submitted them
        Assert.Equal("self_approval_not_allowed", await DocMgmt.DecisionRefusalAsync(submitter.Id, Company.Id, inW1.Id));
        Fails(await DocMgmt.ApproveAsync(submitter.Id, Company.Id, inW1.Id, inW1.Revision), ConfigStatus.Conflict, "self_approval_not_allowed");   // the decide path says the same
        Assert.Equal("forbidden", await DocMgmt.DecisionRefusalAsync(w1Approver.Id, Company.Id, transfer.Id));
        Fails(await DocMgmt.ApproveAsync(w1Approver.Id, Company.Id, transfer.Id, transfer.Revision), ConfigStatus.Forbidden, "forbidden");

        var item = (await inbox.WaitingForAsync(w1Approver.Id, Company.Id)).Items.Single();
        Assert.Equal((InboxSources.StockDocument, "receipt", "pending", submitter.Id, (string?)null), (item.Source, item.Kind, item.State, item.RequestedBy, item.Amount));
        Ok(await DocMgmt.ApproveAsync(w1Approver.Id, Company.Id, inW1.Id, item.Revision));
        Assert.Empty((await inbox.WaitingForAsync(w1Approver.Id, Company.Id)).Items);
        Assert.Equal("invalid_status", await DocMgmt.DecisionRefusalAsync(anyApprover.Id, Company.Id, inW1.Id));
        Ok(await DocMgmt.RejectAsync(anyApprover.Id, Company.Id, inW2.Id, inW2.Revision, "wrong quantity"));

        var mine = (await inbox.MyRequestsAsync(submitter.Id, Company.Id)).Items.ToDictionary(i => i.Id);
        Assert.Equal("approved", mine[inW1.Id].State);
        Assert.Equal(("rejected", "wrong quantity"), (mine[inW2.Id].State, mine[inW2.Id].Note));
        Assert.Equal("pending", mine[transfer.Id].State);
        Assert.Empty((await inbox.MyRequestsAsync(anyApprover.Id, Company.Id)).Items);
    }
}
