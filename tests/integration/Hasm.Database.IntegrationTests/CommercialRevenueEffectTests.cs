using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CommercialAccounting;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Identity;
using Hasm.Infrastructure.Inventory;
using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.Pricing;
using Hasm.Infrastructure.Taxes;
using Npgsql;
using A = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Account;
using Audit_ = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BusinessAudit;
using CDA = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentApproval;
using CD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument;
using JE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;
using JL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalLine;
using NI = Hasm.Infrastructure.CompanyDatabase.CompanySchema.NumberIssue;
using PE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.DocumentPhysicalEvent;
using SD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockDocument;
using Ver = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialAccountingVersion;
using VL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialAccountingVersionLine;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Shared composition of the Phase 3.13 S4d-4 classes (no tests here): the S3h composition (an INVOICE type of role 1 with the direct-mode stock effect, a DELIVERY type of role 2 with the separate-mode effect, a role-0 ORDER) plus the ACCOUNTING seam registered with
/// <see cref="CommercialRevenueAccountingEffect"/> in THIS test composition only (production registers none until S4d-8). The mapping is approved through the real S4a service. Expectations are written by hand. Disposable cluster only.
/// </summary>
public abstract class RevenueEffectBase : ExecutionGatesBase
{
    protected CommercialAccountingService Maps = null!;
    protected Guid Revenue, Receivable, Unbilled, DiscountAcc, Receivable2;
    protected Guid IssueCounter;
    private UserRecord? poster;
    private int dates;

    /// <summary>The S3h composition, the chart accounts of the mapping and the commercial service with the accounting seam for the given types (and the physical effects unless <paramref name="physical"/> is false).</summary>
    protected async Task SetupRevenue(bool physical = true, params string[] accountingTypes)
    {
        await Setup2();
        Maps = new CommercialAccountingService(Resolver, AuditedTx, Reg2(), Clock);
        var chart = new ChartOfAccountsService(Resolver, AuditedTx, new AccountUsageGuard(), new FinancialHistoryGuard(), Clock);
        Guid Make(string code, string type) { var r = chart.CreateAsync(Admin.Id, Company.Id, new AccountInput(code, null, "حساب", "Account " + code, type, null, false, null, null)).GetAwaiter().GetResult(); Assert.True(r.IsOk, r.Code); return r.Value!.Id; }
        Revenue = Make("4101", "revenue"); Receivable = Make("1201", "asset"); Unbilled = Make("1202", "asset"); DiscountAcc = Make("4102", "revenue"); Receivable2 = Make("1203", "asset");
        IssueCounter = await Sql<Guid>($"SELECT {A.Id} FROM {A.Table} WHERE {A.Code} = '5101'");
        Compose(physical, accountingTypes.Length == 0 ? [InvoiceType, DeliveryType] : accountingTypes);
    }

    protected sealed class RecordingEffect(ICommercialAccountingEffect inner, List<(string DocType, AccountingEffectResult Result)> outcomes) : ICommercialAccountingEffect
    {
        public string DocType => inner.DocType;
        public async Task<AccountingEffectResult> ApplyAsync(CompanyAuditedWork work, CommercialDocumentView document, SealedAccountingQuote quote, Guid approver, CancellationToken ct = default)
        {
            var r = await inner.ApplyAsync(work, document, quote, approver, ct);
            outcomes.Add((inner.DocType, r));
            return r;
        }
    }

    protected void Compose(bool physical, params string[] accountingTypes) => ComposeWith(physical, [.. accountingTypes.Select(t => (ICommercialAccountingEffect)new CommercialRevenueAccountingEffect(t, Reg2(), Journal))]);

    protected void ComposeWith(bool physical, IEnumerable<ICommercialAccountingEffect> effects)
    {
        Docs = new CommercialDocumentService(Resolver, AuditedTx, Clock, Reg2(), Pricing, Tax, new CommercialPhysicalEffectRegistry(physical ? RealEffects() : []), new CommercialAccountingEffectRegistry(effects));
        DocMgmt = new CommercialDocumentManagementService(Rbac, Docs);
    }

    /// <summary>One mapping line WITHOUT tax recognition (the only policy S4a accepts); a delivery-based line carries the unbilled account.</summary>
    protected MappingLineInput Line(string type, int revenueTrigger = 1, int presentation = 2, Guid? discount = null, Guid? cogs = null, Guid? receivable = null) =>
        new(type, revenueTrigger, 0, presentation, Revenue, receivable ?? Receivable, revenueTrigger == 2 ? Unbilled : null, discount, null, cogs);

    protected async Task<MappingVersionView> ApproveMapping(params MappingLineInput[] lines)
    {
        var draft = Ok(await Maps.CreateDraftAsync(Admin.Id, Company.Id, new MappingDraftInput("s4d4", lines)));
        var submitted = Ok(await Maps.SubmitAsync(Admin.Id, Company.Id, draft.Id, draft.Revision));
        return Ok(await Maps.ApproveAsync(Approver.Id, Company.Id, submitted.Id, submitted.Revision));
    }

    /// <summary>A submitted invoice (or other type) of one line of the given quantity on the given document date.</summary>
    protected async Task<CommercialDocumentView> On(string type, int mode, DateOnly date, decimal qty, params LineSourceInput[] sources)
    {
        var input = new CommercialDocumentInput(type, Branch, Party, "jod", date, mode, null, $"s4d4-key-{Interlocked.Increment(ref dates):00000}", [new CommercialLineInput(Item, Unit, qty, W1, sources.Length == 0 ? null : sources)]);
        var d = Ok(await Docs.CreateAsync(Admin.Id, Company.Id, input));
        return Ok(await Docs.SubmitAsync(Submitter.Id, Company.Id, d.Id, d.Revision));
    }

