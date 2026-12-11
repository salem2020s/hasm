using Hasm.Infrastructure.SystemDatabase;
using System.Net;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Cash;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Ledger;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using AP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CashTransferApproval;
using CAcc = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CashAccount;
using CT = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CashTransfer;
using FY = Hasm.Infrastructure.CompanyDatabase.CompanySchema.FiscalYear;
using JE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;
using JL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalLine;
using NU = Hasm.Infrastructure.CompanyDatabase.CompanySchema.NumberIssue;
using RV = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CashPostingReview;
using VD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CashTransferVoid;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Phase 3.14 slice S3b: cash transfer approval, official number, the two-sided journal entry and the privileged reverse action, INERT behind the D-214 gate (the twin of <see cref="CashVoucherPostingTestBase"/>, slice S2b). Over real HTTP
/// and by direct SQL on the disposable cluster. The approve and reverse codes are in no preset role, so every member holds them through a role the test creates. The gate is opened by inserting the two review rows on the owner
/// connection (the only way: no API or runtime path writes them). Two cashboxes of ONE branch (D-211 Q7): <see cref="BoxA"/> (source) and <see cref="BoxB"/> (target).
/// </summary>
public abstract class CashTransferPostingTestBase : CashTransferTestBase
{
    protected static readonly string[] Approvers = [PermissionCatalog.Codes.CashTransfersView, PermissionCatalog.Codes.CashTransfersApprove, PermissionCatalog.Codes.CashTransfersReverse];
    protected Guid Main, BoxA, BoxB, GlA, GlB, Equity, Rent;
    protected string Maker = "";
    protected FiscalCalendarService Fiscal => factory!.Services.GetRequiredService<FiscalCalendarService>();
    protected JournalService Jrn => factory!.Services.GetRequiredService<JournalService>();

    /// <summary>The API, the base currency, the fiscal year 2026 (monthly, open), two cashboxes of the main branch with their ledger accounts, an equity and an expense account, and a teller.</summary>
    protected async Task StartP()
    {
        await StartV();
        Main = await MainBranch();
        BoxA = await Box("ta", Main, "1101"); BoxB = await Box("tb", Main, "1102");
        GlA = await Sql<Guid>($"SELECT {CAcc.AccountId} FROM {CAcc.Table} WHERE {CAcc.Id} = '{BoxA}'");
        GlB = await Sql<Guid>($"SELECT {CAcc.AccountId} FROM {CAcc.Table} WHERE {CAcc.Id} = '{BoxB}'");
        Equity = await Gl("3101", 3); Rent = await Gl("5101", 5);
        var settings = await factory!.Services.GetRequiredService<CompanyConfigurationService>().PutSettingsAsync(Admin.Id, Company.Id, 0, new SettingsInput("en", "yyyy-MM-dd", "latin", "UTC"));
        Assert.True(settings.IsOk, settings.Code);
        var y = await Fiscal.CreateYearAsync(Admin.Id, Company.Id, new FiscalYearInput("FY2026", new DateOnly(2026, 1, 1), "monthly"));
        Assert.True(y.IsOk, y.Code);
        Maker = await AsMember(Teller);
    }

    // ---- PA-5 helpers (approval policy of the cash transfer single approval step) ----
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

    /// <summary>A transfer created and SUBMITTED by the teller (the same user): returns its id and revision (2).</summary>
    protected async Task<(Guid Id, long Revision)> SubmittedT(string key, decimal amount, Guid? from = null, Guid? to = null, string? date = null)
    {
        var created = await PostT(Maker, Tb(from ?? BoxA, to ?? BoxB, key, amount, date ?? "2026-03-10"));
        var id = IdOf(created);
        var sub = await ActT(Maker, id, "submit", Rev(created));
        Assert.Equal(HttpStatusCode.OK, sub.Status);
        return (id, Rev(sub));
    }

    protected async Task<string> Approver() => await AsMember(Approvers);
    protected Task<ApiResponse> ApproveT(string cookie, Guid id, long revision) => ActT(cookie, id, "approve", revision);

    protected async Task<decimal> Balance(Guid gl) => await Sql<decimal>($"SELECT COALESCE(sum(l.{JL.BaseDebit} - l.{JL.BaseCredit}), 0) FROM {JL.Table} l JOIN {JE.Table} e ON e.{JE.Id} = l.{JL.Entry} WHERE l.{JL.Account} = '{gl}' AND e.{JE.Status} IN (4, 5)");
    protected Task<long> Entries(string where = "true") => Sql<long>($"SELECT count(*) FROM {JE.Table} WHERE {where}");
    protected Task<long> Approvals() => Sql<long>($"SELECT count(*) FROM {AP.Table}");
    protected Task<Guid> EntryOf(Guid transfer) => Sql<Guid>($"SELECT {AP.JournalEntryId} FROM {AP.Table} WHERE {AP.TransferId} = '{transfer}'");
    protected Task<string> NumberOf(Guid transfer) => Sql<string>($"SELECT {AP.OfficialNumber} FROM {AP.Table} WHERE {AP.TransferId} = '{transfer}'");
    protected Task<short> EntryStatus(Guid entry) => Sql<short>($"SELECT {JE.Status} FROM {JE.Table} WHERE {JE.Id} = '{entry}'");
    protected Task<long> EntryRev(Guid entry) => Sql<long>($"SELECT {JE.Rev} FROM {JE.Table} WHERE {JE.Id} = '{entry}'");
    protected static string StateOf(ApiResponse r) => r.Json.GetProperty("approval").GetProperty("accountingState").GetString()!;
    protected static string NumberIn(ApiResponse r) => r.Json.GetProperty("approval").GetProperty("officialNumber").GetString()!;

    /// <summary>A POSTED manual entry that moves money on a cashbox's ledger account against equity (a debit puts money in the box, a credit takes it out).</summary>
    protected async Task Manual(Guid gl, decimal amount, bool debit)
    {
        JournalLineInput L(Guid a, decimal? d, decimal? c) => new(a, null, null, d, c, Main, null, null, null);
        var d = await Jrn.CreateDraftAsync(Guid.NewGuid(), Company.Id, new JournalInput(new DateOnly(2026, 3, 1), "manual", Main, [L(gl, debit ? amount : null, debit ? null : amount), L(Equity, debit ? null : amount, debit ? amount : null)], null), false);
        Assert.True(d.IsOk, d.Code);
        await PostEntry(d.Value!.Header.Id, d.Value.Header.Revision);
    }
    protected Task Fund(Guid gl, decimal amount) => Manual(gl, amount, true);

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

/// <summary>THE GATE (D-214): while the independent accounting and security reviews are not both recorded, nothing is approved, numbered or posted, whatever the caller holds. The gate is the ONE of company migration 0064.</summary>
public class CashTransferPostingGateTests : CashTransferPostingTestBase
{
    [PostgresFact]
    public async Task While_the_gate_is_closed_approve_and_reverse_refuse_and_nothing_is_written_even_with_one_review_recorded()
    {
        await StartP();
        var (id, rev) = await SubmittedT("tgate-key-0001", 10m);
        var approver = await Approver();
        var audit = await Sql<long>($"SELECT count(*) FROM {Hasm.Infrastructure.CompanyDatabase.CompanySchema.BusinessAudit.Table}");
        foreach (var reviews in new[] { 0, 1 })
        {
            if (reviews == 1) await Sql($"INSERT INTO {RV.Table} ({RV.Kind}, {RV.Reference}, {RV.RecordedBy}, {RV.RecordedAtUtc}) VALUES (1, 'accounting-only', 'owner', now())");
            Assert.Equal((HttpStatusCode.Conflict, "cash_posting_not_enabled"), Refusal(await ApproveT(approver, id, rev)));
            Assert.Equal((HttpStatusCode.Conflict, "cash_posting_not_enabled"), Refusal(await ActT(approver, id, "reverse", rev, new { reason = "x", reversalDate = "2026-03-11" })));
        }
        Assert.Equal((0L, 0L, 0L, (short)2, rev), (await Approvals(), await Rows(VD.Table), await Entries(), await TStatus(id), await TRevision(id)));
        Assert.Equal(audit, await Sql<long>($"SELECT count(*) FROM {Hasm.Infrastructure.CompanyDatabase.CompanySchema.BusinessAudit.Table}"));
        Assert.Equal((0L, 0L), (await Events(CashTransferAuditEvents.Approved), await Events(CashTransferAuditEvents.Reversed)));
        Assert.Equal(HttpStatusCode.Forbidden, (await ApproveT(Maker, id, rev)).Status);   // the same answer for a caller that holds nothing: 403, never the gate state
    }

