using System.Data;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Companies;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Costing;
using Hasm.Infrastructure.Inventory;
using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.Pricing;
using Hasm.Infrastructure.Purchasing;
using Hasm.Infrastructure.SystemDatabase;
using Npgsql;
using SIC = Hasm.Infrastructure.CompanyDatabase.CompanySchema.SupplierInvoiceClearing;
using RV = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ReceiptValuation;
using CD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument;
using CL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentLine;
using PDL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.PurchaseDocumentLine;
using DL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.DocumentLink;
using JE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;
using JL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalLine;

namespace Hasm.Database.IntegrationTests;

public class SupplierInvoiceClearingRegisterCasesTests : PurchaseSkeletonBase
{
    protected override bool RolesRequired => true;
    private const int Minor = 3;
    private static string F(decimal v) => v.ToString(System.Globalization.CultureInfo.InvariantCulture);
    private InventoryCostingService Cost = null!;
    private InventoryAccountingService Acc = null!;
    private JournalService Journal = null!;
    private StockPostingService Posting = null!;
    private StockDocumentService StockDocs = null!;
    private CompanyWarehouseService Warehouses = null!;
    private CompanyAuditedTransactions Atx => new(Resolver, Audit, Clock);
    private Guid W1, StockApprover, StockSubmitter, Grni, TaxAcc, Ap, Misc;
    private int seq;
    private static readonly string[] StockApproverCodes = [PermissionCatalog.Codes.StockDocsApprove, PermissionCatalog.Codes.StockDocsPost];
    private static readonly string[] StockSubmitCodes = [PermissionCatalog.Codes.StockDocsCreate, PermissionCatalog.Codes.StockDocsSubmit];

    // refusal texts of the approved design (the candidate's string literals)
    private const string NeedRow = "every invoice line linked from a goods receipt line needs its clearing row";
    private const string NeedLink = "a clearing row needs its invoice document link";
    private const string NoRows = "invoice_has_no_lines";
    private const string OneTx = "all clearing rows of an invoice are written in one transaction";
    private const string NotOwnJournal = "the journal entry must be the posted automatic base-currency entry of this invoice";
    private const string NoCover = "the journal entry does not cover the clearing register";
    private const string GrniDiffers = "the journal GRNI component differs from the clearing register";
    private const string ValueDiffers = "value_differs_from_receipt_valuation";
    private const string ReturnRecorded = "return_recorded_kind_not_enabled";
    private const string AppendOnly = "supplier_invoice_clearing is append-only";

    private sealed record Rc(Guid Doc);
    private sealed record Fl(Rc R, Guid Inv, Guid Je);

    // ------------------------------------------------------------------------------------------------------------ plumbing

