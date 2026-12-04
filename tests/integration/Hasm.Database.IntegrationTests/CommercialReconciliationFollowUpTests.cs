using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CommercialAccounting;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Ledger;
using Npgsql;
using JE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;
using RR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.RevenueRecognitionRecord;
using CL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentLine;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Follow-ups of the independent review of PR 471 (S4d-6d), no migration, nothing activated: L-3 the derived <c>ub</c> finding names a recognition journal CANCELLED underneath a live reconciliation; L-5 the approval-versus-post/cancel races of a
/// drafted reversal run in a FORCED order (a lock barrier makes both paths queue, and the second is started only after the first is observed waiting, so which path takes the locks first is decided by the test) for 100 rounds in both orders; L-6 the effect's OWN
/// period gate (step 7 of the reconciliation effect) is reached in isolation, in a Soft Closed and a Final Closed period, with and without a journal. Expectations are hand-written. Disposable cluster only.
/// </summary>
public class CommercialReconciliationFollowUpTests : ReconciliationBase
{
    private const string Dep = "accounting_journal_has_dependents";

    private async Task Raw(string table, string statement) => await Sql($"ALTER TABLE {table} DISABLE TRIGGER USER; {statement}; ALTER TABLE {table} ENABLE TRIGGER USER");

    /// <summary>Cancels a POSTED journal behind every path's back: status 6 with the posted columns cleared (the table check ties number, posting stamp and period to the Posted/Reversed statuses).</summary>
    private Task CancelRaw(Guid journal) =>
        Raw(JE.Table, $"UPDATE {JE.Table} SET {JE.Status} = 6, {JE.Number} = NULL, {JE.PostedAt} = NULL, {JE.PostedBy} = NULL, {JE.Period} = NULL, {JE.SoftPost} = false WHERE {JE.Id} = '{journal}'");

    [PostgresFact]
    public async Task A_recognition_journal_cancelled_beneath_a_live_reconciliation_is_reported_with_its_own_finding_and_a_cancelled_one_without_a_reconciliation_is_not()
    {
        await Prepare();
        var d = await Delivered(4m, 40m);
        var inv = Ok(await Approve(await Invoice(d, 4m)));
        await Post((await RecJournal(inv.Id))!.Value);
        var e = await Delivered(2m, 20m);
        Assert.Empty(await Nonzero());
        // control: a recognition Cancelled with NO live reconciliation above it is the ordinary failed delivery, not this finding
        await CancelRaw(e.Journal!.Value);
        Assert.Equal(["accounting_effect_failed=1"], await Nonzero());
        // the recognition journal beneath a LIVE reconciliation is Cancelled behind the journal paths' back (they refuse it: accounting_journal_has_dependents)
        await CancelRaw(d.Journal!.Value);
        var findings = await Nonzero();
        Assert.Contains("accounting_unbilled_inconsistent=1", findings);                                        // the specific diagnosis of the delivery under the reconciliation
        Assert.Contains("accounting_effect_failed=1", findings);                                                // plus the control delivery
        Assert.Equal(2, findings.Length);
    }

    // ---- L-5: forced orders ----

