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

/// <summary>
/// The direct-mode OUTBOUND physical effect of a commercial document type (Phase 3.13 slice S3c, docs/PHASE-3.13.md section 6.2 and Q17 / D-206 design (a)): approving the invoice creates ONE physical event
/// (<c>commdoc:&lt;id&gt;:physical:1</c>) that executes ONE stock Issue document through <see cref="StockPostingService"/> in the SAME transaction as the approval. INERT in production: the type of this effect is
/// registered only by a test composition (production registers no <see cref="ICommercialPhysicalEffect"/>).
/// <para>Steps, all inside the caller's approval transaction (the caller holds the branch advisory lock FIRST, then the commercial row lock; this class only adds locks below them): (1) the read-only authority check
/// (<see cref="CommercialStockAuthorityCheck"/>), (2) the pure line mapping with the item types and warehouse branches read in this same transaction, (3) the stock Issue document is CREATED and SUBMITTED as the invoice's
/// submitter and APPROVED as the invoice's approver through the ordinary in-work stock paths (independence, numbering, period gate and audit are those of the public stock methods), (4) executed through
/// <c>PostInWorkAsync</c> (costing key <c>stock_document:&lt;id&gt;</c>), (5) the event and its lines are inserted with the stock document and costing operation ids, (6) the audit event, (7) the counting hook is called ONCE
/// (the only call site, D-215; the registered counter is a no-op). A refusal is returned as a stable code and the caller aborts the whole approval; an exception propagates and aborts it (fail closed).</para>
/// <para>TEAM choices (D-271): one warehouse per document (an Issue document has one source warehouse; several warehouses are refused <c>multiple_warehouses_not_supported</c>, never split into several documents), event line quantities
/// are the commercial line quantities in the line's own unit, the audit detail names the event key and ids but no amount.</para>
/// </summary>
public class CommercialDirectOutboundEffect : ICommercialPhysicalEffect
{
    /// <summary>The counting-hook kind of the single S3 call site (D-215; which kinds count is open item O-4 and the registered counter is a no-op).</summary>
    public const string CountingKind = "commercial_direct_outbound";

    private readonly CommercialStockAuthorityCheck authority;
    private readonly StockDocumentService stockDocuments;
    private readonly StockPostingService posting;
    private readonly IPostedBusinessTransactionCounter counter;
    private readonly TimeProvider clock;
    private readonly ICommercialPhysicalEffectRegistry self;

    private readonly CommercialMode mode;

    public CommercialDirectOutboundEffect(string docType, CommercialStockAuthorityCheck authority, StockDocumentService stockDocuments, StockPostingService posting, IPostedBusinessTransactionCounter counter, TimeProvider clock)
        : this(docType, authority, stockDocuments, posting, counter, clock, CommercialMode.Direct) { }

    /// <summary>The shared body (S3d): <paramref name="mode"/> is the mode of the documents this effect executes; Direct is S3c (an invoice), Separate is S3d (a delivery, see <see cref="CommercialSeparateOutboundEffect"/>).</summary>
    protected CommercialDirectOutboundEffect(string docType, CommercialStockAuthorityCheck authority, StockDocumentService stockDocuments, StockPostingService posting, IPostedBusinessTransactionCounter counter, TimeProvider clock, CommercialMode mode)
    {
        this.mode = mode;
        ArgumentException.ThrowIfNullOrWhiteSpace(docType);
        DocType = docType;
        this.authority = authority ?? throw new ArgumentNullException(nameof(authority));
        this.stockDocuments = stockDocuments ?? throw new ArgumentNullException(nameof(stockDocuments));
        this.posting = posting ?? throw new ArgumentNullException(nameof(posting));
        this.counter = counter ?? throw new ArgumentNullException(nameof(counter));
        this.clock = clock ?? throw new ArgumentNullException(nameof(clock));
        self = new CommercialPhysicalEffectRegistry([this]);
    }

    public string DocType { get; }

    /// <summary>The answer for a document of the type but of the OTHER mode. S3c: no effect (a separate-mode invoice moves nothing). The delivery effect overrides it to refuse (S3d, D-272 (6)).</summary>
    protected virtual PhysicalEffectResult OtherModeResult(CommercialDocumentView document) => PhysicalEffectResult.None;

