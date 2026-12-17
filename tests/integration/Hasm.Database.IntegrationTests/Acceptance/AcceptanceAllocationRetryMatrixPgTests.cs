using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.Receivables;
using AP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CashVoucherApproval;
using AR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.AllocationRecord;
using CV = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CashVoucher;
using JE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;
using VD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CashVoucherVoid;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Q-L1 / SRS 21.6, allocation side of the retry matrix. LOCAL EVIDENCE. Same fidelity note as <see cref="AllocationRecordTests"/>: the cash VOUCHERS are fabricated (guards and foreign keys of migrations 0040/0064 disabled on the
/// disposable database), the commercial documents are real. Pinned (documented): an allocation request or approval, repeated, raced or abandoned by the caller at any moment and retried, leaves ONE request row, ONE approval row, ONE
/// un-allocation approval, never a double active amount, and no journal entry (allocation records create no ledger posting).
/// </summary>
public class AcceptanceAllocationRetryMatrixPgTests : CommercialTestBase
{
    private Guid branch, party, item, unit, approver, approver2;
    private AllocationService Alloc = null!;
    private int voucherSeq;

    private async Task Setup()
    {
        await Prepare();
        branch = await NewBranchId("QA1"); party = await NewCustomerId("QC1"); (item, unit) = await NewItemAndUnit("QAL1"); approver = await NewApprover(); approver2 = await NewApprover();
        await Sql($@"ALTER TABLE {CV.Table} DROP CONSTRAINT {CV.FkCashAccount};
            ALTER TABLE {CV.Table} DISABLE TRIGGER {CV.TrRow}; ALTER TABLE {CV.Table} DISABLE TRIGGER {CV.TrHistory};
            ALTER TABLE {AP.Table} DROP CONSTRAINT {AP.FkYear}; ALTER TABLE {AP.Table} DROP CONSTRAINT {AP.FkEntry};
            ALTER TABLE {AP.Table} DISABLE TRIGGER {AP.TrRow}; ALTER TABLE {CV.Table} DISABLE TRIGGER {AP.TrFinal};
            ALTER TABLE {VD.Table} DROP CONSTRAINT {VD.FkReversal};
            ALTER TABLE {VD.Table} DISABLE TRIGGER {VD.TrRow}; ALTER TABLE {VD.Table} DISABLE TRIGGER {VD.TrCoherent};");
        Alloc = new AllocationService(Resolver, new CompanyAuditedTransactions(Resolver, Audit, Clock),
            new AllocatableDocumentTypes(new Dictionary<string, DocumentTypeClassification> { [CommercialTestType.Name] = new(AllocationDirection.Receivable, "test composition"), [CommercialTestType.Other] = new(AllocationDirection.Payable, "test composition") }));
    }

    private async Task<Guid> Voucher(decimal total)
    {
        var id = Guid.NewGuid(); var n = ++voucherSeq;
        await Sql($@"INSERT INTO {CV.Table} ({CV.Id}, {CV.Kind}, {CV.CashAccountId}, {CV.BranchId}, {CV.Currency}, {CV.VoucherDate}, {CV.PartyId}, {CV.Status}, {CV.LinesRevision}, {CV.IdempotencyKey}, {CV.PayloadHash}, {CV.UpdatedBy}, {CV.Revision}, {CV.CreatedBy}, {CV.CreatedAtUtc}, {CV.UpdatedAtUtc})
            VALUES ('{id}', 1, gen_random_uuid(), '{branch}', 'JOD', DATE '2026-06-15', '{party}', 2, 1, 'q-fake-voucher-{n:D6}', repeat('a', 64), '{Admin.Id}', 1, '{Admin.Id}', now(), now())");
        await Sql($@"INSERT INTO {AP.Table} ({AP.VoucherId}, {AP.VoucherRevision}, {AP.ApprovedBy}, {AP.ApprovedAtUtc}, {AP.OfficialNumber}, {AP.FiscalYearId}, {AP.JournalEntryId}, {AP.Total})
            VALUES ('{id}', 1, '{approver}', now(), 'QFAKE-{n:D6}', gen_random_uuid(), gen_random_uuid(), {total.ToString(System.Globalization.CultureInfo.InvariantCulture)})");
        return id;
    }

    private static AllocationInput ToDoc(Guid voucher, Guid doc, decimal amount, string key) => new(AllocationDirection.Receivable, AllocationSourceKind.CashVoucher, voucher, doc, amount, key);
    private Task<long> Rows(string where = "true") => Sql<long>($"SELECT count(*) FROM {AR.Table} WHERE {where}");
    private Task<decimal> ActiveSumForTarget(Guid d) => Sql<decimal>($"SELECT coalesce(sum(CASE a.{AR.Kind} WHEN 2 THEN a.{AR.Amount} ELSE -a.{AR.Amount} END), 0) FROM {AR.Table} a WHERE a.{AR.TargetDocumentId} = '{d}' AND a.{AR.Kind} IN (2, 4)");
    private Task<long> Journals() => Sql<long>($"SELECT count(*) FROM {JE.Table}");

    /// <summary>Runs the call, abandoning it through the token after <paramref name="afterMs"/> ms; a cancellation is the caller's disconnection.</summary>
    private static async Task Abandoned(Func<CancellationToken, Task> call, int afterMs)
    {
        using var cts = new CancellationTokenSource();
        cts.CancelAfter(afterMs);
        try { await call(cts.Token); } catch (OperationCanceledException) { }
    }

    [PostgresFact]
    public async Task Twelve_simultaneous_identical_requests_create_one_request_row_and_every_caller_gets_the_same_request()
    {
        await Setup();
        var voucher = await Voucher(150m);
        var inv = await NewApproved(branch, party, "q-alloc-doc-0001", approver, CommercialTestType.Name, (item, unit, 10m));
        var all = await Task.WhenAll(Enumerable.Range(0, 12).Select(_ => Alloc.RequestAsync(Admin.Id, Company.Id, ToDoc(voucher, inv.Id, 60m, "q-alloc-req-0001"))));
        // REAL behaviour: the loser of the race gets the named, retryable conflict idempotency_race (not a replay); exactly one row exists
        Assert.All(all, r => Assert.True(r.IsOk || r.Code == "idempotency_race", $"{r.Status} {r.Code}"));
        Assert.Equal(1, all.Count(r => r.IsOk && !r.Value!.Replayed));
        Assert.Equal(1L, await Rows());
        var retry = Ok(await Alloc.RequestAsync(Admin.Id, Company.Id, ToDoc(voucher, inv.Id, 60m, "q-alloc-req-0001")));            // the retry of a loser is the original
        Assert.True(retry.Replayed);
        Assert.Equal(1L, await Rows());
        Assert.Equal(0m, await ActiveSumForTarget(inv.Id));
        Assert.Equal(0L, await Journals());
    }

    [PostgresFact]
    public async Task Twelve_simultaneous_approvals_by_two_approvers_activate_the_allocation_once_and_never_double_the_active_amount()
    {
        await Setup();
        var voucher = await Voucher(150m);
        var inv = await NewApproved(branch, party, "q-alloc-doc-0002", approver, CommercialTestType.Name, (item, unit, 10m));
        var req = Ok(await Alloc.RequestAsync(Admin.Id, Company.Id, ToDoc(voucher, inv.Id, 60m, "q-alloc-req-0002")));
        var all = await Task.WhenAll(Enumerable.Range(0, 12).Select(i => Alloc.ApproveAsync(i % 2 == 0 ? approver : approver2, Company.Id, req.Id)));
        // REAL behaviour (finding F-2): losers of the race get a named conflict (allocation_exceeds_open_amount, as the winner's approval already consumed the capacity), not a replay; a later retry replays
        string[] named = ["allocation_exceeds_open_amount", "allocation_already_answered", "idempotency_race"];
        Assert.All(all, r => Assert.True(r.IsOk || named.Contains(r.Code), $"{r.Status} {r.Code}"));
        Assert.Equal(1, all.Count(r => r.IsOk && !r.Value!.Replayed));
        Assert.True(Ok(await Alloc.ApproveAsync(approver2, Company.Id, req.Id)).Replayed);
        Assert.Equal((1L, 1L), (await Rows($"{AR.Kind} = 1"), await Rows($"{AR.Kind} = 2")));
        Assert.Equal(60m, await ActiveSumForTarget(inv.Id));
        Assert.Equal(0L, await Journals());
    }

    [PostgresFact]
    public async Task A_request_and_an_approval_abandoned_by_the_caller_at_any_moment_then_retried_leave_one_row_each_and_one_active_amount()
    {
        await Setup();
        var voucher = await Voucher(1000m);
        var delays = new[] { 0, 1, 3, 8, 20, 60 };
        foreach (var (d, n) in delays.Select((d, n) => (d, n)))
        {
            var inv = await NewApproved(branch, party, $"q-alloc-cx-doc-{n:000}", approver, CommercialTestType.Name, (item, unit, 2m));
            var key = $"q-alloc-cx-req-{n:000}";
            await Abandoned(ct => Alloc.RequestAsync(Admin.Id, Company.Id, ToDoc(voucher, inv.Id, 5m + n, key), ct), d);
            await Task.Delay(150);
            var req = Ok(await Alloc.RequestAsync(Admin.Id, Company.Id, ToDoc(voucher, inv.Id, 5m + n, key)));             // retry: the original or a replay
            Assert.Equal(1L, await Rows($"{AR.IdempotencyKey} = '{key}'"));
            await Abandoned(ct => Alloc.ApproveAsync(approver, Company.Id, req.Id, ct), d);
            await Task.Delay(150);
            Ok(await Alloc.ApproveAsync(approver, Company.Id, req.Id));
            Assert.Equal(5m + n, await ActiveSumForTarget(inv.Id));
            Assert.Equal((1L, 1L), (await Rows($"{AR.TargetDocumentId} = '{inv.Id}' AND {AR.Kind} = 1"), await Rows($"{AR.TargetDocumentId} = '{inv.Id}' AND {AR.Kind} = 2")));
        }
        Assert.Equal(0L, await Journals());
    }

    [PostgresFact]
    public async Task Simultaneous_approvals_of_one_unallocation_take_the_amount_back_once()
    {
        await Setup();
        var voucher = await Voucher(150m);
        var inv = await NewApproved(branch, party, "q-alloc-doc-0003", approver, CommercialTestType.Name, (item, unit, 10m));
        var req = Ok(await Alloc.RequestAsync(Admin.Id, Company.Id, ToDoc(voucher, inv.Id, 60m, "q-alloc-req-0003")));
        var app = Ok(await Alloc.ApproveAsync(approver, Company.Id, req.Id));
        var un = Ok(await Alloc.RequestUnallocationAsync(Admin.Id, Company.Id, app.Id, 20m, "q-l1 retry matrix", "q-alloc-unreq-0001"));
        var all = await Task.WhenAll(Enumerable.Range(0, 10).Select(i => Alloc.ApproveUnallocationAsync(i % 2 == 0 ? approver : approver2, Company.Id, un.Id)));
        string[] named = ["allocation_exceeds_open_amount", "allocation_already_answered", "allocation_unallocation_exceeds_remaining", "idempotency_race"];
        Assert.All(all, r => Assert.True(r.IsOk || named.Contains(r.Code), $"{r.Status} {r.Code}"));
        Assert.Equal(1, all.Count(r => r.IsOk && !r.Value!.Replayed));
        Assert.True(Ok(await Alloc.ApproveUnallocationAsync(approver, Company.Id, un.Id)).Replayed);
        Assert.Equal(1L, await Rows($"{AR.Kind} = 4"));
        Assert.Equal(40m, await ActiveSumForTarget(inv.Id));
        Assert.Equal(0L, await Journals());
    }
}
