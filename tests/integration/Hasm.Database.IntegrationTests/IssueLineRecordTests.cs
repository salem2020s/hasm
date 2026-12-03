using System.Globalization;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CommercialAccounting;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Inventory;
using Hasm.Infrastructure.Ledger;
using Npgsql;
using NpgsqlTypes;
using A = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Account;
using CD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument;
using CL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentLine;
using IR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.IssueLineRecord;
using JL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalLine;
using PE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.DocumentPhysicalEvent;
using PEL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.DocumentPhysicalEventLine;
using SD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockDocument;
using SP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockPosting;

namespace Hasm.Database.IntegrationTests;

/// <summary>A test double of the facts source of the clearing decision (flag-on test compositions only; production has the flag off and no provider).</summary>
public sealed class FixedClearingFacts(IssueClearingFacts facts) : IIssueClearingFactsProvider
{
    public IssueClearingFacts Facts { get; set; } = facts;
    public Task<IssueClearingFacts> ReadAsync(CompanyAuditedWork work, CommercialDocumentView document, CancellationToken ct = default) => Task.FromResult(Facts);
}

/// <summary>
/// Shared fixtures of Phase 3.13 S4d3-5e (company migration 0051: the per-issued-line record and its always-on writer; plan docs/PHASE-3.13-S4D3-5-IMPLEMENTATION-PLAN.md S4d3-5e, owner decisions D-336, D-354, D-363, D-366). The writer runs through the REAL commercial
/// approvals; the guards are exercised by DIRECT SQL as the database owner (nobody can bypass them). Disposable cluster only.
/// </summary>
public abstract class IssueLineRecordTestBase : CommercialSeparateTestBase
{
    protected const string Guard = "P0001", Check = "23514", Unique = "23505", Fk = "23503";
    protected record Row(Guid EventId, int EventLineNo, Guid StockDocumentId, int PostingLineNo, Guid? JournalEntryId, Guid? HolderAccountId, bool ReclassRequired, Guid? MappingVersionId, decimal IssuedCost, decimal ExecutedQuantity);
    protected ChartOfAccountsService Chart = null!;
    protected Guid K, KcAccount, CAccount;
    private int accounts, stocks;

    protected async Task<Guid> AccountId(string code) => await Sql<Guid>($"SELECT {A.Id} FROM {A.Table} WHERE {A.Code} = '{code}'");

    protected async Task PrepareRecords(bool direct = true, bool flag = true, decimal stocked = 10m)
    {
        if (direct) await PrepareDirect(accounting: true, flag: flag, stocked: stocked); else await PrepareSeparate(true, flag, stocked);
        Chart = new ChartOfAccountsService(Resolver, Tx, new AccountUsageGuard(), new FinancialHistoryGuard(), Clock);
        K = (await Acc.GetAsync(Company.Id)).IssueCounterAccountId!.Value;
    }

    protected async Task<Guid> Make(string type, string? code = null)
    {
        code ??= "9" + Interlocked.Increment(ref accounts).ToString("000");
        return Ok(await Chart.CreateAsync(Admin.Id, Company.Id, new AccountInput(code, null, "حساب", "Account " + code, type, null, false, null, null))).Id;
    }

    /// <summary>A new inventory accounting version that sets the commercial counter KC (the flag-on service of the test composition; every other account as in the current version).</summary>
    protected async Task<Guid> SaveVersionWithKc()
    {
        var on = new InventoryAccountingService(Resolver, Tx, Clock, new CommercialClearingOptions(true));
        var cfg = await Acc.GetAsync(Company.Id);
        KcAccount = await Make("asset");
        Ok(await on.SaveAsync(Admin.Id, Company.Id, cfg.Version!.VersionNo, new InventoryAccountingInput(cfg.DefaultInventoryAccountId, cfg.ReceiptCounterAccountId, cfg.IssueCounterAccountId, [], "kc", null, null, null, KcAccount)));
        return KcAccount;
    }