    [PostgresFact]
    public async Task PostgreSQL_refuses_an_approval_row_while_the_gate_is_closed_even_for_the_owner_connection()
    {
        await StartP();
        var (id, _) = await SubmittedT("tgate-key-0002", 10m);
        var sql = $"INSERT INTO {AP.Table} ({AP.TransferId}, {AP.TransferRevision}, {AP.ApprovedBy}, {AP.ApprovedAtUtc}, {AP.OfficialNumber}, {AP.FiscalYearId}, {AP.JournalEntryId}, {AP.Amount}) VALUES ('{id}', 2, '{Guid.NewGuid()}', now(), 'X-1', '{Guid.NewGuid()}', '{Guid.NewGuid()}', 10)";
        Assert.Equal("cash_posting_gate_closed", await SqlError(sql));
        await Sql($"INSERT INTO {RV.Table} ({RV.Kind}, {RV.Reference}, {RV.RecordedBy}, {RV.RecordedAtUtc}) VALUES (1, 'a', 'o', now())");
        Assert.Equal("cash_posting_gate_closed", await SqlError(sql));   // one review is not enough
        Assert.Equal(0L, await Approvals());
    }

    [PostgresFact]
    public async Task No_runtime_path_can_write_a_review_and_the_runtime_role_holds_only_SELECT_and_INSERT_on_the_approval_tables()
    {
        await StartP();
        var privileges = Hasm.Infrastructure.CompanyDatabase.CompanyRuntimePrivileges.Tables;
        Assert.Equal(["SELECT"], privileges.Single(t => t.Table == RV.Table).Privileges);
        Assert.Equal(["INSERT", "SELECT"], privileges.Single(t => t.Table == AP.Table).Privileges.Order());
        Assert.Equal(["INSERT", "SELECT"], privileges.Single(t => t.Table == VD.Table).Privileges.Order());
        Assert.Equal(0L, await Rows(RV.Table));   // a company has no review rows until the operator records them
    }
}

public class CashTransferPostingLifecycleTests : CashTransferPostingTestBase
{
    private static readonly string[] TellerApprover = [.. Teller, PermissionCatalog.Codes.CashTransfersApprove];

    private async Task<(Guid Id, string Cookie)> Member(string[] permissions)
    {
        var u = await Holder(permissions, ScopeKind.Company, null);
        return (u.Id, await SignIn(u));
    }

    /// <summary>PA-5 (D-545, D-212): the approval-policy engine decides WHO may do the single approval step of a transfer, by branch, amount and role.</summary>
    [PostgresFact]
    public async Task An_approval_policy_decides_who_may_do_the_single_approval_step_of_a_transfer_by_amount_and_role_and_a_refusal_writes_and_numbers_nothing()
    {
        await StartP(); await OpenGate();
        await Fund(GlA, 1000m);
        var plain = await Approver();
        var designatedUser = await Holder(Approvers, ScopeKind.Company, null);
        var designated = await SignIn(designatedUser);
        var role = await RoleOf(designatedUser.Id);
        var policy = await NewPolicy("cash_transfer", 100m, role);
        var (small, rs) = await SubmittedT("tpol-key-0001", 10m);
        var (big, rb) = await SubmittedT("tpol-key-0002", 150m);
        Assert.Equal(HttpStatusCode.OK, (await ApproveT(plain, small, rs)).Status);                                   // below the minimum: no policy applies
        var before = (await Approvals(), await Entries());
        Assert.Equal((HttpStatusCode.Conflict, "approval_policy_role_required"), Refusal(await ApproveT(plain, big, rb)));
        Assert.Equal(before, (await Approvals(), await Entries()));
        var ok = await ApproveT(designated, big, rb);
        Assert.Equal(HttpStatusCode.OK, ok.Status);
        Assert.EndsWith("000002", NumberIn(ok));                                                                        // the refusal consumed no number
        // a policy of the voucher type never applies to a transfer, and an inactive transfer policy no longer restricts
        await NewPolicy("cash_voucher", 0m, await RoleOf((await Holder(Approvers, ScopeKind.Company, null)).Id));
        var (again, ra) = await SubmittedT("tpol-key-0003", 200m);
        Assert.Equal((HttpStatusCode.Conflict, "approval_policy_role_required"), Refusal(await ApproveT(plain, again, ra)));
        Assert.True((await Policies.DeactivateAsync(Admin.Id, Company.Id, policy.Id, policy.Revision)).IsOk);
        Assert.Equal(HttpStatusCode.OK, (await ApproveT(plain, again, ra)).Status);
    }

    [PostgresFact]
    public async Task A_transfer_policy_is_single_step_only_and_a_policy_of_the_transfer_branch_restricts_from_then_on()
    {
        await StartP(); await OpenGate();
        await Fund(GlA, 1000m);
        var role = await RoleOf((await Holder(Approvers, ScopeKind.Company, null)).Id);
        var multi = await Policies.CreateAsync(Admin.Id, Company.Id, new ApprovalPolicyInput("cash_transfer", "any", null, 0m, 2, "p", "p"));
        Assert.Equal("requiredApprovals:single_step_only", string.Join(",", multi.Fields!.Select(f => f.Field + ":" + f.Code)));
        var (t, rev) = await SubmittedT("tpol-key-0004", 10m);
        Assert.Equal(HttpStatusCode.OK, (await ApproveT(await Approver(), t, rev)).Status);                          // no policy yet
        await NewPolicy("cash_transfer", 0m, role, "main", Main);                                                      // the main branch policy now restricts
        var (t2, rev2) = await SubmittedT("tpol-key-0005", 10m);
        Assert.Equal((HttpStatusCode.Conflict, "approval_policy_role_required"), Refusal(await ApproveT(await Approver(), t2, rev2)));
    }

    /// <summary>Review H1 of PR 736 for transfers: every matching role-bound policy applies, whatever its age; a no-role policy adds nothing.</summary>
    [PostgresFact]
    public async Task Every_matching_policy_applies_to_a_transfer_so_an_older_one_never_overrides_a_newer_stricter_one()
    {
        await StartP(); await OpenGate();
        await Fund(GlA, 2000m);
        var userA = await Holder(Approvers, ScopeKind.Company, null); var a = await SignIn(userA); var roleA = await RoleOf(userA.Id);
        var userB = await Holder(Approvers, ScopeKind.Company, null); var b = await SignIn(userB); var roleB = await RoleOf(userB.Id);
        await Policies.CreateAsync(Admin.Id, Company.Id, new ApprovalPolicyInput("cash_transfer", "any", null, 0m, 1, "older-norole", "older-norole"));   // older, no role
        await NewPolicy("cash_transfer", 100m, roleA, "newer-A");
        await NewPolicy("cash_transfer", 100m, roleB, "newer-B");
        var (t, rev) = await SubmittedT("h1t-key-0001", 150m);
        Assert.Equal((HttpStatusCode.Conflict, "approval_policy_role_required"), Refusal(await ApproveT(await Approver(), t, rev)));   // the older no-role policy does not let a plain approver through
        Assert.Equal((HttpStatusCode.Conflict, "approval_policy_role_required"), Refusal(await ApproveT(a, t, rev)));                   // role A only: role B is also required
        Assert.Equal((HttpStatusCode.Conflict, "approval_policy_role_required"), Refusal(await ApproveT(b, t, rev)));
        Assert.Equal(0L, await Approvals());
        await GrantAlso(userA.Id, roleB);
        Assert.Equal(HttpStatusCode.OK, (await ApproveT(a, t, rev)).Status);
        var (small, rs) = await SubmittedT("h1t-key-0002", 50m);                                                                        // below 100 only the older no-role policy matches
        Assert.Equal(HttpStatusCode.OK, (await ApproveT(await Approver(), small, rs)).Status);
    }