    protected static string KeyOf(Guid document) => CommercialAccountingEventKey.Of(document, CommercialAccountingEventKey.Revenue);
    protected Task<List<Guid>> KeyJournals(Guid document) => SqlList<Guid>($"SELECT {JE.Id} FROM {JE.Table} WHERE {JE.SourceKey} = '{KeyOf(document)}' ORDER BY {JE.CreatedAt}");
    protected async Task<long> AccountingJournals() => await Sql<long>($"SELECT count(*) FROM {JE.Table} WHERE {JE.SourceKey} LIKE 'commdoc:%:accounting:%'");

    /// <summary>The journal's lines as (account, debit, credit), in line order.</summary>
    protected async Task<(Guid Account, decimal Debit, decimal Credit)[]> LinesOf(Guid journal) =>
        [.. (await Journal.GetAsync(Company.Id, journal))!.Lines.OrderBy(l => l.LineNo).Select(l => (l.AccountId, l.Debit, l.Credit))];

    protected async Task<IReadOnlyList<ReconciliationFinding>> Findings()
    {
        await using var conn = await Resolver.OpenAsync(Company.Id);
        await using var tx = await conn.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead);
        await using (var ro = new NpgsqlCommand("SET TRANSACTION READ ONLY", conn, tx)) await ro.ExecuteNonQueryAsync();
        var r = await CommercialAccountingPending.ReportAsync(conn, tx, Reg2(), default);
        await tx.RollbackAsync();
        return r;
    }

    protected async Task<string[]> Nonzero() => [.. (await Findings()).Where(f => f.Count > 0).Select(f => $"{f.Check}={f.Count}")];

    protected async Task Post(Guid journal)
    {
        poster ??= (await Member([PermissionCatalog.Codes.JournalView, PermissionCatalog.Codes.JournalPost], ScopeKind.Company, null)).User;
        var d = (await Journal.GetAsync(Company.Id, journal))!;
        var submitted = Ok(await Journal.SubmitAsync(Admin.Id, Company.Id, journal, d.Header.Revision));
        Assert.Equal(JournalStatus.Posted, Ok(await Journal.PostAsync(poster.Id, Company.Id, journal, submitted.Header.Revision, false)).Header.Status);
    }

    /// <summary>The state a refused approval must leave untouched, with the number of journals under accounting keys.</summary>
    protected async Task<string> Everything2() => string.Join("|", await Footprint(), await AccountingJournals(), await Sql<long>($"SELECT count(*) FROM {JL.Table}"));

    protected static void Refuses(ConfigResult<CommercialDocumentView> r, string code) => Assert.Equal((ConfigStatus.Conflict, code), (r.Status, r.Code));
}

/// <summary>
/// Phase 3.13 S4d-4 (D-348), direct-mode invoice-based revenue behind the accounting seam: approving a direct-mode invoice of a type registered with the effect creates ONE Draft journal under <c>commdoc:&lt;id&gt;:accounting:revenue</c> dated the DOCUMENT date,
/// in the same transaction as the stock issue; the judge (S4d-3) runs at effect time (a version approved before the timing refusal existed, a stale COGS equality, Pending outcomes that do not abort); the key rules (replay, Cancelled frees, Reversed keeps);
/// the cancel guard. Test composition only. Disposable cluster only.
/// </summary>
public class CommercialRevenueEffectTests : RevenueEffectBase
{
    [PostgresFact]
    public async Task A_direct_invoice_approval_creates_one_draft_journal_on_the_document_date_with_the_hand_written_lines_beside_the_stock_issue_and_a_cancel_is_then_refused()
    {
        await SetupRevenue(true, InvoiceType);
        var v = await ApproveMapping(Line(InvoiceType));
        Assert.Equal(1, v.Version);
        var inv = await On(InvoiceType, 1, Day, 2m);                               // 2 units at 10 = 20.000, no discount, no tax
        var approved = Ok(await Approve(inv));
        Assert.Equal(CommercialStatus.Approved, approved.Status);
        var journals = await KeyJournals(inv.Id);
        var id = Assert.Single(journals);
        var entry = (await Journal.GetAsync(Company.Id, id))!;
        Assert.Equal((JournalStatus.Draft, DocumentSource.Automatic, KeyOf(inv.Id), Day, Branch, true), (entry.Header.Status, entry.Header.Source, entry.Header.SourceKey, entry.Header.EntryDate, entry.Header.BranchId, entry.Balanced));
        Assert.Equal([(Receivable, 20m, 0m), (Revenue, 0m, 20m)], await LinesOf(id));   // Dr receivable 20 / Cr revenue 20, from the sealed 2 x 10, written by hand
        // the stock issue, its cost and ITS journal are there too (two journals: stock and revenue), the physical event once
        Assert.Equal((98m, 1L, 2L), (await OnHand(), await EventCount(), await Sql<long>($"SELECT count(*) FROM {JE.Table}")));
        Assert.Equal(1L, await AccountingJournals());
        // S4b: a Draft journal under the key is "pending" (not financially posted), and it clears when the journal is posted
        Assert.Equal(["accounting_effect_pending=1"], await Nonzero());
        // a document with an accounting effect stays non-cancellable (D-051)
        Refuses(await Docs.CancelAsync(Admin.Id, Company.Id, inv.Id, approved.Revision, "mistake"), "document_has_effects");
        await Post(id);
        Assert.Empty(await Nonzero());
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
        await AssertBusinessAuditSound();
    }