    /// <summary>An approved commercial accounting mapping version (any content: the record only references the version used).</summary>
    protected async Task<Guid> MappingVersion()
    {
        var svc = new CommercialAccountingService(Resolver, Tx, TestRegistry(), Clock);
        var line = new MappingLineInput(CommercialTestType.Name, 1, 0, 2, await Make("revenue"), await Make("asset"), null, null, null, null);
        var d = Ok(await svc.CreateDraftAsync(Admin.Id, Company.Id, new MappingDraftInput("record test", [line])));
        var s = Ok(await svc.SubmitAsync(Admin.Id, Company.Id, d.Id, d.Revision));
        return Ok(await svc.ApproveAsync(Approver.Id, Company.Id, s.Id, s.Revision)).Id;
    }

    protected async Task<List<Row>> Rows()
    {
        await using var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));
        await conn.OpenAsync();
        await using var q = new NpgsqlCommand($"SELECT {IR.EventId}, {IR.EventLineNo}, {IR.StockDocumentId}, {IR.PostingLineNo}, {IR.JournalEntryId}, {IR.HolderAccountId}, {IR.ReclassRequired}, {IR.MappingVersionId}, {IR.IssuedCost}, {IR.ExecutedQuantity} FROM {IR.Table} ORDER BY {IR.RecordedAtUtc}, {IR.StockDocumentId}, {IR.PostingLineNo}", conn);
        await using var r = await q.ExecuteReaderAsync();
        var rows = new List<Row>();
        while (await r.ReadAsync())
            rows.Add(new Row(r.GetGuid(0), r.GetInt32(1), r.GetGuid(2), r.GetInt32(3), r.IsDBNull(4) ? null : r.GetGuid(4), r.IsDBNull(5) ? null : r.GetGuid(5), r.GetBoolean(6), r.IsDBNull(7) ? null : r.GetGuid(7), r.GetDecimal(8), r.GetDecimal(9)));
        return rows;
    }

    protected async Task<IReadOnlyList<IssueLineRecordReader.Line>> Reading(Guid documentId)
    {
        await using var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));
        await conn.OpenAsync();
        return await IssueLineRecordReader.ReadDocumentAsync(conn, null, documentId);
    }

    /// <summary>The (account, debit, credit) lines of a journal, by account id.</summary>
    protected async Task<Dictionary<Guid, (decimal Debit, decimal Credit)>> JournalLines(Guid journal)
    {
        await using var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));
        await conn.OpenAsync();
        await using var q = new NpgsqlCommand($"SELECT {JL.Account}, sum({JL.BaseDebit}), sum({JL.BaseCredit}) FROM {JL.Table} WHERE {JL.Entry} = '{journal}' GROUP BY {JL.Account}", conn);
        await using var r = await q.ExecuteReaderAsync();
        var map = new Dictionary<Guid, (decimal, decimal)>();
        while (await r.ReadAsync()) map[r.GetGuid(0)] = (r.GetDecimal(1), r.GetDecimal(2));
        return map;
    }

    protected async Task<StockPostingView> PostingOf(Guid commercialDocument) =>
        (await Posting.GetAsync(Company.Id, await Sql<Guid>($"SELECT {PE.StockDocumentId} FROM {PE.Table} WHERE {PE.DocumentId} = '{commercialDocument}'")))!;

    /// <summary>An ordinary stock Issue document, created, submitted, approved and POSTED through the public services (no commercial document, no event).</summary>
    protected async Task<StockPostingView> PostedIssue(params (Guid Item, Guid Unit, decimal Qty)[] lines)
    {
        var created = Ok(await StockDocs.CreateAsync(Submitter.Id, Company.Id, new StockDocumentInput((int)StockDocType.Issue, W1, null, Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), $"rec-{Interlocked.Increment(ref stocks)}", null, [.. lines.Select(l => new StockLineInput(l.Item, l.Unit, l.Qty, null))])));
        var submitted = Ok(await StockDocs.SubmitAsync(Submitter.Id, Company.Id, created.Id, created.Revision));
        var approved = Ok(await StockDocs.ApproveAsync(Approver.Id, Company.Id, created.Id, submitted.Revision));
        return Ok(await Posting.PostAsync(Approver.Id, Company.Id, created.Id, approved.Revision, null));
    }

    protected async Task<(bool Ok, string? Code)> TryApprove(CommercialDocumentView d)
    {
        var r = await Approve(d);
        return (r.IsOk, r.Code);
    }

    protected async Task<long> RecordCount() => await Sql<long>($"SELECT count(*) FROM {IR.Table}");
}

