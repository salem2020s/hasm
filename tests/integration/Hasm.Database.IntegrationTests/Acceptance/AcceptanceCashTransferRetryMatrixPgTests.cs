using System.Net;
using System.Net.Http.Json;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.TestSupport.D214;
using Npgsql;
using Xunit;
using AP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CashTransferApproval;
using CT = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CashTransfer;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Q-L1 / SRS 21.6 retry matrix, cash transfer side (same method as the voucher class). LOCAL EVIDENCE ONLY: ONE gate (<see cref="D214Gate.CashPosting"/>) opened by the supported test composition on the disposable loopback:5433
/// cluster. A transfer approves into ONE journal entry (two lines), ONE approval row and ONE number however the approval is repeated, raced or abandoned by the client; a repeated create with one key yields one transfer.
/// </summary>
public class AcceptanceCashTransferRetryMatrixPgTests : CashTransferPostingTestBase
{
    private async Task Open()
    {
        await using var owner = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));
        await D214TestComposition.OpenCashPostingAsync(owner);
    }

    private async Task<HttpStatusCode?> ApproveAbandoned(string cookie, Guid id, long revision, int afterMs)
    {
        using var cts = new CancellationTokenSource();
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{T}/{id}/approve") { Content = JsonContent.Create(new { }) };
        request.Headers.Add("X-Hasm-Request", "1");
        request.Headers.Add("Cookie", $"{CookieName}={cookie}");
        request.Headers.TryAddWithoutValidation("If-Match", $"\"{revision}\"");
        cts.CancelAfter(afterMs);
        try { using var response = await client.SendAsync(request, cts.Token); return response.StatusCode; }
        catch (OperationCanceledException) { return null; }
    }

    [PostgresFact]
    public async Task Repeating_an_approval_five_times_gives_one_entry_with_two_lines_one_approval_one_number_and_the_balances_move_once()
    {
        await StartP(); await Open();
        await Fund(GlA, 100m);
        var (id, rev) = await SubmittedT("q-tretry-0001", 30m);
        var approver = await Approver();
        var first = await ApproveT(approver, id, rev);
        Assert.Equal(HttpStatusCode.OK, first.Status);
        for (var i = 0; i < 4; i++) Assert.Equal(HttpStatusCode.OK, (await ApproveT(approver, id, rev)).Status);
        Assert.Equal(1L, await Approvals());
        Assert.Equal(1L, await Entries($"{JE_Source(id)}"));
        var entry = await EntryOf(id);
        Assert.Equal(2L, await Sql<long>($"SELECT count(*) FROM {Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalLine.Table} WHERE {Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalLine.Entry} = '{entry}'"));
        Assert.Equal(1L, await Sql<long>($"SELECT count(DISTINCT {AP.OfficialNumber}) FROM {AP.Table}"));
        await PostEntry(entry, await EntryRev(entry));
        Assert.Equal((70m, 30m), (await Balance(GlA), await Balance(GlB)));                       // moved exactly once, never twice
    }

    private static string JE_Source(Guid transfer) => $"{Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry.Id} IN (SELECT {AP.JournalEntryId} FROM {AP.Table} WHERE {AP.TransferId} = '{transfer}')";

    [PostgresFact]
    public async Task Twelve_simultaneous_approvals_create_exactly_one_effect_and_every_answer_is_a_success_or_a_named_conflict()
    {
        await StartP(); await Open();
        await Fund(GlA, 100m);
        var (id, rev) = await SubmittedT("q-tretry-0002", 40m);
        var approver = await Approver();
        var all = await Task.WhenAll(Enumerable.Range(0, 12).Select(_ => ApproveT(approver, id, rev)));
        Assert.All(all, r => Assert.True(r.Status == HttpStatusCode.OK || (r.Status == HttpStatusCode.Conflict && r.Error is "cash_transfer_already_approved" or "concurrent_change"), $"{(int)r.Status} {r.Body}"));
        Assert.Equal(1L, await Approvals());
        Assert.Equal(1L, await Entries(JE_Source(id)));
        Assert.Equal(1L, await Sql<long>($"SELECT count(DISTINCT {AP.OfficialNumber}) FROM {AP.Table}"));
    }

    [PostgresFact]
    public async Task An_approval_abandoned_by_the_client_at_any_moment_and_then_retried_never_duplicates_the_entry_or_the_approval()
    {
        await StartP(); await Open();
        await Fund(GlA, 1000m);
        var approver = await Approver();
        var delays = new[] { 0, 1, 3, 8, 20, 60 };
        var ids = new List<Guid>();
        foreach (var (d, n) in delays.Select((d, n) => (d, n)))
        {
            var (id, rev) = await SubmittedT($"q-tretry-cx-{n:000}", 10m + n);
            ids.Add(id);
            await ApproveAbandoned(approver, id, rev, d);
            await Task.Delay(150);
            Assert.Equal(HttpStatusCode.OK, (await ApproveT(approver, id, rev)).Status);
        }
        Assert.Equal((long)delays.Length, await Approvals());
        foreach (var id in ids) Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {AP.Table} WHERE {AP.TransferId} = '{id}'"));
        Assert.Equal((long)delays.Length, await Entries($"{Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry.Id} IN (SELECT {AP.JournalEntryId} FROM {AP.Table})"));
        Assert.Equal((long)delays.Length, await Sql<long>($"SELECT count(DISTINCT {AP.OfficialNumber}) FROM {AP.Table}"));
    }

    [PostgresFact]
    public async Task One_idempotency_key_creates_one_transfer_however_often_or_concurrently_it_is_sent()
    {
        await StartP();
        var first = await PostT(Maker, Tb(BoxA, BoxB, "q-tretry-create-1", 5m));
        var id = IdOf(first);
        var sequential = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => Send(HttpMethod.Post, T, Tb(BoxA, BoxB, "q-tretry-create-1", 5m), Maker)));
        var concurrent = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Send(HttpMethod.Post, T, Tb(BoxA, BoxB, "q-tretry-create-2", 6m), Maker)));
        Assert.All(sequential, r => { Assert.True(r.Status is HttpStatusCode.OK or HttpStatusCode.Created, $"{(int)r.Status} {r.Body}"); Assert.Equal(id, IdOf(r)); });
        Assert.All(concurrent, r => Assert.True(r.Status is HttpStatusCode.OK or HttpStatusCode.Created or HttpStatusCode.Conflict, $"{(int)r.Status} {r.Body}"));
        Assert.Equal(2L, await Sql<long>($"SELECT count(*) FROM {CT.Table}"));
        Assert.Equal((0L, 0L), (await Entries(), await Approvals()));
    }
}