    // P1-9 (D-520): each explicit untaxed category approves, posts the revenue journal with tax total 0 and seals its treatment and rule reference in the tax snapshot
    private async Task ExplicitCategoryPosts(TaxTreatment category)
    {
        await SetupRevenue(true, InvoiceType);
        await NoDefaultUntaxed(InvoiceType, CommercialDefaults.TaxOperation);
        var tax = Ok(await Tax.CreateTaxAsync(Admin.Id, Company.Id, new TaxInput("CAT" + (int)category, "فئة", "Category " + category)));
        var rule = Ok(await Tax.CreateRuleAsync(Admin.Id, Company.Id, new TaxRuleInput(InvoiceType, CommercialDefaults.TaxOperation, null, null, tax.Id, 10, [], new DateOnly(2026, 1, 1), null, null, category))).Rule;
        await ApproveMapping(Line(InvoiceType));
        var inv = await On(InvoiceType, 1, Day, 2m);
        var approved = Ok(await Approve(inv));
        Assert.Equal((CommercialStatus.Approved, 20m, 0m, 20m), (approved.Status, approved.TotalNet!.Value, approved.TotalTax!.Value, approved.TotalGross!.Value));
        var id = Assert.Single(await KeyJournals(inv.Id));
        Assert.Equal([(Receivable, 20m, 0m), (Revenue, 0m, 20m)], await LinesOf(id));       // no tax line: Dr receivable 20 / Cr revenue 20
        var json = await Sql<string>($"SELECT {CDA.TaxSnapshot}::text FROM {CD.Table} WHERE {CD.Id} = '{inv.Id}'");
        using var doc = System.Text.Json.JsonDocument.Parse(json);
        var treatments = new List<int>(); var refs = new List<string>();
        void Walk(System.Text.Json.JsonElement e)
        {
            if (e.ValueKind == System.Text.Json.JsonValueKind.Object) foreach (var pr in e.EnumerateObject())
            {
                if (pr.Name.Equals("Treatment", StringComparison.OrdinalIgnoreCase) && pr.Value.ValueKind == System.Text.Json.JsonValueKind.Number) treatments.Add(pr.Value.GetInt32());
                if (pr.Name.Equals("RuleRef", StringComparison.OrdinalIgnoreCase) && pr.Value.ValueKind == System.Text.Json.JsonValueKind.String) refs.Add(pr.Value.GetString()!);
                Walk(pr.Value);
            }
            else if (e.ValueKind == System.Text.Json.JsonValueKind.Array) foreach (var x in e.EnumerateArray()) Walk(x);
        }
        Walk(doc.RootElement);
        Assert.NotEmpty(treatments); Assert.All(treatments, t => Assert.Equal((int)category, t));
        Assert.Contains(refs, r => r.StartsWith($"rule:{rule.Id:N}"));
    }

    [PostgresFact]
    public Task A_zero_rated_document_posts_its_revenue_journal_with_tax_zero_and_the_sealed_treatment() => ExplicitCategoryPosts(TaxTreatment.ZeroRated);

    [PostgresFact]
    public Task An_exempt_document_posts_its_revenue_journal_with_tax_zero_and_the_sealed_treatment() => ExplicitCategoryPosts(TaxTreatment.Exempt);

    [PostgresFact]
    public Task A_not_applicable_document_posts_its_revenue_journal_with_tax_zero_and_the_sealed_treatment() => ExplicitCategoryPosts(TaxTreatment.NotApplicable);

    [PostgresFact]
    public async Task The_effective_mapping_is_the_highest_version_and_the_gross_and_net_presentations_of_a_discount_post_the_planned_lines()
    {
        await SetupRevenue(true, InvoiceType);
        Ok(await Pricing.CreateDiscountAsync(Admin.Id, Company.Id, new DiscountRuleInput("D10", "خصم", "Discount 10", 1, new DateOnly(2026, 1, 1), null, true, 10m, null, null, Item, null)));   // 10 %: 2 x 10 = 20 gross, 2 discount, 18 net
        await ApproveMapping(Line(InvoiceType, 1, 2, receivable: Receivable));                                     // version 1: net presentation, receivable 1201
        await ApproveMapping(Line(InvoiceType, 1, 1, DiscountAcc, receivable: Receivable2));                       // version 2 (the effective one): GROSS presentation with its discount account, receivable 1203
        var gross = Ok(await Approve(await On(InvoiceType, 1, Day, 2m)));
        Assert.Equal([(Receivable2, 18m, 0m), (DiscountAcc, 2m, 0m), (Revenue, 0m, 20m)], await LinesOf(Assert.Single(await KeyJournals(gross.Id))));   // Dr receivable (net) 18, Dr discount 2, Cr revenue (gross) 20
        await ApproveMapping(Line(InvoiceType, 1, 2));                                                              // version 3: net presentation again
        var net = Ok(await Approve(await On(InvoiceType, 1, Day, 2m)));
        Assert.Equal([(Receivable, 18m, 0m), (Revenue, 0m, 18m)], await LinesOf(Assert.Single(await KeyJournals(net.Id))));          // Dr receivable 18 / Cr revenue 18
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
    }