/// <summary>
/// The ALWAYS-ON WRITER of the per-issued-line record (S4d3-5e) through the real approvals with the clearing OFF (production behaviour): one row per issued line holding the company counter K, no reclassification, the journal exactly as before; partial deliveries;
/// zero-cost and mixed issues; atomicity with the posting transaction; concurrent approvals; the previous-build simulation (an effect that writes the event but no record fails closed at COMMIT with no residue).
/// </summary>
public class IssueLineRecordWriterTests : IssueLineRecordTestBase
{
    [PostgresFact]
    public async Task A_direct_invoice_records_one_row_per_issued_line_on_the_company_counter_and_the_journal_is_the_one_it_always_was()
    {
        await PrepareRecords();
        var (item2, unit2) = await NewItemAndUnit("DIR2");
        await Stock(item2, W1, 5m, 50m);
        var inv = await Submitted(lines: [(Item, Unit, 4m, W1), (item2, unit2, 1m, W1)]);
        Assert.Equal(0L, await RecordCount());
        Ok(await Approve(inv));

        var posting = await PostingOf(inv.Id);
        var rows = await Rows();
        Assert.Equal(2, rows.Count);
        var eventId = await Sql<Guid>($"SELECT {PE.Id} FROM {PE.Table}");
        var expected = new List<Row> { new(eventId, 1, posting.DocumentId, 1, posting.JournalEntryId, K, false, null, 40m, 4m), new(eventId, 2, posting.DocumentId, 2, posting.JournalEntryId, K, false, null, 10m, 1m) };
        Assert.Equal(expected, [.. rows.OrderBy(r => r.EventLineNo)]);
        Assert.Equal(posting.Lines.OrderBy(l => l.LineNo).Select(l => l.Amount), rows.OrderBy(r => r.PostingLineNo).Select(r => r.IssuedCost));
        // the journal is what it always was: Dr K 50 / Cr the inventory account 50, one entry, nothing else
        var inventoryAccount = (await Acc.GetAsync(Company.Id)).DefaultInventoryAccountId!.Value;
        var lines = await JournalLines(posting.JournalEntryId!.Value);
        Assert.Equal(new Dictionary<Guid, (decimal, decimal)> { [K] = (50m, 0m), [inventoryAccount] = (0m, 50m) }, lines);
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {CompanySchema.JournalEntry.Table}"));
        // the reader: a recorded line reads its own facts; issue_on_company_k
        var reading = await Reading(inv.Id);
        Assert.Equal(2, reading.Count);
        Assert.All(reading, l => Assert.Equal((IssueLineSource.Recorded, true, (Guid?)K, false), (l.Reading.Source, l.Reading.IssueOnCompanyK, l.Reading.HolderAccountId, l.Reading.ReclassRequired)));
        Assert.Equal(50m, await Sql<decimal>($"SELECT sum({IR.IssuedCost}) FROM {IR.Table}"));
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
        await AssertBusinessAuditSound();
    }

    [PostgresFact]
    public async Task Partial_deliveries_each_record_their_own_lines_and_the_separate_invoice_records_nothing_and_is_not_refused()
    {
        await PrepareRecords(direct: false);
        var d1 = await Delivered(2m);
        Ok(await Approve(d1));
        var d2 = await Delivered(3m);
        Ok(await Approve(d2));
        var rows = await Rows();
        Assert.Equal(2, rows.Count);
        Assert.Equal(2, rows.Select(r => r.EventId).Distinct().Count());                                                      // one event per delivery, one row per delivery line
        Assert.Equal([20m, 30m], rows.OrderBy(r => r.IssuedCost).Select(r => r.IssuedCost));
        Assert.All(rows, r => Assert.Equal((K, false, (Guid?)null, 1), (r.HolderAccountId, r.ReclassRequired, r.MappingVersionId, r.PostingLineNo)));
        Assert.Single(await Reading(d1.Id));
        Assert.Single(await Reading(d2.Id));
        // the separate-mode invoice issues nothing: no event, no row, and the approval is not refused by the commit-time constraint
        var inv = await SeparateInvoice(2m);
        Ok(await Approve(inv));
        Assert.Equal(2L, await RecordCount());
        Assert.Empty(await Reading(inv.Id));
    }

