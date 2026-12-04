using System.Globalization;
using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.Costing;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Inventory;
using Hasm.Infrastructure.Ledger;
using Npgsql;
using CL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentLine;
using BR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Branch;
using INVS = Hasm.Infrastructure.CompanyDatabase.CompanySchema.InventorySettings;
using PO = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostPosition;
using IT = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Item;
using PE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.DocumentPhysicalEvent;
using PEL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.DocumentPhysicalEventLine;
using WH = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Warehouse;
using AC = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Account;

namespace Hasm.Infrastructure.Commercial;

/// <summary>The explicit stock valuation of ONE commercial line of a receipt: the amount (in the base currency) the Receipt stock document carries for it. Never derived from a price or a cost by the physical effect itself.</summary>
public sealed record ReceiptLineAmount(int SourceLineNo, decimal Amount);

/// <summary>
/// The mode-neutral source of the per-line receipt valuation (S3e, D-205/Q16, O-2 and O-5 answered). The physical effect takes the receipt amounts ONLY from here and never computes one. A source returns exactly one entry per commercial line it values; the effect refuses
/// (<c>receipt_amount_required</c>) a line without an entry, a line with two entries, an entry for a line the document does not have, and a non-positive amount. PRODUCTION registers NO valuation source and no effect at all (pinned by PhysicalTrackProductionGateTests; <see cref="NoReceiptValuationSource"/> is only an empty source for composition and tests): the test composition supplies
/// explicit amounts as test data, not as a policy.
/// </summary>
public interface IReceiptValuationSource
{
    Task<IReadOnlyList<ReceiptLineAmount>> ReadAsync(CompanyAuditedWork work, CommercialDocumentView document, CancellationToken ct = default);
}

/// <summary>The source that values nothing: every receipt is refused <c>receipt_amount_required</c>.</summary>
public sealed class NoReceiptValuationSource : IReceiptValuationSource
{
    public Task<IReadOnlyList<ReceiptLineAmount>> ReadAsync(CompanyAuditedWork work, CommercialDocumentView document, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<ReceiptLineAmount>>([]);
}

/// <summary>
/// The INBOUND physical effect of a commercial document type (Phase 3.13 slice S3e, docs/PHASE-3.13.md section 6.2): approving a purchase invoice (direct mode) or a goods receipt document (separate mode) creates ONE physical event
/// (<c>commdoc:&lt;id&gt;:physical:1</c>, kind inbound) that executes ONE stock Receipt document through <see cref="StockPostingService"/> in the SAME transaction as the approval, with exactly the authority check, lock order, one-warehouse rule,
/// stock-document steps, atomicity and audit of <see cref="CommercialDirectOutboundEffect"/>. The only difference is the value: each Receipt line carries an amount taken from <see cref="IReceiptValuationSource"/>; a missing, duplicated, unknown or non-positive amount
/// refuses the approval <c>receipt_amount_required</c> BEFORE anything is written. No GRNI or other commercial journal is posted (S4) and the counting hook has no call site (O-4). INERT in production: registered by a test composition only.
/// A document of the other mode is not this effect's: the direct effect leaves it alone (a separate-mode purchase invoice moves nothing), the separate effect refuses it <c>receipt_requires_separate_mode</c>.
/// </summary>
public sealed class CommercialInboundEffect : ICommercialPhysicalEffect
{
    private readonly CommercialStockAuthorityCheck authority;
    private readonly StockDocumentService stockDocuments;
    private readonly StockPostingService posting;
    private readonly IReceiptValuationSource valuation;
    private readonly TimeProvider clock;
    private readonly ICommercialPhysicalEffectRegistry self;
    private readonly CommercialMode mode;

    public CommercialInboundEffect(string docType, CommercialMode mode, CommercialStockAuthorityCheck authority, StockDocumentService stockDocuments, StockPostingService posting, IReceiptValuationSource valuation, TimeProvider clock)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(docType);
        if (!Enum.IsDefined(mode)) throw new ArgumentOutOfRangeException(nameof(mode));
        DocType = docType;
        this.mode = mode;
        this.authority = authority ?? throw new ArgumentNullException(nameof(authority));
        this.stockDocuments = stockDocuments ?? throw new ArgumentNullException(nameof(stockDocuments));
        this.posting = posting ?? throw new ArgumentNullException(nameof(posting));
        this.valuation = valuation ?? throw new ArgumentNullException(nameof(valuation));
        this.clock = clock ?? throw new ArgumentNullException(nameof(clock));
        self = new CommercialPhysicalEffectRegistry([this]);
    }

    public string DocType { get; }

