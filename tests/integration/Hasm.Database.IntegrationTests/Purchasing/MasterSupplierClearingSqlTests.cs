using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Costing;
using Hasm.Infrastructure.Inventory;
using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.Pricing;
using Hasm.Infrastructure.Purchasing;
using Npgsql;
using SIC = Hasm.Infrastructure.CompanyDatabase.CompanySchema.SupplierInvoiceClearing;
using RV = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ReceiptValuation;
using CD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// M-PUR-01/02 LOCAL EVIDENCE (real PostgreSQL, company migrations through 0076 installed by the loader): the SQL facts reader and the transaction-bound register writer against real goods receipts, a real approved separate-mode supplier invoice with its Kind 2 links
/// and a real posted automatic journal entry (fixtures of the existing 0076 case class; the receipt valuation guards are not under test and are switched off there too). No production posting is called; the journal is the test fixture. The writer runs inside a real
/// CompanyAuditedWork: it never commits by itself.
/// </summary>
public abstract class MasterSupplierClearingFixtureBase : PurchaseSkeletonBase
{
    protected override bool RolesRequired => true;
    protected const int Minor = 3;
    protected const short FixtureAuditEvent = 1100;
    protected static string F(decimal v) => v.ToString(System.Globalization.CultureInfo.InvariantCulture);
    private InventoryCostingService Cost = null!;
    private InventoryAccountingService Acc = null!;
    private JournalService Journal = null!;
    private StockPostingService Posting = null!;
    private StockDocumentService StockDocs = null!;
    private CompanyWarehouseService Warehouses = null!;
    protected CompanyAuditedTransactions Atx => new(Resolver, Audit, Clock);
    protected Guid W1, StockApprover, StockSubmitter, Grni, TaxAcc, Ap, Misc;
    private int seq;
    private static readonly string[] StockApproverCodes = [PermissionCatalog.Codes.StockDocsApprove, PermissionCatalog.Codes.StockDocsPost];
    private static readonly string[] StockSubmitCodes = [PermissionCatalog.Codes.StockDocsCreate, PermissionCatalog.Codes.StockDocsSubmit];

    protected sealed record Rc(Guid Doc);
    protected sealed record Fl(Rc R, Guid Inv, Guid Je);

    protected async Task Setup()
    {
        await PrepareSkeleton();
        Ok(await Pricing.SavePolicyAsync(Admin.Id, Company.Id, 0, new PricingPolicyInput(6, Minor, null, (int)MarginAction.Warn, (int)PriceListPrecedence.ScopeThenPriority, (int)DiscountPrecedence.SpecificityThenPriority)));
        Ok(await Tax.AddPolicyAsync(Admin.Id, Company.Id, new Hasm.Infrastructure.Taxes.TaxPolicyInput(Minor, Hasm.Infrastructure.Taxes.TaxRoundingMode.HalfAwayFromZero, Hasm.Infrastructure.Taxes.TaxRoundingLevel.PerLine)));
        var tx = Atx;
        Ok(await Inv.SaveSettingsAsync(Admin.Id, Company.Id, 0, new InventorySettingsInput(2)));
        Cost = new InventoryCostingService(Resolver, tx, Inv, Clock);
        Acc = new InventoryAccountingService(Resolver, tx, Clock);
        Journal = new JournalService(Resolver, tx, Clock);
        Posting = new StockPostingService(Resolver, tx, Cost, Journal, Clock);
        StockDocs = new StockDocumentService(Resolver, tx, Clock);
        Warehouses = new CompanyWarehouseService(Resolver, tx, new WarehouseLimitPolicy(50), Clock);
        var chart = new ChartOfAccountsService(Resolver, tx, new AccountUsageGuard(), new FinancialHistoryGuard(), Clock);
        Guid Make(string code, string type) => Ok(chart.CreateAsync(Admin.Id, Company.Id, new AccountInput(code, null, "حساب", "Account " + code, type, null, false, null, null)).GetAwaiter().GetResult()).Id;
        Ok(await Acc.SaveAsync(Admin.Id, Company.Id, 0, new InventoryAccountingInput(Make("1301", "asset"), Make("2101", "liability"), Make("5101", "expense"), [], null)));
        Grni = Make("2201", "liability"); TaxAcc = Make("1401", "asset"); Ap = Make("2301", "liability"); Misc = Make("5201", "expense");
        W1 = Ok(await Warehouses.CreateAsync(Admin.Id, Company.Id, new WarehouseInput("DW1", Branch, "مستودع", "Warehouse", null, null, null, null, null, null, null, null))).Id;
        StockApprover = (await Member(StockApproverCodes, ScopeKind.Company, null)).User.Id;
        StockSubmitter = (await Member(StockSubmitCodes, ScopeKind.Company, null)).User.Id;
        // the receipt valuation guards (S5) are not under test (same fixture rule as the 0076 case class); the deferred document and link checks stay off so the register row checks alone decide at commit
        await Sql($"ALTER TABLE {CD.Table} DISABLE TRIGGER {CompanySchema.ReceiptValuationDocument.TrCheck}");
        await Sql($"ALTER TABLE {RV.Table} DISABLE TRIGGER USER");
        await Sql($"ALTER TABLE {CD.Table} DISABLE TRIGGER {SIC.TrDeferredDocument}; ALTER TABLE {CompanySchema.DocumentLink.Table} DISABLE TRIGGER {SIC.TrDeferredLink}");
    }