    [PostgresFact]
    public async Task A_zero_cost_issue_records_no_journal_and_no_holder_and_a_mixed_issue_records_the_zero_line_on_K()
    {
        await PrepareRecords();
        var (free, freeUnit) = await NewItemAndUnit("FREE");
        await Stock(free, W1, 5m, 0m);
        var onlyFree = await Submitted(lines: [(free, freeUnit, 2m, W1)]);
        Ok(await Approve(onlyFree));
        var posting = await PostingOf(onlyFree.Id);
        Assert.Null(posting.JournalEntryId);
        Assert.Equal((int)StockAccountingState.NotRequired, posting.AccountingState);
        var r = Assert.Single(await Rows());
        Assert.Equal((null, null, false, null, 0m, 2m, 1), (r.JournalEntryId, r.HolderAccountId, r.ReclassRequired, r.MappingVersionId, r.IssuedCost, r.ExecutedQuantity, r.PostingLineNo));
        // a mixed document: a journal exists, so both lines name K, the free line with cost 0
        var mixed = await Submitted(lines: [(Item, Unit, 1m, W1), (free, freeUnit, 1m, W1)]);
        Ok(await Approve(mixed));
        var mixedPosting = await PostingOf(mixed.Id);
        var mixedRows = (await Rows()).Where(x => x.StockDocumentId == mixedPosting.DocumentId).OrderBy(x => x.PostingLineNo).ToList();
        Assert.Equal([(true, 10m), (true, 0m)], mixedRows.Select(x => (x.JournalEntryId == mixedPosting.JournalEntryId && x.HolderAccountId == K, x.IssuedCost)));
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {CompanySchema.JournalEntry.Table}"));
    }

    [PostgresFact]
    public async Task A_line_with_no_row_is_read_as_issue_on_company_K_and_a_pure_reader_answers_the_same()
    {
        await PrepareRecords(direct: true, flag: false);
        var legacy = Assert.Single(await ApproveWithoutRecords());
        Assert.Equal(0L, await RecordCount());
        var line = Assert.Single(await Reading(legacy));
        Assert.Null(line.Row);
        Assert.Equal((IssueLineSource.IssuedBeforeRecord, true, false, null), (line.Reading.Source, line.Reading.IssueOnCompanyK, line.Reading.ReclassRequired, line.Reading.HolderAccountId));
        Assert.Equal(line.Reading, IssueLineRecordReader.Resolve(null));
        var row = new IssueLineRecordRow(Guid.NewGuid(), 1, Guid.NewGuid(), 1, Guid.NewGuid(), Guid.NewGuid(), true, Guid.NewGuid(), 5m, 1m);
        Assert.Equal(new IssueLineReading(IssueLineSource.Recorded, true, row.HolderAccountId, row.MappingVersionId), IssueLineRecordReader.Resolve(row));
        Assert.False(IssueLineRecordReader.Resolve(row).IssueOnCompanyK);
    }

