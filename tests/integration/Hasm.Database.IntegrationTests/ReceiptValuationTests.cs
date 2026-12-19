using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Costing;
using Hasm.Infrastructure.Inventory;
using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.Pricing;
using Hasm.Infrastructure.Purchasing;
using Npgsql;
using RV = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ReceiptValuation;
using CD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument;
using CDA = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentApproval;
using CL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentLine;
using PDL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.PurchaseDocumentLine;
using EV = Hasm.Infrastructure.CompanyDatabase.CompanySchema.DocumentPhysicalEvent;
using EVL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.DocumentPhysicalEventLine;
using DL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.DocumentLink;
using ATT = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Attachment;

namespace Hasm.Database.IntegrationTests;

// Phase 3.15 S5 (company migration 0067, owner-authorized 2026-12-11): the receipt valuation record, INERT (no service writes it yet). The helper function zz_ins exists only in the disposable test database: it computes the hash with the
// migration's own hash function and inserts a row, so the tests can offer PostgreSQL both valid and tampered rows exactly as any writer could. The document-side commit-check trigger is disabled in Setup() only because the approval service
// that writes the event and valuation in one transaction is a post-authorization slice; T5 enables it again and proves the real approval refuses a receipt without a valuation.
public class ReceiptValuationTests : PurchaseSkeletonBase
{
    protected override bool RolesRequired => true;
    private CompanyAuditedTransactions Tx2 => new(Resolver, Audit, Clock);
    private InventoryCostingService Cost = null!;
    private InventoryAccountingService Acc = null!;
    private JournalService Journal = null!;
    private StockPostingService Posting = null!;
    private StockDocumentService StockDocs = null!;
    private CompanyWarehouseService Warehouses = null!;
    private Guid W1, W2, StockApprover, StockSubmitter;
    private static readonly string[] StockApproverCodes = [PermissionCatalog.Codes.StockDocsApprove, PermissionCatalog.Codes.StockDocsPost];
    private static readonly string[] StockSubmitCodes = [PermissionCatalog.Codes.StockDocsCreate, PermissionCatalog.Codes.StockDocsSubmit];
    private int seq;
    private const int Minor = 3;
    private static decimal R(decimal v) => Math.Round(v, Minor, MidpointRounding.AwayFromZero);
    private static string F(decimal v) => v.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private async Task Setup(bool pricingMatchesCurrency = true)
    {
        await PrepareSkeleton();
        // P-3: the sealed order line nets are rounded to the company PRICING money decimals; the valuation refuses unless they equal the minor units of the base currency (JOD: 3). The default policy has 2.
        if (pricingMatchesCurrency) Ok(await Pricing.SavePolicyAsync(Admin.Id, Company.Id, 0, new PricingPolicyInput(6, Minor, null, (int)MarginAction.Warn, (int)PriceListPrecedence.ScopeThenPriority, (int)DiscountPrecedence.SpecificityThenPriority)));
        if (pricingMatchesCurrency) Ok(await Tax.AddPolicyAsync(Admin.Id, Company.Id, new Hasm.Infrastructure.Taxes.TaxPolicyInput(Minor, Hasm.Infrastructure.Taxes.TaxRoundingMode.HalfAwayFromZero, Hasm.Infrastructure.Taxes.TaxRoundingLevel.PerLine)));   // the commercial service already refuses a pricing policy and a tax policy with different money decimals (rounding_policy_mismatch)
        var tx = Tx2;
        Ok(await Inv.SaveSettingsAsync(Admin.Id, Company.Id, 0, new InventorySettingsInput(2)));
        Cost = new InventoryCostingService(Resolver, tx, Inv, Clock);
        Acc = new InventoryAccountingService(Resolver, tx, Clock);
        Journal = new JournalService(Resolver, tx, Clock);
        Posting = new StockPostingService(Resolver, tx, Cost, Journal, Clock);
        StockDocs = new StockDocumentService(Resolver, tx, Clock);
        Warehouses = new CompanyWarehouseService(Resolver, tx, new WarehouseLimitPolicy(50), Clock);
        var chart = new ChartOfAccountsService(Resolver, tx, new AccountUsageGuard(), new FinancialHistoryGuard(), Clock);
        AccountView Make(string code, string type) => Ok(chart.CreateAsync(Admin.Id, Company.Id, new AccountInput(code, null, "حساب", "Account " + code, type, null, false, null, null)).GetAwaiter().GetResult());
        Ok(await Acc.SaveAsync(Admin.Id, Company.Id, 0, new InventoryAccountingInput(Make("1301", "asset").Id, Make("2101", "liability").Id, Make("5101", "expense").Id, [], null)));
        W1 = Ok(await Warehouses.CreateAsync(Admin.Id, Company.Id, new WarehouseInput("DW1", Branch, "مستودع", "Warehouse", null, null, null, null, null, null, null, null))).Id;
        W2 = Ok(await Warehouses.CreateAsync(Admin.Id, Company.Id, new WarehouseInput("DW2", Branch, "مستودع", "Warehouse 2", null, null, null, null, null, null, null, null))).Id;
        StockApprover = (await Member(StockApproverCodes, ScopeKind.Company, null)).User.Id;
        StockSubmitter = (await Member(StockSubmitCodes, ScopeKind.Company, null)).User.Id;
        await Sql($"ALTER TABLE {CD.Table} DISABLE TRIGGER {CompanySchema.ReceiptValuationDocument.TrCheck}");
        await Sql(@"CREATE FUNCTION zz_ins(doc uuid, line int, amount numeric, basis smallint, po_doc uuid, po_line int, net numeric, ord numeric, rec numeric, prior numeric, resid boolean, minor smallint, evc int, ev text, posting uuid, pline int, approver uuid, approved timestamptz) RETURNS void LANGUAGE plpgsql AS $$
DECLARE r " + RV.Table + @";
BEGIN
  r := ROW(doc, line, amount, basis, po_doc, po_line, net, ord, rec, prior, resid, minor, evc, ev, posting, pline, approver, approved, txid_current(), repeat('0', 64))::" + RV.Table + @";
  r." + RV.ContentHash + " := " + RV.FnHash + @"(r);
  INSERT INTO " + RV.Table + @" SELECT (r).*;
END $$;");
    }

    private async Task<CommercialDocumentView> PoApproved(decimal qty, decimal price, decimal discount)
    {
        var input = new CommercialDocumentInput(PurchaseDocumentTypes.PurchaseOrder, Branch, Supplier, "jod", Day, 1, null, "po-" + Guid.NewGuid().ToString("N")[..12], [new(Item, Unit, qty, null, null)]);
        var doc = Ok(await PDocs.CreateAsync(Admin.Id, Company.Id, input));
        var header = Ok(await Purchases.SaveHeaderAsync(Admin.Id, Company.Id, doc.Id, 0, new PurchaseHeaderInput(null, null, "sk")));
        Ok(await Purchases.SetPricesAsync(Admin.Id, Company.Id, doc.Id, header.Header!.Revision, Prices((1, price, discount))));
        var s = Ok(await PDocs.SubmitAsync(Admin.Id, Company.Id, doc.Id, await Rev(doc.Id)));
        return Ok(await PDocs.ApproveAsync(Approver, Company.Id, s.Id, s.Revision));
    }

    private async Task<CommercialDocumentView> ReceiptApproved(int mode, Guid? po, params (decimal Qty, Guid? Wh)[] lines)
    {
        var inputs = lines.Select(l => po is null ? new CommercialLineInput(Item, Unit, l.Qty, l.Wh, null) : new CommercialLineInput(Item, Unit, l.Qty, l.Wh, [Src(po.Value, 1, CommercialLinkKind.Fulfils, l.Qty)])).ToArray();
        var input = new CommercialDocumentInput(PurchaseDocumentTypes.GoodsReceipt, Branch, Supplier, "jod", Day, mode, null, "gr-" + Guid.NewGuid().ToString("N")[..12], inputs);
        var doc = Ok(await PDocs.CreateAsync(Admin.Id, Company.Id, input));
        var header = Ok(await Purchases.SaveHeaderAsync(Admin.Id, Company.Id, doc.Id, 0, new PurchaseHeaderInput(null, null, "sk")));
        Ok(await Purchases.SetPricesAsync(Admin.Id, Company.Id, doc.Id, header.Header!.Revision, Prices([.. lines.Select((_, i) => (i + 1, 10m, 0m))])));
        var s = Ok(await PDocs.SubmitAsync(Admin.Id, Company.Id, doc.Id, await Rev(doc.Id)));
        return Ok(await PDocs.ApproveAsync(Approver, Company.Id, s.Id, s.Revision));
    }

    /// <summary>An approved stock receipt document (not yet posted).</summary>
    private async Task<StockDocumentView> StockApprovedDoc(Guid wh, params decimal[] qtys) => await StockApprovedDocOf(Item, Unit, wh, qtys);
    private async Task<StockDocumentView> StockApprovedDocOf(Guid item, Guid unit, Guid wh, params decimal[] qtys)
    {
        var d = Ok(await StockDocs.CreateAsync(Admin.Id, Company.Id, new StockDocumentInput(1, null, wh, "2026-06-15", "REF-" + ++seq, null, [.. qtys.Select(q => new StockLineInput(item, unit, q, null))])));
        var s = Ok(await StockDocs.SubmitAsync(StockSubmitter, Company.Id, d.Id, d.Revision));
        return Ok(await StockDocs.ApproveAsync(StockApprover, Company.Id, s.Id, s.Revision));
    }

    private async Task<(Guid StockDoc, Guid Posting)> StockPosted(Guid wh, decimal[] qtys, decimal[] amounts)
    {
        var a = await StockApprovedDoc(wh, qtys);
        var p = Ok(await Posting.PostAsync(Admin.Id, Company.Id, a.Id, a.Revision, new StockPostInput([.. amounts.Select((x, i) => new StockPostLineInput(i + 1, x))])));
        return (a.Id, p.Id);
    }

    private async Task<Guid> LineId(Guid doc, int lineNo) => await Sql<Guid>($"SELECT {CL.Id} FROM {CL.Table} WHERE {CL.DocumentId} = '{doc}' AND {CL.LineNo} = {lineNo}");

    private readonly Dictionary<Guid, List<string>> pending = [];
    /// <summary>The event rows (event + lines). Registered as PENDING for the receipt (written together with its valuation rows by <see cref="Tx"/>) unless <paramref name="alone"/>, which writes them at once.</summary>
    private async Task<string?> Event(Guid receipt, int ordinal, int kind, int mode, Guid stockDoc, (int ReceiptLine, int EventLine, decimal Qty)[] map, bool alone = false)
    {
        var ev = Guid.NewGuid();
        var stmts = new List<string> { $"INSERT INTO {EV.Table} ({EV.Id}, {EV.DocumentId}, {EV.Ordinal}, {EV.Kind}, {EV.Mode}, {EV.EventKey}, {EV.StockDocumentId}, {EV.CostOperationId}, {EV.LineCount}, {EV.CreatedBy}, {EV.CreatedAtUtc}) VALUES ('{ev}', '{receipt}', {ordinal}, {kind}, {mode}, 'commdoc:{receipt}:physical:{ordinal}', '{stockDoc}', NULL, {map.Length}, '{Admin.Id}', now())" };
        foreach (var m in map) stmts.Add($"INSERT INTO {EVL.Table} ({EVL.EventId}, {EVL.LineNo}, {EVL.DocumentLineId}, {EVL.Quantity}) VALUES ('{ev}', {m.EventLine}, '{await LineId(receipt, m.ReceiptLine)}', {F(m.Qty)})");
        if (alone) return await TxRaw([.. stmts]);
        if (!pending.TryGetValue(receipt, out var l)) pending[receipt] = l = [];
        l.AddRange(stmts);
        return null;
    }
    private Task<string?> Event(Guid receipt, int ordinal, int kind, int mode, Guid stockDoc, params (int ReceiptLine, int EventLine, decimal Qty)[] map) => Event(receipt, ordinal, kind, mode, stockDoc, map, false);

    private string[] WithPending(string[] statements)
    {
        var docs = statements.SelectMany(x => System.Text.RegularExpressions.Regex.Matches(x, @"zz_ins\('([0-9a-f-]{36})'").Select(m => Guid.Parse(m.Groups[1].Value))).Distinct().ToList();
        return [.. docs.Where(pending.ContainsKey).SelectMany(d => pending[d]), .. statements];
    }
    private void Done(string[] statements)
    {
        foreach (var d in statements.SelectMany(x => System.Text.RegularExpressions.Regex.Matches(x, @"zz_ins\('([0-9a-f-]{36})'").Select(m => Guid.Parse(m.Groups[1].Value))).Distinct().ToList()) pending.Remove(d);
    }

    private async Task<(Guid Approver, DateTime At)> ApprovedFacts(Guid doc)
    {
        await using var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));
        await conn.OpenAsync();
        await using var q = new NpgsqlCommand($"SELECT {CDA.ApprovedBy}, {CDA.ApprovedAtUtc} FROM {CD.Table} WHERE {CD.Id} = '{doc}'", conn);
        await using var r = await q.ExecuteReaderAsync();
        await r.ReadAsync();
        return (r.GetGuid(0), r.GetDateTime(1));
    }

    private async Task<string?> Tx(string[] statements, bool immediate = false, System.Data.IsolationLevel level = System.Data.IsolationLevel.ReadCommitted)
    {
        var msg = await TxRaw(WithPending(statements), immediate, level);
        if (msg is null) Done(statements);
        return msg;
    }

    private async Task<string?> TxRaw(string[] statements, bool immediate = false, System.Data.IsolationLevel level = System.Data.IsolationLevel.ReadCommitted)
    {
        await using var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync(level);
        try
        {
            if (immediate) { await using var c0 = new NpgsqlCommand("SET CONSTRAINTS ALL IMMEDIATE", conn, tx); await c0.ExecuteNonQueryAsync(); }
            foreach (var s in statements) { await using var cmd = new NpgsqlCommand(s, conn, tx); await cmd.ExecuteNonQueryAsync(); }
            await tx.CommitAsync();
            return null;
        }
        catch (PostgresException ex) { return ex.MessageText; }
    }

    private string Ins(Guid doc, int line, decimal amount, short basis, Guid? poDoc, int? poLine, decimal? net, decimal? ord, decimal? rec, decimal? prior, bool? resid, Guid posting, int pline, Guid approver, DateTime at, short minor = Minor, int evc = 0, string? ev = null) =>
        $"SELECT zz_ins('{doc}', {line}, {F(amount)}, {basis}::smallint, {(poDoc is null ? "NULL::uuid" : $"'{poDoc}'")}, {(poLine is null ? "NULL::int" : poLine.ToString())}, {(net is null ? "NULL::numeric" : F(net.Value))}, {(ord is null ? "NULL::numeric" : F(ord.Value))}, " +
        $"{(rec is null ? "NULL::numeric" : F(rec.Value))}, {(prior is null ? "NULL::numeric" : F(prior.Value))}, {(resid is null ? "NULL::boolean" : resid.Value.ToString().ToLowerInvariant())}, {minor}::smallint, {evc}, {(ev is null ? "NULL::text" : $"'{ev}'")}, '{posting}', {pline}, '{approver}', '{at:yyyy-MM-dd HH:mm:ss.ffffff}+00'::timestamptz)";

    private async Task<decimal> Net(Guid po) => await Sql<decimal>($"SELECT {PDL.LineNet} FROM {PDL.Table} WHERE {PDL.DocumentId} = '{po}' AND {PDL.LineNo} = 1");

    private async Task<NpgsqlConnection> AsRuntime()
    {
        await new CompanyRuntimeProvisioner(Configured(useRoleAdmin: true), Registry).GrantAsync(Company.Id);
        var credential = (await new FileCompanyCredentialStore(CredentialDirectory).GetAsync(Company.Id))!;
        var cs = new NpgsqlConnectionStringBuilder(Configured().BuildCompanyRuntimeConnectionString(Company.PhysicalDatabaseName, credential.Username, credential.Password)) { Pooling = false };
        var conn = new NpgsqlConnection(cs.ConnectionString);
        await conn.OpenAsync();
        return conn;
    }

    private static async Task<string?> TryRt(NpgsqlConnection conn, params string[] sql)
    {
        await using var tx = await conn.BeginTransactionAsync();
        try { foreach (var s in sql) { await using var cmd = new NpgsqlCommand(s, conn, tx); await cmd.ExecuteNonQueryAsync(); } await tx.CommitAsync(); return null; }
        catch (PostgresException ex) { return ex.MessageText; }
    }


    private async Task<Guid> PoLine(Guid po) => await LineId(po, 1);

    [PostgresRoleFact]
    public async Task T1_multi_line_receipt_against_one_order_line()
    {
        await Setup();
        var vectors = new (decimal Net, decimal K, decimal Q, int Minor)[] { (1000000m, 3m, 7m, 2), (1000000m, 5m, 7m, 2), (1.005m, 1m, 1m, 2), (2.5m, 1m, 1m, 0), (0.125m, 1m, 1m, 2), (63.0063m, 3m, 7m, 3), (9.999999m, 1m, 3m, 3), (123456789.123456m, 7m, 13m, 3) };
        foreach (var (n, k, q, m) in vectors) Assert.Equal(Math.Round(n * k / q, m, MidpointRounding.AwayFromZero), await Sql<decimal>($"SELECT round({F(n)}::numeric * {F(k)}::numeric / {F(q)}::numeric, {m})"));
        // the old behaviour (all links counted): 70 / 0 must be refused
        var po = await PoApproved(7m, 10m, 0m);
        var net = await Net(po.Id);
        var gr = await ReceiptApproved(2, po.Id, (3m, null), (4m, null));
        var (apr, at) = await ApprovedFacts(gr.Id);
        var (sd, p) = await StockPosted(W1, [3m, 4m], [net, 0m]);
        Assert.Null(await Event(gr.Id, 1, 2, 2, sd, (1, 1, 3m), (2, 2, 4m)));
        var old = await Tx([Ins(gr.Id, 1, net, 1, po.Id, 1, net, 7m, 3m, 0m, true, p, 1, apr, at), Ins(gr.Id, 2, 0m, 1, po.Id, 1, net, 7m, 4m, 3m, false, p, 2, apr, at)]);
                Assert.Contains("does not equal the derivation", old);
        // correct values 30 / 40, in line order
        var po2 = await PoApproved(7m, 10m, 0m);
        var gr2 = await ReceiptApproved(2, po2.Id, (3m, null), (4m, null));
        var (apr2, at2) = await ApprovedFacts(gr2.Id);
        var (sd2, p2) = await StockPosted(W1, [3m, 4m], [30m, 40m]);
        Assert.Null(await Event(gr2.Id, 1, 2, 2, sd2, (1, 1, 3m), (2, 2, 4m)));
        var wrongResid = await Tx([Ins(gr2.Id, 1, 30m, 1, po2.Id, 1, net, 7m, 3m, 0m, true, p2, 1, apr2, at2)]);
        Assert.Contains("does not equal the derivation", wrongResid);
        var ok = await Tx([Ins(gr2.Id, 1, 30m, 1, po2.Id, 1, net, 7m, 3m, 0m, false, p2, 1, apr2, at2), Ins(gr2.Id, 2, 40m, 1, po2.Id, 1, net, 7m, 4m, 30m, true, p2, 2, apr2, at2)]);
        Assert.Null(ok);
        // reverse insertion order (line 2 first) is REFUSED by the ascending-line-order rule
        var po3 = await PoApproved(7m, 10m, 0m);
        var gr3 = await ReceiptApproved(2, po3.Id, (3m, null), (4m, null));
        var (apr3, at3) = await ApprovedFacts(gr3.Id);
        var (sd3, p3) = await StockPosted(W1, [3m, 4m], [30m, 40m]);
        Assert.Null(await Event(gr3.Id, 1, 2, 2, sd3, (1, 1, 3m), (2, 2, 4m)));
        var rev = await Tx([Ins(gr3.Id, 2, 40m, 1, po3.Id, 1, net, 7m, 4m, 0m, false, p3, 2, apr3, at3), Ins(gr3.Id, 1, 30m, 1, po3.Id, 1, net, 7m, 3m, 40m, true, p3, 1, apr3, at3)]);
        Assert.Contains("ascending line order", rev);                                                       // P-1: the reverse order is refused (ascending line order is enforced)
        Assert.Equal(70m, await Sql<decimal>($"SELECT sum({RV.Amount}) FROM {RV.Table}"));
    }

    [PostgresRoleFact]
    public async Task T2_warehouse_split_two_events()
    {
        await Setup();
        var po = await PoApproved(7m, 10m, 0m);
        var net = await Net(po.Id);
        var gr = await ReceiptApproved(2, po.Id, (3m, W1), (4m, W2));
        var (apr, at) = await ApprovedFacts(gr.Id);
        var (sa, pa) = await StockPosted(W1, [3m], [30m]);
        var (sb, pb) = await StockPosted(W2, [4m], [40m]);
        Assert.Null(await Event(gr.Id, 1, 2, 2, sa, (1, 1, 3m)));
        Assert.Null(await Event(gr.Id, 2, 2, 2, sb, (2, 1, 4m)));
        var ok = await Tx([Ins(gr.Id, 1, 30m, 1, po.Id, 1, net, 7m, 3m, 0m, false, pa, 1, apr, at), Ins(gr.Id, 2, 40m, 1, po.Id, 1, net, 7m, 4m, 30m, true, pb, 1, apr, at)]);
        Assert.Null(ok);
    }

    [PostgresRoleFact]
    public async Task T3_direct_mode_receipt_with_a_stock_posting_is_covered()
    {
        await Setup();
        var po = await PoApproved(7m, 10m, 0m);
        var gr = await ReceiptApproved(1, po.Id, (2m, null));                       // MODE 1 (direct)
        var (sd, p) = await StockPosted(W1, [2m], [12345m]);
        var ev = await Event(gr.Id, 1, 2, 1, sd, [(1, 1, 2m)], true);
        Assert.Contains("needs exactly one valuation row", ev);                                                         // the event of a receipt without valuation cannot commit
        // a skeleton receipt without any stock effect is outside (the S3 behaviour)
        var skel = await ReceiptApproved(1, po.Id, (1m, null));
        Assert.Equal(CommercialStatus.Approved, (await PDocs.GetAsync(Company.Id, skel.Id))!.Status);
    }

    [PostgresRoleFact]
    public async Task T4_second_event_isolation_and_runtime_role()
    {
        await Setup();
        var po = await PoApproved(7m, 10m, 0m);
        var net = await Net(po.Id);
        var gr = await ReceiptApproved(2, po.Id, (3m, null));
        var (apr, at) = await ApprovedFacts(gr.Id);
        var (sd, p) = await StockPosted(W1, [3m], [30m]);
        Assert.Null(await Event(gr.Id, 1, 2, 2, sd, (1, 1, 3m)));
        var ser = await Tx([Ins(gr.Id, 1, 30m, 1, po.Id, 1, net, 7m, 3m, 0m, false, p, 1, apr, at)], level: System.Data.IsolationLevel.Serializable);
        Assert.Contains("READ COMMITTED", ser);
        await using var rt = await AsRuntime();
        var rtStmt = Ins(gr.Id, 1, 30m, 1, po.Id, 1, net, 7m, 3m, 0m, false, p, 1, apr, at);
        var rtOk = await TryRt(rt, WithPending([rtStmt]));
        Done([rtStmt]);
        Assert.Null(rtOk);
        var upd = await TryRt(rt, $"UPDATE {RV.Table} SET {RV.Basis} = 1");
        var del = await TryRt(rt, $"DELETE FROM {RV.Table}");
        var trunc = await TryRt(rt, $"TRUNCATE {RV.Table}");
        Assert.Contains("permission denied", upd); Assert.Contains("permission denied", del); Assert.Contains("permission denied", trunc);
        var (sd9, p9) = await StockPosted(W1, [3m], [99999m]);
        var second = await Event(gr.Id, 2, 2, 2, sd9, [(1, 1, 3m)], true);
        Assert.Contains("exactly one physical event line", second);
    }

    [PostgresRoleFact]
    public async Task T5_regression_of_round_one()
    {
        await Setup();
        var po = await PoApproved(7m, 10.001m, 10m);
        var net = await Net(po.Id);
        var gr1 = await ReceiptApproved(2, po.Id, (3m, null));
        var (apr, at) = await ApprovedFacts(gr1.Id);
        var a1 = R(net * 3m / 7m);
        var (s1, p1) = await StockPosted(W1, [3m], [a1]);
        Assert.Null(await Event(gr1.Id, 1, 2, 2, s1, (1, 1, 3m)));
        Assert.Contains("does not equal the derivation", await Tx([Ins(gr1.Id, 1, a1, 1, po.Id, 1, 999m, 7m, 3m, 0m, false, p1, 1, apr, at)]));
        Assert.Contains("does not equal the derivation", await Tx([Ins(gr1.Id, 1, R(net), 1, po.Id, 1, net, 7m, 3m, 0m, true, p1, 1, apr, at)]));
        Assert.Contains("does not equal the derivation", await Tx([Ins(gr1.Id, 1, a1 * 5m, 1, po.Id, 1, net, 7m, 3m, 0m, false, p1, 1, apr, at)]));
        Assert.Contains("approver and time", await Tx([Ins(gr1.Id, 1, a1, 1, po.Id, 1, net, 7m, 3m, 0m, false, p1, 1, Guid.NewGuid(), at)]));
        Assert.Contains("minor unit is that of the base currency", await Tx([Ins(gr1.Id, 1, a1, 1, po.Id, 1, net, 7m, 3m, 0m, false, p1, 1, apr, at, 2)]));
        Assert.Null(await Tx([Ins(gr1.Id, 1, a1, 1, po.Id, 1, net, 7m, 3m, 0m, false, p1, 1, apr, at)]));
        Assert.Contains("append-only", await Tx([$"UPDATE {RV.Table} SET {RV.Basis} = 1"])); Assert.Contains("append-only", await Tx([$"DELETE FROM {RV.Table}"])); // the supplier invoice clearing register (0076) references this table, so a plain TRUNCATE is refused by PostgreSQL itself before any trigger ("cannot truncate a table referenced in a foreign key constraint"); CASCADE lets the statement triggers fire, and this table's own trigger (listed first, so it fires first) must refuse with ITS text, not the register's
        Assert.Contains("receipt valuation rows are append-only", await Tx([$"TRUNCATE {RV.Table} CASCADE"]));
        Assert.Contains("cannot truncate a table referenced in a foreign key constraint", await Tx([$"TRUNCATE {RV.Table}"]));   // the plain statement stays refused (by the foreign key, a second line of defence)
        var gr2 = await ReceiptApproved(2, po.Id, (2m, null));
        var (apr2, at2) = await ApprovedFacts(gr2.Id);
        var a2 = R(net * 2m / 7m);
        var (s2, p2) = await StockPosted(W1, [2m], [a2]);
        Assert.Null(await Event(gr2.Id, 1, 2, 2, s2, (1, 1, 2m)));
        Assert.Null(await Tx([Ins(gr2.Id, 1, a2, 1, po.Id, 1, net, 7m, 2m, a1, false, p2, 1, apr2, at2)]));
        var gr3 = await ReceiptApproved(2, po.Id, (2m, null));
        var (apr3, at3) = await ApprovedFacts(gr3.Id);
        var a3 = R(net) - a1 - a2;
        var (s3, p3) = await StockPosted(W1, [2m], [a3]);
        Assert.Null(await Event(gr3.Id, 1, 2, 2, s3, (1, 1, 2m)));
        Assert.Contains("does not equal the derivation", await Tx([Ins(gr3.Id, 1, a3 + 0.001m, 1, po.Id, 1, net, 7m, 2m, a1 + a2, false, p3, 1, apr3, at3)]));
        Assert.Null(await Tx([Ins(gr3.Id, 1, a3, 1, po.Id, 1, net, 7m, 2m, a1 + a2, true, p3, 1, apr3, at3)]));
        Assert.Equal(R(net), await Sql<decimal>($"SELECT sum({RV.Amount}) FROM {RV.Table}"));
        var po2 = await PoApproved(7m, 10.001m, 10m);
        var grx = await ReceiptApproved(2, po2.Id, (3m, null));
        var (aprx, atx) = await ApprovedFacts(grx.Id);
        var (sx, px) = await StockPosted(W1, [3m], [a1 + 1m]);
        Assert.Null(await Event(grx.Id, 1, 2, 2, sx, (1, 1, 3m)));
        Assert.Contains("must equal the stock posting line", await Tx([Ins(grx.Id, 1, a1, 1, po2.Id, 1, net, 7m, 3m, 0m, false, px, 1, aprx, atx)]));
        Assert.Contains("needs exactly one valuation row", await Tx([Ins(grx.Id, 1, a1 + 1m, 1, po2.Id, 1, net, 7m, 3m, 0m, false, px, 1, aprx, atx)], immediate: true));
        var grv = await ReceiptApproved(2, null, (2m, null));
        var (aprv, atv) = await ApprovedFacts(grv.Id);
        var (sv, pv) = await StockPosted(W1, [2m], [55m]);
        Assert.Null(await Event(grv.Id, 1, 2, 2, sv, (1, 1, 2m)));
        Assert.Contains("seals at least one active source attachment", await Tx([Ins(grv.Id, 1, 55m, 2, null, null, null, null, null, null, null, pv, 1, aprv, atv, Minor, 1, "x")]));
        var attId = Guid.NewGuid(); var sha = new string('a', 64);
        await Sql($"INSERT INTO {ATT.Table} ({ATT.Id}, {ATT.SubjectKind}, {ATT.SubjectId}, {ATT.FileName}, {ATT.ContentType}, {ATT.SizeBytes}, {ATT.Sha256}, {ATT.Sensitivity}, {ATT.StorageName}, {ATT.State}, {ATT.Revision}, {ATT.CreatedBy}, {ATT.CreatedAtUtc}, {ATT.UpdatedAtUtc}) VALUES ('{attId}', 'commercial_document', '{grv.Id}', 'f.pdf', 'application/pdf', 10, '{sha}', 1, '{Guid.NewGuid():N}.att', 1, 1, '{Admin.Id}', now(), now())");
        Assert.Null(await Tx([Ins(grv.Id, 1, 55m, 2, null, null, null, null, null, null, null, pv, 1, aprv, atv, Minor, 1, $"{attId}:{sha}")]));
        await Sql($"ALTER TABLE {CD.Table} ENABLE TRIGGER {CompanySchema.ReceiptValuationDocument.TrCheck}");
        var po3 = await PoApproved(7m, 10m, 0m);
        var input = new CommercialDocumentInput(PurchaseDocumentTypes.GoodsReceipt, Branch, Supplier, "jod", Day, 2, null, "gr-" + Guid.NewGuid().ToString("N")[..12], [new(Item, Unit, 1m, null, [Src(po3.Id, 1, CommercialLinkKind.Fulfils, 1m)])]);
        var doc = Ok(await PDocs.CreateAsync(Admin.Id, Company.Id, input));
        var header = Ok(await Purchases.SaveHeaderAsync(Admin.Id, Company.Id, doc.Id, 0, new PurchaseHeaderInput(null, null, "sk")));
        Ok(await Purchases.SetPricesAsync(Admin.Id, Company.Id, doc.Id, header.Header!.Revision, Prices((1, 10m, 0m))));
        var sub = Ok(await PDocs.SubmitAsync(Admin.Id, Company.Id, doc.Id, await Rev(doc.Id)));
        var r = await PDocs.ApproveAsync(Approver, Company.Id, sub.Id, sub.Revision);
        Assert.False(r.IsOk);
        Assert.Equal(CommercialStatus.Submitted, (await PDocs.GetAsync(Company.Id, doc.Id))!.Status);
    }

    [PostgresRoleFact]
    public async Task T7_P3_pricing_money_decimals_different_from_the_base_currency_minor_units_are_refused()
    {
        await Setup(pricingMatchesCurrency: false);                                // default pricing policy: 2 money decimals against the 3 minor units of JOD
        var po = await PoApproved(7m, 10m, 0m);
        var net = await Net(po.Id);
        var gr = await ReceiptApproved(2, po.Id, (7m, null));
        var (apr, at) = await ApprovedFacts(gr.Id);
        var (sd, p) = await StockPosted(W1, [7m], [net]);
        Assert.Null(await Event(gr.Id, 1, 2, 2, sd, (1, 1, 7m)));
        var refused = await Tx([Ins(gr.Id, 1, net, 1, po.Id, 1, net, 7m, 7m, 0m, true, p, 1, apr, at)]);
        Assert.Contains("pricing money decimals", refused);
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {RV.Table}"));
    }

    [PostgresRoleFact]
    public async Task T9_M1_a_receipt_line_of_another_item_than_its_order_line_is_refused()
    {
        await Setup();
        var (item2, unit2) = await NewItemAndUnit("rv2");
        var po = await PoApproved(7m, 10m, 0m);
        var net = await Net(po.Id);
        var input = new CommercialDocumentInput(PurchaseDocumentTypes.GoodsReceipt, Branch, Supplier, "jod", Day, 2, null, "gr-" + Guid.NewGuid().ToString("N")[..12], [new(item2, unit2, 7m, null, null)]);   // the link service refuses a mismatch (link_item_mismatch): the link is written directly below, as any writer with table rights could
        var doc = Ok(await PDocs.CreateAsync(Admin.Id, Company.Id, input));
        var header = Ok(await Purchases.SaveHeaderAsync(Admin.Id, Company.Id, doc.Id, 0, new PurchaseHeaderInput(null, null, "sk")));
        Ok(await Purchases.SetPricesAsync(Admin.Id, Company.Id, doc.Id, header.Header!.Revision, Prices((1, 10m, 0m))));
        var s = Ok(await PDocs.SubmitAsync(Admin.Id, Company.Id, doc.Id, await Rev(doc.Id)));
        var gr = Ok(await PDocs.ApproveAsync(Approver, Company.Id, s.Id, s.Revision));
        var (apr, at) = await ApprovedFacts(gr.Id);
        var link = $"INSERT INTO {DL.Table} ({DL.Id}, {DL.FromDocumentId}, {DL.FromLineId}, {DL.ToDocumentId}, {DL.ToLineId}, {DL.Kind}, {DL.Quantity}, {DL.IdempotencyKey}, {DL.PayloadHash}, {DL.CreatedBy}, {DL.CreatedAtUtc}) " +
            $"VALUES ('{Guid.NewGuid()}', '{po.Id}', '{await LineId(po.Id, 1)}', '{gr.Id}', '{await LineId(gr.Id, 1)}', 1, 7, 'k-{Guid.NewGuid():N}', '{new string('b', 64)}', '{Admin.Id}', now())";
        var linked = await TxRaw([link]);
        Assert.Null(linked);                                                        // the existing link guards (0030, 0045 with a role-less receipt type) accept it: only the valuation guard can refuse
        var sd = await StockApprovedDocOf(item2, unit2, W1, 7m);
        var p = Ok(await Posting.PostAsync(Admin.Id, Company.Id, sd.Id, sd.Revision, new StockPostInput([new StockPostLineInput(1, net)])));
        Assert.Null(await Event(gr.Id, 1, 2, 2, sd.Id, [(1, 1, 7m)]));
        Assert.Contains("same item and unit", await Tx([Ins(gr.Id, 1, net, 1, po.Id, 1, net, 7m, 7m, 0m, true, p.Id, 1, apr, at)]));
    }

    [PostgresRoleFact]
    public async Task T10_basis_2_on_a_linked_line_and_a_snapshot_net_differing_from_the_stored_net_are_refused()
    {
        await Setup();
        var po = await PoApproved(7m, 10m, 0m);
        var net = await Net(po.Id);
        var gr = await ReceiptApproved(2, po.Id, (7m, null));
        var (apr, at) = await ApprovedFacts(gr.Id);
        var (sd, p) = await StockPosted(W1, [7m], [net]);
        Assert.Null(await Event(gr.Id, 1, 2, 2, sd, [(1, 1, 7m)]));
        Assert.Contains("without any order link", await Tx([Ins(gr.Id, 1, net, 2, null, null, null, null, null, null, null, p, 1, apr, at, Minor, 1, "x")]));
        // a stored LineNet that differs from the sealed snapshot (tampered by the owner with the sealing triggers off) is refused
        await Sql($"ALTER TABLE {PDL.Table} DISABLE TRIGGER USER");
        await Sql($"UPDATE {PDL.Table} SET {PDL.LineNet} = {PDL.LineNet} + 1 WHERE {PDL.DocumentId} = '{po.Id}' AND {PDL.LineNo} = 1");
        await Sql($"ALTER TABLE {PDL.Table} ENABLE TRIGGER USER");
        Assert.Contains("pricing money decimals", await Tx([Ins(gr.Id, 1, net + 1m, 1, po.Id, 1, net + 1m, 7m, 7m, 0m, true, p, 1, apr, at)]));
    }

    [PostgresRoleFact]
    public async Task T11_M2_a_later_link_into_a_valued_receipt_line_is_refused()
    {
        await Setup();
        var po = await PoApproved(7m, 10m, 0m);
        var grv = await ReceiptApproved(2, null, (2m, null));                       // no order link: basis 2
        var (aprv, atv) = await ApprovedFacts(grv.Id);
        var (sv, pv) = await StockPosted(W1, [2m], [55m]);
        Assert.Null(await Event(grv.Id, 1, 2, 2, sv, (1, 1, 2m)));
        var attId = Guid.NewGuid(); var sha = new string('a', 64);
        await Sql($"INSERT INTO {ATT.Table} ({ATT.Id}, {ATT.SubjectKind}, {ATT.SubjectId}, {ATT.FileName}, {ATT.ContentType}, {ATT.SizeBytes}, {ATT.Sha256}, {ATT.Sensitivity}, {ATT.StorageName}, {ATT.State}, {ATT.Revision}, {ATT.CreatedBy}, {ATT.CreatedAtUtc}, {ATT.UpdatedAtUtc}) VALUES ('{attId}', 'commercial_document', '{grv.Id}', 'f.pdf', 'application/pdf', 10, '{sha}', 1, '{Guid.NewGuid():N}.att', 1, 1, '{Admin.Id}', now(), now())");
        Assert.Null(await Tx([Ins(grv.Id, 1, 55m, 2, null, null, null, null, null, null, null, pv, 1, aprv, atv, Minor, 1, $"{attId}:{sha}")]));
        var link = $"INSERT INTO {DL.Table} ({DL.Id}, {DL.FromDocumentId}, {DL.FromLineId}, {DL.ToDocumentId}, {DL.ToLineId}, {DL.Kind}, {DL.Quantity}, {DL.IdempotencyKey}, {DL.PayloadHash}, {DL.CreatedBy}, {DL.CreatedAtUtc}) " +
            $"VALUES ('{Guid.NewGuid()}', '{po.Id}', '{await LineId(po.Id, 1)}', '{grv.Id}', '{await LineId(grv.Id, 1)}', 1, 2, 'k-{Guid.NewGuid():N}', '{new string('b', 64)}', '{Admin.Id}', now())";
        Assert.Contains("valued receipt line", await TxRaw([link]));
    }

    [PostgresRoleFact]
    public async Task T6_four_concurrent_receipts_against_one_order_line_with_real_postings_no_deadlock() => await Concurrent(4, 8m, 10m);

    [PostgresRoleFact]
    public async Task T8_sixteen_concurrent_receipts_with_a_rounding_residue_one_residual_no_deadlock() => await Concurrent(16, 16m, 0.1235m);

    private async Task Concurrent(int receipts, decimal orderQty, decimal price)
    {
        await Setup();
        var per = orderQty / receipts;
        var po = await PoApproved(orderQty, price, 0m);
        var net = await Net(po.Id);
        var poLine = await PoLine(po.Id);
        var jobs = new List<(CommercialDocumentView Gr, StockDocumentView Sd, Guid Line, Guid Apr, DateTime At)>();
        for (var i = 0; i < receipts; i++)
        {
            var gr = await ReceiptApproved(2, po.Id, (per, null));
            var (apr, at) = await ApprovedFacts(gr.Id);
            jobs.Add((gr, await StockApprovedDoc(W1, per), await LineId(gr.Id, 1), apr, at));
        }
        var tx = Tx2;
        var results = await Task.WhenAll(jobs.Select(j => Task.Run(async () =>
        {
            return await tx.ExecuteAsync(Company.Id, async work =>
            {
                async Task<object?> Scalar(string sql) { await using var c = new NpgsqlCommand(sql, work.Connection, work.Transaction); return await c.ExecuteScalarAsync(); }
                async Task Exec(string sql) { await using var c = new NpgsqlCommand(sql, work.Connection, work.Transaction); await c.ExecuteNonQueryAsync(); }
                var ids = new[] { poLine, j.Line }.OrderBy(x => x).ToArray();
                await Exec($"SELECT 1 FROM {CL.Table} WHERE {CL.Id} IN ('{ids[0]}', '{ids[1]}') ORDER BY {CL.Id} FOR NO KEY UPDATE");
                var valued = (decimal)(await Scalar($"SELECT COALESCE(sum({RV.QuantityReceived}), 0) FROM {RV.Table} WHERE {RV.PoDocumentId} = '{po.Id}' AND {RV.PoLineNo} = 1"))!;
                var prior = (decimal)(await Scalar($"SELECT COALESCE(sum({RV.Amount}), 0) FROM {RV.Table} WHERE {RV.PoDocumentId} = '{po.Id}' AND {RV.PoLineNo} = 1"))!;
                var resid = valued + per == orderQty;
                var amt = resid ? R(net) - prior : R(net * per / orderQty);
                var view = await Posting.PostInWorkAsync(work, Admin.Id, j.Sd.Id, j.Sd.Revision, new StockPostInput([new StockPostLineInput(1, amt)]));
                var ev = Guid.NewGuid();
                await Exec($"INSERT INTO {EV.Table} ({EV.Id}, {EV.DocumentId}, {EV.Ordinal}, {EV.Kind}, {EV.Mode}, {EV.EventKey}, {EV.StockDocumentId}, {EV.CostOperationId}, {EV.LineCount}, {EV.CreatedBy}, {EV.CreatedAtUtc}) VALUES ('{ev}', '{j.Gr.Id}', 1, 2, 2, 'commdoc:{j.Gr.Id}:physical:1', '{j.Sd.Id}', NULL, 1, '{Admin.Id}', now())");
                await Exec($"INSERT INTO {EVL.Table} ({EVL.EventId}, {EVL.LineNo}, {EVL.DocumentLineId}, {EVL.Quantity}) VALUES ('{ev}', 1, '{j.Line}', {F(per)})");
                await Exec(Ins(j.Gr.Id, 1, amt, 1, po.Id, 1, net, orderQty, per, prior, resid, view.Id, 1, j.Apr, j.At));
                return (amt, resid);
            });
        })));
        Assert.Equal(1, results.Count(r => r.resid));
        Assert.Equal(R(net), results.Sum(r => r.amt));
        Assert.Equal(R(net), await Sql<decimal>($"SELECT sum({RV.Amount}) FROM {RV.Table}"));
        Assert.Equal((long)receipts, await Sql<long>($"SELECT count(*) FROM {RV.Table}"));
    }
}
