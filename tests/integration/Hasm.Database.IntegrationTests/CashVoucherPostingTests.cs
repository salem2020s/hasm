using Hasm.Infrastructure.SystemDatabase;
using System.Net;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Cash;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Ledger;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Hasm.Infrastructure.CompanyDatabase;
using NU = Hasm.Infrastructure.CompanyDatabase.CompanySchema.NumberIssue;
using CAcc = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CashAccount;
using Acct = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Account;
using AP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CashVoucherApproval;
using CV = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CashVoucher;
using JE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;
using JL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalLine;
using RV = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CashPostingReview;
using VD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CashVoucherVoid;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Phase 3.14 slice S2b (D-522): cash voucher approval, official number, journal entry link and the privileged reverse action, INERT behind the D-214 gate. Over real HTTP and by direct SQL on the disposable cluster. The approve and reverse
/// codes are in no preset role, so every member holds them through a role the test creates. The gate is opened by inserting the two review rows on the owner connection (the only way: no API or runtime path writes them).
/// </summary>
public abstract class CashVoucherPostingTestBase : CashVoucherTestBase
{
    protected static readonly string[] Approvers = [PermissionCatalog.Codes.CashVouchersView, PermissionCatalog.Codes.CashVouchersApprove, PermissionCatalog.Codes.CashVouchersReverse];
    protected Guid Main, Box, Sales, Rent, CashGl, Equity;
    protected string Maker = "";
    protected FiscalCalendarService Fiscal => factory!.Services.GetRequiredService<FiscalCalendarService>();
    protected JournalService Jrn => factory!.Services.GetRequiredService<JournalService>();

    /// <summary>The API, the base currency, the fiscal year 2026 (monthly, open), a cashbox with its ledger account, a revenue, an expense and an equity account, and a clerk.</summary>
    protected async Task StartP()
    {
        await StartV();
        Main = await MainBranch();
        CashGl = await Gl("1101");
        Box = IdOf(await Create(await AccountManager(), Cashbox("c1", Main, CashGl)));
        Sales = await Gl("4101", 4); Rent = await Gl("5101", 5); Equity = await Gl("3101", 3);
        var settings = await factory!.Services.GetRequiredService<CompanyConfigurationService>().PutSettingsAsync(Admin.Id, Company.Id, 0, new SettingsInput("en", "yyyy-MM-dd", "latin", "UTC"));
        Assert.True(settings.IsOk, settings.Code);
        var y = await Fiscal.CreateYearAsync(Admin.Id, Company.Id, new FiscalYearInput("FY2026", new DateOnly(2026, 1, 1), "monthly"));
        Assert.True(y.IsOk, y.Code);
        Maker = await AsMember(Clerk);
    }

    // ---- PA-5 helpers (approval policy of the cash voucher single approval step) ----
    protected ApprovalPolicyService Policies => factory!.Services.GetRequiredService<ApprovalPolicyService>();

    /// <summary>The role (system database) the test helper created for a member: the stage role of a policy.</summary>
    protected async Task<Guid> RoleOf(Guid userId)
    {
        await using var conn = new NpgsqlConnection(Options.BuildSystemConnectionString(admin: true));
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand($"SELECT {SystemSchema.RoleAssignment.RoleId} FROM {SystemSchema.RoleAssignment.Table} WHERE {SystemSchema.RoleAssignment.UserId} = @u", conn);
        cmd.Parameters.AddWithValue("u", userId);
        return (Guid)(await cmd.ExecuteScalarAsync())!;
    }

    /// <summary>An additional role assignment (system database, test infrastructure only): the user then holds one more role, company-wide or scoped.</summary>
    protected async Task GrantAlso(Guid userId, Guid roleId, ScopeKind scope = ScopeKind.Company, Guid? scopeId = null)
    {
        await using var conn = new NpgsqlConnection(Options.BuildSystemConnectionString(admin: true));
        await conn.OpenAsync();
        await using var ins = new NpgsqlCommand(
            $"INSERT INTO {SystemSchema.RoleAssignment.Table} ({SystemSchema.RoleAssignment.Id}, {SystemSchema.RoleAssignment.UserId}, {SystemSchema.RoleAssignment.CompanyId}, {SystemSchema.RoleAssignment.RoleId}, {SystemSchema.RoleAssignment.ScopeKind}, {SystemSchema.RoleAssignment.ScopeId}, " +
            $"{SystemSchema.RoleAssignment.ScopeEpoch}, {SystemSchema.RoleAssignment.GrantedAtUtc}, {SystemSchema.RoleAssignment.GrantedBy}) VALUES (@i, @u, @c, @r, @k, @s, @e, now(), @g)", conn);
        ins.Parameters.AddWithValue("i", Guid.NewGuid()); ins.Parameters.AddWithValue("u", userId); ins.Parameters.AddWithValue("c", Company.Id); ins.Parameters.AddWithValue("r", roleId);
        ins.Parameters.AddWithValue("k", (short)scope); ins.Parameters.AddWithValue("s", (object?)scopeId ?? DBNull.Value); ins.Parameters.AddWithValue("e", scope == ScopeKind.Branch ? 1L : DBNull.Value); ins.Parameters.AddWithValue("g", Admin.Id);
        await ins.ExecuteNonQueryAsync();
    }

    protected async Task<ApprovalPolicyView> NewPolicy(string docType, decimal min, Guid? role, string name = "p", Guid? branch = null)
    {
        var r = await Policies.CreateAsync(Admin.Id, Company.Id, new ApprovalPolicyInput(docType, "any", branch, min, 1, name, name, Stages: [new ApprovalStageInput(1, role)]));
        Assert.True(r.IsOk, $"{r.Code} {string.Join(",", r.Fields?.Select(f => f.Field + ":" + f.Code) ?? [])}");
        return r.Value!;
    }

    protected Task OpenGate() => Sql($"INSERT INTO {RV.Table} ({RV.Kind}, {RV.Reference}, {RV.RecordedBy}, {RV.RecordedAtUtc}) VALUES (1, 'review-records/accounting', 'owner', now()), (2, 'review-records/security', 'owner', now())");

    /// <summary>A voucher created and SUBMITTED by the clerk (the same user): returns its id and revision (2). One counter line per amount.</summary>
    protected async Task<(Guid Id, long Revision)> Submitted(string kind, string key, decimal[] amounts, string? date = null, Guid? counter = null)
    {
        var lines = amounts.Select(a => Line(counter ?? (kind == "receipt" ? Sales : Rent), a)).ToArray();
        var created = await Post(Maker, new { kind, cashAccountId = Box, voucherDate = date ?? "2026-03-10", idempotencyKey = key, lines });
        var id = IdOf(created);
        var sub = await Act(Maker, id, "submit", Rev(created));
        Assert.Equal(HttpStatusCode.OK, sub.Status);
        return (id, Rev(sub));
    }

    protected async Task<string> Approver() => await AsMember(Approvers);
    protected Task<ApiResponse> Approve(string cookie, Guid id, long revision) => Act(cookie, id, "approve", revision);

    protected async Task<decimal> Balance(Guid gl) => await Sql<decimal>($"SELECT COALESCE(sum(l.{JL.BaseDebit} - l.{JL.BaseCredit}), 0) FROM {JL.Table} l JOIN {JE.Table} e ON e.{JE.Id} = l.{JL.Entry} WHERE l.{JL.Account} = '{gl}' AND e.{JE.Status} IN (4, 5)");
    protected Task<long> Entries(string where = "true") => Sql<long>($"SELECT count(*) FROM {JE.Table} WHERE {where}");
    protected Task<long> Approvals() => Sql<long>($"SELECT count(*) FROM {AP.Table}");
    protected Task<Guid> EntryOf(Guid voucher) => Sql<Guid>($"SELECT {AP.JournalEntryId} FROM {AP.Table} WHERE {AP.VoucherId} = '{voucher}'");
    protected Task<string> NumberOf(Guid voucher) => Sql<string>($"SELECT {AP.OfficialNumber} FROM {AP.Table} WHERE {AP.VoucherId} = '{voucher}'");
    protected Task<short> EntryStatus(Guid entry) => Sql<short>($"SELECT {JE.Status} FROM {JE.Table} WHERE {JE.Id} = '{entry}'");

    /// <summary>A POSTED manual entry that debits the cashbox's ledger account (money in the box): the opening balance of a payment test.</summary>
    protected async Task Fund(decimal amount)
    {
        JournalLineInput L(Guid a, decimal? d, decimal? c) => new(a, null, null, d, c, Main, null, null, null);
        var d = await Jrn.CreateDraftAsync(Guid.NewGuid(), Company.Id, new JournalInput(new DateOnly(2026, 3, 1), "opening", Main, [L(CashGl, amount, null), L(Equity, null, amount)], null), false);
        Assert.True(d.IsOk, d.Code);
        await PostEntry(d.Value!.Header.Id, d.Value.Header.Revision);
    }

    /// <summary>Submits and posts a draft entry through the journal workflow (two different actors; no approval policy is configured).</summary>
    protected async Task PostEntry(Guid entry, long revision)
    {
        var s = await Jrn.SubmitAsync(Guid.NewGuid(), Company.Id, entry, revision);
        Assert.True(s.IsOk, s.Code);
        var p = await Jrn.PostAsync(Guid.NewGuid(), Company.Id, entry, s.Value!.Header.Revision, false);
        Assert.True(p.IsOk, p.Code);
    }

    protected async Task<string> SqlError(string sql)
    {
        try { await Sql(sql); return ""; }
        catch (PostgresException ex) { return ex.MessageText; }
    }
}

/// <summary>THE GATE (D-214): while the independent accounting and security reviews are not both recorded, nothing is approved, numbered or posted, whatever the caller holds.</summary>
public class CashVoucherPostingGateTests : CashVoucherPostingTestBase
{
    [PostgresFact]
    public async Task While_the_gate_is_closed_approve_and_reverse_refuse_and_nothing_is_written_even_with_one_review_recorded()
    {
        await StartP();
        var (id, rev) = await Submitted("receipt", "gate-key-0001", [10m]);
        var approver = await Approver();
        var audit = await Sql<long>("SELECT count(*) FROM " + CompanySchemaAuditTable());
        foreach (var reviews in new[] { 0, 1 })
        {
            if (reviews == 1) await Sql($"INSERT INTO {RV.Table} ({RV.Kind}, {RV.Reference}, {RV.RecordedBy}, {RV.RecordedAtUtc}) VALUES (1, 'accounting-only', 'owner', now())");
            Assert.Equal((HttpStatusCode.Conflict, "cash_posting_not_enabled"), Refusal(await Approve(approver, id, rev)));
            Assert.Equal((HttpStatusCode.Conflict, "cash_posting_not_enabled"), Refusal(await Act(approver, id, "reverse", rev, new { reason = "x", reversalDate = "2026-03-11" })));
        }
        Assert.Equal((0L, 0L, 0L, (short)2, rev), (await Approvals(), await Rows(VD.Table), await Entries(), await DbStatus(id), await DbRevision(id)));
        Assert.Equal(audit, await Sql<long>("SELECT count(*) FROM " + CompanySchemaAuditTable()));
        Assert.Equal(0L, await Events(CashVoucherAuditEvents.Approved));
        // the same answer for a caller that holds nothing: 403, never the gate state
        Assert.Equal(HttpStatusCode.Forbidden, (await Approve(Maker, id, rev)).Status);
    }