    /// <summary>A "line issued before migration 0051": an approved document with an outbound event line and NO record, written by direct SQL on a stock document that has no posting (the completeness check does not judge it).</summary>
    private async Task<List<Guid>> ApproveWithoutRecords()
    {
        var d = Ok(await Docs.CreateAsync(Admin.Id, Company.Id, new CommercialDocumentInput(CommercialTestType.Name, Branch, Party, "jod", Day, 1, null, "legacy-line-1", [new CommercialLineInput(Item, Unit, 2m, W1)])));
        var s = Ok(await Docs.SubmitAsync(Submitter.Id, Company.Id, d.Id, d.Revision));
        var a = Ok(await Approve(s));
        var stock = await Sql<Guid>($"INSERT INTO {SD.Table} ({SD.DocType}, {SD.Status}, {SD.BranchId}, {SD.SourceWarehouseId}, {SD.DocumentDate}, {SD.CreatedBy}, {SD.CreatedAtUtc}, {SD.UpdatedAtUtc}) VALUES (2, 1, '{Branch}', '{W1}', '2026-06-15', '{Admin.Id}', now(), now()) RETURNING {SD.Id}");
        var lineId = await Sql<Guid>($"SELECT {CL.Id} FROM {CL.Table} WHERE {CL.DocumentId} = '{a.Id}'");
        var ev = Guid.NewGuid();
        await Sql($"INSERT INTO {PE.Table} ({PE.Id}, {PE.DocumentId}, {PE.Ordinal}, {PE.Kind}, {PE.Mode}, {PE.EventKey}, {PE.StockDocumentId}, {PE.LineCount}, {PE.CreatedBy}, {PE.CreatedAtUtc}) VALUES ('{ev}', '{a.Id}', 1, 1, 1, 'commdoc:{a.Id:D}:physical:1', '{stock}', 1, '{Admin.Id}', now()); " +
                  $"INSERT INTO {PEL.Table} ({PEL.EventId}, {PEL.LineNo}, {PEL.DocumentLineId}, {PEL.Quantity}) VALUES ('{ev}', 1, '{lineId}', 2)");   // one command = one transaction: the event and its announced line count commit together
        return [a.Id];
    }

    [PostgresFact]
    public async Task A_failure_writing_the_record_leaves_nothing_and_the_same_invoice_then_approves_once()
    {
        await PrepareRecords();
        var inv = await Submitted();
        await Sql(FailFunction + $" CREATE TRIGGER zz_forced_failure BEFORE INSERT ON {IR.Table} FOR EACH ROW EXECUTE FUNCTION zz_forced_failure();");
        var r = await Approve(inv);
        Assert.False(r.IsOk);
        Assert.Equal((ConfigStatus.Conflict, "invariant_violation"), (r.Status, r.Code));
        Assert.Equal(Nothing, await Everything());                                                                              // no stock document, costing, posting, journal, event, line, number or audit event
        Assert.Equal(0L, await RecordCount());
        Assert.Equal(10m, await OnHand());
        Assert.Equal((CommercialStatus.Submitted, (string?)null), ((await Reload(inv.Id)).Status, (await Reload(inv.Id)).OfficialNumber));
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
        await AssertBusinessAuditSound();
        await Sql($"DROP TRIGGER zz_forced_failure ON {IR.Table}; DROP FUNCTION zz_forced_failure();");
        Ok(await Approve(inv));
        Assert.Equal(1L, await RecordCount());
        Assert.Equal(8m, await OnHand());
    }

    [PostgresFact]
    public async Task Twelve_concurrent_approvals_of_one_invoice_write_exactly_one_set_of_rows_and_different_invoices_each_their_own()
    {
        await PrepareRecords(stocked: 100m);
        var one = await Submitted();
        var results = await Task.WhenAll(Enumerable.Range(0, 12).Select(_ => Task.Run(() => Approve(one))));
        Assert.Equal(1, results.Count(x => x.IsOk));
        Assert.Equal(1L, await RecordCount());
        var many = new List<CommercialDocumentView>();
        for (var i = 0; i < 4; i++) many.Add(await Submitted());
        var outcome = await Task.WhenAll(many.Select(d => Task.Run(() => Approve(d))));
        Assert.All(outcome, x => Assert.True(x.IsOk, x.Code));
        var rows = await Rows();
        Assert.Equal(5, rows.Count);
        Assert.Equal(5, rows.Select(r => r.StockDocumentId).Distinct().Count());
        Assert.All(rows, r => Assert.Equal((K, false), (r.HolderAccountId, r.ReclassRequired)));
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
    }

