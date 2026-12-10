using System.Net;
using Hasm.Infrastructure.Cash;
using Hasm.Infrastructure.Ledger;
using Microsoft.Extensions.DependencyInjection;
using Hasm.Infrastructure.CompanyConfiguration;
using JE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;
using Npgsql;
using CA = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CashAccount;
using VD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CashVoucherVoid;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Phase 3.14 pre-activation follow-ups (docs/PHASE-3.14-PRE-ACTIVATION-GAP-AUDIT.md; D-213; PR 662 review r3 L-1): the reversal date of a posted VOUCHER must fall in an open period (like the transfer since PR 702), and the no-negative-cash
/// rule at the POSTING of any entry (a manual journal, a voucher entry), including the money an approved payment has reserved. PostgreSQL on the disposable cluster only. D-214 stays closed: every test opens the gate the only way there is (owner connection rows).
/// </summary>
public class CashPostingPreActivationTests : CashVoucherPostingTestBase
{
    private JournalLineInput L(Guid account, decimal? debit, decimal? credit) => new(account, null, null, debit, credit, Main, null, null, null);

    /// <summary>A manual entry that CREDITS the cashbox's ledger account (money out) against the rent account, submitted (Approved: no policy), not yet posted.</summary>
    private async Task<(Guid Id, long Revision)> ManualCredit(decimal amount, string date = "2026-03-02")
    {
        var d = await Jrn.CreateDraftAsync(Guid.NewGuid(), Company.Id, new JournalInput(DateOnly.Parse(date), "manual payment", Main, [L(Rent, amount, null), L(CashGl, null, amount)], null), false);
        Assert.True(d.IsOk, d.Code);
        var s = await Jrn.SubmitAsync(Guid.NewGuid(), Company.Id, d.Value!.Header.Id, d.Value.Header.Revision);
        Assert.True(s.IsOk, s.Code);
        return (s.Value!.Header.Id, s.Value.Header.Revision);
    }

    private Task<ConfigResult<JournalEntryView>> TryPost((Guid Id, long Revision) e) => Jrn.PostAsync(Guid.NewGuid(), Company.Id, e.Id, e.Revision, false);

    [PostgresFact]
    public async Task The_reversal_date_of_a_posted_voucher_must_fall_in_an_open_period_so_a_reversal_that_can_never_post_is_refused_up_front()
    {
        await StartP(); await OpenGate();
        var (id, rev) = await Submitted("receipt", "rdate-key-0001", [10m]);
        var approver = await Approver();
        Assert.Equal(HttpStatusCode.OK, (await Approve(approver, id, rev)).Status);
        var entry = await EntryOf(id);
        await PostEntry(entry, await Sql<long>($"SELECT {JE.Rev} FROM {JE.Table} WHERE {JE.Id} = '{entry}'"));
        var apr = (await Fiscal.FindPeriodAsync(Company.Id, new DateOnly(2026, 4, 10)))!;
        var closed = await Fiscal.SoftCloseAsync(Admin.Id, Company.Id, apr.Id, apr.Revision);
        Assert.True(closed.IsOk, closed.Code);
        var before = (await Entries(), await Events(CashVoucherAuditEvents.Reversed));
        Assert.Equal((HttpStatusCode.Conflict, "fiscal_period_soft_closed"), Refusal(await Act(approver, id, "reverse", rev, new { reason = "wrong box", reversalDate = "2026-04-10" })));
        var fin = await Fiscal.FinalCloseAsync(Admin.Id, Company.Id, apr.Id, closed.Value!.Revision);
        Assert.True(fin.IsOk, fin.Code);
        Assert.Equal((HttpStatusCode.Conflict, "fiscal_period_final_closed"), Refusal(await Act(approver, id, "reverse", rev, new { reason = "wrong box", reversalDate = "2026-04-10" })));
        Assert.Equal((HttpStatusCode.Conflict, "no_fiscal_period"), Refusal(await Act(approver, id, "reverse", rev, new { reason = "wrong box", reversalDate = "2027-06-01" })));
        Assert.Equal((before, 0L), ((await Entries(), await Events(CashVoucherAuditEvents.Reversed)), await Rows(VD.Table)));   // nothing was drafted, nothing was voided
        Assert.Equal(HttpStatusCode.OK, (await Act(approver, id, "reverse", rev, new { reason = "wrong box", reversalDate = "2026-03-12" })).Status);   // the same voucher can still be reversed in an open period
    }

