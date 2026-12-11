using Hasm.Infrastructure.Ledger;
namespace Hasm.Infrastructure.Tests;

/// <summary>
/// Phase 3.14 pre-activation follow-ups (docs/PHASE-3.14-PRE-ACTIVATION-GAP-AUDIT.md), no database needed: source pins that fail when a guard is removed or reordered. Review L-9 of PR 702 (the journal deadlock mapping had no test),
/// the reversal-date period check of the voucher (PR 662 r3 L-1), and the posting-time funds rule placed before the period gate and the number.
/// </summary>
public class CashPreActivationPinTests
{
    private static string Root()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "src", "backend", "Hasm.slnx"))) dir = dir.Parent;
        return dir!.FullName;
    }
    private static string Source(params string[] parts) => File.ReadAllText(Path.Combine([Root(), "src", "backend", "Hasm.Infrastructure", .. parts]));

    [Fact]
    public void The_journal_service_maps_a_deadlock_and_a_serialization_failure_to_the_retryable_concurrent_change()
    {
        var s = Source("Ledger", "JournalService.cs");
        var m = s.IndexOf("private async Task<ConfigResult<T>> MutateAsync<T>", StringComparison.Ordinal);
        Assert.True(m > 0);
        var body = s[m..(m + 2500)];
        Assert.Contains("PostgresErrorCodes.DeadlockDetected or PostgresErrorCodes.SerializationFailure", body);
        Assert.Contains("ConfigResult<T>.Fail(ConfigStatus.Conflict, \"concurrent_change\")", body);
    }

    [Fact]
    public void The_approval_policy_engine_is_consulted_before_the_period_gate_and_the_funds_rule_for_both_documents_and_the_client_never_supplies_the_grants()
    {
        // PA-5 (D-545, D-212): who may do the single approval step; the grants come from the server-side effective permissions, the check runs first, a literal null grants list is never passed
        foreach (var (file, gate, doc) in new[] { ("CashVoucherPostingService.cs", "FiscalPeriodGate.CheckAsync(work.Connection, work.Transaction, cur.VoucherDate", "DocumentTypes.CashVoucher"), ("CashTransferPostingService.cs", "FiscalPeriodGate.CheckAsync(work.Connection, work.Transaction, cur.TransferDate", "DocumentTypes.CashTransfer") })
        {
            var s = Source("Cash", file);
            var policy = s.IndexOf($"CashApprovalPolicy.CheckAsync(work, {doc}, branchId,", StringComparison.Ordinal);
            Assert.True(policy > 0 && s.IndexOf(gate, StringComparison.Ordinal) > policy, file);
            Assert.Contains("approverGrants", s);
        }
        foreach (var file in new[] { "CashVoucherManagementService.cs", "CashTransferManagementService.cs" })
            Assert.Contains("(await access.GetEffectivePermissionsAsync(userId, companyId, ct)).Grants", Source("Cash", file));
        var model = Source("Ledger", "ApprovalModel.cs");
        Assert.Contains("DocumentTypes.UsesSingleStepApprovalPolicies(docType)", model);
        Assert.Contains("policy.Stages.Count > 1 || policy.Total != 1", model);
        Assert.False(DocumentTypes.UsesApprovalPolicies(DocumentTypes.CashVoucher));   // the journal-only engine paths stay journal-only
    }

    [Fact]
    public void The_reversal_date_of_a_posted_voucher_is_period_checked_before_anything_is_drafted_and_soft_closed_only_through_the_callers_permission()
    {
        var s = Source("Cash", "CashVoucherPostingService.cs");
        var gate = s.IndexOf("FiscalPeriodGate.CheckAsync(work.Connection, work.Transaction, reversalDate.Value, allowSoftClosed, ct)", StringComparison.Ordinal);
        Assert.DoesNotContain("reversalDate.Value, true", s);   // PA-1 (D-157): soft closed only through the caller's permission, never a literal
        Assert.DoesNotContain("cur.VoucherDate, true", s);
        Assert.Contains("FiscalPeriodGate.CheckAsync(work.Connection, work.Transaction, cur.VoucherDate, allowSoftClosed, ct)", s);
        Assert.Contains("bool allowSoftClosed = false", s);   // review L-3: the default of both public methods is fail closed
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(s, @"bool allowSoftClosed = false").Count);
        var mgmt = Source("Cash", "CashVoucherManagementService.cs");
        Assert.Contains("access.IsAllowedAsync(userId, companyId, PermissionCatalog.Codes.JournalSoftClosedPost, ScopeTarget.Company, ct)", mgmt);
        Assert.Contains("posting!.ApproveAsync(userId, companyId, id, revision, (await access.GetEffectivePermissionsAsync(userId, companyId, ct)).Grants, soft, ct)", mgmt);   // the derived value, not a literal, is what is passed
        Assert.Contains("posting!.ReverseAsync(userId, companyId, id, revision, reason, reversalDate, soft, ct)", mgmt);
        var draft = s.IndexOf("journal.ReverseInWorkAsync(", StringComparison.Ordinal);
        Assert.True(gate > 0 && draft > gate, "the reversal date is checked before the reversal entry is drafted");
    }

    [Fact]
    public void Posting_checks_the_cash_funds_before_the_period_gate_and_before_a_number_is_issued_and_the_rule_keeps_its_shape()
    {
        var s = Source("Ledger", "JournalService.cs");
        var post = s.IndexOf("public async Task<ConfigResult<JournalEntryView>> PostAsync(", StringComparison.Ordinal);
        var lockCash = s.IndexOf("CashFundsAtPosting.LockAsync(work, id, ct)", post, StringComparison.Ordinal);
        var require = s.IndexOf("RequireAsync(work, id, expectedRevision.Value, ct)", post, StringComparison.Ordinal);
        var check = s.IndexOf("CashFundsAtPosting.CheckAsync(work, id, cashLocked, ct)", post, StringComparison.Ordinal);
        var gate = s.IndexOf("FiscalPeriodGate.CheckAsync(work.Connection, work.Transaction, cur.EntryDate, allowSoftClosed, ct)", post, StringComparison.Ordinal);
        var number = s.IndexOf("NumberingService.IssueOrRefuseAsync(", post, StringComparison.Ordinal);
        Assert.True(post > 0 && lockCash > post && require > lockCash, "the cash rows are locked BEFORE the entry row (review M-1 of PR 714)");
        Assert.True(check > require && gate > check && number > gate, "the rule runs before the period gate and before a number is issued");

        var f = Source("Ledger", "CashFundsAtPosting.cs");
        Assert.Contains("FOR UPDATE", f);                                           // the cash account row is locked first
        Assert.Contains("ORDER BY c.{CA.Id}", f);                                   // in ascending id order (the order of the transfer approval)
        Assert.Contains("NotCarryforward(\"e\")", f);                               // review H-1: carryforward entries are never counted
        Assert.Contains("posted - c.Net - committed < 0", f);                       // the rule
        Assert.Contains("e.{JE.Id} <> @e", f);                                      // the entry itself is not its own commitment
        Assert.Contains("cashvoucher:%", f);
        Assert.Contains("cashtransfer:%", f);
        Assert.Equal("cash_insufficient_funds", CashFundsCode());
        // the approval-time checks of vouchers and transfers exclude carryforward entries too
        Assert.Contains("CashFundsAtPosting.NotCarryforward(\"e\")", Source("Cash", "CashVoucherPostingService.cs"));
        Assert.Contains("CashFundsAtPosting.NotCarryforward(\"e\")", Source("Cash", "CashTransferPostingService.cs"));
    }

    private static string CashFundsCode() => Hasm.Infrastructure.Cash.CashVoucherPostingCodes.InsufficientFunds;
}