    /// <summary>The pre-lock phase: as the outbound one (items, inventory settings, warehouses, branches FOR SHARE; existing cost positions FOR UPDATE; the inventory accounts and the RECEIPT counter account FOR SHARE). Nothing is written.</summary>
    public async Task PreLockAsync(CompanyAuditedWork work, CommercialDocumentView document, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(work);
        ArgumentNullException.ThrowIfNull(document);
        if (document.DocType != DocType || document.Mode != mode) return;
        var itemIds = document.Lines.Select(l => l.ItemId).Distinct().Order().ToArray();
        var warehouseIds = document.Lines.Where(l => l.WarehouseId is not null).Select(l => l.WarehouseId!.Value).Distinct().Order().ToArray();
        async Task Run(string sql, params (string, object)[] ps)
        {
            await using var q = new NpgsqlCommand(sql, work.Connection, work.Transaction);
            foreach (var (n, v) in ps) q.Parameters.AddWithValue(n, v);
            await using var r = await q.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) { }
        }
        await Run($"SELECT 1 FROM {IT.Table} WHERE {IT.Id} = ANY(@ids) ORDER BY {IT.Id} FOR SHARE", ("ids", itemIds));
        await Run($"SELECT 1 FROM {INVS.Table} FOR SHARE");
        await Run($"SELECT 1 FROM {WH.Table} WHERE {WH.Id} = ANY(@ids) ORDER BY {WH.Id} FOR SHARE", ("ids", warehouseIds));
        await Run($"SELECT 1 FROM {BR.Table} WHERE {BR.Id} IN (SELECT {WH.BranchId} FROM {WH.Table} WHERE {WH.Id} = ANY(@ids)) ORDER BY {BR.Id} FOR SHARE", ("ids", warehouseIds));
        var pairs = document.Lines.Where(l => l.WarehouseId is not null).Select(l => (W: l.WarehouseId!.Value, I: l.ItemId)).Distinct().OrderBy(p => p.W).ThenBy(p => p.I).ToArray();
        await Run($"SELECT 1 FROM {PO.Table} WHERE ({PO.WarehouseId}, {PO.ItemId}) IN (SELECT * FROM unnest(@w::uuid[], @i::uuid[])) ORDER BY {PO.WarehouseId}, {PO.ItemId} FOR UPDATE", ("w", pairs.Select(p => p.W).ToArray()), ("i", pairs.Select(p => p.I).ToArray()));
        var groups = await StockPostingService.ItemGroupsAsync(work, itemIds, ct);
        var accounts = new HashSet<Guid>();
        try
        {
            foreach (var g in groups.Values.Distinct())
            {
                var r = await InventoryAccountingService.ResolveAsync(work, g, ct);
                accounts.Add(r.InventoryAccountId);
                if (r.ReceiptCounterAccountId is { } counter) accounts.Add(counter);
            }
        }
        catch (InvalidOperationException e) when (e.Message is "inventory_accounting_not_configured" or "inventory_account_not_configured") { accounts.Clear(); }
        if (accounts.Count > 0) await Run($"SELECT 1 FROM {AC.Table} WHERE {AC.Id} = ANY(@ids) ORDER BY {AC.Id} FOR SHARE", ("ids", accounts.Order().ToArray()));
    }

    public async Task<PhysicalEffectResult> ApplyAsync(CompanyAuditedWork work, CommercialDocumentView document, Guid approver, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(work);
        ArgumentNullException.ThrowIfNull(document);
        if (document.DocType != DocType) return PhysicalEffectResult.None;
        if (document.Mode != mode) return mode == CommercialMode.Separate ? PhysicalEffectResult.Refused("receipt_requires_separate_mode") : PhysicalEffectResult.None;

        var checkedAuthority = await authority.CheckAsync(work.CompanyId, document, approver, ct);
        if (!checkedAuthority.IsOk) return PhysicalEffectResult.Refused(checkedAuthority.Code!);

        var warehouseBranches = await CommercialDirectOutboundEffect.WarehouseBranchesAsync(work, document, ct);
        var itemTypes = await CommercialDirectOutboundEffect.ItemTypesAsync(work, document, ct);
        var mapped = PhysicalLineMapping.MapInbound(document, self, warehouseBranches, itemTypes, mode);
        if (mapped.IsRefused) return PhysicalEffectResult.Refused(mapped.Code!);
        var warehouse = mapped.Lines.Select(l => l.WarehouseId).Distinct().ToList();
        if (warehouse.Count != 1) return PhysicalEffectResult.Refused("multiple_warehouses_not_supported");

        // the value comes ONLY from the explicit source; nothing is written before every line has exactly one positive amount
        var supplied = await valuation.ReadAsync(work, document, ct) ?? [];
        var byLine = new Dictionary<int, decimal>();
        foreach (var s in supplied)
        {
            if (s is null || !byLine.TryAdd(s.SourceLineNo, s.Amount)) return PhysicalEffectResult.Refused("receipt_amount_required");   // a null or duplicated entry is ambiguous
        }
        var mappedLines = mapped.Lines.Select(l => l.SourceLineNo).ToHashSet();
        if (byLine.Keys.Any(n => !mappedLines.Contains(n))) return PhysicalEffectResult.Refused("receipt_amount_required");   // an entry for a line the document does not have is ambiguous
        foreach (var l in mapped.Lines)
            if (!byLine.TryGetValue(l.SourceLineNo, out var amount) || amount <= 0m) return PhysicalEffectResult.Refused("receipt_amount_required");

        var key = PhysicalEventKey.Of(document.Id, 1);
        StockPostingView posted;
        try
        {
            var input = new StockDocumentInput((int)StockDocType.Receipt, null, warehouse[0], document.DocumentDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), key, null,
                [.. mapped.Lines.Select(l => new StockLineInput(l.ItemId, l.UnitId, l.Quantity, null))]);
            var submitter = document.SubmittedBy!.Value;
            var created = await stockDocuments.CreateInWorkAsync(work, submitter, input, ct);
            var submitted = await stockDocuments.SubmitInWorkAsync(work, submitter, created.Id, created.Revision, ct);
            var approved = await stockDocuments.ApproveInWorkAsync(work, approver, created.Id, submitted.Revision, ct);
            var amounts = new StockPostInput([.. created.Lines.OrderBy(l => l.LineNo).Select((l, i) => new StockPostLineInput(l.LineNo, byLine[mapped.Lines[i].SourceLineNo]))]);
            posted = await posting.PostInWorkAsync(work, approver, created.Id, approved.Revision, amounts, ct);
            if (posted.Replayed) return PhysicalEffectResult.Refused("physical_effect_inconsistent");
        }
        catch (StockDocumentService.Abort a) { return PhysicalEffectResult.Refused(a.Message); }
        catch (CostingException c) { return PhysicalEffectResult.Refused(c.Code); }
        catch (JournalService.Abort j) { return PhysicalEffectResult.Refused(j.Message); }
        catch (InvalidOperationException e) when (e.Message is "inventory_accounting_not_configured" or "inventory_account_not_configured") { return PhysicalEffectResult.Refused(e.Message); }

        await InsertEventAsync(work, document, approver, key, posted, mapped.Lines, ct);
        await work.AppendAuditAsync(new AuditEventData(CommercialAuditEvents.PhysicalEventRecorded, ActorUserId: approver, SubjectId: document.Id,
            Detail: $"physical event recorded key={key} kind=inbound mode={(mode == CommercialMode.Direct ? "direct" : "separate")} stock_document={posted.DocumentId:D} cost_operation={posted.CostOperationId:D} lines={mapped.Lines.Count}"), ct);
        return PhysicalEffectResult.Ok(key);   // no counting-hook call site in S3e (O-4)
    }

    private async Task InsertEventAsync(CompanyAuditedWork work, CommercialDocumentView document, Guid approver, string key, StockPostingView posted, IReadOnlyList<PhysicalIssueLine> lines, CancellationToken ct)
    {
        var lineIds = new Dictionary<int, Guid>();
        await using (var q = new NpgsqlCommand($"SELECT {CL.LineNo}, {CL.Id} FROM {CL.Table} WHERE {CL.DocumentId} = @d", work.Connection, work.Transaction))
        {
            q.Parameters.AddWithValue("d", document.Id);
            await using var r = await q.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) lineIds[r.GetInt32(0)] = r.GetGuid(1);
        }
        var eventId = Guid.NewGuid();
        await using (var ins = new NpgsqlCommand($"INSERT INTO {PE.Table} ({PE.Id}, {PE.DocumentId}, {PE.Ordinal}, {PE.Kind}, {PE.Mode}, {PE.EventKey}, {PE.StockDocumentId}, {PE.CostOperationId}, {PE.LineCount}, {PE.CreatedBy}, {PE.CreatedAtUtc}) " +
            "VALUES (@id, @d, 1, 2, @mode, @key, @sd, @co, @n, @by, @now)", work.Connection, work.Transaction))
        {
            ins.Parameters.AddWithValue("id", eventId); ins.Parameters.AddWithValue("d", document.Id); ins.Parameters.AddWithValue("key", key); ins.Parameters.AddWithValue("mode", (short)mode);
            ins.Parameters.AddWithValue("sd", posted.DocumentId); ins.Parameters.AddWithValue("co", posted.CostOperationId); ins.Parameters.AddWithValue("n", lines.Count);
            ins.Parameters.AddWithValue("by", approver); ins.Parameters.AddWithValue("now", clock.GetUtcNow());
            await ins.ExecuteNonQueryAsync(ct);
        }
        for (var i = 0; i < lines.Count; i++)
        {
            await using var ins = new NpgsqlCommand($"INSERT INTO {PEL.Table} ({PEL.EventId}, {PEL.LineNo}, {PEL.DocumentLineId}, {PEL.Quantity}) VALUES (@e, @n, @l, @q)", work.Connection, work.Transaction);
            ins.Parameters.AddWithValue("e", eventId); ins.Parameters.AddWithValue("n", i + 1); ins.Parameters.AddWithValue("l", lineIds[lines[i].SourceLineNo]); ins.Parameters.AddWithValue("q", lines[i].Quantity);
            await ins.ExecuteNonQueryAsync(ct);
        }
    }
}