    [PostgresFact]
    public async Task PostgreSQL_refuses_an_approval_row_while_the_gate_is_closed_even_for_the_owner_connection()
    {
        await StartP();
        var (id, _) = await Submitted("receipt", "gate-key-0002", [10m]);
        var sql = $"INSERT INTO {AP.Table} ({AP.VoucherId}, {AP.VoucherRevision}, {AP.ApprovedBy}, {AP.ApprovedAtUtc}, {AP.OfficialNumber}, {AP.FiscalYearId}, {AP.JournalEntryId}, {AP.Total}) VALUES ('{id}', 2, '{Guid.NewGuid()}', now(), 'X-1', '{Guid.NewGuid()}', '{Guid.NewGuid()}', 10)";
        Assert.Equal("cash_posting_gate_closed", await SqlError(sql));
        await Sql($"INSERT INTO {RV.Table} ({RV.Kind}, {RV.Reference}, {RV.RecordedBy}, {RV.RecordedAtUtc}) VALUES (1, 'a', 'o', now())");
        Assert.Equal("cash_posting_gate_closed", await SqlError(sql));   // one review is not enough
        Assert.Equal(0L, await Approvals());
    }

    [PostgresFact]
    public async Task The_review_rows_are_written_once_never_changed_and_the_runtime_path_cannot_write_them()
    {
        await StartP();
        await OpenGate();
        Assert.Equal(2L, await Rows(RV.Table));
        Assert.Equal("the cash posting reviews are append-only", await SqlError($"UPDATE {RV.Table} SET {RV.Reference} = 'changed'"));
        Assert.Equal("the cash posting reviews are append-only", await SqlError($"DELETE FROM {RV.Table}"));
        Assert.Equal("the cash posting reviews are never emptied as a whole", await SqlError($"TRUNCATE {RV.Table}"));
        Assert.Contains("duplicate key", await SqlError($"INSERT INTO {RV.Table} ({RV.Kind}, {RV.Reference}, {RV.RecordedBy}, {RV.RecordedAtUtc}) VALUES (1, 'again', 'o', now())"));
        Assert.Contains("violates check constraint", await SqlError($"INSERT INTO {RV.Table} ({RV.Kind}, {RV.Reference}, {RV.RecordedBy}, {RV.RecordedAtUtc}) VALUES (3, 'x', 'o', now())"));
        // the runtime role (the application) holds SELECT only on the review table
        var privileges = Hasm.Infrastructure.CompanyDatabase.CompanyRuntimePrivileges.Tables.Single(t => t.Table == RV.Table).Privileges;
        Assert.Equal(["SELECT"], privileges);
    }

    private static string CompanySchemaAuditTable() => Hasm.Infrastructure.CompanyDatabase.CompanySchema.BusinessAudit.Table;
}

public class CashVoucherPostingLifecycleTests : CashVoucherPostingTestBase
{
    private static readonly string[] ClerkApprover = [.. Clerk, PermissionCatalog.Codes.CashVouchersApprove];

    private async Task<(Guid Id, string Cookie)> Member(string[] permissions)
    {
        var u = await Holder(permissions, ScopeKind.Company, null);
        return (u.Id, await SignIn(u));
    }

    /// <summary>PA-5 (D-545, D-212): the approval-policy engine decides WHO may do the single approval step; the independent-approver rule stays the floor and a missing policy changes nothing.</summary>
    [PostgresFact]
    public async Task An_approval_policy_decides_who_may_do_the_single_approval_step_by_amount_and_role_and_a_refusal_writes_and_numbers_nothing()
    {
        await StartP(); await OpenGate();
        var plain = await Approver();
        var designatedUser = await Holder(Approvers, ScopeKind.Company, null);
        var designated = await SignIn(designatedUser);
        var role = await RoleOf(designatedUser.Id);
        var policy = await NewPolicy("cash_voucher", 100m, role);
        var (small, rs) = await Submitted("receipt", "pol-key-000001", [10m]);
        var (big, rb) = await Submitted("receipt", "pol-key-000002", [150m]);
        // below the policy minimum: no policy applies, any independent approver may approve (the behaviour before PA-5)
        Assert.Equal(HttpStatusCode.OK, (await Approve(plain, small, rs)).Status);
        // at or above the minimum the single step belongs to the holders of the stage role: refused, nothing written, no number consumed
        var before = (await Approvals(), await Entries());
        Assert.Equal((HttpStatusCode.Conflict, "approval_policy_role_required"), Refusal(await Approve(plain, big, rb)));
        Assert.Equal(before, (await Approvals(), await Entries()));
        var ok = await Approve(designated, big, rb);
        Assert.Equal(HttpStatusCode.OK, ok.Status);
        Assert.EndsWith("000002", ok.Json.GetProperty("approval").GetProperty("officialNumber").GetString());   // the refusal consumed no number
        // an inactive policy no longer restricts
        var (again, ra) = await Submitted("receipt", "pol-key-000003", [200m]);
        Assert.Equal((HttpStatusCode.Conflict, "approval_policy_role_required"), Refusal(await Approve(plain, again, ra)));
        Assert.True((await Policies.DeactivateAsync(Admin.Id, Company.Id, policy.Id, policy.Revision)).IsOk);
        Assert.Equal(HttpStatusCode.OK, (await Approve(plain, again, ra)).Status);
    }

    [PostgresFact]
    public async Task A_policy_without_a_role_allows_any_independent_approver_a_transfer_policy_never_applies_to_a_voucher_and_the_policy_does_not_touch_reversal()
    {
        await StartP(); await OpenGate();
        var plain = await Approver();
        var other = await Holder(Approvers, ScopeKind.Company, null);
        await NewPolicy("cash_voucher", 0m, null);                                         // a stage with no role: any holder of the approve permission
        await NewPolicy("cash_transfer", 0m, await RoleOf(other.Id));                      // another document type: irrelevant to a voucher
        var (id, rev) = await Submitted("receipt", "pol-key-000004", [10m]);
        Assert.Equal(HttpStatusCode.OK, (await Approve(plain, id, rev)).Status);
        // the policy decides the approval only: the privileged reverse action is unchanged (its own permission)
        Assert.Equal(HttpStatusCode.OK, (await Act(plain, id, "reverse", rev, new { reason = "wrong box" })).Status);
        // fail closed at evaluation: a multi-step policy that reached the table by a direct SQL writer (the service refuses to create one) is never executed as a single step
        await Sql($"INSERT INTO {Hasm.Infrastructure.CompanyDatabase.CompanySchema.ApprovalPolicy.Table} ({Hasm.Infrastructure.CompanyDatabase.CompanySchema.ApprovalPolicy.Id}, {Hasm.Infrastructure.CompanyDatabase.CompanySchema.ApprovalPolicy.DocType}, {Hasm.Infrastructure.CompanyDatabase.CompanySchema.ApprovalPolicy.Source}, {Hasm.Infrastructure.CompanyDatabase.CompanySchema.ApprovalPolicy.MinAmount}, {Hasm.Infrastructure.CompanyDatabase.CompanySchema.ApprovalPolicy.RequiredApprovals}, {Hasm.Infrastructure.CompanyDatabase.CompanySchema.ApprovalPolicy.NameEn}, {Hasm.Infrastructure.CompanyDatabase.CompanySchema.ApprovalPolicy.IsActive}, {Hasm.Infrastructure.CompanyDatabase.CompanySchema.ApprovalPolicy.Revision}, {Hasm.Infrastructure.CompanyDatabase.CompanySchema.ApprovalPolicy.CreatedAtUtc}, {Hasm.Infrastructure.CompanyDatabase.CompanySchema.ApprovalPolicy.UpdatedAtUtc}) VALUES (gen_random_uuid(), 'cash_voucher', 3, 500, 2, 'multi', true, 1, now(), now())");
        var (huge, rh) = await Submitted("receipt", "pol-key-000005", [600m]);
        var before = (await Approvals(), await Entries());
        Assert.Equal((HttpStatusCode.Conflict, "approval_policy_not_single_step"), Refusal(await Approve(plain, huge, rh)));
        Assert.Equal(before, (await Approvals(), await Entries()));
    }

    [PostgresFact]
    public async Task A_policy_of_a_cash_document_is_single_step_only_at_creation_and_update_and_its_stage_role_must_be_able_to_approve_that_document()
    {
        await StartP();
        var stageRoleUser = await Holder(Approvers, ScopeKind.Company, null);
        var role = await RoleOf(stageRoleUser.Id);
        ApprovalPolicyInput Input(string docType, int? required, params ApprovalStageInput[] stages) => new(docType, "any", null, 0m, required, "p", "p", Stages: stages.Length == 0 ? null : stages);
        async Task<string> Code(ApprovalPolicyInput i) { var r = await Policies.CreateAsync(Admin.Id, Company.Id, i); return r.IsOk ? "ok" : string.Join(",", r.Fields?.Select(f => f.Field + ":" + f.Code) ?? [r.Code!]); }
        Assert.Equal("requiredApprovals:single_step_only", await Code(Input("cash_voucher", 2)));
        Assert.Equal("stages:single_step_only", await Code(Input("cash_voucher", null, new ApprovalStageInput(1, role), new ApprovalStageInput(1, null))));
        Assert.Equal("stages:single_step_only", await Code(Input("cash_voucher", null, new ApprovalStageInput(2, role))));
        Assert.Equal("ok", await Code(Input("cash_voucher", 1)));
        var created = (await Policies.CreateAsync(Admin.Id, Company.Id, Input("cash_voucher", null, new ApprovalStageInput(1, role)))).Value!;
        var update = await Policies.UpdateAsync(Admin.Id, Company.Id, created.Id, created.Revision, new ApprovalPolicyDetailsInput("any", null, 0m, null, "p", "p", Stages: [new ApprovalStageInput(1, role), new ApprovalStageInput(1, null)]));
        Assert.Equal("stages:single_step_only", string.Join(",", update.Fields!.Select(f => f.Field + ":" + f.Code)));
        // the stage role needs the approve permission of THAT document (the management service), not the journal approval
        var mgmt = factory!.Services.GetRequiredService<ApprovalPolicyManagementService>();
        var noCash = await Holder([PermissionCatalog.Codes.JournalApprove], ScopeKind.Company, null);
        var bad = await mgmt.CreateAsync(Admin.Id, Company.Id, Input("cash_voucher", null, new ApprovalStageInput(1, await RoleOf(noCash.Id))));
        Assert.Equal("stages[0].roleId:role_cannot_approve", string.Join(",", bad.Fields!.Select(f => f.Field + ":" + f.Code)));
        var good = await mgmt.CreateAsync(Admin.Id, Company.Id, Input("cash_voucher", null, new ApprovalStageInput(1, role)) with { MinAmount = 5m });
        Assert.True(good.IsOk, $"{good.Code} {string.Join(",", good.Fields?.Select(f => f.Field + ":" + f.Code) ?? [])}");
        Assert.Equal("stages[0].roleId:role_cannot_approve", string.Join(",", (await mgmt.CreateAsync(Admin.Id, Company.Id, Input("cash_transfer", null, new ApprovalStageInput(1, await RoleOf(stageRoleUser.Id))))).Fields!.Select(f => f.Field + ":" + f.Code)));   // a voucher approver is not a transfer approver
        // a journal-only condition never applies to a cash document
        var cond = await Policies.CreateAsync(Admin.Id, Company.Id, new ApprovalPolicyInput("cash_voucher", "any", null, 0m, 1, "p", "p", JournalType: "reversal"));
        Assert.Equal("journalType:not_applicable", string.Join(",", cond.Fields!.Select(f => f.Field + ":" + f.Code)));
    }