    [PostgresFact]
    public async Task A_manual_journal_that_would_overdraw_a_cash_ledger_account_is_refused_at_posting_and_a_debit_or_a_fitting_credit_is_not()
    {
        await StartP();
        await Fund(100m);
        var big = await ManualCredit(150m);
        var refused = await TryPost(big);
        Assert.False(refused.IsOk);
        Assert.Equal((ConfigStatus.Conflict, "cash_insufficient_funds"), (refused.Status, refused.Code));
        Assert.Equal((100m, (short)3, 1L), (await Balance(CashGl), await EntryStatus(big.Id), await Rows(JE.Table, $"{JE.Id} = '{big.Id}' AND {JE.Number} IS NULL")));   // nothing posted, no number consumed, still Approved
        var fits = await ManualCredit(100m);
        Assert.True((await TryPost(fits)).IsOk);
        Assert.Equal(0m, await Balance(CashGl));
        // money in is never refused, and the refused entry fits once funds exist
        await Fund(200m);
        Assert.True((await TryPost(big)).IsOk);
        Assert.Equal(50m, await Balance(CashGl));
    }

    [PostgresFact]
    public async Task A_manual_journal_cannot_take_the_money_an_approved_payment_has_reserved_and_the_payment_still_posts()
    {
        await StartP(); await OpenGate();
        await Fund(100m);
        var (id, rev) = await Submitted("payment", "pay-key-000001", [60m]);
        Assert.Equal(HttpStatusCode.OK, (await Approve(await Approver(), id, rev)).Status);   // pending credit of 60: the approval proved 100 - 0 >= 60
        var payEntry = await EntryOf(id);
        var greedy = await ManualCredit(50m);
        var r = await TryPost(greedy);
        Assert.False(r.IsOk);
        Assert.Equal("cash_insufficient_funds", r.Code);                                   // 100 - 50 - 60 < 0: the reserved 60 is protected
        var modest = await ManualCredit(40m);
        Assert.True((await TryPost(modest)).IsOk);                                         // 100 - 40 - 60 = 0
        await PostEntry(payEntry, await Sql<long>($"SELECT {JE.Rev} FROM {JE.Table} WHERE {JE.Id} = '{payEntry}'"));   // the owned entry never fails after its approval
        Assert.Equal(0m, await Balance(CashGl));
    }

    [PostgresFact]
    public async Task Two_manual_drafts_that_each_fit_are_checked_in_posting_order_and_simultaneous_postings_cannot_both_win()
    {
        await StartP();
        await Fund(100m);
        var a = await ManualCredit(60m);
        var b = await ManualCredit(60m);
        Assert.True((await TryPost(a)).IsOk);                                              // a manual draft never blocks another manual draft
        Assert.Equal("cash_insufficient_funds", (await TryPost(b)).Code);
        Assert.Equal(40m, await Balance(CashGl));
        // simultaneous: balance 40 after a; two more drafts of 30 each: exactly one posts (the cash account row serialises the two postings)
        var c = await ManualCredit(30m);
        var d = await ManualCredit(30m);
        var results = await Task.WhenAll(TryPost(c), TryPost(d));
        Assert.Equal(1, results.Count(x => x.IsOk));
        Assert.Equal(["cash_insufficient_funds"], results.Where(x => !x.IsOk).Select(x => x.Code).ToArray());
        Assert.Equal(10m, await Balance(CashGl));
    }

    [PostgresFact]
    public async Task The_posting_check_applies_to_the_reversal_of_a_manual_entry_that_debited_the_cashbox_and_never_to_other_accounts()
    {
        await StartP();
        await Fund(50m);
        var spent = await ManualCredit(50m);
        Assert.True((await TryPost(spent)).IsOk);
        Assert.Equal(0m, await Balance(CashGl));
        // reversing the opening funding would credit the cashbox by 50: refused (it has nothing), exactly like a manual credit
        var fundEntry = await Sql<Guid>($"SELECT {JE.Id} FROM {JE.Table} WHERE {JE.Desc} = 'opening' LIMIT 1");
        var rev = await Jrn.ReverseAsync(Guid.NewGuid(), Company.Id, fundEntry, await Sql<long>($"SELECT {JE.Rev} FROM {JE.Table} WHERE {JE.Id} = '{fundEntry}'"), new ReversalInput(new DateOnly(2026, 3, 5), null));
        Assert.True(rev.IsOk, rev.Code);
        var s = await Jrn.SubmitAsync(Guid.NewGuid(), Company.Id, rev.Value!.Header.Id, rev.Value.Header.Revision);
        Assert.True(s.IsOk, s.Code);
        Assert.Equal("cash_insufficient_funds", (await TryPost((rev.Value.Header.Id, s.Value!.Header.Revision))).Code);
        Assert.Equal(1L, await Rows(JE.Table, $"{JE.Id} = '{rev.Value.Header.Id}' AND {JE.Number} IS NULL"));   // no number was issued for the refused posting
    }