    private async Task<StockDocumentView> StockApprovedDoc(Guid wh, params decimal[] qtys)
    {
        var d = Ok(await StockDocs.CreateAsync(Admin.Id, Company.Id, new StockDocumentInput(1, null, wh, "2026-06-15", "REF-" + ++seq, null, [.. qtys.Select(q => new StockLineInput(Item, Unit, q, null))])));
        var s = Ok(await StockDocs.SubmitAsync(StockSubmitter, Company.Id, d.Id, d.Revision));
        return Ok(await StockDocs.ApproveAsync(StockApprover, Company.Id, s.Id, s.Revision));
    }

    protected async Task<Guid> StockPosted(decimal[] qtys, decimal[] amounts)
    {
        var a = await StockApprovedDoc(W1, qtys);
        return Ok(await Posting.PostAsync(Admin.Id, Company.Id, a.Id, a.Revision, new StockPostInput([.. amounts.Select((x, i) => new StockPostLineInput(i + 1, x))]))).Id;
    }

    protected async Task<Rc> Receipt(params (decimal Qty, decimal Value)[] lines)
    {
        var input = new CommercialDocumentInput(PurchaseDocumentTypes.GoodsReceipt, Branch, Supplier, "jod", Day, 2, null, "gr-" + Guid.NewGuid().ToString("N")[..12], [.. lines.Select(l => new CommercialLineInput(Item, Unit, l.Qty, null, null))]);
        var doc = Ok(await PDocs.CreateAsync(Admin.Id, Company.Id, input));
        var header = Ok(await Purchases.SaveHeaderAsync(Admin.Id, Company.Id, doc.Id, 0, new PurchaseHeaderInput(null, null, "sk")));
        Ok(await Purchases.SetPricesAsync(Admin.Id, Company.Id, doc.Id, header.Header!.Revision, Prices([.. lines.Select((_, i) => (i + 1, 10m, 0m))])));
        var s = Ok(await PDocs.SubmitAsync(Admin.Id, Company.Id, doc.Id, await Rev(doc.Id)));
        var approved = Ok(await PDocs.ApproveAsync(Approver, Company.Id, s.Id, s.Revision));
        var posting = await StockPosted([.. lines.Select(l => l.Qty)], [.. lines.Select(l => Math.Round(l.Value, Minor, MidpointRounding.AwayFromZero))]);
        for (var i = 0; i < lines.Length; i++)
            await Sql($"INSERT INTO {RV.Table} ({RV.DocumentId}, {RV.LineNo}, {RV.Amount}, {RV.Basis}, {RV.MinorUnits}, {RV.EvidenceCount}, {RV.Evidence}, {RV.StockPostingId}, {RV.PostingLineNo}, {RV.ValuationApprover}, {RV.ApprovedAtUtc}, {RV.TxId}, {RV.ContentHash}) " +
                      $"VALUES ('{approved.Id}', {i + 1}, {F(lines[i].Value)}, 2, {Minor}, 1, 'S6 test evidence', '{posting}', {i + 1}, '{Approver}', now(), txid_current(), repeat('0', 64))");
        return new Rc(approved.Id);
    }