    /// <summary>Review H1 of PR 736: EVERY matching role-bound policy applies; an older policy never overrides a newer, stricter one; a policy of another branch never applies.</summary>
    [PostgresFact]
    public async Task Every_matching_policy_applies_so_an_older_one_never_overrides_a_newer_stricter_one_and_a_policy_of_another_branch_does_not_apply()
    {
        await StartP(); await OpenGate();
        var userA = await Holder(Approvers, ScopeKind.Company, null); var a = await SignIn(userA); var roleA = await RoleOf(userA.Id);
        var userB = await Holder(Approvers, ScopeKind.Company, null); var b = await SignIn(userB); var roleB = await RoleOf(userB.Id);
        var plain = await Approver();
        await NewPolicy("cash_voucher", 0m, roleA, "older");          // older: every amount, role A
        await NewPolicy("cash_voucher", 100m, roleB, "newer");        // newer and stricter above 100: role B
        var (small, rs) = await Submitted("receipt", "h1-key-000001", [50m]);
        var (big1, r1) = await Submitted("receipt", "h1-key-000002", [150m]);
        var (big2, r2) = await Submitted("receipt", "h1-key-000003", [150m]);
        var (big3, r3) = await Submitted("receipt", "h1-key-000004", [150m]);
        Assert.Equal((HttpStatusCode.Conflict, "approval_policy_role_required"), Refusal(await Approve(plain, small, rs)));   // only the older applies below 100: a holder of neither role is refused
        Assert.Equal((HttpStatusCode.Conflict, "approval_policy_role_required"), Refusal(await Approve(a, big1, r1)));        // role A holder: the newer policy (role B) is NOT bypassed
        Assert.Equal((HttpStatusCode.Conflict, "approval_policy_role_required"), Refusal(await Approve(b, big1, r1)));        // role B holder: the older policy (role A) still applies
        Assert.Equal((0L, 0L), (await Approvals(), await Entries()));
        Assert.Equal(HttpStatusCode.OK, (await Approve(a, small, rs)).Status);                                                  // below 100 only the older applies
        await GrantAlso(userA.Id, roleB);                                                                                      // a holder of BOTH roles satisfies both policies
        Assert.Equal(HttpStatusCode.OK, (await Approve(a, big1, r1)).Status);
        // a no-role policy adds nothing, and does not shadow a role-bound one (the review repro: older no-role + newer role-bound)
        await Policies.CreateAsync(Admin.Id, Company.Id, new ApprovalPolicyInput("cash_voucher", "any", null, 10m, 1, "norole", "norole"));
        Assert.Equal(HttpStatusCode.OK, (await Approve(a, big2, r2)).Status);
        // another branch: a policy bound to a second branch never applies to a main-branch voucher
        var second = (await Domain.CreateAsync(Admin.Id, Company.Id, new BranchInput("B2", "فرع", "Second", null, null, null, null, null, null, null, null))).Value!.Id;
        await NewPolicy("cash_voucher", 0m, await RoleOf((await Holder(Approvers, ScopeKind.Company, null)).Id), "otherbranch", second);
        Assert.Equal(HttpStatusCode.OK, (await Approve(a, big3, r3)).Status);
    }

    [PostgresFact]
    public async Task An_older_policy_without_a_role_never_shadows_a_newer_role_bound_one_and_a_role_held_only_at_another_scope_gives_nothing()
    {
        await StartP(); await OpenGate();
        var plain = await Approver();
        var holderUser = await Holder(Approvers, ScopeKind.Company, null); var holder = await SignIn(holderUser); var role = await RoleOf(holderUser.Id);
        await Policies.CreateAsync(Admin.Id, Company.Id, new ApprovalPolicyInput("cash_voucher", "any", null, 0m, 1, "older-norole", "older-norole"));
        await NewPolicy("cash_voucher", 100m, role, "newer-role");
        var (id1, r1) = await Submitted("receipt", "h1-key-000005", [150m]);
        Assert.Equal((HttpStatusCode.Conflict, "approval_policy_role_required"), Refusal(await Approve(plain, id1, r1)));      // the plain approver does not pass because an older no-role policy matched first
        // the role held ONLY for another branch (a second branch) gives no authority on the main branch; a grant for the document's own branch does
        var second = (await Domain.CreateAsync(Admin.Id, Company.Id, new BranchInput("B3", "فرع", "Third", null, null, null, null, null, null, null, null))).Value!.Id;
        var scoped = await Holder(Approvers, ScopeKind.Company, null); var scopedCookie = await SignIn(scoped);
        await GrantAlso(scoped.Id, role, ScopeKind.Branch, second);
        Assert.Equal((HttpStatusCode.Conflict, "approval_policy_role_required"), Refusal(await Approve(scopedCookie, id1, r1)));
        await GrantAlso(scoped.Id, role, ScopeKind.Branch, Main);
        Assert.Equal(HttpStatusCode.OK, (await Approve(scopedCookie, id1, r1)).Status);
        var (id2, r2) = await Submitted("receipt", "h1-key-000006", [150m]);
        Assert.Equal(HttpStatusCode.OK, (await Approve(holder, id2, r2)).Status);
    }

    /// <summary>PA-1 (D-157, owner decision D-545): the approver or reverser who holds company.journalsoftclosed.post may act into a Soft Closed period; everyone else is refused as before; Final Closed and missing periods are refused for the holder too.</summary>
    [PostgresFact]
    public async Task A_holder_of_the_soft_closed_permission_approves_and_reverses_into_a_soft_closed_period_a_non_holder_does_not_and_final_closed_is_refused_for_both()
    {
        await StartP(); await OpenGate();
        var plain = await Approver();
        var holder = await AsMember([.. Approvers, PermissionCatalog.Codes.JournalSoftClosedPost]);
        async Task<long> Tagged() => await Sql<long>($"SELECT count(*) FROM {CompanySchema.BusinessAudit.Table} WHERE {CompanySchema.BusinessAudit.Detail} LIKE '%softclosed=permitted%'");   // PA-1 review L-1: the audit shows that the permission was USED
        var (r1, rev1) = await Submitted("receipt", "soft-key-00001", [10m], "2026-02-10");
        var (r2, rev2) = await Submitted("receipt", "soft-key-00002", [10m], "2026-02-11");
        var feb = (await Fiscal.FindPeriodAsync(Company.Id, new DateOnly(2026, 2, 10)))!;
        var closed = await Fiscal.SoftCloseAsync(Admin.Id, Company.Id, feb.Id, feb.Revision);
        Assert.True(closed.IsOk, closed.Code);
        Assert.Equal((HttpStatusCode.Conflict, "fiscal_period_soft_closed"), Refusal(await Approve(plain, r1, rev1)));   // without the permission: refused, nothing written
        Assert.Equal((0L, 0L), (await Approvals(), await Entries()));
        var ok = await Approve(holder, r1, rev1);
        Assert.Equal(HttpStatusCode.OK, ok.Status);                                                                     // the holder: approved, numbered, ONE pending entry in the soft-closed period
        Assert.EndsWith("000001", ok.Json.GetProperty("approval").GetProperty("officialNumber").GetString());
        Assert.Equal(1L, await Tagged());                                                                               // the approval audit records that the soft-closed permission was used
        Assert.Equal((1L, 1L), (await Approvals(), await Entries($"{JE.Status} = 1")));
        var entry = await EntryOf(r1);
        var sub1 = await Jrn.SubmitAsync(Guid.NewGuid(), Company.Id, entry, await Sql<long>($"SELECT {JE.Rev} FROM {JE.Table} WHERE {JE.Id} = '{entry}'"));
        Assert.True(sub1.IsOk, sub1.Code);
        var posted = await Jrn.PostAsync(Guid.NewGuid(), Company.Id, entry, sub1.Value!.Header.Revision, true);   // the journal's own rule: posting into a soft-closed period needs the poster's permission
        Assert.True(posted.IsOk, posted.Code);
        // reversal dated in the soft-closed period: refused for the non-holder, accepted for the holder
        Assert.Equal((HttpStatusCode.Conflict, "fiscal_period_soft_closed"), Refusal(await Act(plain, r1, "reverse", rev1, new { reason = "wrong box", reversalDate = "2026-02-12" })));
        Assert.Equal(0L, await Rows(VD.Table));
        Assert.Equal(HttpStatusCode.OK, (await Act(holder, r1, "reverse", rev1, new { reason = "wrong box", reversalDate = "2026-02-12" })).Status);
        Assert.Equal(2L, await Tagged());                                                                               // and the reversal audit too
        var reversal = await Sql<Guid>($"SELECT {JE.Id} FROM {JE.Table} WHERE {JE.Reverses} = '{entry}'");
        var sub2 = await Jrn.SubmitAsync(Guid.NewGuid(), Company.Id, reversal, await Sql<long>($"SELECT {JE.Rev} FROM {JE.Table} WHERE {JE.Id} = '{reversal}'"));
        Assert.True(sub2.IsOk, sub2.Code);
        var rposted = await Jrn.PostAsync(Guid.NewGuid(), Company.Id, reversal, sub2.Value!.Header.Revision, true);
        Assert.True(rposted.IsOk, rposted.Code);
        // Final Closed is refused for the holder too (approval and reversal date), and so is a missing period
        var fin = await Fiscal.FinalCloseAsync(Admin.Id, Company.Id, feb.Id, (await Fiscal.FindPeriodAsync(Company.Id, new DateOnly(2026, 2, 10)))!.Revision);
        Assert.True(fin.IsOk, fin.Code);
        Assert.Equal((HttpStatusCode.Conflict, "fiscal_period_final_closed"), Refusal(await Approve(holder, r2, rev2)));
        var (r3, rev3) = await Submitted("receipt", "soft-key-00003", [10m]);
        Assert.Equal(HttpStatusCode.OK, (await Approve(holder, r3, rev3)).Status);
        var e3 = await EntryOf(r3);
        await PostEntry(e3, await Sql<long>($"SELECT {JE.Rev} FROM {JE.Table} WHERE {JE.Id} = '{e3}'"));
        Assert.Equal((HttpStatusCode.Conflict, "fiscal_period_final_closed"), Refusal(await Act(holder, r3, "reverse", rev3, new { reason = "wrong box", reversalDate = "2026-02-20" })));
        Assert.Equal((HttpStatusCode.Conflict, "no_fiscal_period"), Refusal(await Act(holder, r3, "reverse", rev3, new { reason = "wrong box", reversalDate = "2027-06-01" })));
        Assert.Equal(1L, await Rows(VD.Table));                                                                          // only the first reversal was written
        Assert.Equal(2L, await Tagged());                                                                               // an approval in an OPEN period by the same holder is not tagged
    }