    /// <summary>PA-1 (D-157, owner decision D-545): the approver or reverser who holds company.journalsoftclosed.post may act into a Soft Closed period; everyone else is refused as before; Final Closed and missing periods are refused for the holder too.</summary>
    [PostgresFact]
    public async Task A_holder_of_the_soft_closed_permission_approves_and_reverses_into_a_soft_closed_period_a_non_holder_does_not_and_final_closed_is_refused_for_both()
    {
        await StartP(); await OpenGate();
        await Fund(GlA, 500m);
        var plain = await Approver();
        var holder = await AsMember([.. Approvers, PermissionCatalog.Codes.JournalSoftClosedPost]);
        async Task<long> Tagged() => await Sql<long>($"SELECT count(*) FROM {CompanySchema.BusinessAudit.Table} WHERE {CompanySchema.BusinessAudit.Detail} LIKE '%softclosed=permitted%'");   // PA-1 review L-1: the audit shows that the permission was USED
        var (t1, rev1) = await SubmittedT("tsoft-key-0001", 10m, date: "2026-02-10");
        var (t2, rev2) = await SubmittedT("tsoft-key-0002", 10m, date: "2026-02-11");
        var feb = (await Fiscal.FindPeriodAsync(Company.Id, new DateOnly(2026, 2, 10)))!;
        var closed = await Fiscal.SoftCloseAsync(Admin.Id, Company.Id, feb.Id, feb.Revision);
        Assert.True(closed.IsOk, closed.Code);
        var before = await Entries();
        Assert.Equal((HttpStatusCode.Conflict, "fiscal_period_soft_closed"), Refusal(await ApproveT(plain, t1, rev1)));   // without the permission: refused, nothing written
        Assert.Equal((0L, before), (await Approvals(), await Entries()));
        var ok = await ApproveT(holder, t1, rev1);
        Assert.Equal(HttpStatusCode.OK, ok.Status);                                                                      // the holder: approved, numbered, ONE pending entry
        Assert.EndsWith("000001", NumberIn(ok));
        Assert.Equal(1L, await Tagged());                                                                                // the approval audit records that the soft-closed permission was used
        Assert.Equal((1L, 1L), (await Approvals(), await Entries($"{JE.Status} = 1 AND {JE.SourceKey} LIKE 'cashtransfer:%'")));
        var entry = await EntryOf(t1);
        var sub1 = await Jrn.SubmitAsync(Guid.NewGuid(), Company.Id, entry, await EntryRev(entry));
        Assert.True(sub1.IsOk, sub1.Code);
        var posted = await Jrn.PostAsync(Guid.NewGuid(), Company.Id, entry, sub1.Value!.Header.Revision, true);               // the journal's own rule: the poster's permission
        Assert.True(posted.IsOk, posted.Code);
        Assert.Equal((HttpStatusCode.Conflict, "fiscal_period_soft_closed"), Refusal(await ActT(plain, t1, "reverse", rev1, new { reason = "wrong box", reversalDate = "2026-02-12" })));
        Assert.Equal(0L, await Rows(VD.Table));
        Assert.Equal(HttpStatusCode.OK, (await ActT(holder, t1, "reverse", rev1, new { reason = "wrong box", reversalDate = "2026-02-12" })).Status);
        Assert.Equal(2L, await Tagged());                                                                                // and the reversal audit too
        var reversal = await Sql<Guid>($"SELECT {JE.Id} FROM {JE.Table} WHERE {JE.Reverses} = '{entry}'");
        var sub2 = await Jrn.SubmitAsync(Guid.NewGuid(), Company.Id, reversal, await EntryRev(reversal));
        Assert.True(sub2.IsOk, sub2.Code);
        var rposted = await Jrn.PostAsync(Guid.NewGuid(), Company.Id, reversal, sub2.Value!.Header.Revision, true);
        Assert.True(rposted.IsOk, rposted.Code);
        var fin = await Fiscal.FinalCloseAsync(Admin.Id, Company.Id, feb.Id, (await Fiscal.FindPeriodAsync(Company.Id, new DateOnly(2026, 2, 10)))!.Revision);
        Assert.True(fin.IsOk, fin.Code);
        Assert.Equal((HttpStatusCode.Conflict, "fiscal_period_final_closed"), Refusal(await ApproveT(holder, t2, rev2)));
        var (t3, rev3) = await SubmittedT("tsoft-key-0003", 10m);
        Assert.Equal(HttpStatusCode.OK, (await ApproveT(holder, t3, rev3)).Status);
        var e3 = await EntryOf(t3);
        await PostEntry(e3, await EntryRev(e3));
        Assert.Equal((HttpStatusCode.Conflict, "fiscal_period_final_closed"), Refusal(await ActT(holder, t3, "reverse", rev3, new { reason = "wrong box", reversalDate = "2026-02-20" })));
        Assert.Equal((HttpStatusCode.Conflict, "no_fiscal_period"), Refusal(await ActT(holder, t3, "reverse", rev3, new { reason = "wrong box", reversalDate = "2027-06-01" })));
        Assert.Equal(1L, await Rows(VD.Table));
        Assert.Equal(2L, await Tagged());                                                                                // an approval in an OPEN period by the same holder is not tagged
    }

    [PostgresFact]
    public async Task An_independent_approver_approves_the_exact_revision_and_the_transfer_gets_its_number_and_exactly_one_pending_two_sided_entry()
    {
        await StartP(); await OpenGate();
        await Fund(GlA, 50m);
        var (id, rev) = await SubmittedT("tlife-key-0001", 12.125m);
        var (approverId, approver) = await Member(Approvers);
        var r = await ApproveT(approver, id, rev);
        Assert.Equal(HttpStatusCode.OK, r.Status);
        Assert.Equal(("submitted", rev), (StatusOf(r), Rev(r)));                                    // the transfer row never moves: approval is its own, derived fact
        var a = r.Json.GetProperty("approval");
        Assert.Equal((approverId, rev, "pending"), (a.GetProperty("approvedBy").GetGuid(), a.GetProperty("approvedRevision").GetInt64(), StateOf(r)));
        var number = NumberIn(r);
        Assert.StartsWith("CT", number); Assert.EndsWith("000001", number);
        Assert.Equal(number, await NumberOf(id));
        // exactly ONE entry under the transfer's key: a draft in the transfer's branch and date; the target account is debited, the source account credited, by the amount
        var entry = await EntryOf(id);
        Assert.Equal(1L, await Entries($"{JE.SourceKey} LIKE 'cashtransfer:%'"));
        Assert.Equal(("cashtransfer:" + id.ToString("D"), (short)1, Main, new DateOnly(2026, 3, 10), 12.125m),
            (await Sql<string>($"SELECT {JE.SourceKey} FROM {JE.Table} WHERE {JE.Id} = '{entry}'"), await EntryStatus(entry), await Sql<Guid>($"SELECT {JE.Branch} FROM {JE.Table} WHERE {JE.Id} = '{entry}'"),
             await Sql<DateOnly>($"SELECT {JE.Date} FROM {JE.Table} WHERE {JE.Id} = '{entry}'"), await Sql<decimal>($"SELECT {JE.BaseTotal} FROM {JE.Table} WHERE {JE.Id} = '{entry}'")));
        Assert.Equal(2L, await Rows(JL.Table, $"{JL.Entry} = '{entry}'"));
        Assert.Equal((12.125m, 0m), (await Sql<decimal>($"SELECT {JL.BaseDebit} FROM {JL.Table} WHERE {JL.Entry} = '{entry}' AND {JL.Account} = '{GlB}'"), await Sql<decimal>($"SELECT {JL.BaseCredit} FROM {JL.Table} WHERE {JL.Entry} = '{entry}' AND {JL.Account} = '{GlB}'")));
        Assert.Equal((0m, 12.125m), (await Sql<decimal>($"SELECT {JL.BaseDebit} FROM {JL.Table} WHERE {JL.Entry} = '{entry}' AND {JL.Account} = '{GlA}'"), await Sql<decimal>($"SELECT {JL.BaseCredit} FROM {JL.Table} WHERE {JL.Entry} = '{entry}' AND {JL.Account} = '{GlA}'")));
        Assert.Equal((50m, 0m), (await Balance(GlA), await Balance(GlB)));                         // the balances change only when the entry POSTS
        Assert.Equal(1L, await Events(CashTransferAuditEvents.Approved));
        Assert.Equal(new short[] { 1, 3 }, EventKinds(await ReadT(approver, id)));                  // the transfer's own history is unchanged
        // the entry posts through the journal workflow: money moves from A to B, the total of the two boxes is unchanged
        await PostEntry(entry, await EntryRev(entry));
        Assert.Equal((37.875m, 12.125m, "posted"), (await Balance(GlA), await Balance(GlB), StateOf(await ReadT(approver, id))));
    }

    [PostgresFact]
    public async Task The_approver_is_never_the_creator_the_last_editor_or_the_submitter_and_the_revision_fence_holds()
    {
        await StartP(); await OpenGate();
        await Fund(GlA, 100m);
        var (c1, k1) = await Member(TellerApprover); var (c2, k2) = await Member(TellerApprover); var (c3, k3) = await Member(TellerApprover);
        var created = await PostT(k1, Tb(BoxA, BoxB, "tindep-key-0001"));
        var id = IdOf(created);
        var edited = await PutT(k2, id, Rev(created), new { transferDate = "2026-03-10", amount = 11m });
        Assert.Equal(HttpStatusCode.OK, edited.Status);
        var submitted = await ActT(k3, id, "submit", Rev(edited));
        var rev = Rev(submitted);
        foreach (var k in new[] { k1, k2, k3 }) Assert.Equal((HttpStatusCode.Conflict, "cash_transfer_approver_not_independent"), Refusal(await ApproveT(k, id, rev)));
        Assert.Equal((0L, 0L), (await Approvals(), await Entries($"{JE.SourceKey} LIKE 'cashtransfer:%'")));
        var (_, d) = await Member(Approvers);
        Assert.Equal((HttpStatusCode.PreconditionFailed, "revision_conflict"), Refusal(await ApproveT(d, id, rev - 1)));            // bound to the revision the approver saw
        Assert.Equal(HttpStatusCode.PreconditionRequired, (await Send(HttpMethod.Post, $"{T}/{id}/approve", new { }, d)).Status);
        Assert.Equal(HttpStatusCode.OK, (await ApproveT(d, id, rev)).Status);
        _ = (c1, c2, c3);
        // a draft and a cancelled transfer are not approvable
        var draft = IdOf(await PostT(Maker, Tb(BoxA, BoxB, "tindep-key-0002")));
        Assert.Equal((HttpStatusCode.Conflict, "cash_transfer_not_submitted"), Refusal(await ApproveT(d, draft, 1)));
    }