    internal static string CandidateText() => CandidateSql();
    private static string CandidateSql()
    {
        var embedded = MigrationScript.LoadEmbeddedCompany().SingleOrDefault(m => m.Version == 76);   // after authorization the real migration, never the docs file
        if (embedded is not null) return embedded.Sql;
        var env = Environment.GetEnvironmentVariable("HASM_S6_CANDIDATE_SQL");
        if (!string.IsNullOrWhiteSpace(env)) return File.ReadAllText(env);
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var p = Path.Combine(dir.FullName, "docs", "strategy", "mig", "final", "s6", "0076_company_supplier_invoice_clearing_register.sql.candidate");
            if (File.Exists(p)) return File.ReadAllText(p);
        }
        throw new FileNotFoundException("the candidate SQL was not found (set HASM_S6_CANDIDATE_SQL)");
    }

    private static string DoBlock(string sql) { var from = sql.IndexOf("DO $$", StringComparison.Ordinal); return sql[from..(sql.IndexOf("END $$;", from, StringComparison.Ordinal) + "END $$;".Length)]; }
    private async Task<bool> TableExists() => await Sql<long>($"SELECT count(*) FROM pg_class WHERE relname = '{SIC.Table}' AND relkind = 'r'") == 1;

    /// <summary>The message of the PostgreSQL refusal of the statements run in ONE transaction as the owner (null = committed).</summary>
    private async Task<string?> TxMessage(string[] statements, IsolationLevel level = IsolationLevel.ReadCommitted)
    {
        await using var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync(level);
        try
        {
            foreach (var s in statements) { await using var cmd = new NpgsqlCommand(s, conn, tx); await cmd.ExecuteNonQueryAsync(); }
            await tx.CommitAsync();
            return null;
        }
        catch (PostgresException ex) { return ex.MessageText; }
    }

    private static string Flat(Exception e) { var m = new List<string>(); for (var x = e; x is not null; x = x.InnerException!) { m.Add(x is PostgresException p ? p.MessageText : x.Message); if (x.InnerException is null) break; } return string.Join(" | ", m); }
    private static async Task<string?> Attempt(Func<Task> f) { try { await f(); return null; } catch (Exception e) { return Flat(e); } }
    private static void Has(string? actual, string expected) { Assert.NotNull(actual); Assert.Contains(expected, actual, StringComparison.OrdinalIgnoreCase); }
    private static async Task ExecIn(CompanyAuditedWork w, string sql) { await using var cmd = new NpgsqlCommand(sql, w.Connection, w.Transaction); await cmd.ExecuteNonQueryAsync(); }

    private async Task Setup()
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
        // the receipt valuation guards (S5) are not under test: its document check and the user triggers of its table are off; the foreign keys stay
        await Sql($"ALTER TABLE {CD.Table} DISABLE TRIGGER {CompanySchema.ReceiptValuationDocument.TrCheck}");
        await Sql($"ALTER TABLE {RV.Table} DISABLE TRIGGER USER");
        if (!await TableExists()) Assert.Null(await TxMessage([CandidateSql()]));
        await Sql($@"CREATE FUNCTION zz_reg(inv uuid, ln int, rd uuid, rl int, q numeric, g numeric, t numeric, fin boolean, je uuid, ac uuid, k smallint DEFAULT 1, tx bigint DEFAULT NULL, h text DEFAULT NULL) RETURNS void LANGUAGE plpgsql AS $$
DECLARE r {SIC.Table};
BEGIN
  r := ROW(inv, k, ln, rd, rl, q, g, t, NULL, fin, {Minor}::smallint, je, ac, coalesce(tx, txid_current()), repeat('0', 64))::{SIC.Table};
  r.{SIC.ContentHash} := coalesce(h, {SIC.FnHash}(r));
  INSERT INTO {SIC.Table} SELECT (r).*;
END $$;");
        await Disarm();
    }

    private Task Arm() => Sql($"ALTER TABLE {CD.Table} ENABLE TRIGGER {SIC.TrDeferredDocument}; ALTER TABLE {DL.Table} ENABLE TRIGGER {SIC.TrDeferredLink}");
    private Task Disarm() => Sql($"ALTER TABLE {CD.Table} DISABLE TRIGGER {SIC.TrDeferredDocument}; ALTER TABLE {DL.Table} DISABLE TRIGGER {SIC.TrDeferredLink}");
    /// <summary>Statements run as the owner with the named table's USER triggers off (the fixture tampering); the table's triggers are all on again afterwards.</summary>
    private async Task Priv(string table, params string[] sql) => Assert.Null(await TxMessage([$"ALTER TABLE {table} DISABLE TRIGGER USER", .. sql, $"ALTER TABLE {table} ENABLE TRIGGER USER"]));

    private async Task<StockDocumentView> StockApprovedDoc(Guid wh, params decimal[] qtys)
    {
        var d = Ok(await StockDocs.CreateAsync(Admin.Id, Company.Id, new StockDocumentInput(1, null, wh, "2026-06-15", "REF-" + ++seq, null, [.. qtys.Select(q => new StockLineInput(Item, Unit, q, null))])));
        var s = Ok(await StockDocs.SubmitAsync(StockSubmitter, Company.Id, d.Id, d.Revision));
        return Ok(await StockDocs.ApproveAsync(StockApprover, Company.Id, s.Id, s.Revision));
    }
    private async Task<Guid> StockPosted(decimal[] qtys, decimal[] amounts)
    {
        var a = await StockApprovedDoc(W1, qtys);
        return Ok(await Posting.PostAsync(Admin.Id, Company.Id, a.Id, a.Revision, new StockPostInput([.. amounts.Select((x, i) => new StockPostLineInput(i + 1, x))]))).Id;
    }

    /// <summary>An approved SEPARATE-mode goods receipt (one line per entry, no source) with a receipt valuation row per line (basis 2, evidence) whose amount is the given value.</summary>
    private async Task<Rc> Receipt(params (decimal Qty, decimal Value)[] lines)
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

    /// <summary>A supplier invoice, approved (its approval writes the Kind 2 links of the sources). Per line: quantity, unit price and the receipt lines it is fed from.</summary>
    private async Task<Guid> Invoice(int mode, params (decimal Qty, decimal Price, (Guid Doc, int Line, decimal Qty)[]? Src)[] lines)
    {
        await Disarm();
        var inputs = lines.Select(l => new CommercialLineInput(Item, Unit, l.Qty, null, l.Src is null ? null : [.. l.Src.Select(s => Src(s.Doc, s.Line, CommercialLinkKind.Invoices, s.Qty))])).ToArray();
        var input = new CommercialDocumentInput(PurchaseDocumentTypes.SupplierInvoice, Branch, Supplier, "jod", Day, mode, null, "si-" + Guid.NewGuid().ToString("N")[..12], inputs);
        var doc = Ok(await PDocs.CreateAsync(Admin.Id, Company.Id, input));
        var header = Ok(await Purchases.SaveHeaderAsync(Admin.Id, Company.Id, doc.Id, 0, new PurchaseHeaderInput("INV-" + Guid.NewGuid().ToString("N")[..8], null, "sk")));
        Ok(await Purchases.SetPricesAsync(Admin.Id, Company.Id, doc.Id, header.Header!.Revision, Prices([.. lines.Select((l, i) => (i + 1, l.Price, 0m))])));
        var s = Ok(await PDocs.SubmitAsync(Admin.Id, Company.Id, doc.Id, await Rev(doc.Id)));
        return Ok(await PDocs.ApproveAsync(Approver, Company.Id, s.Id, s.Revision)).Id;
    }

    private JournalLineInput L(Guid account, decimal amount, bool debit) => new(account, null, "jod", debit ? amount : null, debit ? null : amount, Branch, null, null, null);
    private async Task PostJournal(Guid id)
    {
        var poster = (await Member([PermissionCatalog.Codes.JournalView, PermissionCatalog.Codes.JournalPost], ScopeKind.Company, null)).User;
        var d = (await Journal.GetAsync(Company.Id, id))!;
        var submitted = Ok(await Journal.SubmitAsync(Admin.Id, Company.Id, id, d.Header.Revision));
        Assert.Equal(JournalStatus.Posted, Ok(await Journal.PostAsync(poster.Id, Company.Id, id, submitted.Header.Revision, false)).Header.Status);
    }
    /// <summary>The journal of an invoice: Dr GRNI, Dr tax (if any), Dr other (if any), Cr supplier control for the sum. Automatic under the key (default: the invoice's supplier-invoice key), posted unless <paramref name="post"/> is false; manual when <paramref name="manual"/>.</summary>
    private async Task<Guid> Je(Guid inv, decimal grni, decimal tax = 0m, decimal extra = 0m, string? key = null, bool post = true, bool manual = false)
    {
        var lines = new List<JournalLineInput> { L(Grni, grni, true) };
        if (tax > 0m) lines.Add(L(TaxAcc, tax, true));
        if (extra > 0m) lines.Add(L(Misc, extra, true));
        lines.Add(L(Ap, grni + tax + extra, false));
        var input = new JournalInput(Day, manual ? "manual" : "reclass", Branch, lines, null);
        var id = manual ? Ok(await Journal.CreateDraftAsync(Admin.Id, Company.Id, input, false)).Header.Id
                        : Ok(await Journal.CreateAutomaticAsync(Admin.Id, Company.Id, new AutomaticJournalInput(key?.Replace("{inv}", inv.ToString("D")) ?? $"commdoc:{inv:D}:accounting:supplier-invoice", input), false)).Header.Id;
        if (post) await PostJournal(id);
        return id;
    }

    /// <summary>One receipt line of qty 10 valued 100.000, one invoice line of 10 at 10 (net 100.000), its journal.</summary>
    private async Task<Fl> Std(decimal tax = 0m, decimal extra = 0m, decimal grni = 100m, string? key = null, bool post = true, bool manual = false, int mode = 2)
    {
        var r = await Receipt((10m, 100m));
        var inv = await Invoice(mode, (10m, 10m, [(r.Doc, 1, 10m)]));
        return new Fl(r, inv, await Je(inv, grni, tax, extra, key, post, manual));
    }
    /// <summary>Receipt lines (3, 30.000) and (4, 40.000); invoice lines of 3 and 4 at 10 fed from them (or, with <paramref name="lateSecond"/>, the second line without a source); journal GRNI 70 (or <paramref name="grni"/>).</summary>
    private async Task<Fl> Two(decimal grni = 70m, bool lateSecond = false)
    {
        var r = await Receipt((3m, 30m), (4m, 40m));
        var inv = await Invoice(2, (3m, 10m, [(r.Doc, 1, 3m)]), (4m, 10m, lateSecond ? null : [(r.Doc, 2, 4m)]));
        return new Fl(r, inv, await Je(inv, grni));
    }

    private string Reg(Guid inv, int ln, Guid rd, int rl, decimal q, decimal g, decimal t, bool fin, Guid je, Guid? acct = null, int kind = 1, string? tx = null, string? hash = null) =>
        $"SELECT zz_reg('{inv}', {ln}, '{rd}', {rl}, {F(q)}, {F(g)}, {F(t)}, {fin.ToString().ToLowerInvariant()}, '{je}', '{acct ?? Grni}', {kind}::smallint, {tx ?? "NULL"}::bigint, {(hash is null ? "NULL::text" : $"'{hash}'")})";
    private string R1(Fl f, decimal tax = 0m) => Reg(f.Inv, 1, f.R.Doc, 1, 10m, 100m, tax, true, f.Je);
    private string RA(Fl f, int n) => n == 1 ? Reg(f.Inv, 1, f.R.Doc, 1, 3m, 30m, 0m, true, f.Je) : Reg(f.Inv, 2, f.R.Doc, 2, 4m, 40m, 0m, true, f.Je);
    private string Bump(Guid inv) => $"UPDATE {CD.Table} SET {CD.Revision} = {CD.Revision} + 1 WHERE {CD.Id} = '{inv}'";
    private string SetC(string trigger, string mode) => $"SET CONSTRAINTS {trigger} {mode}";

    /// <summary>ARMS the register's deferred checks, then runs the rows (and the document write, first by default) in ONE transaction.</summary>
    private async Task<string?> Go(Guid inv, bool bump, params string[] rows) => await GoWith(IsolationLevel.ReadCommitted, [.. (bump ? [Bump(inv)] : Array.Empty<string>()), .. rows]);
    private async Task<string?> GoWith(IsolationLevel level, string[] statements) { await Arm(); return await TxMessage(statements, level); }
    /// <summary>A late link (and statements) in one real transaction of the service layer; the message of a refusal at commit or null.</summary>
    private async Task<string?> LinkTx(Func<CompanyAuditedWork, Task> body) { await Arm(); return await Attempt(() => Atx.ExecuteAsync(Company.Id, body)); }
    private Task<Guid> Link(CompanyAuditedWork w, Guid fromDoc, int fromLine, Guid toDoc, int toLine, CommercialLinkKind kind, decimal qty) =>
        PLinks.CreateInWorkAsync(w, Admin.Id, fromDoc, fromLine, toDoc, toLine, kind, qty, "s6-" + Guid.NewGuid().ToString("N")[..20]);
    private Task<long> Rows() => Sql<long>($"SELECT count(*) FROM {SIC.Table}");

    private async Task Mutate(string function, Func<string, string> edit)
    {
        var def = await Sql<string>($"SELECT pg_get_functiondef('{function}'::regproc)");
        var mutated = edit(def);
        Assert.NotEqual(def, mutated);
        Assert.Null(await TxMessage([mutated]));
    }
    private static Func<string, string> Drop(string message) => def => System.Text.RegularExpressions.Regex.Replace(def, "RAISE EXCEPTION '" + System.Text.RegularExpressions.Regex.Escape(message) + "[^']*'", "NULL");   // the message may be a prefix of the RAISE text

    // ------------------------------------------------------------------------------------------------------------ the 77 revision 5 cases (R5_57 sales-invoice target: not authored, see STATUS.md)

    [PostgresRoleFact]
    public async Task R5_01_happy_path()
    {
        await Setup(); var f = await Std(); Assert.Null(await Go(f.Inv, true, R1(f))); Assert.Equal(1L, await Rows());
    }

    [PostgresRoleFact]
    public async Task R5_02_one_row_of_two()
    {
        await Setup(); var f = await Two(); Has(await Go(f.Inv, true, RA(f, 1)), NeedRow);
    }

    [PostgresRoleFact]
    public async Task R5_03_only_the_second_row()
    {
        await Setup(); var f = await Two(); Has(await Go(f.Inv, true, RA(f, 2)), NeedRow);
    }

    [PostgresRoleFact]
    public async Task R5_04_descending_receipt_line_order()
    {
        await Setup(); var f = await Two(); Has(await Go(f.Inv, false, RA(f, 2), RA(f, 1)), "ascending receipt line order");
    }

    [PostgresRoleFact]
    public async Task R5_05_value_one_minor_unit_off()
    {
        await Setup(); var f = await Std(); Has(await Go(f.Inv, true, Reg(f.Inv, 1, f.R.Doc, 1, 10m, 100.001m, 0m, true, f.Je)), "the cleared value differs from the sealed invoice line net");
    }

    [PostgresRoleFact]
    public async Task R5_06_quantity_differs()
    {
        await Setup(); var f = await Std(); Has(await Go(f.Inv, true, Reg(f.Inv, 1, f.R.Doc, 1, 9m, 100m, 0m, true, f.Je)), "the cleared quantity differs from the invoice line quantity");
    }

    [PostgresRoleFact]
    public async Task R5_07_no_sealed_purchase_row()
    {
        await Setup(); var f = await Std(); await Priv(PDL.Table, $"DELETE FROM {PDL.Table} WHERE {PDL.DocumentId} = '{f.Inv}' AND {PDL.LineNo} = 1"); Has(await Go(f.Inv, true, R1(f)), "the invoice line has no sealed amount");
    }

    [PostgresRoleFact]
    public async Task R5_08_item_differs()
    {
        await Setup(); var f = await Std(); var (item2, _) = await NewItemAndUnit("PU2"); await Priv(CL.Table, $"UPDATE {CL.Table} SET {CL.ItemId} = '{item2}' WHERE {CL.DocumentId} = '{f.Inv}' AND {CL.LineNo} = 1"); Has(await Go(f.Inv, true, R1(f)), "the invoice line and the receipt line must have the same item and unit");
    }

    [PostgresRoleFact]
    public async Task R5_09_no_kind_2_link()
    {
        await Setup(); var f = await Std(); await Priv(DL.Table, $"DELETE FROM {DL.Table} WHERE {DL.ToDocumentId} = '{f.Inv}'"); Has(await Go(f.Inv, true, R1(f)), NeedLink);
    }

    [PostgresRoleFact]
    public async Task R5_10_kind_1_link_instead_of_kind_2()
    {
        await Setup(); var f = await Std(); await Priv(DL.Table, $"UPDATE {DL.Table} SET {DL.Kind} = 1 WHERE {DL.ToDocumentId} = '{f.Inv}'"); Has(await Go(f.Inv, true, R1(f)), NeedLink);
    }

    [PostgresRoleFact]
    public async Task R5_11_journal_with_another_event_key()
    {
        await Setup(); var f = await Std(key: "commdoc:{inv}:accounting:revenue"); Has(await Go(f.Inv, true, R1(f)), NotOwnJournal);
    }

    [PostgresRoleFact]
    public async Task R5_12_journal_with_the_old_key_form()
    {
        await Setup(); var f = await Std(key: "supplier-invoice:{inv}"); Has(await Go(f.Inv, true, R1(f)), NotOwnJournal);
    }

    [PostgresRoleFact]
    public async Task R5_13_journal_with_another_invoice_s_key()
    {
        await Setup(); var f = await Std(key: $"commdoc:{Guid.NewGuid():D}:accounting:supplier-invoice"); Has(await Go(f.Inv, true, R1(f)), NotOwnJournal);
    }

    [PostgresRoleFact]
    public async Task R5_14_manual_journal()
    {
        await Setup(); var f = await Std(manual: true); Has(await Go(f.Inv, true, R1(f)), NotOwnJournal);
    }

    [PostgresRoleFact]
    public async Task R5_15_journal_not_posted()
    {
        await Setup(); var f = await Std(post: false); Has(await Go(f.Inv, true, R1(f)), NotOwnJournal);
    }

    [PostgresRoleFact]
    public async Task R5_16_journal_not_in_base_currency()
    {
        await Setup(); var f = await Std(); await Priv(JE.Table, $"UPDATE {JE.Table} SET {JE.BaseCur} = 'USD' WHERE {JE.Id} = '{f.Je}'"); Has(await Go(f.Inv, true, R1(f)), NotOwnJournal);
    }

    [PostgresRoleFact]
    public async Task R5_17_journal_debit_side_short()
    {
        await Setup(); var f = await Std(tax: 10m); await Priv(JL.Table, $"UPDATE {JL.Table} SET {JL.BaseDebit} = {JL.BaseDebit} - 1 WHERE {JL.Entry} = '{f.Je}' AND {JL.Account} = '{TaxAcc}'"); Has(await Go(f.Inv, true, R1(f, 10m)), NoCover);
    }

    [PostgresRoleFact]
    public async Task R5_18_journal_credit_side_short()
    {
        await Setup(); var f = await Std(tax: 10m); await Priv(JL.Table, $"UPDATE {JL.Table} SET {JL.BaseCredit} = {JL.BaseCredit} - 1 WHERE {JL.Entry} = '{f.Je}' AND {JL.Account} = '{Ap}'"); Has(await Go(f.Inv, true, R1(f, 10m)), NoCover);
    }

    [PostgresRoleFact]
    public async Task R5_19_journal_short_by_one_cent()
    {
        await Setup(); var f = await Std(tax: 10m); await Priv(JL.Table, $"UPDATE {JL.Table} SET {JL.BaseDebit} = {JL.BaseDebit} - 0.01 WHERE {JL.Entry} = '{f.Je}' AND {JL.Account} = '{TaxAcc}'"); await Priv(JL.Table, $"UPDATE {JL.Table} SET {JL.BaseCredit} = {JL.BaseCredit} - 0.01 WHERE {JL.Entry} = '{f.Je}' AND {JL.Account} = '{Ap}'"); Has(await Go(f.Inv, true, R1(f, 10m)), NoCover);
    }

    [PostgresRoleFact]
    public async Task R5_20_journal_larger_than_the_register()
    {
        await Setup(); var f = await Std(extra: 7m); Assert.Null(await Go(f.Inv, true, R1(f)));
    }

    [PostgresRoleFact]
    public async Task R5_21_approved_invoice_without_rows()
    {
        await Setup(); var f = await Std(); Has(await Go(f.Inv, true), NoRows);
    }

    [PostgresRoleFact]
    public async Task R5_22_wrong_txid()
    {
        await Setup(); var f = await Std(); Has(await Go(f.Inv, true, Reg(f.Inv, 1, f.R.Doc, 1, 10m, 100m, 0m, true, f.Je, tx: "txid_current() + 1000000")), "written in the transaction that records it");
    }

    [PostgresRoleFact]
    public async Task R5_23_wrong_residual_flag()
    {
        await Setup(); var f = await Std(); Has(await Go(f.Inv, true, Reg(f.Inv, 1, f.R.Doc, 1, 10m, 100m, 0m, false, f.Je)), "the residual flag differs from the derivation");
    }

    [PostgresRoleFact]
    public async Task R5_24_serializable()
    {
        await Setup(); var f = await Std(); Has(await GoWith(IsolationLevel.Serializable, [Bump(f.Inv), R1(f)]), "requires READ COMMITTED");
    }

    [PostgresRoleFact]
    public async Task R5_25_update_of_a_register_row()
    {
        await Setup(); var f = await Std(); Assert.Null(await Go(f.Inv, true, R1(f))); Has(await TxMessage([$"UPDATE {SIC.Table} SET {SIC.MinorUnits} = {SIC.MinorUnits}"]), AppendOnly);
    }

    [PostgresRoleFact]
    public async Task R5_26_delete_of_a_register_row()
    {
        await Setup(); var f = await Std(); Assert.Null(await Go(f.Inv, true, R1(f))); Has(await TxMessage([$"DELETE FROM {SIC.Table}"]), AppendOnly);
    }

    [PostgresRoleFact]
    public async Task R5_27_truncate_of_the_register()
    {
        await Setup(); var f = await Std(); Assert.Null(await Go(f.Inv, true, R1(f))); Has(await TxMessage([$"TRUNCATE {SIC.Table}"]), AppendOnly);
    }

    [PostgresRoleFact]
    public async Task R5_28_cancel_with_rows_refused_by_0030()
    {
        await Setup(); var f = await Std(); Assert.Null(await Go(f.Inv, true, R1(f))); Has(await TxMessage([$"UPDATE {CD.Table} SET {CD.Status} = 5, {CD.Revision} = {CD.Revision} + 1 WHERE {CD.Id} = '{f.Inv}'"]), "cannot leave the approved status");
    }

    [PostgresRoleFact]
    public async Task R5_29_cancel_with_rows_0030_guard_disabled_refused_by_the_register()
    {
        await Setup(); var f = await Std(); Assert.Null(await Go(f.Inv, true, R1(f))); Has(await TxMessage([$"ALTER TABLE {CD.Table} DISABLE TRIGGER {DL.TrDocGuard}", $"UPDATE {CD.Table} SET {CD.Status} = 5, {CD.Revision} = {CD.Revision} + 1 WHERE {CD.Id} = '{f.Inv}'"]), "clearing rows exist for a supplier invoice that is not approved");   // ASSUME: no other guard of the document table refuses the cancellation first
    }

    [PostgresRoleFact]
    public async Task R5_30_reversal_entry_of_the_register_s_journal()
    {
        await Setup(); var f = await Std();
        var ctl = await Std(); var ctlRev = (await Journal.GetAsync(Company.Id, ctl.Je))!.Header.Revision; Assert.True((await Journal.ReverseAsync(Admin.Id, Company.Id, ctl.Je, ctlRev, new ReversalInput(Day, null))).IsOk);   // control (review M-1): the SAME service reverses an UNREGISTERED automatic journal, so a refusal below is not a general refusal of the service
        Assert.Null(await Go(f.Inv, true, R1(f))); var rev = (await Journal.GetAsync(Company.Id, f.Je))!.Header.Revision; Has(await Attempt(async () => { var r = await Journal.ReverseAsync(Admin.Id, Company.Id, f.Je, rev, new ReversalInput(Day, null)); if (!r.IsOk) throw new InvalidOperationException("service:" + r.Code); }), "service:reversal_invalid");   // the journal service maps the database refusal ("... never reversed" contains "revers") to reversal_invalid and hides the text; the register trigger is the only reversal refusal after the row exists (the same journal is not refused before the row: see R5_01)
    }

    [PostgresRoleFact]
    public async Task R5_31_status_change_of_the_register_s_journal()
    {
        await Setup(); var f = await Std(); Assert.Null(await Go(f.Inv, true, R1(f))); Has(await TxMessage([$"ALTER TABLE {JE.Table} DISABLE TRIGGER USER", $"ALTER TABLE {JE.Table} ENABLE TRIGGER {SIC.TrJournal}", $"UPDATE {JE.Table} SET {JE.Status} = 5 WHERE {JE.Id} = '{f.Je}'"]), "stays posted");
    }

    [PostgresRoleFact]
    public async Task R5_32_m_a_three_linked_lines_with_two_rows()
    {
        await Setup(); var r = await Receipt((1m, 10m), (1m, 10m), (1m, 10m)); var inv = await Invoice(2, (1m, 10m, [(r.Doc, 1, 1m)]), (1m, 10m, [(r.Doc, 2, 1m)]), (1m, 10m, [(r.Doc, 3, 1m)])); var je = await Je(inv, 30m);
        Has(await Go(inv, true, Reg(inv, 1, r.Doc, 1, 1m, 10m, 0m, true, je), Reg(inv, 2, r.Doc, 2, 1m, 10m, 0m, true, je)), NeedRow);
    }

    [PostgresRoleFact]
    public async Task R5_33_m_a_three_linked_lines_with_three_rows()
    {
        await Setup(); var r = await Receipt((1m, 10m), (1m, 10m), (1m, 10m)); var inv = await Invoice(2, (1m, 10m, [(r.Doc, 1, 1m)]), (1m, 10m, [(r.Doc, 2, 1m)]), (1m, 10m, [(r.Doc, 3, 1m)])); var je = await Je(inv, 30m);
        Assert.Null(await Go(inv, true, Reg(inv, 1, r.Doc, 1, 1m, 10m, 0m, true, je), Reg(inv, 2, r.Doc, 2, 1m, 10m, 0m, true, je), Reg(inv, 3, r.Doc, 3, 1m, 10m, 0m, true, je)));
    }

    [PostgresRoleFact]
    public async Task R5_34_m_a_top_up_row_in_a_later_transaction()
    {
        await Setup(); var f = await Two(30m); Assert.Null(await Go(f.Inv, false, RA(f, 1))); Has(await Go(f.Inv, true, RA(f, 2)), OneTx);
    }

    [PostgresRoleFact]
    public async Task R5_35_m_a_invoice_line_fed_from_two_receipt_lines_with_one_row()
    {
        await Setup(); var a = await Receipt((4m, 40m)); var b = await Receipt((6m, 60m)); var inv = await Invoice(2, (10m, 10m, [(a.Doc, 1, 4m), (b.Doc, 1, 6m)])); var je = await Je(inv, 100m);
        Has(await Go(inv, true, Reg(inv, 1, a.Doc, 1, 10m, 100m, 0m, true, je)), "quantity_exceeds_received");
    }

    [PostgresRoleFact]
    public async Task R5_36_m_a_kind_1_link_demands_no_row()
    {
        await Setup(); var f = await Std(); var po = await Approved(PurchaseDocumentTypes.PurchaseOrder, [10m]); var other = await Approved(PurchaseDocumentTypes.GoodsReceipt, [2m]);
        Assert.Null(await Attempt(() => Atx.ExecuteAsync(Company.Id, w => Link(w, po.Id, 1, other.Id, 1, CommercialLinkKind.Fulfils, 1m))));   // a Fulfils link into the VALUED receipt is refused by the S5 guard (a valued receipt line takes no further fulfils link), so the Kind 1 link goes into a second, unvalued receipt
        Assert.Null(await Go(f.Inv, true, R1(f)));
    }

    [PostgresRoleFact]
    public async Task R5_37_m_a_purchase_order_link_demands_no_row()
    {
        await Setup(); var r = await Receipt((10m, 100m)); var po = await Approved(PurchaseDocumentTypes.PurchaseOrder, [10m]);
        var inv = await Invoice(2, (10m, 10m, [(r.Doc, 1, 10m)]), (2m, 10m, [(po.Id, 1, 2m)])); var je = await Je(inv, 100m);
        Assert.Null(await Go(inv, true, Reg(inv, 1, r.Doc, 1, 10m, 100m, 0m, true, je)));
    }

    [PostgresRoleFact]
    public async Task R5_38_m_c_second_journal_entry_under_the_same_key()
    {
        await Setup(); var f = await Std(); var key = $"commdoc:{f.Inv:D}:accounting:supplier-invoice";
        await Attempt(async () => Ok(await Journal.CreateAutomaticAsync(Admin.Id, Company.Id, new AutomaticJournalInput(key, new JournalInput(Day, "reclass", Branch, [L(Grni, 100m, true), L(Ap, 100m, false)], null)), false)));
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {JE.Table} WHERE {JE.SourceKey} = '{key}'"));   // one entry per key (the 0008 unique index), whichever way the service answered
    }

    [PostgresRoleFact]
    public async Task R5_39_l_b_100_005_cleared_as_100_01()
    {
        await Setup(); var r = await Receipt((1m, 100.0005m)); var inv = await Invoice(2, (1m, 100.001m, [(r.Doc, 1, 1m)])); var je = await Je(inv, 100.001m);
        Assert.Null(await Go(inv, true, Reg(inv, 1, r.Doc, 1, 1m, 100.001m, 0m, true, je)));   // 100.0005 rounded half away to 3 minor units (the case of 100.005 at 2 minor units, transposed: the test company is JOD)
    }

    [PostgresRoleFact]
    public async Task R5_40_l_b_100_005_cleared_as_100_00()
    {
        await Setup(); var r = await Receipt((1m, 100.0005m)); var inv = await Invoice(2, (1m, 100.000m, [(r.Doc, 1, 1m)])); var je = await Je(inv, 100m);
        Has(await Go(inv, true, Reg(inv, 1, r.Doc, 1, 1m, 100m, 0m, true, je)), ValueDiffers);
    }

    [PostgresRoleFact]
    public async Task R5_41_l_b_two_invoices_50_00_50_01()
    {
        await Setup(); var r = await Receipt((2m, 100.0005m));
        var i1 = await Invoice(2, (1m, 50.000m, [(r.Doc, 1, 1m)])); var j1 = await Je(i1, 50m); Assert.Null(await Go(i1, true, Reg(i1, 1, r.Doc, 1, 1m, 50m, 0m, false, j1)));
        var i2 = await Invoice(2, (1m, 50.001m, [(r.Doc, 1, 1m)])); var j2 = await Je(i2, 50.001m); Assert.Null(await Go(i2, true, Reg(i2, 1, r.Doc, 1, 1m, 50.001m, 0m, true, j2)));
    }

    [PostgresRoleFact]
    public async Task R5_42_l_b_two_invoices_50_00_50_00()
    {
        await Setup(); var r = await Receipt((2m, 100.0005m));
        var i1 = await Invoice(2, (1m, 50.000m, [(r.Doc, 1, 1m)])); var j1 = await Je(i1, 50m); Assert.Null(await Go(i1, true, Reg(i1, 1, r.Doc, 1, 1m, 50m, 0m, false, j1)));
        var i2 = await Invoice(2, (1m, 50.000m, [(r.Doc, 1, 1m)])); var j2 = await Je(i2, 50m); Has(await Go(i2, true, Reg(i2, 1, r.Doc, 1, 1m, 50m, 0m, true, j2)), ValueDiffers);
    }

    [PostgresRoleFact]
    public async Task R5_43_l_b_check_backstop_with_the_guard_bypassed()
    {
        await Setup(); var f = await Std(); Has(await GoWith(IsolationLevel.ReadCommitted, [$"ALTER TABLE {SIC.Table} DISABLE TRIGGER {SIC.TrGuard}", Reg(f.Inv, 1, f.R.Doc, 1, 10m, 100.0001m, 0m, true, f.Je)]), SIC.CkValues);
    }

    [PostgresRoleFact]
    public async Task R5_44_1_of_3_of_100_00_33_33()
    {
        await Setup(); var r = await Receipt((3m, 100m)); var inv = await Invoice(2, (1m, 33.333m, [(r.Doc, 1, 1m)])); var je = await Je(inv, 33.333m);
        Assert.Null(await Go(inv, true, Reg(inv, 1, r.Doc, 1, 1m, 33.333m, 0m, false, je)));
    }

    [PostgresRoleFact]
    public async Task R5_45_1_of_3_of_100_00_33_34()
    {
        await Setup(); var r = await Receipt((3m, 100m)); var inv = await Invoice(2, (1m, 33.334m, [(r.Doc, 1, 1m)])); var je = await Je(inv, 33.334m);
        Has(await Go(inv, true, Reg(inv, 1, r.Doc, 1, 1m, 33.334m, 0m, false, je)), ValueDiffers);
    }

    [PostgresRoleFact]
    public async Task R5_46_c1_series_3_2_2_of_7_428571_43_285714_29_residual_285714_28()
    {
        await Setup(); var r = await Receipt((7m, 1000000m));
        var i1 = await Invoice(2, (3m, 142857.143m, [(r.Doc, 1, 3m)])); var j1 = await Je(i1, 428571.429m); Assert.Null(await Go(i1, true, Reg(i1, 1, r.Doc, 1, 3m, 428571.429m, 0m, false, j1)));
        var i2 = await Invoice(2, (2m, 142857.143m, [(r.Doc, 1, 2m)])); var j2 = await Je(i2, 285714.286m); Assert.Null(await Go(i2, true, Reg(i2, 1, r.Doc, 1, 2m, 285714.286m, 0m, false, j2)));
        var i3 = await Invoice(2, (2m, 142857.1425m, [(r.Doc, 1, 2m)])); var j3 = await Je(i3, 285714.285m); Assert.Null(await Go(i3, true, Reg(i3, 1, r.Doc, 1, 2m, 285714.285m, 0m, true, j3)));   // 428571.429 + 285714.286 + residual 285714.285 (the case 3+2+2 of 7 at 3 minor units)
    }

    [PostgresRoleFact]
    public async Task R5_47_c1_series_wrong_final_value()
    {
        await Setup(); var r = await Receipt((7m, 1000000m));
        var i1 = await Invoice(2, (3m, 142857.143m, [(r.Doc, 1, 3m)])); var j1 = await Je(i1, 428571.429m); Assert.Null(await Go(i1, true, Reg(i1, 1, r.Doc, 1, 3m, 428571.429m, 0m, false, j1)));
        var i2 = await Invoice(2, (2m, 142857.143m, [(r.Doc, 1, 2m)])); var j2 = await Je(i2, 285714.286m); Assert.Null(await Go(i2, true, Reg(i2, 1, r.Doc, 1, 2m, 285714.286m, 0m, false, j2)));
        var i3 = await Invoice(2, (2m, 142857.143m, [(r.Doc, 1, 2m)])); var j3 = await Je(i3, 285714.286m); Has(await Go(i3, true, Reg(i3, 1, r.Doc, 1, 2m, 285714.286m, 0m, true, j3)), ValueDiffers);
    }

    [PostgresRoleFact]
    public async Task R5_48_cumulative_over_quantity()
    {
        await Setup(); var r = await Receipt((10m, 100m));
        var i1 = await Invoice(2, (6m, 10m, [(r.Doc, 1, 6m)])); var j1 = await Je(i1, 60m); Assert.Null(await Go(i1, true, Reg(i1, 1, r.Doc, 1, 6m, 60m, 0m, false, j1)));
        var i2 = await Invoice(2, (4m, 10m, [(r.Doc, 1, 4m)])); var j2 = await Je(i2, 40m);   // the document services refuse a cumulative over-quantity (over_fulfilment) before the register is reached, so the received quantity is lowered afterwards (fixture tampering, triggers off)
        await Priv(CL.Table, $"UPDATE {CL.Table} SET {CL.Quantity} = 8 WHERE {CL.DocumentId} = '{r.Doc}' AND {CL.LineNo} = 1");
        Has(await Go(i2, true, Reg(i2, 1, r.Doc, 1, 4m, 40m, 0m, true, j2)), "quantity_exceeds_received");
    }

    [PostgresRoleFact]
    public async Task R5_49_non_separate_mode_invoice()
    {
        await Setup(); var f = await Std(mode: 1); Has(await Go(f.Inv, true, R1(f)), "a clearing row needs an approved separate-mode supplier invoice");
    }

    [PostgresRoleFact]
    public async Task R5_50_m_d_late_kind_2_link()
    {
        await Setup(); var f = await Two(30m, true); Assert.Null(await Go(f.Inv, true, RA(f, 1)));
        Has(await LinkTx(w => Link(w, f.R.Doc, 2, f.Inv, 2, CommercialLinkKind.Invoices, 4m)), NeedRow);
    }

    [PostgresRoleFact]
    public async Task R5_51_m_d_late_link_with_a_later_transaction_row()
    {
        await Setup(); var f = await Two(30m, true); Assert.Null(await Go(f.Inv, true, RA(f, 1)));
        Has(await LinkTx(async w => { await Link(w, f.R.Doc, 2, f.Inv, 2, CommercialLinkKind.Invoices, 4m); await ExecIn(w, RA(f, 2)); }), OneTx);
    }

    [PostgresRoleFact]
    public async Task R5_52_m_d_late_link_from_another_receipt()
    {
        await Setup(); var f = await Two(30m, true); Assert.Null(await Go(f.Inv, true, RA(f, 1))); var b = await Receipt((4m, 40m));
        Has(await LinkTx(w => Link(w, b.Doc, 1, f.Inv, 2, CommercialLinkKind.Invoices, 4m)), NeedRow);
    }

    [PostgresRoleFact]
    public async Task R5_53_m_d_late_link_under_set_constraints_immediate()
    {
        await Setup(); var f = await Two(30m, true); Assert.Null(await Go(f.Inv, true, RA(f, 1)));
        Has(await LinkTx(async w => { await ExecIn(w, "SET CONSTRAINTS ALL IMMEDIATE"); await Link(w, f.R.Doc, 2, f.Inv, 2, CommercialLinkKind.Invoices, 4m); }), NeedRow);
    }

    [PostgresRoleFact]
    public async Task R5_54_m_d_late_link_into_a_rowless_approved_separate_invoice()
    {
        await Setup(); var r = await Receipt((10m, 100m)); var inv = await Invoice(2, (10m, 10m, null));
        Has(await LinkTx(w => Link(w, r.Doc, 1, inv, 1, CommercialLinkKind.Invoices, 10m)), NeedRow);
    }

    [PostgresRoleFact]
    public async Task R5_55_m_d_late_kind_1_link()
    {
        await Setup(); var f = await Std(); Assert.Null(await Go(f.Inv, true, R1(f))); var po = await Approved(PurchaseDocumentTypes.PurchaseOrder, [10m]); var other = await Approved(PurchaseDocumentTypes.GoodsReceipt, [2m]);
        Assert.Null(await LinkTx(w => Link(w, po.Id, 1, other.Id, 1, CommercialLinkKind.Fulfils, 1m)));
    }

    [PostgresRoleFact]
    public async Task R5_56_m_d_late_kind_2_link_from_a_purchase_order()
    {
        await Setup(); var f = await Two(30m, true); Assert.Null(await Go(f.Inv, true, RA(f, 1))); var po = await Approved(PurchaseDocumentTypes.PurchaseOrder, [10m]);
        Assert.Null(await LinkTx(w => Link(w, po.Id, 1, f.Inv, 2, CommercialLinkKind.Invoices, 4m)));   // ASSUME: the 0030 and 0045 guards accept a purchase order line feeding the second invoice line
    }

    [PostgresRoleFact]
    public async Task R5_58_m_d_late_kind_2_link_into_a_combined_mode_invoice()
    {
        await Setup(); var r = await Receipt((10m, 100m)); var inv = await Invoice(1, (10m, 10m, null));
        Assert.Null(await LinkTx(w => Link(w, r.Doc, 1, inv, 1, CommercialLinkKind.Invoices, 10m)));   // a combined-mode invoice demands no row
    }

    [PostgresRoleFact]
    public async Task R5_59_links_after_the_rows()
    {
        await Setup(); var r59 = await Receipt((3m, 30m), (4m, 40m)); var i59 = await Invoice(2, (3m, 10m, null), (4m, 10m, null)); var f = new Fl(r59, i59, await Je(i59, 70m)); await Disarm();   // both invoice lines WITHOUT a source: the links are written late, after the rows, in the same transaction
        Assert.Null(await LinkTx(async w => { await ExecIn(w, RA(f, 1)); await ExecIn(w, Reg(f.Inv, 2, f.R.Doc, 2, 4m, 40m, 0m, true, f.Je)); await Link(w, f.R.Doc, 1, f.Inv, 1, CommercialLinkKind.Invoices, 3m); await Link(w, f.R.Doc, 2, f.Inv, 2, CommercialLinkKind.Invoices, 4m); }));
    }

    [PostgresRoleFact]
    public async Task R5_60_bulk_insert_of_three_links_with_three_rows()
    {
        await Setup(); var r = await Receipt((1m, 10m), (1m, 10m), (1m, 10m)); var inv = await Invoice(2, (1m, 10m, null), (1m, 10m, null), (1m, 10m, null)); var je = await Je(inv, 30m);
        Assert.Null(await LinkTx(async w => { for (var i = 1; i <= 3; i++) { await ExecIn(w, Reg(inv, i, r.Doc, i, 1m, 10m, 0m, true, je)); await Link(w, r.Doc, i, inv, i, CommercialLinkKind.Invoices, 1m); } }));
    }

    [PostgresRoleFact]
    public async Task R5_61_bulk_insert_of_three_links_with_two_rows()
    {
        await Setup(); var r = await Receipt((1m, 10m), (1m, 10m), (1m, 10m)); var inv = await Invoice(2, (1m, 10m, null), (1m, 10m, null), (1m, 10m, null)); var je = await Je(inv, 20m);
        Has(await LinkTx(async w => { for (var i = 1; i <= 2; i++) await ExecIn(w, Reg(inv, i, r.Doc, i, 1m, 10m, 0m, true, je)); for (var i = 1; i <= 3; i++) await Link(w, r.Doc, i, inv, i, CommercialLinkKind.Invoices, 1m); }), NeedRow);
    }

    [PostgresRoleFact]
    public async Task R5_62_no_poisoning_after_a_refused_late_link()
    {
        await Setup(); var f = await Two(30m, true); Assert.Null(await Go(f.Inv, true, RA(f, 1)));
        Has(await LinkTx(w => Link(w, f.R.Doc, 2, f.Inv, 2, CommercialLinkKind.Invoices, 4m)), NeedRow);
        var g = await Std(); Assert.Null(await Go(g.Inv, true, R1(g))); Assert.Equal(2L, await Rows());   // the refused late link left nothing behind: an independent invoice still commits
    }

    [PostgresRoleFact]
    public async Task R5_63_update_of_a_link()
    {
        await Setup(); var f = await Std(); Assert.NotNull(await TxMessage([$"UPDATE {DL.Table} SET {DL.Quantity} = {DL.Quantity} WHERE {DL.ToDocumentId} = '{f.Inv}'"]));
    }

    [PostgresRoleFact]
    public async Task R5_64_delete_of_a_link()
    {
        await Setup(); var f = await Std(); Assert.NotNull(await TxMessage([$"DELETE FROM {DL.Table} WHERE {DL.ToDocumentId} = '{f.Inv}'"]));
    }

    [PostgresRoleFact]
    public async Task R5_65_truncate_of_a_link()
    {
        await Setup(); Assert.NotNull(await TxMessage([$"TRUNCATE {DL.Table}"]));
    }

    [PostgresRoleFact]
    public async Task R5_66_m_e_document_trigger_forced_immediate_before_the_rows_exist()
    {
        await Setup(); var f = await Std(); Has(await GoWith(IsolationLevel.ReadCommitted, [SetC(SIC.TrDeferredDocument, "IMMEDIATE"), Bump(f.Inv)]), NoRows);
    }

    [PostgresRoleFact]
    public async Task R5_67_m_e_set_constraints_all_immediate()
    {
        await Setup(); var f = await Std(); Has(await GoWith(IsolationLevel.ReadCommitted, ["SET CONSTRAINTS ALL IMMEDIATE", Bump(f.Inv), R1(f)]), NoRows);
    }

    [PostgresRoleFact]
    public async Task R5_68_m_e_row_trigger_immediate_with_a_short_journal()
    {
        await Setup(); var f = await Std(tax: 10m); await Priv(JL.Table, $"UPDATE {JL.Table} SET {JL.BaseDebit} = {JL.BaseDebit} - 1 WHERE {JL.Entry} = '{f.Je}' AND {JL.Account} = '{TaxAcc}'"); Has(await GoWith(IsolationLevel.ReadCommitted, [SetC(SIC.TrDeferredRow, "IMMEDIATE"), Bump(f.Inv), R1(f, 10m)]), NoCover);
    }

    [PostgresRoleFact]
    public async Task R5_69_m_e_row_trigger_immediate_with_a_valid_flow()
    {
        await Setup(); var f = await Std(); Assert.Null(await GoWith(IsolationLevel.ReadCommitted, [SetC(SIC.TrDeferredRow, "IMMEDIATE"), Bump(f.Inv), R1(f)]));
    }

    [PostgresRoleFact]
    public async Task R5_70_m_e_document_trigger_immediate_after_valid_rows()
    {
        await Setup(); var f = await Std(); Assert.Null(await GoWith(IsolationLevel.ReadCommitted, [R1(f), SetC(SIC.TrDeferredDocument, "IMMEDIATE"), Bump(f.Inv)]));
    }

    [PostgresRoleFact]
    public async Task R5_71_m_e_row_trigger_immediate_with_a_link_missing()
    {
        await Setup(); var f = await Std(); await Priv(DL.Table, $"DELETE FROM {DL.Table} WHERE {DL.ToDocumentId} = '{f.Inv}'"); Has(await GoWith(IsolationLevel.ReadCommitted, [SetC(SIC.TrDeferredRow, "IMMEDIATE"), R1(f)]), NeedLink);
    }

    [PostgresRoleFact]
    public async Task R5_72_m_e_top_up_row_of_a_later_transaction_without_a_document_wri()
    {
        await Setup(); var f = await Two(30m); Assert.Null(await Go(f.Inv, false, RA(f, 1))); Has(await Go(f.Inv, false, RA(f, 2)), OneTx);
    }

    [PostgresRoleFact]
    public async Task R5_73_m_e_rows_with_no_link_and_no_document_write()
    {
        await Setup(); var f = await Std(); await Priv(DL.Table, $"DELETE FROM {DL.Table} WHERE {DL.ToDocumentId} = '{f.Inv}'"); Has(await Go(f.Inv, false, R1(f)), NeedLink);
    }

    [PostgresRoleFact]
    public async Task R5_74_m_e_row_bound_to_another_invoice_s_journal()
    {
        await Setup(); var a = await Std(); Assert.Null(await Go(a.Inv, true, R1(a))); var b = await Std(); Has(await Go(b.Inv, true, Reg(b.Inv, 1, b.R.Doc, 1, 10m, 100m, 0m, true, a.Je)), NotOwnJournal);
    }

    [PostgresRoleFact]
    public async Task R5_75_m_e_row_trigger_alone_short_journal_deferred()
    {
        await Setup(); var f = await Std(tax: 10m); await Priv(JL.Table, $"UPDATE {JL.Table} SET {JL.BaseDebit} = {JL.BaseDebit} - 1 WHERE {JL.Entry} = '{f.Je}' AND {JL.Account} = '{TaxAcc}'"); Has(await Go(f.Inv, false, R1(f, 10m)), NoCover);
    }

    [PostgresRoleFact]
    public async Task R5_76_m_e_row_trigger_alone_short_journal_immediate()
    {
        await Setup(); var f = await Std(tax: 10m); await Priv(JL.Table, $"UPDATE {JL.Table} SET {JL.BaseDebit} = {JL.BaseDebit} - 1 WHERE {JL.Entry} = '{f.Je}' AND {JL.Account} = '{TaxAcc}'"); Has(await GoWith(IsolationLevel.ReadCommitted, [SetC(SIC.TrDeferredRow, "IMMEDIATE"), R1(f, 10m)]), NoCover);
    }

    [PostgresRoleFact]
    public async Task R5_77_m_e_row_trigger_alone_valid_flow()
    {
        await Setup(); var f = await Std(); Assert.Null(await Go(f.Inv, false, R1(f)));
    }

    // ------------------------------------------------------------------------------------------------------------ revision 6 scenarios C31-C40

    [PostgresRoleFact]
    public async Task C31_kind_two_row_on_a_valid_invoice_is_refused_return_kind_not_enabled()
    {
        await Setup(); var f = await Std();
        Has(await Go(f.Inv, true, Reg(f.Inv, 1, f.R.Doc, 1, 10m, 100m, 0m, true, f.Je, kind: 2)), "return_kind_not_enabled");
    }

    [PostgresRoleFact]
    public async Task C32_the_journal_net_on_the_declared_account_must_equal_the_register_one_unit_short_or_over_is_refused()
    {
        await Setup();
        var shortF = await Std(grni: 99.999m); Has(await Go(shortF.Inv, true, R1(shortF)), "the journal");   // short by one minor unit: refused (by the coverage check or the GRNI equality, both name the journal)
        var overF = await Std(grni: 100.001m); Has(await Go(overF.Inv, true, R1(overF)), GrniDiffers);
        var okF = await Std(); Assert.Null(await Go(okF.Inv, true, R1(okF)));
        var others = await Std(tax: 10m, extra: 5m); Assert.Null(await Go(others.Inv, true, R1(others, 10m)));   // other accounts (tax, other) do not enter the equality
    }

    [PostgresRoleFact]
    public async Task C33_two_rows_with_different_grni_accounts_are_refused()
    {
        await Setup(); var f = await Two();
        Has(await Go(f.Inv, true, RA(f, 1), Reg(f.Inv, 2, f.R.Doc, 2, 4m, 40m, 0m, true, f.Je, acct: TaxAcc)), "all clearing rows of an invoice declare one GRNI account");
    }

    [PostgresRoleFact]
    public async Task C35_a_wrong_content_hash_is_refused_and_the_hash_covers_kind_and_account()
    {
        await Setup(); var f = await Std();
        Has(await Go(f.Inv, true, Reg(f.Inv, 1, f.R.Doc, 1, 10m, 100m, 0m, true, f.Je, hash: new string('a', 64))), "the content hash does not match the row");
    }

    [PostgresRoleFact]
    public async Task C36_the_account_check_with_a_tax_line_present()
    {
        await Setup();
        var ok = await Std(tax: 10m); Assert.Null(await Go(ok.Inv, true, R1(ok, 10m)));
        // the whole 110 posted on the GRNI account (no tax line): the net GRNI debit is 110, not the register's 100
        var r = await Receipt((10m, 100m)); var inv = await Invoice(2, (10m, 10m, [(r.Doc, 1, 10m)]));
        var je = await Je(inv, 110m);
        Has(await Go(inv, true, Reg(inv, 1, r.Doc, 1, 10m, 100m, 10m, true, je)), GrniDiffers);
    }

    private async Task<Guid> ReturnDoc(Guid? receiptDoc = null, int line = 1, decimal qty = 2m)
    {
        await Arm();
        Func<int, IReadOnlyList<LineSourceInput>?>? src = receiptDoc is null ? null : _ => [Src(receiptDoc.Value, line, CommercialLinkKind.Returns, qty)];
        return (await Approved(PurchaseDocumentTypes.PurchaseReturn, [qty], src)).Id;
    }

    /// <summary>A Kind 3 link written by raw SQL at the given isolation level with ONLY the register's return-link trigger armed on the link table (the document services and the 0030/0039/0067 guards refuse a non-READ COMMITTED writer before it, so the register trigger is otherwise unreachable at that level).</summary>
    private Task<string?> RawReturnLink(IsolationLevel level, Guid receiptDoc, Guid returnDoc) => TxMessage([
        $"ALTER TABLE {DL.Table} DISABLE TRIGGER USER", $"ALTER TABLE {DL.Table} ENABLE TRIGGER {SIC.TrReturnLink}",
        $"INSERT INTO {DL.Table} ({DL.Id}, {DL.FromDocumentId}, {DL.FromLineId}, {DL.ToDocumentId}, {DL.ToLineId}, {DL.Kind}, {DL.Quantity}, {DL.IdempotencyKey}, {DL.PayloadHash}, {DL.CreatedBy}, {DL.CreatedAtUtc}) " +
        $"SELECT gen_random_uuid(), '{receiptDoc}', fl.{CL.Id}, '{returnDoc}', tl.{CL.Id}, 3, 2, 's6-raw-' || substr(md5(random()::text), 1, 20), repeat('a', 64), '{Admin.Id}', now() FROM {CL.Table} fl, {CL.Table} tl " +
        $"WHERE fl.{CL.DocumentId} = '{receiptDoc}' AND fl.{CL.LineNo} = 1 AND tl.{CL.DocumentId} = '{returnDoc}' AND tl.{CL.LineNo} = 1",
        $"ALTER TABLE {DL.Table} ENABLE TRIGGER USER"], level);

    [PostgresRoleFact]
    public async Task C37_a_clearing_row_on_a_receipt_line_with_a_return_link_is_refused()
    {
        await Setup(); var f = await Std(); await ReturnDoc(f.R.Doc);
        Has(await Go(f.Inv, true, R1(f)), ReturnRecorded);
    }

    [PostgresRoleFact]
    public async Task C38_a_return_link_from_a_receipt_line_that_has_register_rows_is_refused()
    {
        await Setup(); var f = await Std(); Assert.Null(await Go(f.Inv, true, R1(f)));
        Has(await Attempt(() => ReturnDoc(f.R.Doc)), "invariant_violation");   // the approval service maps the register refusal (return_recorded_kind_not_enabled) to invariant_violation and hides the text; C37 approves the same return document when the receipt line has no row
        var ret = await ReturnDoc();   // exact text through raw SQL
        Has(await RawReturnLink(IsolationLevel.ReadCommitted, f.R.Doc, ret), ReturnRecorded);
    }

    [PostgresRoleFact]
    public async Task C39_a_return_link_and_a_clearing_row_for_one_receipt_line_never_both_commit_and_a_repeatable_read_link_writer_is_refused()
    {
        await Setup(); var f = await Std(); var ret = await ReturnDoc();
        var linked = new TaskCompletionSource();
        var writer = Attempt(() => Atx.ExecuteAsync(Company.Id, async w => { await Link(w, f.R.Doc, 1, ret, 1, CommercialLinkKind.Returns, 2m); linked.SetResult(); await Task.Delay(1500); }));
        await linked.Task;
        var row = await Go(f.Inv, true, R1(f));            // waits for the receipt line lock of the link writer, then sees the Kind 3 link
        Assert.Null(await writer);
        Has(row, ReturnRecorded);
        // the variant: a REPEATABLE READ link writer (the first statement of its transaction) is refused by the link trigger
        var g = await Std(); var ret2 = await ReturnDoc();
        Has(await RawReturnLink(IsolationLevel.RepeatableRead, g.R.Doc, ret2), "READ COMMITTED");   // raw SQL: the link service refuses a non-READ COMMITTED writer (invariant_violation) before the database
    }

    [PostgresRoleFact]
    public async Task C40_the_do_block_waits_for_a_concurrent_writer_of_the_document_table()
    {
        await Setup(); var po = await Approved(PurchaseDocumentTypes.PurchaseOrder, [1m]);
        await using var a = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName)); await a.OpenAsync();
        await using var atx = await a.BeginTransactionAsync();
        await using (var u = new NpgsqlCommand(Bump(po.Id), a, atx)) await u.ExecuteNonQueryAsync();      // a concurrent approval-like writer holds ROW EXCLUSIVE on the document table
        Has(await TxMessage(["SET LOCAL lock_timeout = '400ms'", DoBlock(CandidateSql())]), "lock");
        await atx.RollbackAsync();
    }

    // ------------------------------------------------------------------------------------------------------------ mutants: each removes ONE mechanism and must flip the named case

    [PostgresRoleFact]
    public async Task m1_the_late_link_check_made_a_no_op_flips_the_late_link_case()
    {
        await Setup(); var f = await Two(30m, true); Assert.Null(await Go(f.Inv, true, RA(f, 1)));
        await Mutate(SIC.FnCheckLink, Drop(NeedRow));
        Assert.Null(await LinkTx(w => Link(w, f.R.Doc, 2, f.Inv, 2, CommercialLinkKind.Invoices, 4m)));
    }

    [PostgresRoleFact]
    public async Task m2_the_one_transaction_check_of_the_guard_disabled_flips_the_top_up_case()
    {
        await Setup(); var f = await Two(30m); Assert.Null(await Go(f.Inv, false, RA(f, 1)));
        await Priv(JL.Table, $"UPDATE {JL.Table} SET {JL.BaseDebit} = 70 WHERE {JL.Entry} = '{f.Je}' AND {JL.Account} = '{Grni}'", $"UPDATE {JL.Table} SET {JL.BaseCredit} = 70 WHERE {JL.Entry} = '{f.Je}' AND {JL.Account} = '{Ap}'");   // the journal now matches both rows, so ONLY the guard can refuse the later transaction
        await Mutate(SIC.FnGuard, Drop(OneTx));
        Assert.Null(await Go(f.Inv, false, RA(f, 2)));
    }

    [PostgresRoleFact]
    public async Task m3_the_deferred_row_trigger_removed_flips_the_row_trigger_alone_case()
    {
        await Setup(); var f = await Std(tax: 10m); await Arm();
        await Priv(JL.Table, $"UPDATE {JL.Table} SET {JL.BaseDebit} = {JL.BaseDebit} - 1 WHERE {JL.Entry} = '{f.Je}' AND {JL.Account} = '{TaxAcc}'");
        Assert.Null(await TxMessage([$"DROP TRIGGER {SIC.TrDeferredRow} ON {SIC.Table}"]));
        Assert.Null(await TxMessage([R1(f, 10m)]));
    }

    [PostgresRoleFact]
    public async Task m4_the_deferred_document_trigger_removed_flips_the_approved_without_rows_case()
    {
        await Setup(); var f = await Std(); await Arm();
        Assert.Null(await TxMessage([$"DROP TRIGGER {SIC.TrDeferredDocument} ON {CD.Table}"]));
        Assert.Null(await TxMessage([Bump(f.Inv)]));
    }

    [PostgresRoleFact]
    public async Task m5_the_journal_coverage_test_removed_flips_the_short_journal_case()
    {
        await Setup(); var f = await Std(tax: 10m);
        await Priv(JL.Table, $"UPDATE {JL.Table} SET {JL.BaseDebit} = {JL.BaseDebit} - 1 WHERE {JL.Entry} = '{f.Je}' AND {JL.Account} = '{TaxAcc}'");
        await Mutate(SIC.FnCheckJournal, Drop(NoCover));
        Assert.Null(await Go(f.Inv, true, R1(f, 10m)));
    }

    [PostgresRoleFact]
    public async Task m6_the_link_trigger_restricted_to_kind_one_flips_the_late_link_case()
    {
        await Setup(); var f = await Two(30m, true); Assert.Null(await Go(f.Inv, true, RA(f, 1)));
        Assert.Null(await TxMessage([$"DROP TRIGGER {SIC.TrDeferredLink} ON {DL.Table}",
            $"CREATE CONSTRAINT TRIGGER {SIC.TrDeferredLink} AFTER INSERT ON {DL.Table} DEFERRABLE INITIALLY DEFERRED FOR EACH ROW WHEN (NEW.{DL.Kind} = 1) EXECUTE FUNCTION {SIC.FnCheckLink}()"]));
        Assert.Null(await Attempt(() => Atx.ExecuteAsync(Company.Id, w => Link(w, f.R.Doc, 2, f.Inv, 2, CommercialLinkKind.Invoices, 4m))));
    }

    [PostgresRoleFact]
    public async Task m7_the_per_row_link_requirement_removed_flips_the_missing_link_case()
    {
        await Setup(); var f = await Std();
        await Priv(DL.Table, $"DELETE FROM {DL.Table} WHERE {DL.ToDocumentId} = '{f.Inv}'");
        await Mutate(SIC.FnCheckRowData, Drop(NeedLink));
        Assert.Null(await Go(f.Inv, false, R1(f)));
    }

    [PostgresRoleFact]
    public async Task m8_the_journal_side_never_run_by_the_row_trigger_flips_the_row_trigger_alone_case()
    {
        await Setup(); var f = await Std(tax: 10m);
        await Priv(JL.Table, $"UPDATE {JL.Table} SET {JL.BaseDebit} = {JL.BaseDebit} - 1 WHERE {JL.Entry} = '{f.Je}' AND {JL.Account} = '{TaxAcc}'");
        await Mutate(SIC.FnCheckRow, def => System.Text.RegularExpressions.Regex.Replace(def, @"PERFORM [\w.]*" + SIC.FnCheckJournal + @"\(NEW\.\w+\);", "NULL;"));
        Assert.Null(await Go(f.Inv, false, R1(f, 10m)));
    }

    [PostgresRoleFact]
    public async Task m9_the_journal_side_run_by_the_lowest_row_does_not_flip_under_revision_6_because_the_grni_equality_masks_it()
    {
        // STATUS.md: with the exact GRNI equality (R6-2) a forced-IMMEDIATE multi-row invoice is refused at its FIRST row whichever row runs the aggregate, so the revision 5 flip of this mutant is not reproducible; this test documents that (baseline and mutant refuse identically)
        await Setup(); var f = await Two();
        Has(await GoWith(IsolationLevel.ReadCommitted, [SetC(SIC.TrDeferredRow, "IMMEDIATE"), RA(f, 1), RA(f, 2)]), GrniDiffers);
        await Mutate(SIC.FnCheckRow, def => def.Replace(") > (NEW.", ") < (NEW."));
        var g = await Two();
        Has(await GoWith(IsolationLevel.ReadCommitted, [SetC(SIC.TrDeferredRow, "IMMEDIATE"), RA(g, 1), RA(g, 2)]), GrniDiffers);
    }

    [PostgresRoleFact]
    public async Task m10_the_kind_gate_removed_flips_the_kind_two_case()
    {
        await Setup(); var f = await Std();
        await Mutate(SIC.FnGuard, Drop("return_kind_not_enabled"));
        Assert.Null(await Go(f.Inv, true, Reg(f.Inv, 1, f.R.Doc, 1, 10m, 100m, 0m, true, f.Je, kind: 2)));
    }

    [PostgresRoleFact]
    public async Task m11_the_return_recorded_gate_of_the_insert_guard_removed_flips_the_row_after_return_case()
    {
        await Setup(); var f = await Std(); await ReturnDoc(f.R.Doc);
        await Mutate(SIC.FnGuard, Drop(ReturnRecorded));
        Assert.Null(await Go(f.Inv, true, R1(f)));
    }

    [PostgresRoleFact]
    public async Task m12_the_return_link_gate_removed_flips_the_return_after_rows_case()
    {
        await Setup(); var f = await Std(); Assert.Null(await Go(f.Inv, true, R1(f)));
        await Mutate(SIC.FnReturnLinkGuard, Drop(ReturnRecorded));
        Assert.Null(await Attempt(() => ReturnDoc(f.R.Doc)));
    }

    [PostgresRoleFact]
    public async Task m13_the_grni_equality_removed_flips_the_over_posted_journal_case()
    {
        await Setup(); var f = await Std(grni: 100.001m);
        await Mutate(SIC.FnCheckJournal, Drop(GrniDiffers));
        Assert.Null(await Go(f.Inv, true, R1(f)));
    }

    [PostgresRoleFact]
    public async Task m14_the_grni_total_computed_from_the_debit_instead_of_the_net_flips_the_offsetting_credit_case()
    {
        await Setup();
        async Task<(Guid Inv, Guid Rd, Guid Je)> Flow()
        {
            var r = await Receipt((10m, 100m)); var inv = await Invoice(2, (10m, 10m, [(r.Doc, 1, 10m)]));
            var je = Ok(await Journal.CreateAutomaticAsync(Admin.Id, Company.Id, new AutomaticJournalInput($"commdoc:{inv:D}:accounting:supplier-invoice", new JournalInput(Day, "reclass", Branch, [L(Grni, 105m, true), L(Grni, 5m, false), L(Ap, 100m, false)], null)), false)).Header.Id;
            await PostJournal(je); return (inv, r.Doc, je);
        }
        var a = await Flow(); Assert.Null(await Go(a.Inv, true, Reg(a.Inv, 1, a.Rd, 1, 10m, 100m, 0m, true, a.Je)));   // net 100 = the register: accepted
        await Mutate(SIC.FnCheckJournal, def => def.Replace($"l.{JL.BaseDebit} - l.{JL.BaseCredit}", $"l.{JL.BaseDebit}"));
        var b = await Flow(); Has(await Go(b.Inv, true, Reg(b.Inv, 1, b.Rd, 1, 10m, 100m, 0m, true, b.Je)), GrniDiffers);   // debit 105 is not the register: the mutant refuses a correct journal
    }

    [PostgresRoleFact]
    public async Task m15_the_isolation_check_removed_from_the_return_link_trigger_flips_the_repeatable_read_variant()
    {
        await Setup(); var g = await Std(); var ret = await ReturnDoc();
        await Mutate(SIC.FnReturnLinkGuard, Drop("supplier invoice clearing requires READ COMMITTED"));
        Assert.Null(await RawReturnLink(IsolationLevel.RepeatableRead, g.R.Doc, ret));
    }

    [PostgresRoleFact]
    public async Task m16_the_do_block_without_its_lock_flips_the_concurrent_writer_case()
    {
        await Setup(); var po = await Approved(PurchaseDocumentTypes.PurchaseOrder, [1m]);
        var noLock = System.Text.RegularExpressions.Regex.Replace(DoBlock(CandidateSql()), @"LOCK TABLE [^;]*;", "NULL;");
        Assert.NotEqual(DoBlock(CandidateSql()), noLock);
        await using var a = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName)); await a.OpenAsync();
        await using var atx = await a.BeginTransactionAsync();
        await using (var u = new NpgsqlCommand(Bump(po.Id), a, atx)) await u.ExecuteNonQueryAsync();
        Assert.Null(await TxMessage(["SET LOCAL lock_timeout = '400ms'", noLock]));
        await atx.RollbackAsync();
    }
}