    [PostgresFact]
    public async Task An_independent_approver_approves_the_exact_revision_and_the_voucher_gets_its_number_and_exactly_one_pending_balanced_entry()
    {
        await StartP(); await OpenGate();
        var (id, rev) = await Submitted("receipt", "life-key-0001", [10.5m, 4.125m]);
        var (approverId, approver) = await Member(Approvers);
        var r = await Approve(approver, id, rev);
        Assert.Equal(HttpStatusCode.OK, r.Status);
        var j = r.Json;
        Assert.Equal(("submitted", rev), (StatusOf(r), Rev(r)));                                  // the voucher row never moves: approval is its own, derived fact
        var a = j.GetProperty("approval");
        Assert.Equal((approverId, rev, "pending"), (a.GetProperty("approvedBy").GetGuid(), a.GetProperty("approvedRevision").GetInt64(), a.GetProperty("accountingState").GetString()));
        var number = a.GetProperty("officialNumber").GetString()!;
        Assert.StartsWith("CV", number); Assert.EndsWith("000001", number);
        Assert.Equal(number, await NumberOf(id));
        // exactly ONE entry, under the voucher's key, a draft in the voucher's branch and date, balanced: the cash account debited by the total, one credit per voucher line
        var entry = await EntryOf(id);
        Assert.Equal(1L, await Entries());
        Assert.Equal(("cashvoucher:" + id.ToString("D"), (short)1, Main, new DateOnly(2026, 3, 10), 14.625m), (await Sql<string>($"SELECT {JE.SourceKey} FROM {JE.Table}"), await EntryStatus(entry), await Sql<Guid>($"SELECT {JE.Branch} FROM {JE.Table}"), await Sql<DateOnly>($"SELECT {JE.Date} FROM {JE.Table}"), await Sql<decimal>($"SELECT {JE.BaseTotal} FROM {JE.Table}")));
        Assert.Equal((3L, 14.625m, 14.625m), (await Rows(JL.Table), await Sql<decimal>($"SELECT sum({JL.BaseDebit}) FROM {JL.Table}"), await Sql<decimal>($"SELECT sum({JL.BaseCredit}) FROM {JL.Table}")));
        Assert.Equal((14.625m, 0m), (await Sql<decimal>($"SELECT {JL.BaseDebit} FROM {JL.Table} WHERE {JL.Account} = '{CashGl}'"), await Sql<decimal>($"SELECT {JL.BaseCredit} FROM {JL.Table} WHERE {JL.Account} = '{CashGl}'")));
        Assert.Equal(0m, await Balance(CashGl));                                                   // the balance changes only when the entry POSTS
        Assert.Equal(1L, await Events(CashVoucherAuditEvents.Approved));
        Assert.Equal(new short[] { 1, 3 }, EventKinds(await Read(approver, id)));                  // the voucher's own history is unchanged
    }

    [PostgresFact]
    public async Task The_approver_is_never_the_creator_the_last_editor_or_the_submitter_and_the_revision_fence_holds()
    {
        await StartP(); await OpenGate();
        var (c1, k1) = await Member(ClerkApprover); var (c2, k2) = await Member(ClerkApprover); var (c3, k3) = await Member(ClerkApprover);
        var created = await Post(k1, new { kind = "receipt", cashAccountId = Box, voucherDate = "2026-03-10", idempotencyKey = "indep-key-0001", lines = new[] { Line(Sales, 10m) } });
        var id = IdOf(created);
        var edited = await Put(k2, id, Rev(created), new { voucherDate = "2026-03-10", lines = new[] { Line(Sales, 11m) } });
        Assert.Equal(HttpStatusCode.OK, edited.Status);
        var submitted = await Act(k3, id, "submit", Rev(edited));
        var rev = Rev(submitted);
        foreach (var k in new[] { k1, k2, k3 }) Assert.Equal((HttpStatusCode.Conflict, "cash_voucher_approver_not_independent"), Refusal(await Approve(k, id, rev)));
        Assert.Equal((0L, 0L), (await Approvals(), await Entries()));
        var (_, d) = await Member(Approvers);
        Assert.Equal((HttpStatusCode.PreconditionFailed, "revision_conflict"), Refusal(await Approve(d, id, rev - 1)));          // bound to the revision the approver saw
        Assert.Equal(HttpStatusCode.PreconditionRequired, (await Send(HttpMethod.Post, $"{V}/{id}/approve", new { }, d)).Status);
        Assert.Equal(HttpStatusCode.OK, (await Approve(d, id, rev)).Status);
        _ = (c1, c2, c3);
    }

    [PostgresFact]
    public async Task A_retry_by_the_same_approver_returns_the_original_and_another_approver_is_refused_so_one_voucher_has_one_number_and_one_entry()
    {
        await StartP(); await OpenGate();
        var (id, rev) = await Submitted("receipt", "retry-key-0001", [10m]);
        var a1 = await Approver(); var a2 = await Approver();
        var first = await Approve(a1, id, rev);
        var again = await Approve(a1, id, rev);
        Assert.Equal((HttpStatusCode.OK, true), (again.Status, again.Json.GetProperty("replayed").GetBoolean()));
        Assert.Equal(first.Json.GetProperty("approval").GetProperty("officialNumber").GetString(), again.Json.GetProperty("approval").GetProperty("officialNumber").GetString());
        Assert.Equal((HttpStatusCode.Conflict, "cash_voucher_already_approved"), Refusal(await Approve(a2, id, rev)));
        Assert.Equal((1L, 1L, 1L), (await Approvals(), await Entries(), await Events(CashVoucherAuditEvents.Approved)));
    }

    [PostgresFact]
    public async Task Parallel_approvals_by_two_approvers_produce_one_effect()
    {
        await StartP(); await OpenGate();
        var (id, rev) = await Submitted("receipt", "par-key-00001", [10m]);
        var a1 = await Approver(); var a2 = await Approver();
        var all = await Task.WhenAll(Enumerable.Range(0, 6).Select(i => Approve(i % 2 == 0 ? a1 : a2, id, rev)));
        Assert.Equal(1, all.Count(r => r.Status == HttpStatusCode.OK && !r.Json.GetProperty("replayed").GetBoolean()));
        Assert.All(all, r => Assert.True(r.Status is HttpStatusCode.OK || (r.Status == HttpStatusCode.Conflict && r.Error is "cash_voucher_already_approved" or "concurrent_change"), $"{(int)r.Status} {r.Body}"));
        Assert.Equal((1L, 1L, 1L), (await Approvals(), await Entries(), await Events(CashVoucherAuditEvents.Approved)));
        Assert.Equal(1L, await Sql<long>($"SELECT count(DISTINCT {AP.OfficialNumber}) FROM {AP.Table}"));
    }

    [PostgresFact]
    public async Task An_approved_voucher_is_final_and_PostgreSQL_refuses_every_change_of_it()
    {
        await StartP(); await OpenGate();
        var (id, rev) = await Submitted("receipt", "final-key-0001", [10m]);
        var approver = await Approver();
        Assert.Equal(HttpStatusCode.OK, (await Approve(approver, id, rev)).Status);
        Assert.Equal((HttpStatusCode.Conflict, "cash_voucher_approved_is_final"), Refusal(await Act(Maker, id, "cancel", rev, new { reason = "x" })));
        Assert.Equal((HttpStatusCode.Conflict, "cash_voucher_not_draft"), Refusal(await Put(Maker, id, rev, new { voucherDate = "2026-03-10", lines = new[] { Line(Sales, 11m) } })));
        Assert.Equal((HttpStatusCode.Conflict, "cash_voucher_not_draft"), Refusal(await Act(Maker, id, "submit", rev)));
        // two triggers refuse (the guard of migration 0040 and the finality trigger of 0064); which message comes first depends on trigger order, either way the row cannot change
        string[] refusals = ["cash_voucher_approved_is_final", "illegal cash voucher status transition"];
        Assert.Equal("cash_voucher_approved_is_final", await SqlError($"UPDATE {CV.Table} SET {CV.Status} = 5, {CV.Revision} = {CV.Revision} + 1 WHERE {CV.Id} = '{id}'"));   // a move the 0040 guard admits (submitted to cancelled) is refused by the finality trigger
        Assert.Contains(await SqlError($"UPDATE {CV.Table} SET {CV.Note} = 'x', {CV.Revision} = {CV.Revision} + 1 WHERE {CV.Id} = '{id}'"), refusals);
        Assert.Equal("cash vouchers are never removed", await SqlError($"DELETE FROM {CV.Table} WHERE {CV.Id} = '{id}'"));
        // the approval and the void rows are append-only for every writer
        Assert.Equal("cash voucher approvals are append-only", await SqlError($"UPDATE {AP.Table} SET {AP.OfficialNumber} = 'Z-1'"));
        Assert.Equal("cash voucher approvals are append-only", await SqlError($"DELETE FROM {AP.Table}"));
        Assert.Contains(await SqlError($"TRUNCATE {AP.Table}"), new[] { "the cash voucher approvals are never emptied as a whole", "cannot truncate a table referenced in a foreign key constraint" });   // either refusal; the table is also referenced by the void table
        Assert.Equal(((short)2, rev), (await DbStatus(id), await DbRevision(id)));
    }

    [PostgresFact]
    public async Task The_entry_posts_through_the_journal_workflow_and_only_then_the_cash_balance_changes_and_the_state_is_posted()
    {
        await StartP(); await OpenGate();
        var (id, rev) = await Submitted("receipt", "post-key-0001", [25m]);
        var approver = await Approver();
        Assert.Equal(HttpStatusCode.OK, (await Approve(approver, id, rev)).Status);
        Assert.Equal(0m, await Balance(CashGl));
        var entry = await EntryOf(id);
        await PostEntry(entry, await Sql<long>($"SELECT {JE.Rev} FROM {JE.Table} WHERE {JE.Id} = '{entry}'"));
        Assert.Equal((25m, "posted"), (await Balance(CashGl), (await Read(approver, id)).Json.GetProperty("approval").GetProperty("accountingState").GetString()));
        Assert.Equal((HttpStatusCode.Conflict, "cash_voucher_already_approved"), Refusal(await Approve(await Approver(), id, rev)));
        Assert.Equal(1L, await Entries());
    }