    /// <summary>
    /// The pre-lock phase (S3h, D-271 (9)): items, the inventory settings row, the warehouses and their branches <c>FOR SHARE</c> (id order), then the EXISTING cost positions of the (warehouse, item) pairs <c>FOR UPDATE</c> in the costing engine's
    /// order (warehouse, item) (a missing position is created by the engine at its first entry), then the inventory and issue counter accounts the posting will validate <c>FOR SHARE</c> (D-312 (1)). Nothing is written. A document of the other mode takes no stock step, so it takes no lock.
    /// </summary>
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
        // the document's own (warehouse, item) pairs, not the cross product (PR 336 review L-4)
        var pairs = document.Lines.Where(l => l.WarehouseId is not null).Select(l => (W: l.WarehouseId!.Value, I: l.ItemId)).Distinct().OrderBy(p => p.W).ThenBy(p => p.I).ToArray();
        await Run($"SELECT 1 FROM {PO.Table} WHERE ({PO.WarehouseId}, {PO.ItemId}) IN (SELECT * FROM unnest(@w::uuid[], @i::uuid[])) ORDER BY {PO.WarehouseId}, {PO.ItemId} FOR UPDATE", ("w", pairs.Select(p => p.W).ToArray()), ("i", pairs.Select(p => p.I).ToArray()));
        // S3h-5 (D-312 (1)): the inventory accounts and the issue counter account of the posting, FOR SHARE in id order, AFTER the positions (the posting's own order: costing first, then the account validation). The set is derived exactly as the posting
        // derives it (item group -> ResolveAsync under the current configuration, then ValidateForPostingAsync locks inventory accounts plus the counter FOR SHARE). A company without a usable configuration locks nothing here: ApplyAsync refuses it with the stable code.
        var groups = await StockPostingService.ItemGroupsAsync(work, itemIds, ct);
        var accounts = new HashSet<Guid>();
        try
        {
            foreach (var g in groups.Values.Distinct())
            {
                var r = await InventoryAccountingService.ResolveAsync(work, g, ct);
                accounts.Add(r.InventoryAccountId);
                if (r.IssueCounterAccountId is { } counter) accounts.Add(counter);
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
        if (document.Mode != mode) return OtherModeResult(document);   // a document of the other mode has no effect here: a separate-mode invoice moves nothing, its event belongs to the delivery (S3d)

        var checkedAuthority = await authority.CheckAsync(work.CompanyId, document, approver, ct);
        if (!checkedAuthority.IsOk) return PhysicalEffectResult.Refused(checkedAuthority.Code!);

        var warehouseBranches = await WarehouseBranchesAsync(work, document, ct);
        var itemTypes = await ItemTypesAsync(work, document, ct);
        var mapped = PhysicalLineMapping.MapOutbound(document, self, warehouseBranches, itemTypes, mode);
        if (mapped.IsRefused) return PhysicalEffectResult.Refused(mapped.Code!);
        var warehouse = mapped.Lines.Select(l => l.WarehouseId).Distinct().ToList();
        if (warehouse.Count != 1) return PhysicalEffectResult.Refused("multiple_warehouses_not_supported");

        var key = PhysicalEventKey.Of(document.Id, 1);
        StockPostingView posted;
        try
        {
            var input = new StockDocumentInput((int)StockDocType.Issue, warehouse[0], null, document.DocumentDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), key, null,
                [.. mapped.Lines.Select(l => new StockLineInput(l.ItemId, l.UnitId, l.Quantity, null))]);
            var submitter = document.SubmittedBy!.Value;
            var created = await stockDocuments.CreateInWorkAsync(work, submitter, input, ct);
            var submitted = await stockDocuments.SubmitInWorkAsync(work, submitter, created.Id, created.Revision, ct);
            var approved = await stockDocuments.ApproveInWorkAsync(work, approver, created.Id, submitted.Revision, ct);
            posted = await posting.PostInWorkAsync(work, approver, created.Id, approved.Revision, null, ct);
            if (posted.Replayed) return PhysicalEffectResult.Refused("physical_effect_inconsistent");   // a document created a moment ago cannot have been executed before
        }
        catch (StockDocumentService.Abort a) { return PhysicalEffectResult.Refused(a.Message); }
        catch (CostingException c) { return PhysicalEffectResult.Refused(c.Code); }
        catch (JournalService.Abort j) { return PhysicalEffectResult.Refused(j.Message); }
        catch (InvalidOperationException e) when (e.Message is "inventory_accounting_not_configured" or "inventory_account_not_configured") { return PhysicalEffectResult.Refused(e.Message); }

        await InsertEventAsync(work, document, approver, key, posted, mapped.Lines, ct);
        await work.AppendAuditAsync(new AuditEventData(CommercialAuditEvents.PhysicalEventRecorded, ActorUserId: approver, SubjectId: document.Id,
            Detail: $"physical event recorded key={key} kind=outbound mode={(mode == CommercialMode.Direct ? "direct" : "separate")} stock_document={posted.DocumentId:D} cost_operation={posted.CostOperationId:D} lines={mapped.Lines.Count}"), ct);
        if (mode == CommercialMode.Direct) await counter.RecordOnceAsync(work, CountingKind, document.Id, ct);   // S3d (separate mode) has NO call site: which of a delivery and its invoice counts is O-4
        return PhysicalEffectResult.Ok(key);
    }

    private static async Task<Dictionary<Guid, Guid>> WarehouseBranchesAsync(CompanyAuditedWork work, CommercialDocumentView document, CancellationToken ct)
    {
        var map = new Dictionary<Guid, Guid>();
        await using var q = new NpgsqlCommand($"SELECT {WH.Id}, {WH.BranchId} FROM {WH.Table} WHERE {WH.Id} = ANY(@ids)", work.Connection, work.Transaction);
        q.Parameters.AddWithValue("ids", document.Lines.Where(l => l.WarehouseId is not null).Select(l => l.WarehouseId!.Value).Distinct().ToArray());
        await using var r = await q.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) map[r.GetGuid(0)] = r.GetGuid(1);
        return map;
    }

    private static async Task<Dictionary<Guid, ItemType>> ItemTypesAsync(CompanyAuditedWork work, CommercialDocumentView document, CancellationToken ct)
    {
        var map = new Dictionary<Guid, ItemType>();
        await using var q = new NpgsqlCommand($"SELECT {IT.Id}, {IT.ItemType} FROM {IT.Table} WHERE {IT.Id} = ANY(@ids)", work.Connection, work.Transaction);
        q.Parameters.AddWithValue("ids", document.Lines.Select(l => l.ItemId).Distinct().ToArray());
        await using var r = await q.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) map[r.GetGuid(0)] = (ItemType)r.GetInt16(1);
        return map;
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
            "VALUES (@id, @d, 1, 1, @mode, @key, @sd, @co, @n, @by, @now)", work.Connection, work.Transaction))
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