    [PostgresFact]
    public async Task The_journal_is_dated_the_document_date_at_the_first_and_last_day_of_a_period_and_a_closed_adjacent_period_changes_nothing()
    {
        await SetupRevenue(true, InvoiceType);
        await ApproveMapping(Line(InvoiceType));
        var first = Ok(await Approve(await On(InvoiceType, 1, new DateOnly(2026, 6, 1), 1m)));
        var last = Ok(await Approve(await On(InvoiceType, 1, new DateOnly(2026, 6, 30), 1m)));
        var may = await On(InvoiceType, 1, new DateOnly(2026, 5, 31), 1m);                                          // the last day of the adjacent period, submitted while open
        var year = (await Calendar.ListAsync(Company.Id)).Single();
        var pMay = year.Periods.Single(p => p.StartDate == new DateOnly(2026, 5, 1));
        var soft = Ok(await Calendar.SoftCloseAsync(Admin.Id, Company.Id, pMay.Id, pMay.Revision));
        // June is open: its boundary days post on exactly those dates and the closed neighbour changes nothing
        Assert.Equal(new DateOnly(2026, 6, 1), (await Journal.GetAsync(Company.Id, Assert.Single(await KeyJournals(first.Id))))!.Header.EntryDate);
        Assert.Equal(new DateOnly(2026, 6, 30), (await Journal.GetAsync(Company.Id, Assert.Single(await KeyJournals(last.Id))))!.Header.EntryDate);
        var before = await Everything2();
        Refuses(await Approve(may), "fiscal_period_soft_closed");                                                   // Soft Closed: the gate of the approval refuses, nothing is written
        Assert.Equal(before, await Everything2());
        Ok(await Calendar.FinalCloseAsync(Admin.Id, Company.Id, pMay.Id, soft.Revision));
        before = await Everything2();                                                                                // the period close wrote its own audit event
        Refuses(await Approve(may), "fiscal_period_final_closed");                                                  // Final Closed: refused, nothing is written
        Assert.Equal(before, await Everything2());
        Assert.Empty(await KeyJournals(may.Id));
        Assert.Equal(2L, await AccountingJournals());
    }

    [PostgresFact]
    public async Task Without_an_approved_mapping_the_invoice_still_approves_moves_stock_posts_nothing_and_S4b_reports_the_configuration_missing()
    {
        await SetupRevenue(true, InvoiceType);
        var inv = Ok(await Approve(await On(InvoiceType, 1, Day, 2m)));
        Assert.Equal((CommercialStatus.Approved, 98m, 1L), (inv.Status, await OnHand(), await EventCount()));
        Assert.Equal((0L, 1L), (await AccountingJournals(), await Sql<long>($"SELECT count(*) FROM {JE.Table}")));   // only the stock journal
        Assert.Equal(["accounting_configuration_missing=1"], await Nonzero());
    }

    [PostgresFact]
    public async Task An_invoice_type_on_delivery_based_revenue_in_direct_mode_is_pending_unresolved_and_a_taxed_invoice_is_pending_and_neither_aborts_or_posts()
    {
        await SetupRevenue(true, InvoiceType);
        await ApproveMapping(Line(InvoiceType, 2));                                                                 // delivery-based on the invoice type: unresolved in direct mode (plan Q11)
        var a = Ok(await Approve(await On(InvoiceType, 1, Day, 1m)));
        Assert.Empty(await KeyJournals(a.Id));
        Assert.Equal(["accounting_trigger_unresolved=1"], await Nonzero());
        await ApproveMapping(Line(InvoiceType, 1));                                                                 // now invoice-based: the same kind of document posts ...
        var vat = Ok(await Tax.CreateTaxAsync(Admin.Id, Company.Id, new TaxInput("VAT", "ضريبة", "VAT")));
        Ok(await Tax.AddRateAsync(Admin.Id, Company.Id, vat.Id, new TaxRateInput(new DateOnly(2026, 1, 1), TaxTreatment.Standard, 16m)));
        await NoDefaultUntaxed(InvoiceType, CommercialDefaults.TaxOperation);
        Ok(await Tax.CreateRuleAsync(Admin.Id, Company.Id, new TaxRuleInput(InvoiceType, CommercialDefaults.TaxOperation, null, null, vat.Id, 10, [], new DateOnly(2026, 1, 1), null)));
        var taxed = Ok(await Approve(await On(InvoiceType, 1, Day, 1m)));                                           // ... unless it carries tax (no tax recognition policy exists before S4d-7): pending, never a guess
        Assert.Empty(await KeyJournals(taxed.Id));
        Assert.Equal((98m, 2L, 0L), (await OnHand(), await EventCount(), await AccountingJournals()));              // both approved, both issued stock, nothing posted
        Assert.Equal(["accounting_effect_missing=2"], await Nonzero());   // the first document is now mapped on a valid trigger but has no journal; the taxed one has none either
    }

    private async Task PendingAfterPrice(decimal price, bool discount, string stateCode)
    {
        await SetupRevenue(true, InvoiceType);
        if (discount) Ok(await Pricing.CreateDiscountAsync(Admin.Id, Company.Id, new DiscountRuleInput("D10", "خصم", "Discount 10", 1, new DateOnly(2026, 1, 1), null, true, 10m, null, null, Item, null)));
        Ok(await Pricing.UpdateEntryAsync(Admin.Id, Company.Id, Prices[Item].Entry, 1, new PriceEntryInput(Item, null, Unit, 0m, price, null)));
        await ApproveMapping(Line(InvoiceType));
        var inv = Ok(await Approve(await On(InvoiceType, 1, Day, 2m)));
        Assert.Equal((CommercialStatus.Approved, 98m, 1L), (inv.Status, await OnHand(), await EventCount()));   // the approval commits and the stock moved
        Assert.Empty(await KeyJournals(inv.Id));
        Assert.Equal(0L, await AccountingJournals());
        Assert.Equal([stateCode + "=1"], await Nonzero());                                                          // S4b keeps the document pending (it blocks the close)
    }

    [PostgresFact]
    public Task A_gross_that_is_not_whole_minor_units_leaves_the_approved_invoice_pending_with_no_journal() => PendingAfterPrice(10.0004m, true, "accounting_effect_missing");   // 2 x 10.0004 = 20.0008 is not whole at 3 decimals: nothing is rounded

    [PostgresFact]
    public Task A_zero_value_invoice_posts_no_empty_journal_and_stays_pending() => PendingAfterPrice(0m, false, "accounting_effect_missing");