    [PostgresFact]
    public async Task A_retry_by_the_same_approver_returns_the_original_and_another_approver_is_refused_and_parallel_approvals_produce_one_effect()
    {
        await StartP(); await OpenGate();
        await Fund(GlA, 100m);
        var (id, rev) = await SubmittedT("tretry-key-0001", 10m);
        var a1 = await Approver(); var a2 = await Approver();
        var first = await ApproveT(a1, id, rev);
        var again = await ApproveT(a1, id, rev);
        Assert.Equal((HttpStatusCode.OK, true), (again.Status, again.Json.GetProperty("replayed").GetBoolean()));
        Assert.Equal(NumberIn(first), NumberIn(again));
        Assert.Equal((HttpStatusCode.Conflict, "cash_transfer_already_approved"), Refusal(await ApproveT(a2, id, rev)));
        Assert.Equal((1L, 1L, 1L), (await Approvals(), await Entries($"{JE.SourceKey} LIKE 'cashtransfer:%'"), await Events(CashTransferAuditEvents.Approved)));

        var (id2, rev2) = await SubmittedT("tretry-key-0002", 5m);
        var all = await Task.WhenAll(Enumerable.Range(0, 6).Select(i => ApproveT(i % 2 == 0 ? a1 : a2, id2, rev2)));
        Assert.Equal(1, all.Count(r => r.Status == HttpStatusCode.OK && !r.Json.GetProperty("replayed").GetBoolean()));
        Assert.All(all, r => Assert.True(r.Status is HttpStatusCode.OK || (r.Status == HttpStatusCode.Conflict && r.Error is "cash_transfer_already_approved" or "concurrent_change"), $"{(int)r.Status} {r.Body}"));
        Assert.Equal((2L, 2L), (await Approvals(), await Entries($"{JE.SourceKey} LIKE 'cashtransfer:%'")));
        Assert.Equal(2L, await Sql<long>($"SELECT count(DISTINCT {AP.OfficialNumber}) FROM {AP.Table}"));
    }

    [PostgresFact]
    public async Task An_approved_transfer_is_final_and_PostgreSQL_refuses_every_change_of_it()
    {
        await StartP(); await OpenGate();
        await Fund(GlA, 100m);
        var (id, rev) = await SubmittedT("tfinal-key-0001", 10m);
        Assert.Equal(HttpStatusCode.OK, (await ApproveT(await Approver(), id, rev)).Status);
        Assert.Equal((HttpStatusCode.Conflict, "cash_transfer_approved_is_final"), Refusal(await ActT(Maker, id, "cancel", rev, new { reason = "x" })));
        Assert.Equal((HttpStatusCode.Conflict, "cash_transfer_approved_is_final"), Refusal(await PutT(Maker, id, rev, new { transferDate = "2026-03-10", amount = 11m })));
        Assert.Equal((HttpStatusCode.Conflict, "cash_transfer_not_draft"), Refusal(await ActT(Maker, id, "submit", rev)));
        // two triggers refuse (the guard of migration 0041 and the finality trigger of 0065); either way the row cannot change
        Assert.Equal("cash_transfer_approved_is_final", await SqlError($"UPDATE {CT.Table} SET {CT.Status} = 5, {CT.Revision} = {CT.Revision} + 1 WHERE {CT.Id} = '{id}'"));   // a move the 0041 guard admits (submitted to cancelled) is refused by the finality trigger
        Assert.Contains(await SqlError($"UPDATE {CT.Table} SET {CT.Note} = 'x', {CT.Revision} = {CT.Revision} + 1 WHERE {CT.Id} = '{id}'"), new[] { "cash_transfer_approved_is_final", "a status change does not edit the cash transfer" });
        Assert.Equal("cash transfers are never removed", await SqlError($"DELETE FROM {CT.Table} WHERE {CT.Id} = '{id}'"));
        Assert.Equal("cash transfer approvals are append-only", await SqlError($"UPDATE {AP.Table} SET {AP.OfficialNumber} = 'Z-1'"));
        Assert.Equal("cash transfer approvals are append-only", await SqlError($"DELETE FROM {AP.Table}"));
        Assert.Contains(await SqlError($"TRUNCATE {AP.Table}"), new[] { "the cash transfer approvals are never emptied as a whole", "cannot truncate a table referenced in a foreign key constraint" });
        Assert.Equal(((short)2, rev), (await TStatus(id), await TRevision(id)));
    }

    [PostgresFact]
    public async Task Reverse_before_posting_voids_the_transfer_cancels_its_pending_entry_voids_the_number_and_nothing_can_recreate_an_entry()
    {
        await StartP(); await OpenGate();
        await Fund(GlA, 100m);
        var (id, rev) = await SubmittedT("tvoid-key-0001", 10m);
        var approver = await Approver();
        var number = NumberIn(await ApproveT(approver, id, rev));
        Assert.Equal("reason_required", FieldCode(await ActT(approver, id, "reverse", rev, new { reason = "  " }), "reason"));
        var r = await ActT(approver, id, "reverse", rev, new { reason = "entered in error" });
        Assert.Equal(HttpStatusCode.OK, r.Status);
        Assert.Equal(("voided", number, "voided"), (StateOf(r), NumberIn(r), r.Json.GetProperty("approval").GetProperty("void").GetProperty("kind").GetString()));
        var entry = await EntryOf(id);
        Assert.Equal(((short)6, 1L), (await EntryStatus(entry), await Rows(VD.Table)));
        Assert.Equal(1L, await Events(CashTransferAuditEvents.Reversed));
        // the number of a transfer that never reached the ledger is VOIDED in the numbering register; the next transfer gets the next number, never a reused one
        Assert.Equal((1L, 1L), (await Rows(NU.Table, $"{NU.DocType} = 'cash_transfer' AND {NU.Number} = '{number}'"), await Rows(NU.Table, $"{NU.Number} = '{number}' AND {NU.VoidedAtUtc} IS NOT NULL AND {NU.VoidReason} = 'entered in error'")));
        Assert.Equal((HttpStatusCode.Conflict, "cash_transfer_already_reversed"), Refusal(await ActT(approver, id, "reverse", rev, new { reason = "again" })));
        Assert.Equal((HttpStatusCode.Conflict, "cash_transfer_already_approved"), Refusal(await ApproveT(await Approver(), id, rev)));   // never approved a second time: no second entry
        var (id2, rev2) = await SubmittedT("tvoid-key-0002", 5m);
        var number2 = NumberIn(await ApproveT(await Approver(), id2, rev2));
        Assert.True(number2 != number && number2.EndsWith("000002"), number2);
        // the key is free once the entry is cancelled, but only an approval row can own it: a second entry under it is refused when its transaction commits
        var second = await Jrn.CreateAutomaticAsync(Guid.NewGuid(), Company.Id, new AutomaticJournalInput("cashtransfer:" + id.ToString("D"), new JournalInput(new DateOnly(2026, 3, 10), "again", Main,
            [new(GlB, null, null, 10m, null, Main, null, null, null), new(GlA, null, null, null, 10m, Main, null, null, null)], null)), false);
        Assert.False(second.IsOk);
        Assert.Equal(2L, await Entries($"{JE.SourceKey} LIKE 'cashtransfer:%'"));
    }

