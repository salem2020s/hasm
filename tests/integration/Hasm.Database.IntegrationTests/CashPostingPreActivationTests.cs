using System.Net;
using Hasm.Infrastructure.Cash;
using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.CompanyConfiguration;
using JE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;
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
}