    /// <summary>The effect of the PREVIOUS build (before migration 0051): it executes the stock document and writes the event and its lines, and NO record.</summary>
    private sealed class PreviousBuildEffect(string docType, CommercialStockAuthorityCheck authority, StockDocumentService stockDocuments, StockPostingService posting, TimeProvider clock) : ICommercialPhysicalEffect
    {
        public string DocType => docType;
        public Task PreLockAsync(CompanyAuditedWork work, CommercialDocumentView document, CancellationToken ct = default) => Task.CompletedTask;

        public async Task<PhysicalEffectResult> ApplyAsync(CompanyAuditedWork work, CommercialDocumentView document, Guid approver, CancellationToken ct = default)
        {
            var key = PhysicalEventKey.Of(document.Id, 1);
            var line = document.Lines[0];
            var created = await stockDocuments.CreateInWorkAsync(work, document.SubmittedBy!.Value, new StockDocumentInput((int)StockDocType.Issue, line.WarehouseId, null, document.DocumentDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), key, null, [new StockLineInput(line.ItemId, line.UnitId, line.Quantity, null)]), ct);
            var submitted = await stockDocuments.SubmitInWorkAsync(work, document.SubmittedBy!.Value, created.Id, created.Revision, ct);
            var approved = await stockDocuments.ApproveInWorkAsync(work, approver, created.Id, submitted.Revision, ct);
            var posted = await posting.PostInWorkAsync(work, approver, created.Id, approved.Revision, null, ct);
            var ev = Guid.NewGuid();
            await using (var q = new NpgsqlCommand($"SELECT {CL.Id} FROM {CL.Table} WHERE {CL.DocumentId} = @d", work.Connection, work.Transaction))
            {
                q.Parameters.AddWithValue("d", document.Id);
                var lineId = (Guid)(await q.ExecuteScalarAsync(ct))!;
                await using var ins = new NpgsqlCommand($"INSERT INTO {PE.Table} ({PE.Id}, {PE.DocumentId}, {PE.Ordinal}, {PE.Kind}, {PE.Mode}, {PE.EventKey}, {PE.StockDocumentId}, {PE.CostOperationId}, {PE.LineCount}, {PE.CreatedBy}, {PE.CreatedAtUtc}) VALUES (@id, @d, 1, 1, 1, @k, @sd, @co, 1, @by, @now)", work.Connection, work.Transaction);
                ins.Parameters.AddWithValue("id", ev); ins.Parameters.AddWithValue("d", document.Id); ins.Parameters.AddWithValue("k", key); ins.Parameters.AddWithValue("sd", posted.DocumentId); ins.Parameters.AddWithValue("co", posted.CostOperationId);
                ins.Parameters.AddWithValue("by", approver); ins.Parameters.AddWithValue("now", clock.GetUtcNow());
                await ins.ExecuteNonQueryAsync(ct);
                await using var li = new NpgsqlCommand($"INSERT INTO {PEL.Table} ({PEL.EventId}, {PEL.LineNo}, {PEL.DocumentLineId}, {PEL.Quantity}) VALUES (@e, 1, @l, @q)", work.Connection, work.Transaction);
                li.Parameters.AddWithValue("e", ev); li.Parameters.AddWithValue("l", lineId); li.Parameters.AddWithValue("q", line.Quantity);
                await li.ExecuteNonQueryAsync(ct);
            }
            return PhysicalEffectResult.Ok(key);
        }
    }

    [PostgresFact]
    public async Task The_previous_build_inside_the_schema_gate_cache_window_fails_closed_at_COMMIT_with_no_residue()
    {
        await PrepareRecords();
        ComposeDirect([new PreviousBuildEffect(CommercialTestType.Name, new CommercialStockAuthorityCheck(Rbac), StockDocs, Posting, Clock)]);
        var inv = await Submitted(lines: [(Item, Unit, 2m, W1)]);
        var before = await Everything();
        ConfigResult<CommercialDocumentView>? approval = null;
        var e = await Record.ExceptionAsync(async () => approval = await Approve(inv));
        // the commit-time completeness constraint refuses: the service maps the database error to the stable conflict (or the exception reaches the caller); in both cases the approval did NOT complete and nothing persisted
        Assert.True(e is not null || approval is { IsOk: false }, "the approval must fail closed");
        if (e is null) Assert.Equal((ConfigStatus.Conflict, "invariant_violation"), (approval!.Status, approval.Code));
        Assert.Equal(before, await Everything());
        Assert.Equal(0L, await RecordCount());
        Assert.Equal(10m, await OnHand());
        Assert.Equal(CommercialStatus.Submitted, (await Reload(inv.Id)).Status);
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
        // after the restart (the current build) the same approval can be retried and records its line
        ComposeDirect([Effect]);
        Ok(await Approve(inv));
        Assert.Equal(1L, await RecordCount());
        Assert.Equal(8m, await OnHand());
    }
}