    [PostgresFact]
    public async Task Reverse_after_posting_drafts_the_linked_reversal_entry_keeps_the_number_and_the_chain_reaches_reversed_when_it_posts()
    {
        await StartP(); await OpenGate();
        await Fund(GlA, 100m);
        var (id, rev) = await SubmittedT("trev-key-00001", 40m);
        var approver = await Approver();
        var number = NumberIn(await ApproveT(approver, id, rev));
        var entry = await EntryOf(id);
        await PostEntry(entry, await EntryRev(entry));
        Assert.Equal((60m, 40m), (await Balance(GlA), await Balance(GlB)));
        Assert.Equal("required", FieldCode(await ActT(approver, id, "reverse", rev, new { reason = "wrong box" }), "reversalDate"));   // a posted entry needs the reversal date
        var r = await ActT(approver, id, "reverse", rev, new { reason = "wrong box", reversalDate = "2026-03-12" });
        Assert.Equal(HttpStatusCode.OK, r.Status);
        Assert.Equal("reversal_pending", StateOf(r));
        var reversal = await Sql<Guid>($"SELECT {VD.ReversalEntryId} FROM {VD.Table} WHERE {VD.TransferId} = '{id}'");
        Assert.Equal((entry, 60m, 40m), (await Sql<Guid>($"SELECT {JE.Reverses} FROM {JE.Table} WHERE {JE.Id} = '{reversal}'"), await Balance(GlA), await Balance(GlB)));   // unchanged until the reversal posts
        // the reversal entry follows the journal workflow but can never be cancelled outside the transfer
        Assert.Equal("cash_transfer_entry_protected", (await Jrn.CancelAsync(Guid.NewGuid(), Company.Id, reversal, 1)).Code);
        Assert.Equal("cash_transfer_entry_protected", await SqlError($"UPDATE {JE.Table} SET {JE.Status} = 6 WHERE {JE.Id} = '{reversal}'"));
        await PostEntry(reversal, 1);
        Assert.Equal((100m, 0m, "reversed"), (await Balance(GlA), await Balance(GlB), StateOf(await ReadT(approver, id))));
        Assert.Equal(0L, await Rows(NU.Table, $"{NU.Number} = '{number}' AND {NU.VoidedAtUtc} IS NOT NULL"));   // a posted transfer that is reversed keeps its live number: its posted entry stays in the books
        Assert.Equal((2L, 1L), (await Entries($"{JE.SourceKey} LIKE 'cashtransfer:%' OR {JE.Reverses} IS NOT NULL"), await Rows(VD.Table)));   // the transfer's entry and its reversal
    }

    [PostgresFact]
    public async Task The_reversal_date_of_a_posted_transfer_must_fall_in_an_open_period_so_a_reversal_that_can_never_post_is_refused_up_front()
    {
        await StartP(); await OpenGate();
        await Fund(GlA, 100m);
        var (id, rev) = await SubmittedT("trdate-key-0001", 30m);
        var approver = await Approver();
        Assert.Equal(HttpStatusCode.OK, (await ApproveT(approver, id, rev)).Status);
        var entry = await EntryOf(id);
        await PostEntry(entry, await EntryRev(entry));
        var apr = (await Fiscal.FindPeriodAsync(Company.Id, new DateOnly(2026, 4, 10)))!;
        var closed = await Fiscal.SoftCloseAsync(Admin.Id, Company.Id, apr.Id, apr.Revision);
        Assert.True(closed.IsOk, closed.Code);
        var before = (await Entries(), await Events(CashTransferAuditEvents.Reversed));
        Assert.Equal((HttpStatusCode.Conflict, "fiscal_period_soft_closed"), Refusal(await ActT(approver, id, "reverse", rev, new { reason = "wrong box", reversalDate = "2026-04-10" })));
        var fin = await Fiscal.FinalCloseAsync(Admin.Id, Company.Id, apr.Id, closed.Value!.Revision);
        Assert.True(fin.IsOk, fin.Code);
        Assert.Equal((HttpStatusCode.Conflict, "fiscal_period_final_closed"), Refusal(await ActT(approver, id, "reverse", rev, new { reason = "wrong box", reversalDate = "2026-04-10" })));
        Assert.Equal((HttpStatusCode.Conflict, "no_fiscal_period"), Refusal(await ActT(approver, id, "reverse", rev, new { reason = "wrong box", reversalDate = "2027-06-01" })));
        Assert.Equal((before, 0L), ((await Entries(), await Events(CashTransferAuditEvents.Reversed)), await Rows(VD.Table)));   // nothing was drafted, nothing was voided
        Assert.Equal(HttpStatusCode.OK, (await ActT(approver, id, "reverse", rev, new { reason = "wrong box", reversalDate = "2026-03-12" })).Status);   // the same transfer can still be reversed in an open period
    }

    [PostgresFact]
    public async Task The_journal_module_refuses_to_cancel_edit_or_reverse_a_transfer_owned_entry_and_so_does_PostgreSQL()
    {
        await StartP(); await OpenGate();
        await Fund(GlA, 100m);
        var (id, rev) = await SubmittedT("town-key-00001", 10m);
        Assert.Equal(HttpStatusCode.OK, (await ApproveT(await Approver(), id, rev)).Status);
        var entry = await EntryOf(id);
        var erev = await EntryRev(entry);
        var actor = Guid.NewGuid();
        Assert.Equal("cash_transfer_entry_protected", (await Jrn.CancelAsync(actor, Company.Id, entry, erev)).Code);
        JournalLineInput L(Guid a, decimal? d, decimal? c) => new(a, null, null, d, c, Main, null, null, null);
        Assert.Equal("cash_transfer_entry_protected", (await Jrn.UpdateDraftAsync(actor, Company.Id, entry, erev, new JournalInput(new DateOnly(2026, 3, 10), "edited", Main, [L(GlB, 11m, null), L(GlA, null, 11m)], null), false)).Code);
        Assert.Equal("cash_transfer_entry_protected", await SqlError($"UPDATE {JE.Table} SET {JE.Status} = 6 WHERE {JE.Id} = '{entry}'"));
        Assert.Equal("cash_transfer_entry_protected", await SqlError($"UPDATE {JE.Table} SET {JE.Desc} = 'edited' WHERE {JE.Id} = '{entry}'"));
        Assert.Equal("cash_transfer_entry_protected", await SqlError($"UPDATE {JE.Table} SET {JE.Date} = '2026-03-11' WHERE {JE.Id} = '{entry}'"));
        Assert.Equal("cash_transfer_entry_protected", await SqlError($"DELETE FROM {JL.Table} WHERE {JL.Entry} = '{entry}'"));
        Assert.Equal("cash_transfer_entry_protected", await SqlError($"UPDATE {JL.Table} SET {JL.BaseDebit} = 1 WHERE {JL.Entry} = '{entry}' AND {JL.BaseDebit} > 0"));
        var add = $"INSERT INTO {JL.Table} ({JL.Entry}, {JL.No}, {JL.Account}, {JL.Cur}, {JL.Debit}, {JL.Credit}, {JL.Rate}, {JL.BaseDebit}, {JL.BaseCredit}, {JL.Branch}) VALUES ('{entry}', 9, '{Rent}', 'JOD', 1, 0, 1, 1, 0, '{Main}')";
        Assert.Equal("cash_transfer_entry_protected", await SqlError(add));   // no line can be added once the approval exists
        await PostEntry(entry, erev);
        Assert.Equal("cash_transfer_entry_protected", (await Jrn.ReverseAsync(actor, Company.Id, entry, await EntryRev(entry), new ReversalInput(new DateOnly(2026, 3, 12), "x"))).Code);
        Assert.Equal((1L, 2L), (await Approvals(), await Rows(JL.Table, $"{JL.Entry} = '{entry}'")));
    }

    [PostgresFact]
    public async Task The_transfer_date_must_fall_in_an_open_fiscal_period_at_approval_and_a_refusal_writes_and_numbers_nothing()
    {
        await StartP(); await OpenGate();
        await Fund(GlA, 500m);
        var approver = await Approver();
        var (none, r0) = await SubmittedT("tper-key-00001", 10m, date: "2025-12-31");                      // before the first fiscal year: a draft does not need a period
        Assert.Equal((HttpStatusCode.Conflict, "no_fiscal_period"), Refusal(await ApproveT(approver, none, r0)));
        var (soft, r1) = await SubmittedT("tper-key-00002", 10m, date: "2026-02-10");
        var feb = (await Fiscal.FindPeriodAsync(Company.Id, new DateOnly(2026, 2, 10)))!;
        var closed = await Fiscal.SoftCloseAsync(Admin.Id, Company.Id, feb.Id, feb.Revision);
        Assert.True(closed.IsOk, closed.Code);
        Assert.Equal((HttpStatusCode.Conflict, "fiscal_period_soft_closed"), Refusal(await ApproveT(approver, soft, r1)));   // without company.journalsoftclosed.post: refused (PA-1, D-157; the holder is covered by A_holder_of_the_soft_closed_permission...)
        var fin = await Fiscal.FinalCloseAsync(Admin.Id, Company.Id, feb.Id, closed.Value!.Revision);
        Assert.True(fin.IsOk, fin.Code);
        Assert.Equal((HttpStatusCode.Conflict, "fiscal_period_final_closed"), Refusal(await ApproveT(approver, soft, r1)));
        Assert.Equal(0L, await Approvals());
        var (open, r2) = await SubmittedT("tper-key-00003", 10m);
        Assert.EndsWith("000001", NumberIn(await ApproveT(approver, open, r2)));                              // no number was consumed by the refusals
    }