    protected async Task<Guid> Invoice(int mode, params (decimal Qty, decimal Price, (Guid Doc, int Line, decimal Qty)[]? Src)[] lines)
    {
        var inputs = lines.Select(l => new CommercialLineInput(Item, Unit, l.Qty, null, l.Src is null ? null : [.. l.Src.Select(s => Src(s.Doc, s.Line, CommercialLinkKind.Invoices, s.Qty))])).ToArray();
        var input = new CommercialDocumentInput(PurchaseDocumentTypes.SupplierInvoice, Branch, Supplier, "jod", Day, mode, null, "si-" + Guid.NewGuid().ToString("N")[..12], inputs);
        var doc = Ok(await PDocs.CreateAsync(Admin.Id, Company.Id, input));
        var header = Ok(await Purchases.SaveHeaderAsync(Admin.Id, Company.Id, doc.Id, 0, new PurchaseHeaderInput("INV-" + Guid.NewGuid().ToString("N")[..8], null, "sk")));
        Ok(await Purchases.SetPricesAsync(Admin.Id, Company.Id, doc.Id, header.Header!.Revision, Prices([.. lines.Select((l, i) => (i + 1, l.Price, 0m))])));
        var s = Ok(await PDocs.SubmitAsync(Admin.Id, Company.Id, doc.Id, await Rev(doc.Id)));
        return Ok(await PDocs.ApproveAsync(Approver, Company.Id, s.Id, s.Revision)).Id;
    }

    private JournalLineInput L(Guid account, decimal amount, bool debit) => new(account, null, "jod", debit ? amount : null, debit ? null : amount, Branch, null, null, null);

    protected async Task<Guid> Je(Guid inv, decimal grni)
    {
        var lines = new List<JournalLineInput> { L(Grni, grni, true), L(Ap, grni, false) };
        var input = new JournalInput(Day, "reclass", Branch, lines, null);
        var id = Ok(await Journal.CreateAutomaticAsync(Admin.Id, Company.Id, new AutomaticJournalInput($"commdoc:{inv:D}:accounting:supplier-invoice", input), false)).Header.Id;
        var poster = (await Member([PermissionCatalog.Codes.JournalView, PermissionCatalog.Codes.JournalPost], ScopeKind.Company, null)).User;
        var d = (await Journal.GetAsync(Company.Id, id))!;
        var submitted = Ok(await Journal.SubmitAsync(Admin.Id, Company.Id, id, d.Header.Revision));
        Assert.Equal(JournalStatus.Posted, Ok(await Journal.PostAsync(poster.Id, Company.Id, id, submitted.Header.Revision, false)).Header.Status);
        return id;
    }

    /// <summary>One receipt line of qty 10 valued 100.000, one invoice line of 10 at 10 (net 100.000), its posted journal (the test fixture of the posting that stays outside this module).</summary>
    protected async Task<Fl> Std()
    {
        var r = await Receipt((10m, 100m));
        var inv = await Invoice(2, (10m, 10m, [(r.Doc, 1, 10m)]));
        return new Fl(r, inv, await Je(inv, 100m));
    }