    [PostgresFact]
    public async Task Reverse_before_posting_voids_the_voucher_cancels_its_pending_entry_keeps_the_number_void_and_nothing_can_recreate_an_entry()
    {
        await StartP(); await OpenGate();
        var (id, rev) = await Submitted("receipt", "void-key-0001", [10m]);
        var approver = await Approver();
        var number = (await Approve(approver, id, rev)).Json.GetProperty("approval").GetProperty("officialNumber").GetString()!;
        Assert.Equal("reason_required", FieldCode(await Act(approver, id, "reverse", rev, new { reason = "  " }), "reason"));
        var r = await Act(approver, id, "reverse", rev, new { reason = "entered in error" });
        Assert.Equal(HttpStatusCode.OK, r.Status);
        var a = r.Json.GetProperty("approval");
        Assert.Equal(("voided", number, "voided"), (a.GetProperty("accountingState").GetString(), a.GetProperty("officialNumber").GetString(), a.GetProperty("void").GetProperty("kind").GetString() is "voided" ? "voided" : "?"));
        var entry = await EntryOf(id);
        Assert.Equal(((short)6, 1L, 0m), (await EntryStatus(entry), await Rows(VD.Table), await Balance(CashGl)));
        Assert.Equal(1L, await Events(CashVoucherAuditEvents.Reversed));
        Assert.Equal((HttpStatusCode.Conflict, "cash_voucher_already_reversed"), Refusal(await Act(approver, id, "reverse", rev, new { reason = "again" })));
        Assert.Equal((HttpStatusCode.Conflict, "cash_voucher_already_approved"), Refusal(await Approve(await Approver(), id, rev)));   // never approved a second time: no second entry
        // the number stays void and is never reused: the next voucher gets the next one
        var (id2, rev2) = await Submitted("receipt", "void-key-0002", [5m]);
        var number2 = (await Approve(await Approver(), id2, rev2)).Json.GetProperty("approval").GetProperty("officialNumber").GetString()!;
        Assert.Equal((2L, number, true), (await Approvals(), await NumberOf(id), number2 != number && number2.EndsWith("000002")));
        // direct SQL cannot give the voided voucher a second entry (the key is free once the entry is cancelled, but only an approval row can own it)
        var second = await Jrn.CreateAutomaticAsync(Guid.NewGuid(), Company.Id, new AutomaticJournalInput("cashvoucher:" + id.ToString("D"), new JournalInput(new DateOnly(2026, 3, 10), "again", Main,
            [new(CashGl, null, null, 10m, null, Main, null, null, null), new(Sales, null, null, null, 10m, Main, null, null, null)], null)), false);
        Assert.False(second.IsOk);                                                               // refused when its transaction commits (an entry under a voucher key exists only with its approval row); nothing was written
        Assert.Equal(2L, await Entries());
    }

    [PostgresFact]
    public async Task Reverse_after_posting_drafts_the_linked_reversal_entry_and_the_chain_reaches_reversed_when_it_posts()
    {
        await StartP(); await OpenGate();
        var (id, rev) = await Submitted("receipt", "rev-key-00001", [40m]);
        var approver = await Approver();
        Assert.Equal(HttpStatusCode.OK, (await Approve(approver, id, rev)).Status);
        var entry = await EntryOf(id);
        await PostEntry(entry, await Sql<long>($"SELECT {JE.Rev} FROM {JE.Table} WHERE {JE.Id} = '{entry}'"));
        Assert.Equal("required", FieldCode(await Act(approver, id, "reverse", rev, new { reason = "customer returned" }), "reversalDate"));   // a posted entry needs the reversal date
        var r = await Act(approver, id, "reverse", rev, new { reason = "customer returned", reversalDate = "2026-03-12" });
        Assert.Equal(HttpStatusCode.OK, r.Status);
        Assert.Equal("reversal_pending", r.Json.GetProperty("approval").GetProperty("accountingState").GetString());
        var reversal = await Sql<Guid>($"SELECT {VD.ReversalEntryId} FROM {VD.Table} WHERE {VD.VoucherId} = '{id}'");
        Assert.Equal((entry, 40m), (await Sql<Guid>($"SELECT {JE.Reverses} FROM {JE.Table} WHERE {JE.Id} = '{reversal}'"), await Balance(CashGl)));   // still 40 until the reversal posts
        // the reversal entry follows the journal workflow but can never be cancelled outside the voucher
        var cancel = await Jrn.CancelAsync(Guid.NewGuid(), Company.Id, reversal, 1);
        Assert.Equal("cash_voucher_entry_protected", cancel.Code);
        Assert.Equal("cash_voucher_entry_protected", await SqlError($"UPDATE {JE.Table} SET {JE.Status} = 6 WHERE {JE.Id} = '{reversal}'"));
        await PostEntry(reversal, 1);
        Assert.Equal((0m, "reversed"), (await Balance(CashGl), (await Read(approver, id)).Json.GetProperty("approval").GetProperty("accountingState").GetString()));
        Assert.Equal((2L, 1L), (await Entries(), await Rows(VD.Table)));
    }

    [PostgresFact]
    public async Task The_journal_module_refuses_to_cancel_edit_or_reverse_a_voucher_owned_entry_and_so_does_PostgreSQL()
    {
        await StartP(); await OpenGate();
        var (id, rev) = await Submitted("receipt", "own-key-00001", [10m]);
        var approver = await Approver();
        Assert.Equal(HttpStatusCode.OK, (await Approve(approver, id, rev)).Status);
        var entry = await EntryOf(id);
        var erev = await Sql<long>($"SELECT {JE.Rev} FROM {JE.Table} WHERE {JE.Id} = '{entry}'");
        var actor = Guid.NewGuid();
        Assert.Equal("cash_voucher_entry_protected", (await Jrn.CancelAsync(actor, Company.Id, entry, erev)).Code);
        JournalLineInput L(Guid a, decimal? d, decimal? c) => new(a, null, null, d, c, Main, null, null, null);
        Assert.Equal("cash_voucher_entry_protected", (await Jrn.UpdateDraftAsync(actor, Company.Id, entry, erev, new JournalInput(new DateOnly(2026, 3, 10), "edited", Main, [L(CashGl, 11m, null), L(Sales, null, 11m)], null), false)).Code);
        Assert.Equal("cash_voucher_entry_protected", await SqlError($"UPDATE {JE.Table} SET {JE.Status} = 6 WHERE {JE.Id} = '{entry}'"));
        Assert.Equal("cash_voucher_entry_protected", await SqlError($"UPDATE {JE.Table} SET {JE.Desc} = 'edited' WHERE {JE.Id} = '{entry}'"));
        Assert.Equal("cash_voucher_entry_protected", await SqlError($"UPDATE {JE.Table} SET {JE.Date} = '2026-03-11' WHERE {JE.Id} = '{entry}'"));
        Assert.Equal("cash_voucher_entry_protected", await SqlError($"DELETE FROM {JL.Table} WHERE {JL.Entry} = '{entry}'"));
        Assert.Equal("cash_voucher_entry_protected", await SqlError($"UPDATE {JL.Table} SET {JL.BaseDebit} = 1 WHERE {JL.Entry} = '{entry}' AND {JL.BaseDebit} > 0"));
        await PostEntry(entry, erev);
        Assert.Equal("cash_voucher_entry_protected", (await Jrn.ReverseAsync(actor, Company.Id, entry, await Sql<long>($"SELECT {JE.Rev} FROM {JE.Table} WHERE {JE.Id} = '{entry}'"), new ReversalInput(new DateOnly(2026, 3, 12), "x"))).Code);
        Assert.Equal((1L, 1L), (await Entries(), await Approvals()));
    }

    [PostgresFact]
    public async Task The_counter_account_rules_are_checked_again_at_approval_and_a_refused_approval_consumes_no_number()
    {
        await StartP(); await OpenGate();
        var (id, rev) = await Submitted("receipt", "ctr-key-00001", [10m]);
        var approver = await Approver();
        await Sql($"UPDATE {Hasm.Infrastructure.CompanyDatabase.CompanySchema.Account.Table} SET {Hasm.Infrastructure.CompanyDatabase.CompanySchema.Account.IsActive} = false, {Hasm.Infrastructure.CompanyDatabase.CompanySchema.Account.Revision} = {Hasm.Infrastructure.CompanyDatabase.CompanySchema.Account.Revision} + 1 WHERE {Hasm.Infrastructure.CompanyDatabase.CompanySchema.Account.Id} = '{Sales}'");
        var refused = await Approve(approver, id, rev);
        Assert.Equal(HttpStatusCode.BadRequest, refused.Status);
        Assert.Equal("account_not_postable", FieldCode(refused, "lines[0].accountId"));
        Assert.Equal((0L, 0L, 0L), (await Approvals(), await Entries(), await Events(CashVoucherAuditEvents.Approved)));
        await Sql($"UPDATE {Hasm.Infrastructure.CompanyDatabase.CompanySchema.Account.Table} SET {Hasm.Infrastructure.CompanyDatabase.CompanySchema.Account.IsActive} = true, {Hasm.Infrastructure.CompanyDatabase.CompanySchema.Account.Revision} = {Hasm.Infrastructure.CompanyDatabase.CompanySchema.Account.Revision} + 1 WHERE {Hasm.Infrastructure.CompanyDatabase.CompanySchema.Account.Id} = '{Sales}'");
        var ok = await Approve(approver, id, rev);
        Assert.EndsWith("000001", ok.Json.GetProperty("approval").GetProperty("officialNumber").GetString());               // the refused attempt consumed no number
    }

    [PostgresFact]
    public async Task The_voucher_date_must_fall_in_an_open_fiscal_period_at_approval_and_a_refusal_writes_and_numbers_nothing()
    {
        await StartP(); await OpenGate();
        var approver = await Approver();
        var (none, r0) = await Submitted("receipt", "per-key-00001", [10m], "2025-12-31");                 // before the first fiscal year: a draft does not need a period
        Assert.Equal((HttpStatusCode.Conflict, "no_fiscal_period"), Refusal(await Approve(approver, none, r0)));
        var (soft, r1) = await Submitted("receipt", "per-key-00002", [10m], "2026-02-10");
        var feb = (await Fiscal.FindPeriodAsync(Company.Id, new DateOnly(2026, 2, 10)))!;
        var closed = await Fiscal.SoftCloseAsync(Admin.Id, Company.Id, feb.Id, feb.Revision);
        Assert.True(closed.IsOk, closed.Code);
        Assert.Equal((HttpStatusCode.Conflict, "fiscal_period_soft_closed"), Refusal(await Approve(approver, soft, r1)));   // without company.journalsoftclosed.post: refused (PA-1, D-157; the holder is covered by A_holder_of_the_soft_closed_permission...)
        var fin = await Fiscal.FinalCloseAsync(Admin.Id, Company.Id, feb.Id, closed.Value!.Revision);
        Assert.True(fin.IsOk, fin.Code);
        Assert.Equal((HttpStatusCode.Conflict, "fiscal_period_final_closed"), Refusal(await Approve(approver, soft, r1)));
        Assert.Equal((0L, 0L), (await Approvals(), await Entries()));
        var (open, r2) = await Submitted("receipt", "per-key-00003", [10m], "2026-03-10");
        Assert.EndsWith("000001", (await Approve(approver, open, r2)).Json.GetProperty("approval").GetProperty("officialNumber").GetString());   // no number was consumed by the refusals
    }