    [PostgresFact]
    public async Task A_failure_after_the_number_was_issued_rolls_the_whole_approval_back_and_the_next_approval_gets_the_first_number()
    {
        await StartP(); await OpenGate();
        await Fund(GlA, 100m);
        var (id, rev) = await SubmittedT("tfail-key-00001", 10m);
        var approver = await Approver();
        // the journal refuses the entry (the target's ledger account is inactive) AFTER the number was issued: a failed journal creation consumes no number
        await Sql($"UPDATE {Hasm.Infrastructure.CompanyDatabase.CompanySchema.Account.Table} SET {Hasm.Infrastructure.CompanyDatabase.CompanySchema.Account.IsActive} = false, {Hasm.Infrastructure.CompanyDatabase.CompanySchema.Account.Revision} = {Hasm.Infrastructure.CompanyDatabase.CompanySchema.Account.Revision} + 1 WHERE {Hasm.Infrastructure.CompanyDatabase.CompanySchema.Account.Id} = '{GlB}'");
        var refused = await ApproveT(approver, id, rev);
        Assert.False(refused.Status == HttpStatusCode.OK, refused.Body);
        Assert.Equal((0L, 0L, 0L), (await Approvals(), await Entries($"{JE.SourceKey} LIKE 'cashtransfer:%'"), await Rows(NU.Table, $"{NU.DocType} = 'cash_transfer'")));
        await Sql($"UPDATE {Hasm.Infrastructure.CompanyDatabase.CompanySchema.Account.Table} SET {Hasm.Infrastructure.CompanyDatabase.CompanySchema.Account.IsActive} = true, {Hasm.Infrastructure.CompanyDatabase.CompanySchema.Account.Revision} = {Hasm.Infrastructure.CompanyDatabase.CompanySchema.Account.Revision} + 1 WHERE {Hasm.Infrastructure.CompanyDatabase.CompanySchema.Account.Id} = '{GlB}'");
        Assert.EndsWith("000001", NumberIn(await ApproveT(approver, id, rev)));
    }

    [PostgresFact]
    public async Task A_pending_transfer_entry_blocks_the_close_of_its_period_like_any_pending_entry()
    {
        await StartP(); await OpenGate();
        await Fund(GlA, 100m);
        var (id, rev) = await SubmittedT("tblk-key-00001", 10m);
        Assert.Equal(HttpStatusCode.OK, (await ApproveT(await Approver(), id, rev)).Status);
        var mar = (await Fiscal.FindPeriodAsync(Company.Id, new DateOnly(2026, 3, 10)))!;
        Assert.False((await Fiscal.SoftCloseAsync(Admin.Id, Company.Id, mar.Id, mar.Revision)).IsOk);   // the journal's own close guard sees the pending draft entry
    }
}

/// <summary>D-213: a physical cashbox never goes negative; the SOURCE of a transfer is checked at approval, the TARGET at the reversal of a posted transfer (it returns the money: review M-1 of PR 662); simultaneous operations are serialised.</summary>
public class CashTransferPostingFundsTests : CashTransferPostingTestBase
{
    /// <summary>Review L-5 of PR 714: the carryforward exclusion of the transfer approval figure is proved behaviourally (the raw ledger sum doubles the balance after a year-end carryforward).</summary>
    [PostgresFact]
    public async Task A_year_end_carryforward_never_doubles_the_source_balance_of_a_transfer_approval()
    {
        await StartP(); await OpenGate();
        await Fund(GlA, 100m);
        JournalLineInput L(Guid a, decimal? d, decimal? c) => new(a, null, null, d, c, Main, null, null, null);
        var expense = await Jrn.CreateDraftAsync(Guid.NewGuid(), Company.Id, new JournalInput(new DateOnly(2026, 3, 3), "expense", Main, [L(Rent, 10m, null), L(Equity, null, 10m)], null), false);
        Assert.True(expense.IsOk, expense.Code);
        await PostEntry(expense.Value!.Header.Id, expense.Value.Header.Revision);
        var fiscal = factory!.Services.GetRequiredService<FiscalCalendarService>();
        Assert.True((await fiscal.CreateYearAsync(Admin.Id, Company.Id, new FiscalYearInput("FY2027", new DateOnly(2027, 1, 1), "monthly"))).IsOk);
        var closing = factory!.Services.GetRequiredService<FiscalYearClosingService>();
        Assert.True((await closing.PutSettingsAsync(Admin.Id, Company.Id, 0, new ClosingSettingsInput(Equity, null))).IsOk);
        var year = (await fiscal.FindPeriodAsync(Company.Id, new DateOnly(2026, 3, 10)))!.YearId;
        async Task PostYearEnd(Guid entry)
        {
            var sub = await Jrn.SubmitAsync(Admin.Id, Company.Id, entry, await EntryRev(entry));
            Assert.True(sub.IsOk, sub.Code);
            var rev = sub.Value!.Header.Revision;
            if (sub.Value.Header.Status == JournalStatus.PendingApproval)
            {
                var d = await Jrn.DecideAsync(Guid.NewGuid(), Company.Id, entry, rev, new ApprovalDecisionInput(true, null));
                Assert.True(d.IsOk, d.Code);
                rev = d.Value!.Header.Revision;
            }
            var p = await Jrn.PostAsync(Guid.NewGuid(), Company.Id, entry, rev, false);
            Assert.True(p.IsOk, p.Code);
        }
        var close = await closing.StartClosingAsync(Admin.Id, Company.Id, year);
        Assert.True(close.IsOk, close.Code);
        await PostYearEnd(close.Value!.ClosingEntryId);
        var carry = await closing.CarryForwardAsync(Admin.Id, Company.Id, year);
        Assert.True(carry.IsOk, carry.Code);
        await PostYearEnd(carry.Value!.EntryId);
        Assert.Equal(200m, await Balance(GlA));                                                  // the raw ledger sum restates the balance once more; the real money is 100
        var approver = await Approver();
        var (big, bigRev) = await SubmittedT("tcf-key-0000001", 150m, date: "2027-01-10");
        Assert.Equal((HttpStatusCode.Conflict, "cash_insufficient_funds"), Refusal(await ApproveT(approver, big, bigRev)));
        var (fits, fitsRev) = await SubmittedT("tcf-key-0000002", 100m, date: "2027-01-10");
        Assert.Equal(HttpStatusCode.OK, (await ApproveT(approver, fits, fitsRev)).Status);
    }

    [PostgresFact]
    public async Task A_transfer_above_the_available_balance_of_the_source_is_refused_and_pending_transfers_commit_their_money()
    {
        await StartP(); await OpenGate();
        var approver = await Approver();
        var (t0, r0) = await SubmittedT("tfund-key-00001", 10m);
        Assert.Equal((HttpStatusCode.Conflict, "cash_insufficient_funds"), Refusal(await ApproveT(approver, t0, r0)));        // nothing in the source box
        Assert.Equal((0L, 0L), (await Approvals(), await Entries($"{JE.SourceKey} LIKE 'cashtransfer:%'")));
        await Fund(GlA, 100m);
        var (t1, r1) = await SubmittedT("tfund-key-00002", 60m);
        var (t2, r2) = await SubmittedT("tfund-key-00003", 60m);
        var (t3, r3) = await SubmittedT("tfund-key-00004", 40m);
        Assert.Equal(HttpStatusCode.OK, (await ApproveT(approver, t1, r1)).Status);
        Assert.Equal((HttpStatusCode.Conflict, "cash_insufficient_funds"), Refusal(await ApproveT(approver, t2, r2)));        // 100 - 60 committed < 60
        Assert.Equal(HttpStatusCode.OK, (await ApproveT(approver, t3, r3)).Status);                                            // 40 is exactly enough
        Assert.Equal((100m, 0m), (await Balance(GlA), await Balance(GlB)));                                                    // the ledger balances move only when the entries post
        Assert.Equal(HttpStatusCode.OK, (await ActT(approver, t1, "reverse", r1, new { reason = "paid elsewhere" })).Status);   // voiding releases the commitment
        Assert.Equal(HttpStatusCode.OK, (await ApproveT(approver, t2, r2)).Status);
        // the target is NOT checked at approval: a receiving box may be empty, and a transfer away from a box that only RECEIVED pending money is not covered by it
        var (back, rb) = await SubmittedT("tfund-key-00005", 10m, BoxB, BoxA);
        Assert.Equal((HttpStatusCode.Conflict, "cash_insufficient_funds"), Refusal(await ApproveT(approver, back, rb)));      // B holds nothing posted (pending debits are not money)
    }