    [PostgresFact]
    public async Task A_valid_document_whose_total_exceeds_the_planner_bound_is_refused_with_a_stable_code_and_everything_rolls_back()
    {
        await SetupRevenue(true, InvoiceType);
        await Stock(Item, W1, 2000m, 20000m);                                                                       // enough stock: the refusal comes from the seam, AFTER the stock issue
        Ok(await Pricing.UpdateEntryAsync(Admin.Id, Company.Id, Prices[Item].Entry, 1, new PriceEntryInput(Item, null, Unit, 0m, 1000000000000m, null)));
        await ApproveMapping(Line(InvoiceType));
        var input = new CommercialDocumentInput(InvoiceType, Branch, Party, "jod", Day, 1, null, "s4d4-bound", [new CommercialLineInput(Item, Unit, 800m, W1, null), new CommercialLineInput(Item, Unit, 800m, W1, null)]);   // 2 x 8 x 10^14 = 1.6 x 10^15
        var d = Ok(await Docs.CreateAsync(Admin.Id, Company.Id, input));
        var inv = Ok(await Docs.SubmitAsync(Submitter.Id, Company.Id, d.Id, d.Revision));
        var before = await Everything2();
        Refuses(await Approve(inv), "accounting_amount_out_of_range");
        Assert.Equal(before, await Everything2());
        var doc = await Reload(inv.Id);
        Assert.Equal((CommercialStatus.Submitted, inv.Revision, (string?)null), (doc.Status, doc.Revision, doc.OfficialNumber));
        Assert.Equal((2100m, 0L, 0L), (await OnHand(), await EventCount(), await AccountingJournals()));
        Assert.Empty(await KeyJournals(inv.Id));
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
        await AssertBusinessAuditSound();
    }

    [PostgresFact]
    public async Task A_version_approved_before_the_timing_refusal_existed_is_refused_at_effect_time_for_a_separate_invoice_while_its_delivery_stays_pending_and_nothing_is_left_behind()
    {
        await SetupRevenue(true, InvoiceType, DeliveryType);
        await ApproveMapping(Line(InvoiceType, 1), Line(DeliveryType, 1));                                          // S4a approves this combination (the timing is judged per document, never at mapping approval)
        var order = await ApprovedOrder(10m);
        var delivery = Ok(await Approve(await Submitted(DeliveryType, 2, 4m, From(order, 4m))));
        Assert.Empty(await KeyJournals(delivery.Id));                                                               // the delivery itself approves, pending (asymmetric/unproven pair), nothing posted
        var si = await Submitted(InvoiceType, 2, 4m, From(delivery, 4m, kind: 2));
        var before = await Everything2();
        Refuses(await Approve(si), "cogs_revenue_timing_unproven");                                                 // the separate invoice on invoice-based revenue: refused INSIDE the seam, the whole approval aborts
        Assert.Equal(before, await Everything2());
        var doc = await Reload(si.Id);
        Assert.Equal((CommercialStatus.Submitted, (string?)null), (doc.Status, doc.OfficialNumber));
        Assert.Empty(await KeyJournals(si.Id));
        Assert.Equal(0L, await AccountingJournals());
        await AssertBusinessAuditSound();
    }

    [PostgresFact]
    public async Task A_symmetric_delivery_based_pair_approves_both_documents_pending_with_nothing_posted_because_the_delivery_effect_is_not_wired_yet()
    {
        await SetupRevenue(true, InvoiceType, DeliveryType);
        await ApproveMapping(Line(InvoiceType, 2), Line(DeliveryType, 2));
        var outcomes = new List<(string DocType, AccountingEffectResult Result)>();
        ComposeWith(true, [.. new[] { InvoiceType, DeliveryType }.Select(t => (ICommercialAccountingEffect)new RecordingEffect(new CommercialRevenueAccountingEffect(t, Reg2(), Journal), outcomes))]);
        var order = await ApprovedOrder(10m);
        var delivery = Ok(await Approve(await Submitted(DeliveryType, 2, 4m, From(order, 4m))));
        var si = Ok(await Approve(await Submitted(InvoiceType, 2, 4m, From(delivery, 4m, kind: 2))));
        Assert.Equal((CommercialStatus.Approved, CommercialStatus.Approved), (delivery.Status, si.Status));
        Assert.Equal(0L, await AccountingJournals());                                                               // S4d-5a: the delivery is judged Ok but this effect cannot derive the cumulative recognised state without a migration (S4d-6), so it stays pending; the reconciliation is disabled: nothing posts
        Assert.Equal(96m, await OnHand());
        Assert.Contains(outcomes, o => o.DocType == DeliveryType && o.Result.IsPending && o.Result.Code == CommercialEffectReasons.DeliveryRevenueDisabled);   // L1: the guard in the effect itself returns this outcome for the delivery (removing it would return a different Pending code from the hard-coded invoice trigger)
        Assert.Equal("accounting_delivery_revenue_disabled", CommercialEffectReasons.DeliveryRevenueDisabled);
    }

