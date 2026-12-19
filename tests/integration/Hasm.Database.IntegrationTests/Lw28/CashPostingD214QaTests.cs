using System.Net;
using Hasm.TestSupport.D214;
using Npgsql;
using Xunit;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// LW-M28 M-B / T-QA-002 (Local share), LOCAL EVIDENCE ONLY. Scenario: cash receipt posting in a TEST COMPOSITION where ONE gate (D214Gate.CashPosting) is opened by the supported helper on the disposable loopback:5433 cluster.
/// It proves invariants (closed gate writes nothing; open gate posts exactly one balanced effect; a repeated approval has no second effect). It is NOT evidence that the gate may be opened anywhere else: the independent
/// accounting and security reviews, the owner's per-gate instruction and the T-ACC evidence chain are not given by it (docs/local-worker/D214-TEST-COMPOSITION.md).
/// </summary>
public class CashPostingD214QaTests : CashVoucherPostingTestBase
{
    private async Task OpenViaSupportedComposition()
    {
        await using var owner = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));
        await D214TestComposition.OpenCashPostingAsync(owner);   // refuses anything but loopback:5433
    }

    [PostgresFact]
    public async Task A_receipt_posts_exactly_one_balanced_entry_once_the_single_named_gate_is_opened_and_never_twice()
    {
        await StartP();
        var (id, rev) = await Submitted("receipt", "qa-d214-0001", [25m]);
        var approver = await Approver();

        // gate closed: refused, nothing written
        Assert.Equal((HttpStatusCode.Conflict, "cash_posting_not_enabled"), Refusal(await Approve(approver, id, rev)));
        Assert.Equal((0L, 0L), (await Entries(), await Approvals()));

        await OpenViaSupportedComposition();

        var ok = await Approve(approver, id, rev);
        Assert.Equal(HttpStatusCode.OK, ok.Status);
        Assert.Equal(1L, await Entries());
        Assert.Equal(1L, await Approvals());
        Assert.Equal(0m, await Balance(CashGl));       // the balance moves only when the entry POSTS (journal workflow)
        var entry = await EntryOf(id);
        await PostEntry(entry, await Sql<long>($"SELECT {Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry.Rev} FROM {Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry.Table} WHERE {Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry.Id} = '{entry}'"));
        Assert.Equal(25m, await Balance(CashGl));      // debit: money in the box
        Assert.Equal(-25m, await Balance(Sales));      // credit: revenue; the entry balances
        Assert.Equal(0m, await Balance(CashGl) + await Balance(Sales));

        // a repeated approval has no second effect
        var replay = await Approve(approver, id, rev);   // L-8: the same approver's replay is idempotent (CashVoucherPostingService.ApproveAsync: same approver and revision = Replay), asserted exactly
        Assert.Equal((HttpStatusCode.OK, true), (replay.Status, replay.Json.GetProperty("replayed").GetBoolean()));
        Assert.Equal((HttpStatusCode.Conflict, "cash_voucher_already_approved"), Refusal(await Approve(await Approver(), id, rev)));
        Assert.Equal((1L, 1L, 25m), (await Entries(), await Approvals(), await Balance(CashGl)));
    }

    [PostgresFact]
    public async Task With_the_gate_open_a_back_dated_voucher_outside_every_open_fiscal_year_is_refused_and_writes_nothing()
    {
        await StartP();
        await OpenViaSupportedComposition();
        var (id, rev) = await Submitted("receipt", "qa-d214-0002", [25m], date: "2025-06-10");   // the only fiscal year is 2026
        var approver = await Approver();
        var r = await Approve(approver, id, rev);
        Assert.Equal((HttpStatusCode.Conflict, "no_fiscal_period"), Refusal(r));   // L-8: the exact refusal (FiscalPeriodGate.NoPeriod), not merely "not OK"
        Assert.Equal((0L, 0L), (await Entries(), await Approvals()));
        Assert.Equal(0m, await Balance(CashGl));
    }

    [PostgresFact]
    public async Task With_the_gate_open_payments_never_overdraw_the_box_and_pending_payments_commit_their_money_no_reversal_path_is_exercised()
    {
        await StartP();
        await OpenViaSupportedComposition();
        var approver = await Approver();
        var (p0, r0) = await Submitted("payment", "qa-d214-0003", [10m]);
        Assert.Equal((HttpStatusCode.Conflict, "cash_insufficient_funds"), Refusal(await Approve(approver, p0, r0)));   // nothing in the box
        Assert.Equal((0L, 0L), (await Entries(), await Approvals()));
        await Fund(100m);
        var (p1, r1) = await Submitted("payment", "qa-d214-0004", [60m]);
        var (p2, r2) = await Submitted("payment", "qa-d214-0005", [60m]);
        var (p3, r3) = await Submitted("payment", "qa-d214-0006", [40m]);
        Assert.Equal(HttpStatusCode.OK, (await Approve(approver, p1, r1)).Status);
        Assert.Equal((HttpStatusCode.Conflict, "cash_insufficient_funds"), Refusal(await Approve(approver, p2, r2)));   // the pending 60 is committed
        Assert.Equal(HttpStatusCode.OK, (await Approve(approver, p3, r3)).Status);                                      // exactly the remaining 40
        Assert.Equal(2L, await Approvals());
        // each payment entry credits the cash account; the ledger balance moves only when an entry posts
        Assert.Equal(60m, await Sql<decimal>($"SELECT {Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalLine.BaseCredit} FROM {Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalLine.Table} WHERE {Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalLine.Account} = '{CashGl}' AND {Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalLine.Entry} = '{await EntryOf(p1)}'"));
        Assert.Equal(100m, await Balance(CashGl));
    }

    [PostgresFact]
    public async Task Opening_the_gate_a_second_time_is_refused_and_the_helper_refuses_a_non_test_port()
    {
        await StartP();
        await OpenViaSupportedComposition();
        await Assert.ThrowsAnyAsync<PostgresException>(OpenViaSupportedComposition);   // idempotence is not offered: the primary key refuses
        await using var wrong = new NpgsqlConnection("Host=127.0.0.1;Port=5432;Database=x;Username=x;Password=x");
        await Assert.ThrowsAsync<InvalidOperationException>(() => D214TestComposition.OpenCashPostingAsync(wrong));
        Assert.Equal(2L, await Rows(Hasm.Infrastructure.CompanyDatabase.CompanySchema.CashPostingReview.Table));
    }
}