    [PostgresFact]
    public async Task Reversing_a_voucher_that_never_posted_voids_its_number_in_the_numbering_register()
    {
        await StartP(); await OpenGate();
        var (id, rev) = await Submitted("receipt", "nvo-key-00001", [10m]);
        var approver = await Approver();
        var number = (await Approve(approver, id, rev)).Json.GetProperty("approval").GetProperty("officialNumber").GetString()!;
        Assert.Equal(0L, await Rows(NU.Table, $"{NU.Number} = '{number}' AND {NU.VoidedAtUtc} IS NOT NULL"));
        Assert.Equal(HttpStatusCode.OK, (await Act(approver, id, "reverse", rev, new { reason = "entered in error" })).Status);
        Assert.Equal((1L, 1L), (await Rows(NU.Table, $"{NU.DocType} = 'cash_voucher' AND {NU.Number} = '{number}'"), await Rows(NU.Table, $"{NU.Number} = '{number}' AND {NU.VoidedAtUtc} IS NOT NULL AND {NU.VoidReason} = 'entered in error'")));
        // a voucher that POSTED and is then reversed keeps its live number: its posted entry stays in the books
        var (p, pr) = await Submitted("receipt", "nvo-key-00002", [10m]);
        var pn = (await Approve(approver, p, pr)).Json.GetProperty("approval").GetProperty("officialNumber").GetString()!;
        var entry = await EntryOf(p);
        await PostEntry(entry, await Sql<long>($"SELECT {JE.Rev} FROM {JE.Table} WHERE {JE.Id} = '{entry}'"));
        Assert.Equal(HttpStatusCode.OK, (await Act(approver, p, "reverse", pr, new { reason = "returned", reversalDate = "2026-03-12" })).Status);
        Assert.Equal(0L, await Rows(NU.Table, $"{NU.Number} = '{pn}' AND {NU.VoidedAtUtc} IS NOT NULL"));
    }

    [PostgresFact]
    public async Task A_failure_after_the_number_was_issued_rolls_the_whole_approval_back_and_the_next_approval_gets_the_first_number()
    {
        await StartP(); await OpenGate();
        var (id, rev) = await Submitted("receipt", "fail-key-00001", [10m]);
        var approver = await Approver();
        // the journal refuses the entry (its cash ledger account is inactive) AFTER the number was issued: plan section 8, "a failed journal creation consumes no number"
        await Sql($"UPDATE {Acct.Table} SET {Acct.IsActive} = false, {Acct.Revision} = {Acct.Revision} + 1 WHERE {Acct.Id} = '{CashGl}'");
        var refused = await Approve(approver, id, rev);
        Assert.False(refused.Status == HttpStatusCode.OK, refused.Body);
        Assert.Equal((0L, 0L, 0L), (await Approvals(), await Entries(), await Rows(NU.Table, $"{NU.DocType} = 'cash_voucher'")));
        await Sql($"UPDATE {Acct.Table} SET {Acct.IsActive} = true, {Acct.Revision} = {Acct.Revision} + 1 WHERE {Acct.Id} = '{CashGl}'");
        Assert.EndsWith("000001", (await Approve(approver, id, rev)).Json.GetProperty("approval").GetProperty("officialNumber").GetString());
    }

    [PostgresFact]
    public async Task No_line_can_be_added_to_the_entry_of_an_approved_voucher()
    {
        await StartP(); await OpenGate();
        var (id, rev) = await Submitted("receipt", "add-key-00001", [10m]);
        Assert.Equal(HttpStatusCode.OK, (await Approve(await Approver(), id, rev)).Status);
        var entry = await EntryOf(id);
        var sql = $"INSERT INTO {JL.Table} ({JL.Entry}, {JL.No}, {JL.Account}, {JL.Cur}, {JL.Debit}, {JL.Credit}, {JL.Rate}, {JL.BaseDebit}, {JL.BaseCredit}, {JL.Branch}) VALUES ('{entry}', 9, '{Rent}', 'JOD', 1, 0, 1, 1, 0, '{Main}')";
        Assert.Equal("cash_voucher_entry_protected", await SqlError(sql));
        Assert.Equal(2L, await Rows(JL.Table));
    }

    [PostgresFact]
    public async Task A_pending_voucher_entry_blocks_the_close_of_its_period_like_any_pending_entry()
    {
        await StartP(); await OpenGate();
        var (id, rev) = await Submitted("receipt", "blk-key-00001", [10m]);
        Assert.Equal(HttpStatusCode.OK, (await Approve(await Approver(), id, rev)).Status);
        var mar = (await Fiscal.FindPeriodAsync(Company.Id, new DateOnly(2026, 3, 10)))!;
        var close = await Fiscal.SoftCloseAsync(Admin.Id, Company.Id, mar.Id, mar.Revision);
        Assert.False(close.IsOk);                                                                 // the journal's own close guard sees the pending draft entry
    }
}

/// <summary>D-213: a physical cashbox never goes negative (a bank overdraft needs an authorised facility, which is not modelled, so the same rule applies); simultaneous payments are serialised.</summary>
public class CashVoucherPostingFundsTests : CashVoucherPostingTestBase
{
    [PostgresFact]
    public async Task A_payment_above_the_available_balance_is_refused_and_pending_payments_commit_their_money()
    {
        await StartP(); await OpenGate();
        var approver = await Approver();
        var (p0, r0) = await Submitted("payment", "fund-key-00001", [10m]);
        Assert.Equal((HttpStatusCode.Conflict, "cash_insufficient_funds"), Refusal(await Approve(approver, p0, r0)));           // nothing in the box
        Assert.Equal((0L, 0L), (await Approvals(), await Entries()));
        await Fund(100m);
        var (p1, r1) = await Submitted("payment", "fund-key-00002", [60m]);
        var (p2, r2) = await Submitted("payment", "fund-key-00003", [60m]);
        var (p3, r3) = await Submitted("payment", "fund-key-00004", [40m]);
        Assert.Equal(HttpStatusCode.OK, (await Approve(approver, p1, r1)).Status);
        Assert.Equal((HttpStatusCode.Conflict, "cash_insufficient_funds"), Refusal(await Approve(approver, p2, r2)));           // 100 - 60 committed < 60: the pending payment's money is committed
        Assert.Equal(HttpStatusCode.OK, (await Approve(approver, p3, r3)).Status);                                               // 100 - 60 = 40 is exactly enough
        Assert.Equal((2L, 100m), (await Approvals(), await Balance(CashGl)));                                                    // the ledger balance moves only when the entries post
        // voiding the first payment releases its commitment
        Assert.Equal(HttpStatusCode.OK, (await Act(approver, p1, "reverse", r1, new { reason = "paid elsewhere" })).Status);
        Assert.Equal(HttpStatusCode.OK, (await Approve(approver, p2, r2)).Status);
        // the payment entry is the mirror image of a receipt: the cash account is CREDITED
        Assert.Equal(60m, await Sql<decimal>($"SELECT {JL.BaseCredit} FROM {JL.Table} WHERE {JL.Account} = '{CashGl}' AND {JL.Entry} = '{await EntryOf(p2)}'"));
    }

    [PostgresFact]
    public async Task The_pending_reversal_of_a_posted_receipt_commits_its_money_so_a_payment_cannot_overdraw_beside_it()
    {
        await StartP(); await OpenGate();
        var approver = await Approver();
        var (rc, rr) = await Submitted("receipt", "rev-fund-0001", [100m]);
        Assert.Equal(HttpStatusCode.OK, (await Approve(approver, rc, rr)).Status);
        var entry = await EntryOf(rc);
        await PostEntry(entry, await Sql<long>($"SELECT {JE.Rev} FROM {JE.Table} WHERE {JE.Id} = '{entry}'"));          // the box holds 100
        Assert.Equal(HttpStatusCode.OK, (await Act(approver, rc, "reverse", rr, new { reason = "returned", reversalDate = "2026-03-12" })).Status);   // a pending reversal will CREDIT 100
        var (p, pr) = await Submitted("payment", "rev-fund-0002", [100m]);
        Assert.Equal((HttpStatusCode.Conflict, "cash_insufficient_funds"), Refusal(await Approve(approver, p, pr)));       // 100 posted - 100 pending credit = 0 available
        Assert.Equal(1L, await Approvals());
        // nothing is available, so even a small payment is refused
        var (p2, pr2) = await Submitted("payment", "rev-fund-0003", [1m]);
        Assert.Equal((HttpStatusCode.Conflict, "cash_insufficient_funds"), Refusal(await Approve(approver, p2, pr2)));
    }

    [PostgresFact]
    public async Task The_reversal_of_a_posted_receipt_is_refused_when_the_money_was_spent_since_and_allowed_when_the_funds_remain()
    {
        // review M-1 (D-213): receipt 100 posted, payment 100 posted (box 0): reversing the receipt would credit the box 100 and leave it at -100
        await StartP(); await OpenGate();
        var approver = await Approver();
        var (rc, rr) = await Submitted("receipt", "rev-neg-0001", [100m]);
        Assert.Equal(HttpStatusCode.OK, (await Approve(approver, rc, rr)).Status);
        var entry = await EntryOf(rc);
        await PostEntry(entry, await Sql<long>($"SELECT {JE.Rev} FROM {JE.Table} WHERE {JE.Id} = '{entry}'"));
        var (p, pr) = await Submitted("payment", "rev-neg-0002", [100m]);
        Assert.Equal(HttpStatusCode.OK, (await Approve(approver, p, pr)).Status);
        var pe = await EntryOf(p);
        await PostEntry(pe, await Sql<long>($"SELECT {JE.Rev} FROM {JE.Table} WHERE {JE.Id} = '{pe}'"));                   // the box holds 0
        Assert.Equal((HttpStatusCode.Conflict, "cash_insufficient_funds"), Refusal(await Act(approver, rc, "reverse", rr, new { reason = "returned", reversalDate = "2026-03-12" })));
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {JE.Table} WHERE {JE.Id} <> '{entry}' AND {JE.Id} <> '{pe}'"));   // no reversal entry was drafted
        // control: with the funds still in the box the same reversal is allowed (a payment voucher reversal needs no funds either)
        var (rc2, rr2) = await Submitted("receipt", "rev-neg-0003", [50m]);
        Assert.Equal(HttpStatusCode.OK, (await Approve(approver, rc2, rr2)).Status);
        var e2 = await EntryOf(rc2);
        await PostEntry(e2, await Sql<long>($"SELECT {JE.Rev} FROM {JE.Table} WHERE {JE.Id} = '{e2}'"));                   // the box holds 50
        Assert.Equal(HttpStatusCode.OK, (await Act(approver, rc2, "reverse", rr2, new { reason = "returned", reversalDate = "2026-03-12" })).Status);
    }