    [PostgresFact]
    public async Task A_cogs_account_equal_to_the_issue_counter_posts_no_extra_journal_and_a_stale_equality_after_an_inventory_version_change_is_refused_at_effect_time()
    {
        await SetupRevenue(true, InvoiceType);
        await ApproveMapping(Line(InvoiceType, 1, 2, cogs: IssueCounter));                                          // COGS equal to the issue counter (D-325): accepted at approval of the mapping
        var ok = Ok(await Approve(await On(InvoiceType, 1, Day, 1m)));
        Assert.Equal((1L, 2L), (await AccountingJournals(), await Sql<long>($"SELECT count(*) FROM {JE.Table}")));   // ONE revenue journal beside the stock journal, no COGS journal
        Assert.Single(await KeyJournals(ok.Id));
        // the inventory accounting version changes AFTER the mapping was approved: the equality no longer holds
        var cur = await Acc.GetAsync(Company.Id);
        var chart = new ChartOfAccountsService(Resolver, AuditedTx, new AccountUsageGuard(), new FinancialHistoryGuard(), Clock);
        var other = Ok(await chart.CreateAsync(Admin.Id, Company.Id, new AccountInput("5102", null, "حساب", "Account 5102", "expense", null, false, null, null)));
        Ok(await Acc.SaveAsync(Admin.Id, Company.Id, cur.Version!.VersionNo, new InventoryAccountingInput(cur.DefaultInventoryAccountId, cur.ReceiptCounterAccountId, other.Id, [], "moved the issue counter")));
        var stale = await On(InvoiceType, 1, Day, 1m);
        var before = await Everything2();
        Refuses(await Approve(stale), "cogs_clearing_not_supported");
        Assert.Equal(before, await Everything2());
        Assert.Equal((CommercialStatus.Submitted, 1L), ((await Reload(stale.Id)).Status, await AccountingJournals()));
    }

    /// <summary>The second session of the D-348 3(h) test: just before the revenue effect runs (the stock posting of the same approval has already booked its journal under version 1) ANOTHER connection starts saving inventory accounting version 2; this decorator
    /// waits until that session is blocked on the company advisory lock (or has completed, which is the failure), then lets the revenue effect run.</summary>
    private sealed class OtherSessionSavesVersion(ICommercialAccountingEffect inner, Func<Task> startSave, Func<Task<bool>> saveIsBlocked, Func<bool> saveCompleted, Action<bool> record) : ICommercialAccountingEffect
    {
        public string DocType => inner.DocType;
        public async Task<AccountingEffectResult> ApplyAsync(CompanyAuditedWork work, CommercialDocumentView document, SealedAccountingQuote quote, Guid approver, CancellationToken ct = default)
        {
            await startSave();
            var deadline = DateTime.UtcNow.AddSeconds(15); var blocked = false;
            while (DateTime.UtcNow < deadline && !saveCompleted()) { if (blocked = await saveIsBlocked()) break; await Task.Delay(100, ct); }
            record(blocked);
            return await inner.ApplyAsync(work, document, quote, approver, ct);
        }
    }

    [PostgresFact]
    public async Task D348_3h_a_second_session_saving_an_inventory_accounting_version_during_an_approval_waits_for_the_approval_so_the_revenue_judge_sees_the_version_the_stock_posting_used()
    {
        await SetupRevenue(true, InvoiceType);
        await ApproveMapping(Line(InvoiceType, 1, 2, cogs: IssueCounter));                                          // COGS equal to the issue counter K of version 1 (D-325)
        var chart = new ChartOfAccountsService(Resolver, AuditedTx, new AccountUsageGuard(), new FinancialHistoryGuard(), Clock);
        var other = Ok(await chart.CreateAsync(Admin.Id, Company.Id, new AccountInput("5102", null, "حساب", "Account 5102", "expense", null, false, null, null)));
        var cur = await Acc.GetAsync(Company.Id);
        var v1 = cur.Version!.VersionNo;
        Task<ConfigResult<InventoryAccountingView>>? save = null; var sawBlocked = false;
        ComposeWith(true, [new OtherSessionSavesVersion(new CommercialRevenueAccountingEffect(InvoiceType, Reg2(), Journal),
            () => { save = Task.Run(() => Acc.SaveAsync(Admin.Id, Company.Id, v1, new InventoryAccountingInput(cur.DefaultInventoryAccountId, cur.ReceiptCounterAccountId, other.Id, [], "session 2: moved the issue counter mid-approval"))); return Task.CompletedTask; },
            async () => await Sql<long>("SELECT count(*) FROM pg_stat_activity WHERE datname = current_database() AND pid <> pg_backend_pid() AND wait_event_type = 'Lock' AND wait_event = 'advisory'") > 0,
            () => save!.IsCompleted, b => sawBlocked = b)]);
        var inv = await On(InvoiceType, 1, Day, 1m);
        var approved = Ok(await Approve(inv));                                                                       // judged on version 1 (the version the stock posting used): Ok, not cogs_clearing_not_supported
        Assert.True(sawBlocked, "the second session must be waiting on an advisory lock (the company branch lock or the audit-chain lock; either alone serializes) while the approval is open");
        Assert.Equal(CommercialStatus.Approved, approved.Status);
        Assert.Single(await KeyJournals(inv.Id));
        Ok(await save!);                                                                                             // only now does version 2 commit
        Assert.Equal(v1 + 1, (await Acc.GetAsync(Company.Id)).Version!.VersionNo);
    }