/// <summary>
/// The writer with the clearing ON (a test composition: the facts provider and the flag are supplied by the test, production has neither): the selector decides, the override reaches the posting (S4d3-5b), the rows record H and reclass_required, the deferred consistency
/// check passes for a consistent reclass row, the commercial counter KC joins the pre-lock set, and flag on then off keeps recording.
/// </summary>
public class IssueLineRecordClearingWriterTests : IssueLineRecordTestBase
{
    private FixedClearingFacts Facts = null!;

    private async Task Compose(bool enabled)
    {
        var options = new CommercialClearingOptions(enabled);
        var authority = new CommercialStockAuthorityCheck(Rbac);
        Effect = new CommercialDirectOutboundEffect(CommercialTestType.Name, authority, StockDocs, Posting, Counter, Clock, options, enabled ? Facts : null);
        ComposeDirect([Effect]);
        await Task.CompletedTask;
    }

    private async Task PrepareClearing(bool kc)
    {
        await PrepareRecords();
        CAccount = await Make("expense", "5102");
        if (kc) await SaveVersionWithKc();
        Facts = new FixedClearingFacts(new IssueClearingFacts(ClearingShape.Shape1, CAccount, await MappingVersion()));
        await Compose(true);
    }

    [PostgresFact]
    public async Task Flag_on_with_a_differing_C_and_KC_unset_passes_through_on_K_and_records_a_reclass_required_row_with_the_journal_unchanged()
    {
        await PrepareClearing(kc: false);
        var inv = await Submitted(lines: [(Item, Unit, 3m, W1)]);
        Ok(await Approve(inv));
        var posting = await PostingOf(inv.Id);
        var r = Assert.Single(await Rows());
        Assert.Equal((K, true, (Guid?)Facts.Facts.MappingVersionId, 30m, posting.JournalEntryId), (r.HolderAccountId, r.ReclassRequired, r.MappingVersionId, r.IssuedCost, r.JournalEntryId));
        var inventoryAccount = (await Acc.GetAsync(Company.Id)).DefaultInventoryAccountId!.Value;
        Assert.Equal(new Dictionary<Guid, (decimal, decimal)> { [K] = (30m, 0m), [inventoryAccount] = (0m, 30m) }, await JournalLines(posting.JournalEntryId!.Value));   // the issue journal is untouched
        Assert.False((await Reading(inv.Id)).Single().Reading.IssueOnCompanyK);
        Assert.DoesNotContain("issue_counter_override", await Sql<string>($"SELECT string_agg({CompanySchema.BusinessAudit.Detail}, '|') FROM {CompanySchema.BusinessAudit.Table} WHERE {CompanySchema.BusinessAudit.EventType} = {StockPostingAuditEvents.Posted}"));
    }