/// <summary>C34 on a company migrated only to 0075 (the loader of a later build applies 0076 to every company, after which a separate-mode supplier invoice cannot even be approved without register rows): the DO block of R6-3 passes on an empty company and refuses while an approved separate-mode supplier invoice exists.</summary>
public class SupplierInvoiceClearingGateDrillTests : PurchaseSkeletonBase
{
    protected override bool RolesRequired => true;
    private List<MigrationScript>? scripts;
    protected override IReadOnlyList<MigrationScript>? CompanyScripts => scripts ??= [.. MigrationScript.LoadEmbeddedCompany().Where(s => s.Version <= 75)];
    /// <summary>The runtime-access check of this build requires EVERY table of the privilege catalog to exist (<c>CompanyRuntimePrivileges.HasRequiredAccessAsync</c>), so each table of a later migration (the register of 0076 and, on a tree that carries the chain, the tables of 0077 to 0081) exists as an EMPTY placeholder; the register placeholder is dropped just before the candidate is applied. The list is the shared <c>CommercialAccountingTestTables.Since0072</c> (it follows the chain), the columns come from <c>TrackingGateTestSupport.PlaceholderColumns</c> (the column-level UPDATE check needs the catalog columns to exist).</summary>
    protected override async Task OnCompanyProvisioned(CompanyRecord company)
    {
        await using var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(company.PhysicalDatabaseName));
        await conn.OpenAsync();
        foreach (var table in CommercialAccountingTestTables.Since0072)   // the tables of 0072 to 0075 exist already (the company is migrated to 0075): only a later table gets a placeholder
        {
            await using var exists = new NpgsqlCommand("SELECT to_regclass(@t) IS NOT NULL", conn);
            exists.Parameters.AddWithValue("t", table);
            if (await exists.ExecuteScalarAsync() is true) continue;
            await using var create = new NpgsqlCommand($"CREATE TABLE {table} ({TrackingGateTestSupport.PlaceholderColumns(table)})", conn);
            await create.ExecuteNonQueryAsync();
        }
    }
    private async Task<string?> Run(string sql)
    {
        await using var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        try { await using var cmd = new NpgsqlCommand(sql, conn, tx); await cmd.ExecuteNonQueryAsync(); await tx.CommitAsync(); return null; }
        catch (PostgresException ex) { return ex.MessageText; }
    }
    private static string Candidate() => SupplierInvoiceClearingRegisterCasesTests.CandidateText();

    [PostgresRoleFact]
    public async Task C34_the_candidate_applies_to_a_0075_company_without_an_approved_separate_mode_supplier_invoice()
    {
        await PrepareSkeleton();
        Assert.Equal(75L, await Sql<long>($"SELECT count(*) FROM {SystemSchema.MigrationJournalTable}"));
        await Sql($"DROP TABLE {SIC.Table}");
        Assert.Null(await Run(Candidate()));
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM pg_class WHERE relname = '{SIC.Table}' AND relkind = 'r'"));
    }

    [PostgresRoleFact]
    public async Task C34_the_candidate_refuses_to_apply_while_an_approved_separate_mode_supplier_invoice_exists()
    {
        await PrepareSkeleton();
        var input = new CommercialDocumentInput(PurchaseDocumentTypes.SupplierInvoice, Branch, Supplier, "jod", Day, 2, null, "si-" + Guid.NewGuid().ToString("N")[..12], [new CommercialLineInput(Item, Unit, 1m, null, null)]);
        var doc = Ok(await PDocs.CreateAsync(Admin.Id, Company.Id, input));   // the test composition registers the supplier invoice with no physical role: separate mode is allowed
        var header = Ok(await Purchases.SaveHeaderAsync(Admin.Id, Company.Id, doc.Id, 0, new PurchaseHeaderInput("INV-" + Guid.NewGuid().ToString("N")[..8], null, "sk")));
        Ok(await Purchases.SetPricesAsync(Admin.Id, Company.Id, doc.Id, header.Header!.Revision, Prices((1, 10m, 0m))));
        var s = Ok(await PDocs.SubmitAsync(Admin.Id, Company.Id, doc.Id, await Rev(doc.Id)));
        Ok(await PDocs.ApproveAsync(Approver, Company.Id, s.Id, s.Revision));
        await Sql($"DROP TABLE {SIC.Table}");
        var refused = await Run(Candidate());
        Assert.NotNull(refused);
        Assert.Contains("cannot be created while an approved separate-mode supplier invoice exists", refused);
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM pg_class WHERE relname = '{SIC.Table}'"));   // the refusal rolled the whole file back
    }
}