    [PostgresFact]
    public async Task A_journal_already_under_the_key_aborts_the_approval_a_cancelled_one_frees_the_key_and_a_reversed_one_keeps_it()
    {
        await SetupRevenue(true, InvoiceType);
        await ApproveMapping(Line(InvoiceType));
        var inv = await On(InvoiceType, 1, Day, 1m);
        JournalLineInput L(Guid account, bool debit) => new(account, null, "jod", debit ? 5m : null, debit ? null : 5m, Branch, null, null, null);
        async Task<Guid> Planted() => Ok(await Journal.CreateAutomaticAsync(Admin.Id, Company.Id, new AutomaticJournalInput(KeyOf(inv.Id), new JournalInput(Day, "planted", Branch, [L(Receivable, true), L(Revenue, false)], null)), false)).Header.Id;
        var planted = await Planted();
        var before = await Everything2();
        Refuses(await Approve(inv), "accounting_effect_inconsistent");                                               // a journal under the key of a document being approved is never taken as ours: the approval aborts, nothing is posted twice
        Assert.Equal(before, await Everything2());
        Assert.Equal(planted, Assert.Single(await KeyJournals(inv.Id)));
        // a Cancelled journal frees the key: the same approval then posts exactly once
        var d = (await Journal.GetAsync(Company.Id, planted))!;
        Ok(await Journal.CancelAsync(Admin.Id, Company.Id, planted, d.Header.Revision));
        Ok(await Approve(inv));
        var all = await KeyJournals(inv.Id);
        Assert.Equal(2, all.Count);                                                                                  // the cancelled one (history, never deleted) and the new Draft
        Assert.Equal([JournalStatus.Draft, JournalStatus.Cancelled], [.. all.Select(j => Journal.GetAsync(Company.Id, j).GetAwaiter().GetResult()!.Header.Status).Order()]);
        // a REVERSED journal keeps the key: a second document of its own never re-posts under it
        var live = all.Single(j => j != planted);
        await Post(live);
        var posted = (await Journal.GetAsync(Company.Id, live))!;
        var rev = Ok(await Journal.ReverseAsync(Admin.Id, Company.Id, live, posted.Header.Revision, new ReversalInput(Day, "reverse")));
        await Post(rev.Header.Id);
        Assert.Equal(JournalStatus.Reversed, (await Journal.GetAsync(Company.Id, live))!.Header.Status);
        Assert.Equal(["accounting_effect_failed=1"], await Nonzero());                                               // S4b: only Reversed or Cancelled journals under the key = failed, never silently re-posted
        // the key stays taken: another automatic journal for it returns the Reversed one and creates nothing (no re-post under a Reversed key, D-327)
        var again = Ok(await Journal.CreateAutomaticAsync(Admin.Id, Company.Id, new AutomaticJournalInput(KeyOf(inv.Id), new JournalInput(Day, "again", Branch, [L(Receivable, true), L(Revenue, false)], null)), false));
        Assert.Equal(live, again.Header.Id);
        Assert.Equal(2, (await KeyJournals(inv.Id)).Count);
        Refuses(await Docs.ApproveAsync(Approver.Id, Company.Id, inv.Id, (await Reload(inv.Id)).Revision), "document_not_submitted");
    }

    [PostgresFact]
    public async Task A_cancel_is_refused_on_the_journal_key_alone_for_an_approved_document_with_no_physical_event_and_allowed_again_once_the_journal_is_cancelled()
    {
        await SetupRevenue(true, InvoiceType);                                                                       // no mapping: the separate invoice approves pending (no accounting effect), with no physical event of its own
        var order = await ApprovedOrder(10m);
        var delivery = Ok(await Approve(await Submitted(DeliveryType, 2, 4m, From(order, 4m))));
        var si = Ok(await Approve(await Submitted(InvoiceType, 2, 4m, From(delivery, 4m, kind: 2))));
        Assert.Equal((1L, 0L), (await EventCount(), await AccountingJournals()));                                    // only the delivery's physical event
        var id = Ok(await Journal.CreateAutomaticAsync(Admin.Id, Company.Id, new AutomaticJournalInput(KeyOf(si.Id), new JournalInput(Day, "planted", Branch,
            [new JournalLineInput(Receivable, null, "jod", 5m, null, Branch, null, null, null), new JournalLineInput(Revenue, null, "jod", null, 5m, Branch, null, null, null)], null)), false)).Header.Id;
        Refuses(await Docs.CancelAsync(Admin.Id, Company.Id, si.Id, si.Revision, "mistake"), "document_has_effects");   // the service check on the journal key alone (plan risk 9: a database guard comes with S4d-6)
        var d = (await Journal.GetAsync(Company.Id, id))!;
        Ok(await Journal.CancelAsync(Admin.Id, Company.Id, id, d.Header.Revision));                                  // a Cancelled journal frees the key: the effect no longer blocks (the link of the separate invoice still does)
        Refuses(await Docs.CancelAsync(Admin.Id, Company.Id, si.Id, si.Revision, "mistake"), "document_has_links");
    }

    [PostgresFact]
    public async Task A_type_without_an_accounting_registration_is_unaffected_and_a_second_approval_of_the_same_revision_cannot_post_twice()
    {
        await SetupRevenue(true, DeliveryType);                                                                      // only the DELIVERY type is registered with the seam
        await ApproveMapping(Line(InvoiceType));
        var inv = Ok(await Approve(await On(InvoiceType, 1, Day, 1m)));
        Assert.Equal((99m, 0L), (await OnHand(), await AccountingJournals()));                                  // approved and issued stock as before, no accounting effect for an unregistered type
        Refuses(await Approve(inv), "document_not_submitted");                                                       // an approved document cannot be approved again (so no second journal can ever be attempted)
        Assert.Equal(0L, await AccountingJournals());
    }
}

/// <summary>
/// Phase 3.13 S4d-4 atomicity: a forced failure at EVERY step of the approval of a direct invoice (the status update, the number, the Approved audit event, the stock document, the physical event and its audit event, and every accounting step: the journal header, its lines, its audit event,
/// then a throw after the effect and a refusal after the effect) rolls back approval, number, stock issue, cost, journals and audit together; and the same document then approves once, with exactly one revenue journal. Test composition only. Disposable cluster only.
/// </summary>
public class CommercialRevenueEffectAtomicityTests : RevenueEffectBase
{
    private async Task<(CommercialDocumentView Invoice, string Before)> Ready()
    {
        await SetupRevenue(true, InvoiceType);
        await ApproveMapping(Line(InvoiceType));
        var inv = await On(InvoiceType, 1, Day, 2m);
        return (inv, await Everything2());
    }