    [PostgresFact]
    public async Task Flag_on_with_KC_set_debits_KC_instead_of_K_and_the_row_holds_KC()
    {
        await PrepareClearing(kc: true);
        var inv = await Submitted(lines: [(Item, Unit, 3m, W1)]);
        Ok(await Approve(inv));
        var posting = await PostingOf(inv.Id);
        var r = Assert.Single(await Rows());
        Assert.Equal((KcAccount, true, 30m), (r.HolderAccountId, r.ReclassRequired, r.IssuedCost));
        var inventoryAccount = (await Acc.GetAsync(Company.Id)).DefaultInventoryAccountId!.Value;
        Assert.Equal(new Dictionary<Guid, (decimal, decimal)> { [KcAccount] = (30m, 0m), [inventoryAccount] = (0m, 30m) }, await JournalLines(posting.JournalEntryId!.Value));   // Dr KC / Cr inventory; K is untouched
        Assert.Contains($"issue_counter_override={KcAccount:D} reason=commercial_issue_counter", await Sql<string>($"SELECT string_agg({CompanySchema.BusinessAudit.Detail}, '|') FROM {CompanySchema.BusinessAudit.Table} WHERE {CompanySchema.BusinessAudit.EventType} = {StockPostingAuditEvents.Posted}"));
        Assert.Equal(7m, await OnHand());
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
    }

    [PostgresFact]
    public async Task Flag_on_with_C_equal_to_K_or_no_C_records_issue_on_company_K_and_a_refusal_of_the_selector_refuses_the_whole_approval()
    {
        await PrepareClearing(kc: true);
        Facts.Facts = new IssueClearingFacts(ClearingShape.Shape1, K, null);                                                    // C equals K: no differing C
        var a = await Submitted(lines: [(Item, Unit, 1m, W1)]);
        Ok(await Approve(a));
        var r = Assert.Single(await Rows());
        Assert.Equal((K, false, (Guid?)null), (r.HolderAccountId, r.ReclassRequired, r.MappingVersionId));
        Facts.Facts = new IssueClearingFacts(ClearingShape.Shape2, null, null);                                                 // shape 2 without a differing C
        var b = await Submitted(lines: [(Item, Unit, 1m, W1)]);
        var before = await Everything();
        var refused = await Approve(b);
        Assert.False(refused.IsOk);
        Assert.Equal(CommercialEffectReasons.CogsRevenueTimingUnproven, refused.Code);
        Assert.Equal(before, await Everything());
        Assert.Equal(1L, await RecordCount());
        Assert.Equal(9m, await OnHand());
    }

    [PostgresFact]
    public async Task Flag_on_then_off_later_lines_still_have_rows_on_K_without_reclassification()
    {
        await PrepareClearing(kc: true);
        var first = await Submitted(lines: [(Item, Unit, 1m, W1)]);
        Ok(await Approve(first));
        await Compose(false);                                                                                                    // the flag is switched off again
        var second = await Submitted(lines: [(Item, Unit, 1m, W1)]);
        Ok(await Approve(second));
        var rows = await Rows();
        Assert.Equal([(KcAccount, true), (K, false)], rows.Select(x => (x.HolderAccountId!.Value, x.ReclassRequired)).OrderByDescending(x => x.ReclassRequired));
        Assert.Equal(2L, await RecordCount());
        // with the flag off the issue goes to K even though the version names KC (today's behaviour)
        var posting = await PostingOf(second.Id);
        Assert.True((await JournalLines(posting.JournalEntryId!.Value)).ContainsKey(K));
    }

    [PostgresFact]
    public async Task A_composition_with_the_flag_on_and_no_facts_provider_is_refused_at_construction_and_production_options_stay_false()
    {
        await PrepareClearing(kc: false);
        var authority = new CommercialStockAuthorityCheck(Rbac);
        Assert.Throws<ArgumentException>(() => new CommercialDirectOutboundEffect(CommercialTestType.Name, authority, StockDocs, Posting, Counter, Clock, new CommercialClearingOptions(true), null));
        Assert.Throws<ArgumentException>(() => new CommercialSeparateOutboundEffect(CommercialTestType.Name, authority, StockDocs, Posting, Counter, Clock, new CommercialClearingOptions(true)));
        _ = new CommercialDirectOutboundEffect(CommercialTestType.Name, authority, StockDocs, Posting, Counter, Clock);         // the production shape: no options, no provider
        Assert.False(CommercialClearingOptions.Production.ClearingEnabled);
    }
}