    private async Task<NpgsqlConnection> Hold(Guid deliveryDocument)
    {
        var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));
        await conn.OpenAsync();
        await using (var b = new NpgsqlCommand("BEGIN", conn)) await b.ExecuteNonQueryAsync();
        // the delivery LINES, FOR NO KEY UPDATE: the lock both the approval (step 4 of its lock order) and the journal guard take after the delivery row (FOR SHARE, which does not conflict), so both queue here in arrival order
        await using var l = new NpgsqlCommand($"SELECT {CL.Id} FROM {CL.Table} WHERE {CL.DocumentId} = '{deliveryDocument}' ORDER BY {CL.Id} FOR NO KEY UPDATE", conn);
        await using var rd = await l.ExecuteReaderAsync();
        while (await rd.ReadAsync()) { }
        return conn;
    }

    private static async Task<int> BackendPid(NpgsqlConnection c) { await using var q = new NpgsqlCommand("SELECT pg_backend_pid()", c); return (int)(await q.ExecuteScalarAsync())!; }

    /// <summary>Waits until <paramref name="count"/> backends wait, directly or behind a queued waiter, for the lock the holder keeps.</summary>
    private async Task WaitForWaiters(int holderPid, int count)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (DateTime.UtcNow < deadline)
        {
            // a second waiter of the same row queues behind the FIRST waiter (the tuple lock), not directly behind the holder: follow the chain
            var n = await Sql<long>($"WITH RECURSIVE w(pid) AS (SELECT l.pid FROM pg_locks l WHERE NOT l.granted AND {holderPid} = ANY(pg_blocking_pids(l.pid)) UNION SELECT l.pid FROM pg_locks l JOIN w ON w.pid = ANY(pg_blocking_pids(l.pid)) WHERE NOT l.granted) SELECT count(*) FROM w");
            if (n >= count) return;
            await Task.Delay(20);
        }
        Assert.Fail($"{count} waiter(s) never queued behind the barrier");
    }

    private async Task<Hasm.Infrastructure.Identity.UserRecord> Poster() => (await Member([Hasm.Infrastructure.Access.PermissionCatalog.Codes.JournalView, Hasm.Infrastructure.Access.PermissionCatalog.Codes.JournalPost], Hasm.Infrastructure.Access.ScopeKind.Company, null)).User;

    [PostgresFact]
    public async Task The_approval_races_the_drafting_posting_and_cancelling_of_a_reversal_in_a_forced_order_for_100_rounds_with_the_outcome_the_order_decides_and_no_deadlock()
    {
        await Prepare();
        await Stock(Item, W1, 2000m, 20000m);                                                                   // 100 rounds issue stock: enough for all of them
        var poster = await Poster();
        // "reverse": the reversal is DRAFTED during the race (a drafted reversal in flight makes the recognition not live, so an approval that comes after it is refused);
        // "post" / "cancel": a drafted reversal already exists and is posted / cancelled during the race
        var scenarios = new (string Path, bool ApprovalFirst)[] { ("reverse", true), ("reverse", false), ("post", true), ("post", false), ("cancel", true), ("cancel", false) };
        for (var round = 0; round < 100; round++)
        {
            var (path, approvalFirst) = scenarios[round % scenarios.Length];
            var d = await Delivered(2m, 20m);
            var inv = await Invoice(d, 2m);
            var j = d.Journal!.Value;
            var recognitionRevision = (await Journal.GetAsync(Company.Id, j))!.Header.Revision;
            Guid reversal = default; long revision = 0;
            if (path != "reverse")
            {
                reversal = Ok(await Journal.ReverseAsync(Admin.Id, Company.Id, j, recognitionRevision, new ReversalInput(Day, "race"))).Header.Id;
                revision = (await Journal.GetAsync(Company.Id, reversal))!.Header.Revision;
                if (path == "post") revision = Ok(await Journal.SubmitAsync(Admin.Id, Company.Id, reversal, revision)).Header.Revision;
            }
            Task<ConfigResult<CommercialDocumentView>> Approval() => Task.Run(() => Approve(inv));
            Task<(bool Ok, string? Code)> Other() => Task.Run(async () =>
            {
                switch (path)
                {
                    case "reverse": { var r = await Journal.ReverseAsync(Admin.Id, Company.Id, j, recognitionRevision, new ReversalInput(Day, "race")); return (r.IsOk, r.Code); }
                    case "post": { var r = await Journal.PostAsync(poster.Id, Company.Id, reversal, revision, false); return (r.IsOk, r.Code); }
                    default: { var r = await Journal.CancelAsync(Admin.Id, Company.Id, reversal, revision); return (r.IsOk, r.Code); }
                }
            });
            // the barrier: both paths need the delivery lines; the test holds them, starts the FIRST path, waits until it is observed queued, starts the SECOND, waits until both queue, then releases
            await using var holder = await Hold(d.Doc.Id);
            var pid = await BackendPid(holder);
            Task<ConfigResult<CommercialDocumentView>> a; Task<(bool Ok, string? Code)> o;
            if (approvalFirst) { a = Approval(); await WaitForWaiters(pid, 1); o = Other(); }
            else { o = Other(); await WaitForWaiters(pid, 1); a = Approval(); }
            await WaitForWaiters(pid, 2);
            await using (var c = new NpgsqlCommand("COMMIT", holder)) await c.ExecuteNonQueryAsync();
            var finished = Task.WhenAll(a, o);
            Assert.True(await Task.WhenAny(finished, Task.Delay(TimeSpan.FromSeconds(90))) == finished, $"deadlock in round {round} ({path}, approval first {approvalFirst})");
            var approved = (await a).IsOk; var other = await o;
            var recognition = (await Journal.GetAsync(Company.Id, j))!.Header.Status;
            var label = $"round {round} ({path}, approval first {approvalFirst}): approval {(await a).Code ?? "ok"}, other {other.Code ?? "ok"}";
            const string NotPosted = "accounting_recognition_not_posted";
            switch (path, approvalFirst)
            {
                case ("reverse", true):      // the approval takes the locks first and wins; the reversal can then no longer be drafted
                    Assert.True(approved && !other.Ok && other.Code == Dep, label); Assert.Equal(JournalStatus.Posted, recognition); break;
                case ("reverse", false):     // the draft first: the recognition is no longer live and the approval is refused
                    Assert.True(!approved && other.Ok && (await a).Code == NotPosted, label); Assert.Equal(JournalStatus.Posted, recognition); break;
                case ("post", _):            // a reversal in flight or posted: the approval is refused in BOTH orders and the posting succeeds
                    Assert.True(!approved && other.Ok && (await a).Code == NotPosted, label); Assert.Equal(JournalStatus.Reversed, recognition); break;
                case ("cancel", true):       // the approval first sees the reversal still in flight and is refused; the cancel then succeeds
                    Assert.True(!approved && other.Ok && (await a).Code == NotPosted, label); Assert.Equal(JournalStatus.Posted, recognition); break;
                default:                     // the cancel first frees the recognition and the approval succeeds
                    Assert.True(approved && other.Ok, label); Assert.Equal(JournalStatus.Posted, recognition); break;
            }
            Assert.Equal(approved ? 1L : 0L, await Sql<long>($"SELECT count(*) FROM {RR.Table} WHERE {RR.DocumentId} = '{inv.Id}' AND {RR.EventKind} = 2"));   // a refusal wrote nothing
        }
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
        await AssertBusinessAuditSound();
    }

    // ---- L-6: the effect's OWN period gate ----

    /// <summary>Runs the real reconciliation effect on a copy of the document dated in another period: the approval's own gate already passed on the real (open) date, so only the effect's repeated gate can see the closed period.</summary>
    private sealed class DateShiftEffect(ICommercialAccountingEffect inner, DateOnly shifted) : ICommercialAccountingEffect
    {
        public string DocType => inner.DocType;
        public Task<AccountingEffectResult> ApplyAsync(CompanyAuditedWork work, CommercialDocumentView document, SealedAccountingQuote quote, Guid approver, CancellationToken ct = default) =>
            inner.ApplyAsync(work, document with { DocumentDate = shifted }, quote, approver, ct);
    }

    [PostgresFact]
    public async Task The_effects_own_period_gate_refuses_a_reconciliation_and_a_zero_value_event_in_a_soft_or_final_closed_period_when_the_approvals_gate_has_passed()
    {
        await Prepare();
        var year = (await Calendar.ListAsync(Company.Id)).Single();
        async Task Scenario(CommercialDocumentView inv, DateOnly shifted, DateOnly periodStart)
        {
            // the effect sees the document in another period; the approval's own gate already passed on the real (open) document date
            ComposeWith(true, [new RecordingEffect(new DateShiftEffect(new CommercialRevenueAccountingEffect(InvoiceType, Reg2(), Journal, true), shifted), Outcomes)]);
            var p = year.Periods.Single(x => x.StartDate == periodStart);
            var soft = Ok(await Calendar.SoftCloseAsync(Admin.Id, Company.Id, p.Id, p.Revision));
            var before = await Untouched(); Outcomes.Clear();
            Refuses(await Approve(inv), "fiscal_period_soft_closed");
            Assert.Equal("fiscal_period_soft_closed", Outcomes.Single().Result.Code);                           // the refusal came from the EFFECT, not from the approval
            Assert.Equal(before, await Untouched());
            Assert.Empty(await Headers(inv.Id)); Assert.Null(await RecJournal(inv.Id));
            Ok(await Calendar.FinalCloseAsync(Admin.Id, Company.Id, p.Id, soft.Revision));
            before = await Untouched(); Outcomes.Clear();
            Refuses(await Approve(inv), "fiscal_period_final_closed");
            Assert.Equal("fiscal_period_final_closed", Outcomes.Single().Result.Code);
            Assert.Equal(before, await Untouched());
            Assert.Empty(await Headers(inv.Id)); Assert.Null(await RecJournal(inv.Id));
            Assert.Equal(CommercialStatus.Submitted, (await Reload(inv.Id)).Status);
        }
        // a reconciliation that would post a journal (period May) ...
        await Scenario(await Invoice(await Delivered(2m, 20m), 2m), new DateOnly(2026, 5, 31), new DateOnly(2026, 5, 1));
        // ... and a zero-value event that writes NO journal (period April): the second gate guards that path too
        await SetPrice(0m);
        await Scenario(await Invoice(await Delivered(2m, 0m), 2m), new DateOnly(2026, 4, 30), new DateOnly(2026, 4, 1));
    }
}