    private async Task AssertNothingLeft(CommercialDocumentView inv, string before)
    {
        Assert.Equal(before, await Everything2());
        var doc = await Reload(inv.Id);
        Assert.Equal((CommercialStatus.Submitted, inv.Revision, (string?)null), (doc.Status, doc.Revision, doc.OfficialNumber));
        Assert.Equal(100m, await OnHand());
        Assert.Equal(0L, await AccountingJournals());
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
        await AssertBusinessAuditSound();
    }

    private async Task AssertApprovesOnce(CommercialDocumentView inv)
    {
        Ok(await Approve(inv));
        var id = Assert.Single(await KeyJournals(inv.Id));
        Assert.Equal([(Receivable, 20m, 0m), (Revenue, 0m, 20m)], await LinesOf(id));
        Assert.Equal((98m, 1L, 1L), (await OnHand(), await EventCount(), await AccountingJournals()));
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
        await AssertBusinessAuditSound();
    }

    private async Task Forced(string table, string when, string op = "INSERT", string? inside = null)
    {
        var (inv, before) = await Ready();
        var function = inside is null ? FailFunction : $"CREATE FUNCTION zz_forced_failure() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN IF {inside} THEN RAISE EXCEPTION 'forced failure' USING ERRCODE = 'P0001'; END IF; RETURN NEW; END $$;";
        await Sql(function + $" CREATE TRIGGER zz_forced_failure BEFORE {op} ON {table} FOR EACH ROW {when} EXECUTE FUNCTION zz_forced_failure();");
        var r = await Approve(inv);
        Assert.Equal((ConfigStatus.Conflict, "invariant_violation"), (r.Status, r.Code));
        await AssertNothingLeft(inv, before);
        await Sql($"DROP TRIGGER zz_forced_failure ON {table}; DROP FUNCTION zz_forced_failure();");
        await AssertApprovesOnce(inv);
    }

    [PostgresFact] public Task A_failure_of_the_status_update_leaves_nothing() => Forced(CD.Table, $"WHEN (OLD.{CD.Status} = 2 AND NEW.{CD.Status} = 3)", "UPDATE");
    [PostgresFact] public Task A_failure_issuing_the_number_leaves_nothing() => Forced(NI.Table, "");
    [PostgresFact] public Task A_failure_of_the_Approved_audit_event_leaves_nothing() => Forced(Audit_.Table, $"WHEN (NEW.{Audit_.EventType} = {CommercialAuditEvents.Approved})");
    [PostgresFact] public Task A_failure_inserting_the_stock_document_leaves_nothing() => Forced(SD.Table, "");
    [PostgresFact] public Task A_failure_inserting_the_physical_event_leaves_nothing() => Forced(PE.Table, "");
    [PostgresFact] public Task A_failure_of_the_audit_event_of_the_physical_event_leaves_nothing() => Forced(Audit_.Table, $"WHEN (NEW.{Audit_.EventType} = {CommercialAuditEvents.PhysicalEventRecorded})");
    [PostgresFact] public Task A_failure_inserting_the_revenue_journal_header_leaves_nothing() => Forced(JE.Table, $"WHEN (NEW.{JE.SourceKey} LIKE 'commdoc:%:accounting:%')");
    [PostgresFact] public Task A_failure_inserting_the_revenue_journal_lines_leaves_nothing() => Forced(JL.Table, "", inside: $"EXISTS (SELECT 1 FROM {JE.Table} j WHERE j.{JE.Id} = NEW.{JL.Entry} AND j.{JE.SourceKey} LIKE 'commdoc:%:accounting:%')");
    [PostgresFact] public Task A_failure_of_the_audit_event_of_the_revenue_journal_leaves_nothing() => Forced(Audit_.Table, "", inside: $"NEW.{Audit_.EventType} = {LedgerAuditEvents.JournalCreated} AND EXISTS (SELECT 1 FROM {Audit_.Table} a WHERE a.{Audit_.EventType} = {LedgerAuditEvents.JournalCreated})");   // the second JournalCreated event of the approval (the first is the stock journal's)

    private sealed class FaultyEffect(ICommercialAccountingEffect inner, bool throwAfter, bool refuseAfter) : ICommercialAccountingEffect
    {
        public string DocType => inner.DocType;
        public async Task<AccountingEffectResult> ApplyAsync(CompanyAuditedWork work, CommercialDocumentView document, SealedAccountingQuote quote, Guid approver, CancellationToken ct = default)
        {
            var r = await inner.ApplyAsync(work, document, quote, approver, ct);   // the effect has written its journal and audit events
            if (throwAfter) throw new InvalidOperationException("forced failure after the effect");
            return refuseAfter ? AccountingEffectResult.Refused("forced_refusal") : r;
        }
    }

    private async Task Faulty(bool throwAfter, bool refuseAfter)
    {
        var (inv, before) = await Ready();
        ComposeWith(true, [new FaultyEffect(new CommercialRevenueAccountingEffect(InvoiceType, Reg2(), Journal), throwAfter, refuseAfter)]);
        var faulty = Docs;
        if (throwAfter) { try { await faulty.ApproveAsync(Approver.Id, Company.Id, inv.Id, inv.Revision); } catch (InvalidOperationException) { } }
        else Refuses(await Approve(inv), "forced_refusal");
        await AssertNothingLeft(inv, before);
        Compose(true, InvoiceType);
        await AssertApprovesOnce(inv);
    }

    [PostgresFact] public Task An_exception_after_the_accounting_effect_rolls_back_everything() => Faulty(true, false);
    [PostgresFact] public Task A_refusal_after_the_accounting_effect_rolls_back_everything() => Faulty(false, true);
}