    protected ClearingRow Row(Fl f, decimal qty = 10m, decimal grni = 100m) => new(f.Inv, 1, ClearingKind.Invoice, f.R.Doc, 1, qty, grni, 0m, null, true, Minor, Grni, f.Je);
    protected static ClearingSnapshot Snap(Fl f, decimal qty = 0m, decimal amount = 0m) => new(f.R.Doc, 1, qty, amount, 10m, 100m);
    protected Task<long> Rows() => Sql<long>($"SELECT count(*) FROM {SIC.Table}");

    /// <summary>One real audited transaction: the writer appends (or refuses), the fixture audit event satisfies the audited-transaction rule, the transaction commits.</summary>
    protected Task<ClearingAppendResult> AppendTx(Fl f, IReadOnlyList<ClearingRow> rows, IReadOnlyList<ClearingSnapshot> snaps, Func<ClearingAppendResult, Task>? after = null) =>
        Atx.ExecuteAsync(Company.Id, async w =>
        {
            var result = new SqlSupplierInvoiceClearingWriter(w).Append(rows, snaps);
            if (after is not null) await after(result);
            await w.AppendAuditAsync(new AuditEventData(FixtureAuditEvent, ActorUserId: Admin.Id, SubjectId: f.Inv, Detail: "fixture"), default);
            return result;
        });
}

public class MasterSupplierClearingSqlTests : MasterSupplierClearingFixtureBase
{
    [PostgresRoleFact]
    public async Task C01_the_reader_derives_the_facts_from_the_register_and_the_receipt_rows_and_omits_unknown_lines()
    {
        await Setup(); var f = await Std();
        await using var conn = await Resolver.OpenAsync(Company.Id, default);
        var reader = new SqlSupplierInvoiceClearingReader(conn);
        var facts = reader.ReadReceiptFacts([(f.R.Doc, 1), (f.R.Doc, 9), (Guid.NewGuid(), 1)]);
        var one = Assert.Single(facts);
        Assert.Equal((f.R.Doc, 1, 10m, 100m, 0m, 0m, 0m, 0m), (one.ReceiptDocumentId, one.LineNo, one.QuantityReceived, one.RetainedValuation, one.QuantityAlreadyCleared, one.AmountAlreadyCleared, one.QuantityReturned, one.ExpectedTax));
        Assert.Equal("jod", one.CurrencyCode.ToLowerInvariant());
        Assert.Null(one.TaxId);
        Assert.False(reader.ExpectedTaxKnown);   // the 0 above is a placeholder: the application refuses until a tax source resolves
        var recognition = Assert.Single(reader.ReadReceiptRecognition([f.R.Doc, f.R.Doc]));
        Assert.Null(recognition.EffectiveDate);   // no sealed receipt-to-journal link: unknown, so the E-5 date rule refuses
        Assert.Equal(ClearingDateRefusal.ReceiptRecognitionUnknown, ClearingDatePolicy.Evaluate(Day2(), new ClearingPeriod(Day2(), Day2(), true), [recognition]).RefusalCode);
    }

    private static DateOnly Day2() => new(2026, 6, 15);

    [PostgresRoleFact]
    public async Task C02_append_writes_the_row_inside_the_callers_transaction_and_the_reader_then_shows_it_cleared()
    {
        await Setup(); var f = await Std();
        var r = await AppendTx(f, [Row(f)], [Snap(f)]);
        Assert.True(r.Appended, r.RefusalCode);
        Assert.Equal(1L, await Rows());
        await using var conn = await Resolver.OpenAsync(Company.Id, default);
        var facts = Assert.Single(new SqlSupplierInvoiceClearingReader(conn).ReadReceiptFacts([(f.R.Doc, 1)]));
        Assert.Equal((10m, 100m), (facts.QuantityAlreadyCleared, facts.AmountAlreadyCleared));
    }