    /// <summary>Year-end entries need the mandatory approval (a different user decides, a third posts).</summary>
    private async Task PostYearEnd(Guid entry)
    {
        var s = await Jrn.SubmitAsync(Admin.Id, Company.Id, entry, await RevOf(entry));
        Assert.True(s.IsOk, s.Code);
        var rev = s.Value!.Header.Revision;
        if (s.Value.Header.Status == JournalStatus.PendingApproval)
        {
            var d = await Jrn.DecideAsync(Guid.NewGuid(), Company.Id, entry, rev, new ApprovalDecisionInput(true, null));
            Assert.True(d.IsOk, d.Code);
            rev = d.Value!.Header.Revision;
        }
        var p = await Jrn.PostAsync(Guid.NewGuid(), Company.Id, entry, rev, false);
        Assert.True(p.IsOk, p.Code);
    }

    private Task<long> RevOf(Guid entry) => Sql<long>($"SELECT {JE.Rev} FROM {JE.Table} WHERE {JE.Id} = '{entry}'");

    /// <summary>A posted receipt voucher of <paramref name="amount"/> (approved and its entry posted); returns the voucher id, its revision and its entry.</summary>
    private async Task<(Guid Id, long Revision, Guid Entry)> PostedReceipt(decimal amount, string key)
    {
        var (id, rev) = await Submitted("receipt", key, [amount]);
        Assert.Equal(HttpStatusCode.OK, (await Approve(await Approver(), id, rev)).Status);
        var entry = await EntryOf(id);
        await PostEntry(entry, await RevOf(entry));
        return (id, rev, entry);
    }

    [PostgresFact]
    public async Task A_year_end_carryforward_never_doubles_the_cash_balance_in_the_funds_rule_at_posting_or_at_approval()
    {
        await StartP(); await OpenGate();
        await Fund(100m);
        var drafted = await Jrn.CreateDraftAsync(Guid.NewGuid(), Company.Id, new JournalInput(new DateOnly(2026, 3, 3), "expense", Main, [L(Rent, 10m, null), L(Equity, null, 10m)], null), false);
        Assert.True(drafted.IsOk, drafted.Code);
        await PostEntry(drafted.Value!.Header.Id, drafted.Value.Header.Revision);
        var y27 = await Fiscal.CreateYearAsync(Admin.Id, Company.Id, new FiscalYearInput("FY2027", new DateOnly(2027, 1, 1), "monthly"));
        Assert.True(y27.IsOk, y27.Code);
        var closing = factory!.Services.GetRequiredService<FiscalYearClosingService>();
        Assert.True((await closing.PutSettingsAsync(Admin.Id, Company.Id, 0, new ClosingSettingsInput(Equity, null))).IsOk);
        var year = (await Fiscal.FindPeriodAsync(Company.Id, new DateOnly(2026, 3, 10)))!.YearId;
        var close = await closing.StartClosingAsync(Admin.Id, Company.Id, year);
        Assert.True(close.IsOk, $"{close.Code} {string.Join(",", close.Fields?.Select(f => f.Field + ":" + f.Code) ?? [])}");
        await PostYearEnd(close.Value!.ClosingEntryId);
        var carry = await closing.CarryForwardAsync(Admin.Id, Company.Id, year);
        Assert.True(carry.IsOk, $"{carry.Code} {string.Join(",", carry.Fields?.Select(f => f.Field + ":" + f.Code) ?? [])}");
        await PostYearEnd(carry.Value!.EntryId);   // a carryforward entry is exempt from the rule itself
        Assert.Equal(200m, await Balance(CashGl));                                 // the raw ledger sum restates the cash balance once more: the rule must not use it
        // approval of a payment of 150 (the real balance is 100)
        var (id, rev) = await Submitted("payment", "cf-key-0000001", [150m], "2027-01-10");
        Assert.Equal((HttpStatusCode.Conflict, "cash_insufficient_funds"), Refusal(await Approve(await Approver(), id, rev)));
        // posting of a manual credit of 150 is refused, 100 is accepted
        var big = await ManualCredit(150m, "2027-01-05");
        var refused = await TryPost(big);
        Assert.False(refused.IsOk);
        Assert.Equal("cash_insufficient_funds", refused.Code);
        Assert.True((await TryPost(await ManualCredit(100m, "2027-01-05"))).IsOk);
    }