    [PostgresFact]
    public async Task A_payment_may_spend_exactly_the_posted_balance_and_a_receipt_needs_no_funds()
    {
        await StartP(); await OpenGate();
        var approver = await Approver();
        await Fund(50m);
        var (p, r) = await Submitted("payment", "fund-key-00011", [50m]);
        Assert.Equal(HttpStatusCode.OK, (await Approve(approver, p, r)).Status);
        var (rc, rr) = await Submitted("receipt", "fund-key-00012", [5m]);
        Assert.Equal(HttpStatusCode.OK, (await Approve(approver, rc, rr)).Status);
    }

    [PostgresFact]
    public async Task Two_payments_approved_at_the_same_time_cannot_overdraw_the_cashbox()
    {
        await StartP(); await OpenGate();
        await Fund(100m);
        var a1 = await Approver(); var a2 = await Approver();
        var (p1, r1) = await Submitted("payment", "race-key-00001", [60m]);
        var (p2, r2) = await Submitted("payment", "race-key-00002", [60m]);
        var both = await Task.WhenAll(Approve(a1, p1, r1), Approve(a2, p2, r2));
        Assert.Equal(1, both.Count(x => x.Status == HttpStatusCode.OK));
        var lost = both.Single(x => x.Status != HttpStatusCode.OK);
        Assert.True(lost.Error is "cash_insufficient_funds" or "concurrent_change", $"{(int)lost.Status} {lost.Body}");
        Assert.Equal((1L, 1L), (await Approvals(), await Entries(JE.Status + " = 1")));
        // a second round on the same box: post the winner's entry, fund it again, and two more simultaneous payments again admit exactly one
        var winner = both.Single(x => x.Status == HttpStatusCode.OK);
        var wid = winner.Json.GetProperty("id").GetGuid();
        var wentry = await EntryOf(wid);
        await PostEntry(wentry, await Sql<long>($"SELECT {JE.Rev} FROM {JE.Table} WHERE {JE.Id} = '{wentry}'"));   // balance 100 - 60 = 40
        await Fund(20m);                                                                                           // 60 available
        var (p3, r3) = await Submitted("payment", "race-key-00003", [50m]);
        var (p4, r4) = await Submitted("payment", "race-key-00004", [50m]);
        var again = await Task.WhenAll(Approve(a2, p3, r3), Approve(a1, p4, r4));
        Assert.Equal(1, again.Count(x => x.Status == HttpStatusCode.OK));
        Assert.True(again.Single(x => x.Status != HttpStatusCode.OK).Error is "cash_insufficient_funds" or "concurrent_change");
        Assert.Equal(2L, await Approvals());
    }
}

/// <summary>D-259: before posting is activated, a cash or bank account is not deactivated while its ledger account has a non-zero balance or a pending line.</summary>
public class CashVoucherPostingDeactivationTests : CashVoucherPostingTestBase
{
    private Task<string> Deactivate(Guid account) =>
        SqlError($"UPDATE {Hasm.Infrastructure.CompanyDatabase.CompanySchema.CashAccount.Table} SET {Hasm.Infrastructure.CompanyDatabase.CompanySchema.CashAccount.IsActive} = false, {Hasm.Infrastructure.CompanyDatabase.CompanySchema.CashAccount.Revision} = {Hasm.Infrastructure.CompanyDatabase.CompanySchema.CashAccount.Revision} + 1 WHERE {Hasm.Infrastructure.CompanyDatabase.CompanySchema.CashAccount.Id} = '{account}'");

    [PostgresFact]
    public async Task An_account_with_a_non_zero_posted_balance_or_a_pending_line_is_not_deactivated_and_an_empty_one_is()
    {
        await StartP();
        var other = await Gl("1102"); var empty = IdOf(await Create(await AccountManager(), Cashbox("c2", Main, other)));
        Assert.Equal("", await Deactivate(empty));                                                 // no balance, no pending line, no voucher: allowed (the S1 behaviour is unchanged)
        JournalLineInput L(Guid a, decimal? d, decimal? c) => new(a, null, null, d, c, Main, null, null, null);
        var draft = await Jrn.CreateDraftAsync(Guid.NewGuid(), Company.Id, new JournalInput(new DateOnly(2026, 3, 1), "pending", Main, [L(CashGl, 10m, null), L(Equity, null, 10m)], null), false);
        Assert.True(draft.IsOk, draft.Code);
        Assert.Equal("cash_account_has_pending_entries", await Deactivate(Box));                   // a pending (draft) line on its ledger account
        await PostEntry(draft.Value!.Header.Id, draft.Value.Header.Revision);
        Assert.Equal("cash_account_nonzero_balance", await Deactivate(Box));                       // a posted balance of 10
        // taking the money out again (a posted entry of the opposite side) brings the balance to zero: allowed
        var back = await Jrn.CreateDraftAsync(Guid.NewGuid(), Company.Id, new JournalInput(new DateOnly(2026, 3, 2), "out", Main, [L(Equity, 10m, null), L(CashGl, null, 10m)], null), false);
        await PostEntry(back.Value!.Header.Id, back.Value.Header.Revision);
        Assert.Equal("", await Deactivate(Box));
    }

    [PostgresFact]
    public async Task A_journal_line_on_the_ledger_account_of_a_cash_account_share_locks_the_account_row_until_its_transaction_ends()
    {
        await StartP();
        JournalLineInput L(Guid a, decimal? d, decimal? c) => new(a, null, null, d, c, Main, null, null, null);
        var draft = await Jrn.CreateDraftAsync(Guid.NewGuid(), Company.Id, new JournalInput(new DateOnly(2026, 3, 1), "other", Main, [L(Rent, 1m, null), L(Equity, null, 1m)], null), false);
        Assert.True(draft.IsOk, draft.Code);
        // an uncommitted INSERT of a line on the cash ledger account (the draft stays unbalanced and is rolled back) holds a share lock on the cash account row: the deactivation (a row lock) and the funds check of an approval wait for it
        await using var a = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));
        await a.OpenAsync();
        await using var tx = await a.BeginTransactionAsync();
        await using (var ins = new NpgsqlCommand($"INSERT INTO {JL.Table} ({JL.Entry}, {JL.No}, {JL.Account}, {JL.Cur}, {JL.Debit}, {JL.Credit}, {JL.Rate}, {JL.BaseDebit}, {JL.BaseCredit}, {JL.Branch}) VALUES ('{draft.Value!.Header.Id}', 9, '{CashGl}', 'JOD', 0, 1, 1, 0, 1, '{Main}')", a, tx))
            await ins.ExecuteNonQueryAsync();
        await using var b = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));
        await b.OpenAsync();
        await using var probe = new NpgsqlCommand($"SELECT 1 FROM {CAcc.Table} WHERE {CAcc.Id} = '{Box}' FOR UPDATE NOWAIT", b);
        var ex = await Assert.ThrowsAsync<PostgresException>(() => probe.ExecuteNonQueryAsync());
        Assert.Equal(PostgresErrorCodes.LockNotAvailable, ex.SqlState);
        await tx.RollbackAsync();
        await using var after = new NpgsqlCommand($"SELECT 1 FROM {CAcc.Table} WHERE {CAcc.Id} = '{Box}' FOR UPDATE NOWAIT", b);
        Assert.NotNull(await after.ExecuteScalarAsync());                                          // released with the transaction
    }

    [PostgresFact]
    public async Task An_account_with_an_approved_voucher_stays_active_whatever_its_state_until_the_owner_decides_the_loosening()
    {
        await StartP(); await OpenGate();
        var (id, rev) = await Submitted("receipt", "deact-key-0001", [10m]);
        Assert.Equal(HttpStatusCode.OK, (await Approve(await Approver(), id, rev)).Status);
        Assert.Contains(await Deactivate(Box), new[] { "cash_account_has_open_documents", "cash_account_has_pending_entries" });
        var entry = await EntryOf(id);
        await PostEntry(entry, await Sql<long>($"SELECT {JE.Rev} FROM {JE.Table} WHERE {JE.Id} = '{entry}'"));
        Assert.NotEqual("", await Deactivate(Box));                                                // the rule of migration 0040 stays (any voucher not cancelled blocks): owner question Q-H
    }
}

/// <summary>The approval, void and entry guards by direct SQL (the owner connection of the disposable database): what PostgreSQL itself accepts and refuses with the gate OPEN.</summary>
public class CashVoucherPostingGuardTests : CashVoucherPostingTestBase
{
    private string ApprovalSql(Guid voucher, long revision, Guid by, Guid entry, string total = "10", string number = "T-1") =>
        $"INSERT INTO {AP.Table} ({AP.VoucherId}, {AP.VoucherRevision}, {AP.ApprovedBy}, {AP.ApprovedAtUtc}, {AP.OfficialNumber}, {AP.FiscalYearId}, {AP.JournalEntryId}, {AP.Total}) " +
        $"VALUES ('{voucher}', {revision}, '{by}', now(), '{number}', (SELECT {Hasm.Infrastructure.CompanyDatabase.CompanySchema.FiscalYear.Id} FROM {Hasm.Infrastructure.CompanyDatabase.CompanySchema.FiscalYear.Table} LIMIT 1), '{entry}', {total})";

    private async Task<Guid> DraftEntry(string key, decimal amount = 10m)
    {
        var d = await Jrn.CreateAutomaticAsync(Guid.NewGuid(), Company.Id, new AutomaticJournalInput(key, new JournalInput(new DateOnly(2026, 3, 10), "e", Main,
            [new(CashGl, null, null, amount, null, Main, null, null, null), new(Sales, null, null, null, amount, Main, null, null, null)], null)), false);
        return d.IsOk ? d.Value!.Header.Id : Guid.Empty;
    }

    [PostgresFact]
    public async Task An_approval_row_is_accepted_only_for_a_submitted_voucher_at_its_revision_by_an_independent_user_with_exactly_its_entry()
    {
        await StartP(); await OpenGate();
        var (id, rev) = await Submitted("receipt", "grd-key-00001", [10m]);
        var draftOnly = IdOf(await Post(Maker, new { kind = "receipt", cashAccountId = Box, voucherDate = "2026-03-10", idempotencyKey = "grd-key-00002", lines = new[] { Line(Sales, 10m) } }));
        var creator = await Sql<Guid>($"SELECT {CV.CreatedBy} FROM {CV.Table} WHERE {CV.Id} = '{id}'");
        var stranger = Guid.NewGuid();
        // no entry yet: an automatic entry under ANOTHER key cannot be linked, and the key of the voucher cannot be created without its approval row (refused at commit)
        Assert.Equal(Guid.Empty, await DraftEntry("cashvoucher:" + id.ToString("D")));
        var wrongKey = await DraftEntry("other:" + id.ToString("D"));
        Assert.Equal("cash_voucher_entry_mismatch", await SqlError(ApprovalSql(id, rev, stranger, wrongKey)));
        Assert.Equal("cash_voucher_not_submitted", await SqlError(ApprovalSql(draftOnly, 1, stranger, wrongKey)));
        Assert.Equal(0L, await Approvals());
        _ = creator;
    }