    [PostgresFact]
    public async Task The_reversal_of_a_posted_transfer_credits_the_target_so_it_needs_the_funds_there()
    {
        await StartP(); await OpenGate();
        var approver = await Approver();
        await Fund(GlA, 100m);
        var (id, rev) = await SubmittedT("trf-key-000001", 60m);
        Assert.Equal(HttpStatusCode.OK, (await ApproveT(approver, id, rev)).Status);
        var entry = await EntryOf(id);
        await PostEntry(entry, await EntryRev(entry));
        Assert.Equal((40m, 60m), (await Balance(GlA), await Balance(GlB)));
        await Manual(GlB, 50m, debit: false);                                                                                   // the target spent 50 of what it received
        var refused = await ActT(approver, id, "reverse", rev, new { reason = "wrong box", reversalDate = "2026-03-12" });
        Assert.Equal((HttpStatusCode.Conflict, "cash_insufficient_funds"), Refusal(refused));                                   // returning 60 from a box that holds 10
        Assert.Equal((0L, 1L), (await Rows(VD.Table), await Entries($"{JE.Reverses} IS NOT NULL OR {JE.SourceKey} LIKE 'cashtransfer:%'")));   // nothing was written
        await Fund(GlB, 100m);
        var ok = await ActT(approver, id, "reverse", rev, new { reason = "wrong box", reversalDate = "2026-03-12" });
        Assert.Equal((HttpStatusCode.OK, "reversal_pending"), (ok.Status, StateOf(ok)));
        // the pending reversal now commits the money it will take out of the target: another transfer cannot spend it twice
        var (other, ro) = await SubmittedT("trf-key-000002", 100m, BoxB, BoxA);
        Assert.Equal((HttpStatusCode.Conflict, "cash_insufficient_funds"), Refusal(await ApproveT(approver, other, ro)));      // 110 posted - 60 pending credit < 100
    }

    [PostgresFact]
    public async Task Simultaneous_approvals_on_one_source_are_serialised_and_opposite_transfers_never_deadlock()
    {
        await StartP(); await OpenGate();
        var approver = await Approver();
        await Fund(GlA, 100m); await Fund(GlB, 100m);
        var pending = new List<(Guid Id, long Rev)>();
        for (var i = 0; i < 4; i++) pending.Add(await SubmittedT($"tpar-key-0000{i}", 60m));
        var results = await Task.WhenAll(pending.Select(p => ApproveT(approver, p.Id, p.Rev)));
        Assert.Equal(1, results.Count(r => r.Status == HttpStatusCode.OK));                                                       // 100 covers ONE transfer of 60
        Assert.All(results.Where(r => r.Status != HttpStatusCode.OK), r => Assert.Equal((HttpStatusCode.Conflict, "cash_insufficient_funds"), Refusal(r)));
        Assert.Equal(1L, await Approvals());
        // opposite directions at the same time: both accounts are locked in ONE order, so neither waits for the other forever
        var (ab, rab) = await SubmittedT("topp-key-00001", 10m, BoxA, BoxB);
        var (ba, rba) = await SubmittedT("topp-key-00002", 10m, BoxB, BoxA);
        var opposite = await Task.WhenAll(Enumerable.Range(0, 4).Select(i => i % 2 == 0 ? ApproveT(approver, ab, rab) : ApproveT(approver, ba, rba)));
        Assert.All(opposite, r => Assert.True(r.Status == HttpStatusCode.OK || (r.Status == HttpStatusCode.Conflict && r.Error is "cash_transfer_already_approved" or "concurrent_change"), $"{(int)r.Status} {r.Body}"));
        Assert.Equal(3L, await Approvals());
    }
}

/// <summary>The PostgreSQL guards, by direct SQL as the owner of the disposable database: they refuse what the service would never write.</summary>
public class CashTransferPostingGuardTests : CashTransferPostingTestBase
{
    private async Task<Guid> YearId() => await Sql<Guid>($"SELECT {FY.Id} FROM {FY.Table} LIMIT 1");

    /// <summary>An entry under the transfer's key with the given lines, then the approval row, all in ONE statement (so the deferred checks run once, at its end).</summary>
    private string Raw(Guid transfer, Guid approver, Guid year, Guid entry, string number, decimal total, params (Guid Account, decimal Debit, decimal Credit)[] lines)
    {
        var sql = $"INSERT INTO {JE.Table} ({JE.Id}, {JE.Status}, {JE.Type}, {JE.Source}, {JE.SourceKey}, {JE.Date}, {JE.Desc}, {JE.Branch}, {JE.BaseCur}, {JE.BaseTotal}, {JE.Rev}, {JE.CreatedBy}, {JE.CreatedAt}, {JE.UpdatedAt}) " +
                  $"VALUES ('{entry}', 1, 1, {(short)DocumentSource.Automatic}, 'cashtransfer:{transfer:D}', '2026-03-10', 'raw', '{Main}', 'JOD', {total}, 1, '{approver}', now(), now());";
        var no = 1;
        foreach (var (account, debit, credit) in lines)
            sql += $"INSERT INTO {JL.Table} ({JL.Entry}, {JL.No}, {JL.Account}, {JL.Cur}, {JL.Debit}, {JL.Credit}, {JL.Rate}, {JL.BaseDebit}, {JL.BaseCredit}, {JL.Branch}) VALUES ('{entry}', {no++}, '{account}', 'JOD', {debit}, {credit}, 1, {debit}, {credit}, '{Main}');";
        return sql + $"INSERT INTO {AP.Table} ({AP.TransferId}, {AP.TransferRevision}, {AP.ApprovedBy}, {AP.ApprovedAtUtc}, {AP.OfficialNumber}, {AP.FiscalYearId}, {AP.JournalEntryId}, {AP.Amount}) VALUES ('{transfer}', 2, '{approver}', now(), '{number}', '{year}', '{entry}', 10);";
    }

    [PostgresFact]
    public async Task The_approval_row_is_written_only_for_the_exact_two_sided_entry_by_an_independent_approver()
    {
        await StartP(); await OpenGate();
        var (id, _) = await SubmittedT("tguard-key-0001", 10m);
        var year = await YearId(); var independent = Guid.NewGuid();
        var creator = await Sql<Guid>($"SELECT {CT.CreatedBy} FROM {CT.Table} WHERE {CT.Id} = '{id}'");
        Assert.Equal("cash_transfer_approver_not_independent", await SqlError(Raw(id, creator, year, Guid.NewGuid(), "T-1", 10, (GlB, 10, 0), (GlA, 0, 10))));
        Assert.Equal("cash_transfer_entry_mismatch", await SqlError(Raw(id, independent, year, Guid.NewGuid(), "T-2", 10, (GlA, 10, 0), (GlB, 0, 10))));            // the wrong direction
        Assert.Equal("cash_transfer_entry_mismatch", await SqlError(Raw(id, independent, year, Guid.NewGuid(), "T-3", 10, (GlB, 10, 0), (Rent, 0, 10))));           // the wrong source account
        Assert.Equal("cash_transfer_entry_mismatch", await SqlError(Raw(id, independent, year, Guid.NewGuid(), "T-4", 10, (GlB, 10, 0), (GlA, 0, 5), (Rent, 0, 5))));   // a third line
        Assert.Equal("cash_transfer_entry_mismatch", await SqlError(Raw(id, independent, year, Guid.NewGuid(), "T-5", 9, (GlB, 9, 0), (GlA, 0, 9))));              // another amount
        Assert.Equal((0L, 0L, 0L), (await Approvals(), await Entries($"{JE.SourceKey} LIKE 'cashtransfer:%'"), await Rows(JL.Table)));
        // the exact entry is accepted: the same statement with the right lines (and the independent approver)
        Assert.Equal("", await SqlError(Raw(id, independent, year, Guid.NewGuid(), "T-6", 10, (GlB, 10, 0), (GlA, 0, 10))));
        Assert.Equal(1L, await Approvals());
        Assert.Equal("cash_transfer_entry_without_approval", await SqlError($"INSERT INTO {JE.Table} ({JE.Id}, {JE.Status}, {JE.Type}, {JE.Source}, {JE.SourceKey}, {JE.Date}, {JE.Desc}, {JE.Branch}, {JE.BaseCur}, {JE.BaseTotal}, {JE.Rev}, {JE.CreatedBy}, {JE.CreatedAt}, {JE.UpdatedAt}) " +
            $"VALUES (gen_random_uuid(), 1, 1, {(short)DocumentSource.Automatic}, 'cashtransfer:{id:D}x', '2026-03-10', 'orphan', '{Main}', 'JOD', 1, 1, '{independent}', now(), now())"));   // no entry exists under a transfer key without its approval row
    }