    [PostgresFact]
    public async Task A_pending_reversal_of_a_voucher_entry_reserves_its_money_and_a_reversed_original_still_counts_as_posted()
    {
        await StartP(); await OpenGate();
        await Fund(100m);
        var (id, rev, entry) = await PostedReceipt(50m, "rsv-key-000001");            // balance 150
        Assert.Equal(HttpStatusCode.OK, (await Act(await Approver(), id, "reverse", rev, new { reason = "wrong box", reversalDate = "2026-03-12" })).Status);   // a pending reversal that credits 50
        var greedy = await ManualCredit(110m);
        Assert.Equal("cash_insufficient_funds", (await TryPost(greedy)).Code);        // 150 - 110 - 50 < 0: the reversal's 50 is reserved
        Assert.True((await TryPost(await ManualCredit(100m))).IsOk);                  // 150 - 100 - 50 = 0
        var reversal = await Sql<Guid>($"SELECT {JE.Id} FROM {JE.Table} WHERE {JE.Reverses} = '{entry}'");
        await PostEntry(reversal, await RevOf(reversal));                              // the owned reversal still posts: the original is now Reversed (5), the reversal Posted
        Assert.Equal((short)5, await EntryStatus(entry));
        Assert.Equal(0m, await Balance(CashGl));
    }

    [PostgresFact]
    public async Task A_reversed_original_counts_in_the_posted_figure_so_a_credit_up_to_the_real_balance_is_accepted_and_one_cent_more_is_refused()
    {
        await StartP(); await OpenGate();
        await Fund(100m);
        var (id, rev, entry) = await PostedReceipt(50m, "rvd-key-000001");
        Assert.Equal(HttpStatusCode.OK, (await Act(await Approver(), id, "reverse", rev, new { reason = "wrong box", reversalDate = "2026-03-12" })).Status);
        var reversal = await Sql<Guid>($"SELECT {JE.Id} FROM {JE.Table} WHERE {JE.Reverses} = '{entry}'");
        await PostEntry(reversal, await RevOf(reversal));
        Assert.Equal((short)5, await EntryStatus(entry));                              // the original is Reversed; real balance 100 (100 + 50 - 50)
        Assert.Equal("cash_insufficient_funds", (await TryPost(await ManualCredit(100.01m))).Code);
        Assert.True((await TryPost(await ManualCredit(100m))).IsOk);
    }

    [PostgresFact]
    public async Task Posting_takes_the_cash_account_row_lock_before_the_journal_entry_row_lock_like_the_transfer_reverse_so_the_two_cannot_deadlock()
    {
        await StartP();
        await Fund(100m);
        var e = await ManualCredit(10m);
        await using var holder = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName)) { Pooling = false }.ConnectionString);
        await holder.OpenAsync();
        await using var tx = await holder.BeginTransactionAsync();
        await using (var lk = new NpgsqlCommand($"SELECT 1 FROM {CA.Table} WHERE {CA.Id} = '{Box}' FOR UPDATE", holder, tx)) await lk.ExecuteScalarAsync();   // what the transfer reverse does first
        var posting = TryPost(e);
        await Task.Delay(2000);
        Assert.False(posting.IsCompleted, "the posting waits for the cash account row");
        // the waiting posting must not hold the entry row yet: the reverse (which holds the cash row) takes the entry row next
        await using (var probe = new NpgsqlCommand($"SELECT 1 FROM {JE.Table} WHERE {JE.Id} = '{e.Id}' FOR UPDATE NOWAIT", holder, tx)) Assert.Equal(1, await probe.ExecuteScalarAsync());
        await tx.CommitAsync();
        Assert.True((await posting).IsOk);
    }
}