    [PostgresFact]
    public async Task PostgreSQL_itself_refuses_a_stale_revision_and_an_approver_who_created_edited_or_submitted_the_voucher()
    {
        await StartP(); await OpenGate();
        var (id, rev) = await Submitted("receipt", "grd-key-00031", [10m]);
        var creator = await Sql<Guid>($"SELECT {CV.CreatedBy} FROM {CV.Table} WHERE {CV.Id} = '{id}'");
        var submitter = await Sql<Guid>($"SELECT {CV.SubmittedBy} FROM {CV.Table} WHERE {CV.Id} = '{id}'");
        var editor = await Sql<Guid>($"SELECT {CV.UpdatedBy} FROM {CV.Table} WHERE {CV.Id} = '{id}'");
        var entry = Guid.NewGuid();   // the revision and independence rules are judged BEFORE the entry is looked at
        Assert.Equal("cash_voucher_revision_mismatch", await SqlError(ApprovalSql(id, rev - 1, Guid.NewGuid(), entry)));
        foreach (var who in new[] { creator, submitter, editor }) Assert.Equal("cash_voucher_approver_not_independent", await SqlError(ApprovalSql(id, rev, who, entry)));
        Assert.Equal(0L, await Approvals());
    }

    [PostgresFact]
    public async Task A_void_row_needs_an_approval_and_the_review_rows_and_voucher_rows_stay_untouched()
    {
        await StartP(); await OpenGate();
        var (id, _) = await Submitted("receipt", "grd-key-00011", [10m]);
        Assert.Equal("cash_voucher_not_approved", await SqlError($"INSERT INTO {VD.Table} ({VD.VoucherId}, {VD.Kind}, {VD.Reason}, {VD.ActorId}, {VD.AtUtc}) VALUES ('{id}', 1, 'x', '{Guid.NewGuid()}', now())"));
        Assert.Equal((0L, (short)2), (await Rows(VD.Table), await DbStatus(id)));
    }

    [PostgresFact]
    public async Task A_void_row_of_an_approved_voucher_is_append_only_and_kind_one_needs_the_entry_cancelled_in_the_same_transaction()
    {
        await StartP(); await OpenGate();
        var (id, rev) = await Submitted("receipt", "grd-key-00021", [10m]);
        Assert.Equal(HttpStatusCode.OK, (await Approve(await Approver(), id, rev)).Status);
        Assert.Contains("violates check constraint", await SqlError($"INSERT INTO {VD.Table} ({VD.VoucherId}, {VD.Kind}, {VD.Reason}, {VD.ActorId}, {VD.AtUtc}, {VD.ReversalEntryId}) VALUES ('{id}', 1, 'x', '{Guid.NewGuid()}', now(), '{Guid.NewGuid()}')"));   // kind 1 has no reversal entry
        Assert.Contains("violates check constraint", await SqlError($"INSERT INTO {VD.Table} ({VD.VoucherId}, {VD.Kind}, {VD.Reason}, {VD.ActorId}, {VD.AtUtc}) VALUES ('{id}', 1, '   ', '{Guid.NewGuid()}', now())"));   // a reason is mandatory
        // a void of kind 1 without cancelling the entry is refused when the transaction commits
        Assert.Equal("cash_voucher_void_incoherent", await SqlError($"INSERT INTO {VD.Table} ({VD.VoucherId}, {VD.Kind}, {VD.Reason}, {VD.ActorId}, {VD.AtUtc}) VALUES ('{id}', 1, 'x', '{Guid.NewGuid()}', now())"));
        // a void of kind 2 needs the entry POSTED first
        Assert.Equal("cash_voucher_entry_not_posted", await SqlError($"INSERT INTO {VD.Table} ({VD.VoucherId}, {VD.Kind}, {VD.Reason}, {VD.ActorId}, {VD.AtUtc}, {VD.ReversalEntryId}) VALUES ('{id}', 2, 'x', '{Guid.NewGuid()}', now(), '{await EntryOf(id)}')"));
        Assert.Equal(0L, await Rows(VD.Table));
        Assert.Equal(HttpStatusCode.OK, (await Act(await Approver(), id, "reverse", rev, new { reason = "ok" })).Status);
        Assert.Equal("cash voucher voids are append-only", await SqlError($"UPDATE {VD.Table} SET {VD.Reason} = 'changed'"));
        Assert.Equal("cash voucher voids are append-only", await SqlError($"DELETE FROM {VD.Table}"));
        Assert.Equal("the cash voucher voids are never emptied as a whole", await SqlError($"TRUNCATE {VD.Table}"));
    }
}

/// <summary>The permission rows of the two actions: 401, 403, branch scope (another branch answers like an unknown id), and the masked answer for an approver who cannot view.</summary>
public class CashVoucherPostingAccessTests : CashVoucherPostingTestBase
{
    [PostgresFact]
    public async Task Approve_and_reverse_need_their_own_permission_on_the_branch_and_are_inert_without_a_session()
    {
        await StartP(); await OpenGate();
        var (id, rev) = await Submitted("receipt", "acc-key-00001", [10m]);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Post, $"{V}/{id}/approve", new { }, null, ifMatch: $"\"{rev}\"")).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Post, $"{V}/{id}/reverse", new { reason = "x" }, null, ifMatch: $"\"{rev}\"")).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await Approve(Maker, id, rev)).Status);                                         // create/submit/cancel are not approve
        var viewerOnly = await AsMember([PermissionCatalog.Codes.CashVouchersView]);
        Assert.Equal(HttpStatusCode.Forbidden, (await Approve(viewerOnly, id, rev)).Status);
        var approveOnly = await AsMember([PermissionCatalog.Codes.CashVouchersApprove]);
        Assert.Equal(HttpStatusCode.Forbidden, (await Act(approveOnly, id, "reverse", rev, new { reason = "x" })).Status);   // approve is not reverse
        // another branch only: an unknown id, nothing revealed, nothing written
        var other = (await Make("B2")).Id;
        var elsewhere = await AsMember(Approvers, ScopeKind.Branch, other);
        Assert.Equal((HttpStatusCode.NotFound, "cash_voucher_not_found"), Refusal(await Approve(elsewhere, id, rev)));
        Assert.Equal((HttpStatusCode.NotFound, "cash_voucher_not_found"), Refusal(await Act(elsewhere, id, "reverse", rev, new { reason = "x" })));
        Assert.Equal((0L, 0L), (await Approvals(), await Entries()));
        // an approver who may not VIEW the voucher gets the identifiers and the state, never the party, texts, lines or history
        var blind = await AsMember([PermissionCatalog.Codes.CashVouchersApprove]);
        var r = await Approve(blind, id, rev);
        Assert.Equal(HttpStatusCode.OK, r.Status);
        Assert.Equal((0, 0), (r.Json.GetProperty("lines").GetArrayLength(), r.Json.GetProperty("events").GetArrayLength()));
        Assert.Equal(System.Text.Json.JsonValueKind.Null, r.Json.GetProperty("approval").ValueKind);
    }
}

/// <summary>The REAL per-company runtime role (role-capable disposable cluster only): it cannot write the D-214 review table or change an approval, and the whole approval path (its triggers read the review, journal and cash tables with invoker rights, the line trigger share-locks the cash account row) works under it.</summary>
public class CashVoucherPostingRuntimeRoleTests : CashVoucherPostingTestBase
{
    protected override bool RolesRequired => true;

    private static async Task<string?> Try(NpgsqlConnection conn, string sql)
    {
        try { await using var cmd = new NpgsqlCommand(sql, conn); await cmd.ExecuteNonQueryAsync(); return null; }
        catch (PostgresException ex) { return ex.SqlState; }
    }

    [PostgresRoleFact]
    public async Task The_runtime_role_cannot_write_the_review_table_or_change_an_approval_and_runs_the_whole_approval_path()
    {
        await StartP(); await OpenGate();
        await new CompanyRuntimeProvisioner(Configured(useRoleAdmin: true), Registry).GrantAsync(Company.Id);
        var role = CompanyRuntimeRole.NameFor(Company.PhysicalDatabaseName);
        var credential = (await new FileCompanyCredentialStore(CredentialDirectory).GetAsync(Company.Id))!;
        var cs = new NpgsqlConnectionStringBuilder(Configured().BuildCompanyRuntimeConnectionString(Company.PhysicalDatabaseName, credential.Username, credential.Password)) { Pooling = false }.ConnectionString;
        var resolver = RealResolver();
        var tx = new CompanyAuditedTransactions(resolver, Audit, Clock);
        var vouchers = new CashVoucherService(resolver, tx, Clock);
        var posting = new CashVoucherPostingService(resolver, tx, new JournalService(resolver, tx, Clock), Clock);
        var creator = Guid.NewGuid();
        var created = await vouchers.CreateAsync(creator, Company.Id, new CashVoucherInput("receipt", Box, new DateOnly(2026, 3, 10), null, null, null, "rt-key-0000001", [new CashVoucherLineInput(Sales, 10m, null)]));
        Assert.True(created.IsOk, created.Code);
        var id = created.Value!.Id;
        Assert.True((await vouchers.SubmitAsync(creator, Company.Id, id, 1)).IsOk);
        var approved = await posting.ApproveAsync(Guid.NewGuid(), Company.Id, id, 2);
        Assert.True(approved.IsOk, approved.Code);
        Assert.Equal("pending", approved.Value!.Approval!.AccountingState.ToString().ToLowerInvariant());
        Assert.True((await posting.ReverseAsync(Guid.NewGuid(), Company.Id, id, 2, "runtime", null)).IsOk);

        await using var rt = new NpgsqlConnection(cs);
        await rt.OpenAsync();
        Assert.Empty(await CompanyRuntimePrivileges.FindViolationsAsync(rt, role));
        // the review table: read only (the rows are written on the owner connection)
        Assert.Null(await Try(rt, $"SELECT count(*) FROM {RV.Table}"));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, await Try(rt, $"INSERT INTO {RV.Table} ({RV.Kind}, {RV.Reference}, {RV.RecordedBy}, {RV.RecordedAtUtc}) VALUES (1, 'x', 'y', now())"));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, await Try(rt, $"UPDATE {RV.Table} SET {RV.Reference} = 'x'"));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, await Try(rt, $"DELETE FROM {RV.Table}"));
        // approvals and voids: insert and read only
        foreach (var table in new[] { AP.Table, VD.Table })
        {
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, await Try(rt, $"UPDATE {table} SET {(table == AP.Table ? AP.OfficialNumber : VD.Reason)} = 'x'"));
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, await Try(rt, $"DELETE FROM {table}"));
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, await Try(rt, $"TRUNCATE {table} CASCADE"));
        }
    }
}
