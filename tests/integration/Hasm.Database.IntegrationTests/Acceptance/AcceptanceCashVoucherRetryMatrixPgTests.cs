using System.Net;
using System.Net.Http.Json;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.TestSupport.D214;
using Npgsql;
using Xunit;
using AP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CashVoucherApproval;
using CV = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CashVoucher;
using JE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Q-L1 / SRS 21.6 retry matrix, cash voucher side. LOCAL EVIDENCE ONLY: ONE gate (<see cref="D214Gate.CashPosting"/>) is opened by the supported test composition on the disposable loopback:5433 cluster; it says nothing about the gate
/// being approvable elsewhere (docs/local-worker/D214-TEST-COMPOSITION.md). Documented behaviour pinned: one voucher approves into exactly ONE journal entry, ONE approval row and ONE official number however the approval is repeated,
/// raced or cancelled mid-flight; a replay by the same approver answers <c>replayed</c>; a repeated create with one key yields one voucher.
/// </summary>
public class AcceptanceCashVoucherRetryMatrixPgTests : CashVoucherPostingTestBase
{
    private async Task Open()
    {
        await using var owner = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));
        await D214TestComposition.OpenCashPostingAsync(owner);
    }

    /// <summary>An approve request that the CLIENT abandons after <paramref name="afterMs"/> ms (the server may or may not have started it).</summary>
    private async Task<HttpStatusCode?> ApproveAbandoned(string cookie, Guid id, long revision, int afterMs)
    {
        using var cts = new CancellationTokenSource();
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{V}/{id}/approve") { Content = JsonContent.Create(new { }) };
        request.Headers.Add("X-Hasm-Request", "1");
        request.Headers.Add("Cookie", $"{CookieName}={cookie}");
        request.Headers.TryAddWithoutValidation("If-Match", $"\"{revision}\"");
        cts.CancelAfter(afterMs);
        try { using var response = await client.SendAsync(request, cts.Token); return response.StatusCode; }
        catch (OperationCanceledException) { return null; }
    }

    [PostgresFact]
    public async Task Repeating_an_approval_five_times_by_the_same_approver_gives_one_entry_one_approval_one_number_and_replayed_answers()
    {
        await StartP(); await Open();
        var (id, rev) = await Submitted("receipt", "q-retry-0001", [25m]);
        var approver = await Approver();
        var first = await Approve(approver, id, rev);
        Assert.Equal((HttpStatusCode.OK, false), (first.Status, first.Json.GetProperty("replayed").GetBoolean()));
        for (var i = 0; i < 4; i++)
        {
            var again = await Approve(approver, id, rev);
            Assert.Equal((HttpStatusCode.OK, true), (again.Status, again.Json.GetProperty("replayed").GetBoolean()));
        }
        Assert.Equal((1L, 1L), (await Entries(), await Approvals()));
        Assert.Equal(1L, await Sql<long>($"SELECT count(DISTINCT {AP.OfficialNumber}) FROM {AP.Table}"));
        Assert.Equal(1L, await Events(Hasm.Infrastructure.Cash.CashVoucherAuditEvents.Approved));
        Assert.Equal(25m, await Sql<decimal>($"SELECT COALESCE(sum({Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalLine.BaseDebit}), 0) FROM {Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalLine.Table}"));   // one entry's debit, never doubled
    }

    [PostgresFact]
    public async Task Twelve_simultaneous_approvals_by_one_approver_create_exactly_one_effect_and_every_answer_is_a_success_or_a_named_conflict()
    {
        await StartP(); await Open();
        var (id, rev) = await Submitted("receipt", "q-retry-0002", [40m]);
        var approver = await Approver();
        var all = await Task.WhenAll(Enumerable.Range(0, 12).Select(_ => Approve(approver, id, rev)));
        Assert.All(all, r => Assert.True(r.Status == HttpStatusCode.OK || (r.Status == HttpStatusCode.Conflict && r.Error is "cash_voucher_already_approved" or "concurrent_change"), $"{(int)r.Status} {r.Body}"));
        Assert.Equal(1, all.Count(r => r.Status == HttpStatusCode.OK && !r.Json.GetProperty("replayed").GetBoolean()));
        Assert.Equal((1L, 1L), (await Entries(), await Approvals()));
        Assert.Equal(1L, await Sql<long>($"SELECT count(DISTINCT {AP.OfficialNumber}) FROM {AP.Table}"));
    }

    [PostgresFact]
    public async Task An_approval_abandoned_by_the_client_at_any_moment_and_then_retried_never_duplicates_the_entry_or_the_approval()
    {
        await StartP(); await Open();
        var approver = await Approver();
        var delays = new[] { 0, 1, 3, 8, 20, 60 };
        var ids = new List<Guid>();
        foreach (var (d, n) in delays.Select((d, n) => (d, n)))
        {
            var (id, rev) = await Submitted("receipt", $"q-retry-cx-{n:000}", [10m + n]);
            ids.Add(id);
            await ApproveAbandoned(approver, id, rev, d);                              // may have been cancelled before, during or after the server work
            await Task.Delay(150);                                                      // let a server that already started finish its transaction
            var retry = await Approve(approver, id, rev);
            Assert.Equal(HttpStatusCode.OK, retry.Status);                              // the retry is the original or a replay, never a refusal and never a second effect
        }
        Assert.Equal((long)delays.Length, await Approvals());
        Assert.Equal((long)delays.Length, await Entries());
        foreach (var id in ids) Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {AP.Table} WHERE {AP.VoucherId} = '{id}'"));
        Assert.Equal((long)delays.Length, await Sql<long>($"SELECT count(DISTINCT {AP.OfficialNumber}) FROM {AP.Table}"));
        Assert.Equal((long)delays.Length, await Sql<long>($"SELECT count(*) FROM {CV.Table} v JOIN {AP.Table} a ON a.{AP.VoucherId} = v.{CV.Id} WHERE v.{CV.Status} = 2"));   // approval is a row, the voucher stays Submitted (there is no Approved status); none half-done
    }

    [PostgresFact]
    public async Task One_idempotency_key_creates_one_voucher_however_often_or_concurrently_it_is_sent()
    {
        await StartP(); await Open();
        var body = new { kind = "receipt", cashAccountId = Box, voucherDate = "2026-03-10", idempotencyKey = "q-retry-create-1", lines = new[] { Line(Sales, 5m) } };
        var first = await Send(HttpMethod.Post, V, body, Maker);
        Assert.Equal(HttpStatusCode.Created, first.Status);
        var id = IdOf(first);
        var sequential = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => Send(HttpMethod.Post, V, body, Maker)));
        var concurrent = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Send(HttpMethod.Post, V, new { kind = "receipt", cashAccountId = Box, voucherDate = "2026-03-10", idempotencyKey = "q-retry-create-2", lines = new[] { Line(Sales, 6m) } }, Maker)));
        Assert.All(sequential, r => { Assert.True(r.Status is HttpStatusCode.OK or HttpStatusCode.Created, $"{(int)r.Status} {r.Body}"); Assert.Equal(id, IdOf(r)); });
        Assert.All(concurrent, r => Assert.True(r.Status is HttpStatusCode.OK or HttpStatusCode.Created or HttpStatusCode.Conflict, $"{(int)r.Status} {r.Body}"));
        Assert.Equal(2L, await Rows(CV.Table));                                          // exactly two vouchers exist: key 1 and key 2
        Assert.Equal(1L, await Rows(CV.Table, $"{CV.IdempotencyKey} = 'q-retry-create-1'"));
        Assert.Equal(1L, await Rows(CV.Table, $"{CV.IdempotencyKey} = 'q-retry-create-2'"));
        Assert.Equal((0L, 0L), (await Entries(), await Approvals()));                 // creating, however repeated, posts nothing
    }

    [PostgresFact]
    public async Task A_repeated_submit_is_refused_as_not_draft_and_adds_no_history_and_the_gate_stays_the_only_door()
    {
        await StartP();
        var created = await Post(Maker, new { kind = "receipt", cashAccountId = Box, voucherDate = "2026-03-10", idempotencyKey = "q-retry-sub-1", lines = new[] { Line(Sales, 5m) } });
        var id = IdOf(created);
        var sub = await Act(Maker, id, "submit", Rev(created));
        Assert.Equal(HttpStatusCode.OK, sub.Status);
        var eventsAfter = await Rows(Hasm.Infrastructure.CompanyDatabase.CompanySchema.CashVoucherEvent.Table);
        Assert.Equal((HttpStatusCode.PreconditionFailed, "revision_conflict"), Refusal(await Act(Maker, id, "submit", Rev(created))));   // a stale revision is refused first
        Assert.Equal((HttpStatusCode.Conflict, "cash_voucher_not_draft"), Refusal(await Act(Maker, id, "submit", Rev(sub))));
        Assert.Equal(eventsAfter, await Rows(Hasm.Infrastructure.CompanyDatabase.CompanySchema.CashVoucherEvent.Table));
        // gate still closed (not opened in this test): approving writes nothing
        var approver = await Approver();
        Assert.Equal((HttpStatusCode.Conflict, "cash_posting_not_enabled"), Refusal(await Approve(approver, id, Rev(sub))));
        Assert.Equal((0L, 0L), (await Entries(), await Approvals()));
    }
}