    [PostgresFact]
    public async Task A_draft_transfer_cannot_be_approved_and_a_void_row_needs_an_approval_and_a_coherent_entry()
    {
        await StartP(); await OpenGate();
        var draft = IdOf(await PostT(Maker, Tb(BoxA, BoxB, "tguard-key-0002")));
        var year = await YearId();
        Assert.Equal("cash_transfer_not_submitted", await SqlError(Raw(draft, Guid.NewGuid(), year, Guid.NewGuid(), "T-1", 10, (GlB, 10, 0), (GlA, 0, 10))));
        Assert.Equal("cash_transfer_not_approved", await SqlError($"INSERT INTO {VD.Table} ({VD.TransferId}, {VD.Kind}, {VD.Reason}, {VD.ActorId}, {VD.AtUtc}) VALUES ('{draft}', 1, 'x', '{Guid.NewGuid()}', now())"));
        await Fund(GlA, 100m);
        var (id, rev) = await SubmittedT("tguard-key-0003", 10m);
        Assert.Equal(HttpStatusCode.OK, (await ApproveT(await Approver(), id, rev)).Status);
        // a void row of kind 1 without the entry being cancelled is incoherent at commit; kind 2 needs a POSTED entry and a reversal entry
        Assert.Equal("cash_transfer_void_incoherent", await SqlError($"INSERT INTO {VD.Table} ({VD.TransferId}, {VD.Kind}, {VD.Reason}, {VD.ActorId}, {VD.AtUtc}) VALUES ('{id}', 1, 'x', '{Guid.NewGuid()}', now())"));
        Assert.Equal("cash_transfer_entry_not_posted", await SqlError($"INSERT INTO {VD.Table} ({VD.TransferId}, {VD.Kind}, {VD.Reason}, {VD.ActorId}, {VD.AtUtc}, {VD.ReversalEntryId}) VALUES ('{id}', 2, 'x', '{Guid.NewGuid()}', now(), '{Guid.NewGuid()}')"));
        Assert.Contains("violates check constraint", await SqlError($"INSERT INTO {VD.Table} ({VD.TransferId}, {VD.Kind}, {VD.Reason}, {VD.ActorId}, {VD.AtUtc}) VALUES ('{id}', 1, '   ', '{Guid.NewGuid()}', now())"));
        Assert.Equal(0L, await Rows(VD.Table));
    }
}

/// <summary>Access: approve and reverse need their own branch-scoped permission, are never in a preset role, and the result of an action never leaks the content of a transfer the caller may not view.</summary>
public class CashTransferPostingAccessTests : CashTransferPostingTestBase
{
    [PostgresFact]
    public async Task Approve_and_reverse_need_their_permission_on_the_branch_of_the_transfer_and_an_approver_without_view_sees_no_content()
    {
        await StartP(); await OpenGate();
        await Fund(GlA, 100m);
        var other = (await Make("B2")).Id;
        var (id, rev) = await SubmittedT("taccess-key-001", 10m);
        // the permission nowhere: 403; the permission on ANOTHER branch only: answers like an unknown transfer
        var none = await AsMember([PermissionCatalog.Codes.CashTransfersView]);
        Assert.Equal(HttpStatusCode.Forbidden, (await ApproveT(none, id, rev)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await ActT(none, id, "reverse", rev, new { reason = "x" })).Status);
        var elsewhere = await AsMember(Approvers, ScopeKind.Branch, other);
        var unknown = await ApproveT(elsewhere, Guid.NewGuid(), rev);
        Assert.Equal((HttpStatusCode.NotFound, "cash_transfer_not_found"), Refusal(unknown));
        Assert.Equal(Refusal(unknown), Refusal(await ApproveT(elsewhere, id, rev)));
        Assert.Equal(Refusal(unknown), Refusal(await ActT(elsewhere, id, "reverse", rev, new { reason = "x" })));
        Assert.Equal(0L, await Approvals());
        // approve without view: the identifiers and the state, never the amount, texts or history
        var blind = await AsMember([PermissionCatalog.Codes.CashTransfersApprove]);
        var r = await ApproveT(blind, id, rev);
        Assert.Equal(HttpStatusCode.OK, r.Status);
        Assert.Equal(0m, r.Json.GetProperty("amount").GetDecimal());
        Assert.Equal(0, r.Json.GetProperty("events").GetArrayLength());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, r.Json.GetProperty("approval").ValueKind);
        Assert.Equal(1L, await Approvals());
    }

    [PostgresFact]
    public async Task The_approval_and_reverse_codes_are_privileged_and_held_by_no_preset_role()
    {
        await StartP();
        Assert.True(PrivilegedAccess.IsPrivilegedPermission(PermissionCatalog.Codes.CashTransfersApprove));
        Assert.True(PrivilegedAccess.IsPrivilegedPermission(PermissionCatalog.Codes.CashTransfersReverse));
        Assert.False(PrivilegedAccess.IsPrivilegedPermission(PermissionCatalog.Codes.CashTransfersView));
        Assert.All(new[] { PermissionCatalog.Codes.CashTransfersApprove, PermissionCatalog.Codes.CashTransfersReverse }, code => Assert.All(PresetRoles.Definitions.Where(d => d.Value.Permissions.Contains(code)), d => Assert.Equal(PresetRoles.CashApproverId, d.Key)));   // in no preset role except the Cash Approver (PA-7, migration 0046): the only preset holding them
        // even the company administrator cannot approve a transfer (nobody can obtain the code until a preset is built)
        var (id, rev) = await SubmittedT("taccess-key-002", 10m);
        await OpenGate();
        Assert.Equal(HttpStatusCode.Forbidden, (await ApproveT(await SignIn(Admin), id, rev)).Status);
    }
}

/// <summary>The REAL per-company runtime role (role-capable disposable cluster only): it cannot write the D-214 review table or change an approval, and the whole transfer approval and reverse path (its triggers read the review, journal and cash tables with invoker rights) works under it.</summary>
public class CashTransferPostingRuntimeRoleTests : CashTransferPostingTestBase
{
    protected override bool RolesRequired => true;

    private static async Task<string?> Try(NpgsqlConnection conn, string sql)
    {
        try { await using var cmd = new NpgsqlCommand(sql, conn); await cmd.ExecuteNonQueryAsync(); return null; }
        catch (PostgresException ex) { return ex.SqlState; }
    }

    [PostgresRoleFact]
    public async Task The_runtime_role_cannot_write_the_review_table_or_change_an_approval_and_runs_the_whole_transfer_approval_and_reverse_path()
    {
        await StartP(); await OpenGate();
        await Fund(GlA, 100m);
        await new CompanyRuntimeProvisioner(Configured(useRoleAdmin: true), Registry).GrantAsync(Company.Id);
        var role = CompanyRuntimeRole.NameFor(Company.PhysicalDatabaseName);
        var credential = (await new FileCompanyCredentialStore(CredentialDirectory).GetAsync(Company.Id))!;
        var cs = new NpgsqlConnectionStringBuilder(Configured().BuildCompanyRuntimeConnectionString(Company.PhysicalDatabaseName, credential.Username, credential.Password)) { Pooling = false }.ConnectionString;
        var resolver = RealResolver();
        var tx = new CompanyAuditedTransactions(resolver, Audit, Clock);
        var transfers = new CashTransferService(resolver, tx, Clock);
        var posting = new CashTransferPostingService(resolver, tx, new JournalService(resolver, tx, Clock), Clock);
        var creator = Guid.NewGuid();
        var created = await transfers.CreateAsync(creator, Company.Id, new CashTransferInput(BoxA, BoxB, new DateOnly(2026, 3, 10), 10m, null, null, "rt-tkey-000001"));
        Assert.True(created.IsOk, created.Code);
        var id = created.Value!.Id;
        Assert.True((await transfers.SubmitAsync(creator, Company.Id, id, 1)).IsOk);
        var approved = await posting.ApproveAsync(Guid.NewGuid(), Company.Id, id, 2);
        Assert.True(approved.IsOk, approved.Code);
        Assert.Equal(CashVoucherAccountingState.Pending, approved.Value!.Approval!.AccountingState);
        Assert.True((await posting.ReverseAsync(Guid.NewGuid(), Company.Id, id, 2, "runtime", null)).IsOk);

        await using var rt = new NpgsqlConnection(cs);
        await rt.OpenAsync();
        Assert.Empty(await Hasm.Infrastructure.CompanyDatabase.CompanyRuntimePrivileges.FindViolationsAsync(rt, role));
        Assert.Null(await Try(rt, $"SELECT count(*) FROM {RV.Table}"));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, await Try(rt, $"INSERT INTO {RV.Table} ({RV.Kind}, {RV.Reference}, {RV.RecordedBy}, {RV.RecordedAtUtc}) VALUES (1, 'x', 'y', now())"));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, await Try(rt, $"UPDATE {RV.Table} SET {RV.Reference} = 'x'"));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, await Try(rt, $"DELETE FROM {RV.Table}"));
        foreach (var table in new[] { AP.Table, VD.Table })
        {
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, await Try(rt, $"UPDATE {table} SET {(table == AP.Table ? AP.OfficialNumber : VD.Reason)} = 'x'"));
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, await Try(rt, $"DELETE FROM {table}"));
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, await Try(rt, $"TRUNCATE {table} CASCADE"));
        }
    }
}