    [PostgresRoleFact]
    public async Task C03_a_replay_or_a_stale_snapshot_is_refused_and_writes_nothing()
    {
        await Setup(); var f = await Std();
        Assert.True((await AppendTx(f, [Row(f)], [Snap(f)])).Appended);
        var replay = await AppendTx(f, [Row(f)], [Snap(f)]);                                  // planned before the first append: the register changed
        Assert.Equal((false, ClearingServiceRefusal.RegisterChangedConcurrently), (replay.Appended, replay.RefusalCode));
        var fresh = await AppendTx(f, [Row(f)], [Snap(f, 10m, 100m)]);                         // re-planned from fresh facts: the cap now refuses
        Assert.Equal((false, ClearingServiceRefusal.CapExceeded), (fresh.Appended, fresh.RefusalCode));
        Assert.Equal(1L, await Rows());
    }

    [PostgresRoleFact]
    public async Task C04_a_database_guard_refusal_is_mapped_rolls_back_to_the_savepoint_and_leaves_the_callers_transaction_usable()
    {
        await Setup(); var f = await Std();
        long countInside = -1;
        var r = await Atx.ExecuteAsync(Company.Id, async w =>
        {
            var result = new SqlSupplierInvoiceClearingWriter(w).Append([Row(f, grni: 99.999m)], [Snap(f)]);
            // the CALLER'S transaction is still usable after the refusal: a statement runs without "current transaction is aborted"
            await using (var q = new NpgsqlCommand($"SELECT count(*) FROM {SIC.Table}", w.Connection, w.Transaction)) countInside = (long)(await q.ExecuteScalarAsync())!;
            await w.AppendAuditAsync(new AuditEventData(FixtureAuditEvent, ActorUserId: Admin.Id, SubjectId: f.Inv, Detail: "fixture"), default);
            return result;
        });
        // the guard refuses a value that differs from the sealed invoice line net; its message is not a contract code, so the adapter reports the generic guard refusal (never row data)
        Assert.Equal((false, "clearing_register_guard_refused"), (r.Appended, r.RefusalCode));
        Assert.Equal(0L, await Rows());
        Assert.Equal(0L, countInside);
    }

    [PostgresRoleFact]
    public async Task C05_nothing_commits_by_itself_a_later_failure_of_the_caller_rolls_the_append_back()
    {
        await Setup(); var f = await Std();
        await Assert.ThrowsAsync<InvalidOperationException>(() => Atx.ExecuteAsync<int>(Company.Id, async w =>
        {
            Assert.True(new SqlSupplierInvoiceClearingWriter(w).Append([Row(f)], [Snap(f)]).Appended);
            await w.AppendAuditAsync(new AuditEventData(FixtureAuditEvent, ActorUserId: Admin.Id, SubjectId: f.Inv, Detail: "fixture"), default);
            throw new InvalidOperationException("caller failure after the append");
        }));
        Assert.Equal(0L, await Rows());
    }

    [PostgresRoleFact]
    public async Task C06_two_concurrent_appends_of_the_same_plan_write_exactly_one_row()
    {
        await Setup(); var f = await Std();
        var results = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => Task.Run(() => AppendTx(f, [Row(f)], [Snap(f)]))));
        Assert.Equal(1, results.Count(x => x.Appended));
        Assert.Equal(ClearingServiceRefusal.RegisterChangedConcurrently, results.Single(x => !x.Appended).RefusalCode);
        Assert.Equal(1L, await Rows());
    }

    [PostgresRoleFact]
    public async Task C07_kind_two_a_descending_order_and_an_unplanned_line_are_refused_before_any_write()
    {
        await Setup(); var f = await Std();
        var kind2 = await AppendTx(f, [Row(f) with { Kind = ClearingKind.UninvoicedReturn }], [Snap(f)]);
        Assert.Equal(ClearingServiceRefusal.KindNotEnabled, kind2.RefusalCode);
        var unplanned = await AppendTx(f, [Row(f)], []);
        Assert.Equal(ClearingServiceRefusal.RegisterChangedConcurrently, unplanned.RefusalCode);
        Assert.Equal(0L, await Rows());
    }
}
