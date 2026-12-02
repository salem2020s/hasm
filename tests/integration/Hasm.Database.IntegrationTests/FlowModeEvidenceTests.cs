using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CommercialAccounting;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.FlowMode;
using Hasm.Infrastructure.Inventory;
using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.Purchasing;
using CA = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Account;
using CL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentLine;
using JE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;
using Pol = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CompanyFlowModePolicy;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Phase 3.13 slice S4c (D-331, no migration): the AG-5 evidence provider that lifts <c>both_modes_requires_reconciliation_evidence</c>. EMPTY = the reconciliation report is Complete with zero findings in the physical, stock valuation and commercial
/// sections, evaluated on the transaction of the policy submit or approval itself. A section that is only VACUOUSLY empty (no executing sales type registered, production today) is refused (D-327 caution). Real company database on the
/// disposable cluster; tampering uses direct SQL as the owner with the user triggers switched off for one statement, then restores the row.
/// </summary>
public class FlowModeEvidenceTests : ExecutionGatesBase
{
    private const string Sales = BusinessFlows.SalesOutbound;

    /// <summary>Remembers the last answer of the real provider so the tests can name the sections of a refusal (the service itself only answers the one client code).</summary>
    private sealed class Capture(IFlowModeEvidence inner) : IFlowModeEvidence
    {
        public string? Last;
        public async Task<string?> RefusalAsync(CompanyAuditedWork work, string flow, CancellationToken ct) => Last = await inner.RefusalAsync(work, flow, ct);
    }

    private Capture Evidence = null!;
    private FlowModePolicyService Policy = null!;
    private CommercialAccountingService Mapping = null!;
    private Guid Revenue, Receivable, Unbilled;
    private Hasm.Infrastructure.Identity.UserRecord? poster;
    private readonly List<(string Table, string Set, string Where)> pending = [];

    private async Task Prepare(ICommercialDocumentTypeRegistry? registry = null)
    {
        await Setup2(stocked: 0m);
        Evidence = new Capture(new ReconciliationFlowModeEvidence(new CommercialPhysicalEffectRegistry(RealEffects()), registry ?? Reg2()));
        Policy = new FlowModePolicyService(Resolver, AuditedTx, Clock, Evidence);
        Mapping = new CommercialAccountingService(Resolver, AuditedTx, Reg2(), Clock);
        var chart = new ChartOfAccountsService(Resolver, AuditedTx, new AccountUsageGuard(), new FinancialHistoryGuard(), Clock);
        Guid Make(string code, string type) { var r = chart.CreateAsync(Admin.Id, Company.Id, new AccountInput(code, null, "حساب", "Account " + code, type, null, false, null, null)).GetAwaiter().GetResult(); Assert.True(r.IsOk, r.Code); return r.Value!.Id; }
        Revenue = Make("4101", "revenue"); Receivable = Make("1201", "asset"); Unbilled = Make("1202", "asset");
        await Seed(100m, 1000m);   // opening stock through a real posted receipt and its posted journal, so the costing ledger agrees with the inventory account
    }

    private static T V<T>(ConfigResult<T> r) { Assert.True(r.IsOk, $"{r.Status} {r.Code}"); return r.Value!; }

    private async Task<ConfigResult<FlowModeDraftView>> BothSubmit(FlowModePolicyService? policy = null)
    {
        policy ??= Policy;
        var d = V(await policy.CreateDraftAsync(Admin.Id, Company.Id, new FlowModeDraftInput(Sales, true, true, "both", "accepted: RR-1")));
        return await policy.SubmitAsync(Admin.Id, Company.Id, d.Id, d.Revision);
    }

    private static void Refused<T>(ConfigResult<T> r) => Assert.Equal((ConfigStatus.Conflict, "both_modes_requires_reconciliation_evidence"), (r.Status, r.Code));

    private async Task PostAllDraftJournals()
    {
        poster ??= (await Member([PermissionCatalog.Codes.JournalView, PermissionCatalog.Codes.JournalPost], ScopeKind.Company, null)).User;
        foreach (var id in await SqlList<Guid>($"SELECT {JE.Id} FROM {JE.Table} WHERE {JE.Status} = 1 ORDER BY {JE.Id}"))
        {
            var d = (await Journal.GetAsync(Company.Id, id))!;
            var submitted = V(await Journal.SubmitAsync(Admin.Id, Company.Id, id, d.Header.Revision));
            Assert.Equal(JournalStatus.Posted, V(await Journal.PostAsync(poster.Id, Company.Id, id, submitted.Header.Revision, false)).Header.Status);
        }
    }

    private async Task Seed(decimal quantity, decimal amount)
    {
        var created = V(await StockDocs.CreateAsync(Submitter.Id, Company.Id, new StockDocumentInput((int)StockDocType.Receipt, null, W1, "2026-03-10", "evidence-seed", null, [new StockLineInput(Item, Unit, quantity, null)])));
        var submitted = V(await StockDocs.SubmitAsync(Submitter.Id, Company.Id, created.Id, created.Revision));
        var approved = V(await StockDocs.ApproveAsync(Approver.Id, Company.Id, created.Id, submitted.Revision));
        V(await Posting.PostAsync(Approver.Id, Company.Id, created.Id, approved.Revision, new StockPostInput([new StockPostLineInput(1, amount)])));
        await PostAllDraftJournals();
    }

    private async Task ApproveMapping(bool invoiceOnly = false)
    {
        MappingLineInput Line(string type, int trigger) => new(type, trigger, 0, 2, Revenue, Receivable, trigger == 2 ? Unbilled : null, null, null, null);
        var draft = V(await Mapping.CreateDraftAsync(Admin.Id, Company.Id, new MappingDraftInput("s4c", invoiceOnly ? [Line(InvoiceType, 1)] : [Line(InvoiceType, 1), Line(DeliveryType, 2)])));
        var submitted = V(await Mapping.SubmitAsync(Admin.Id, Company.Id, draft.Id, draft.Revision));
        V(await Mapping.ApproveAsync(Approver.Id, Company.Id, submitted.Id, submitted.Revision));
    }

    private JournalInput Entry(Guid debit, Guid credit)
    {
        JournalLineInput Line(Guid account, bool isDebit) => new(account, null, "jod", isDebit ? 5m : null, isDebit ? null : 5m, Branch, null, null, null);
        return new JournalInput(Day, "s4c", Branch, [Line(debit, true), Line(credit, false)], null);
    }

    private async Task KeyJournalPosted(Guid document)
    {
        V(await Journal.CreateAutomaticAsync(Admin.Id, Company.Id, new AutomaticJournalInput(CommercialAccountingEventKey.Of(document, CommercialAccountingEventKey.Revenue), Entry(Receivable, Revenue)), false));
        await PostAllDraftJournals();
    }

    private async Task Tamper(string table, string set, string where, string restoreSet)
    {
        await Sql($"ALTER TABLE {table} DISABLE TRIGGER USER; UPDATE {table} SET {set} WHERE {where}; ALTER TABLE {table} ENABLE TRIGGER USER");
        pending.Add((table, restoreSet, where));
    }

    private async Task Restore()
    {
        foreach (var (table, set, where) in pending) await Sql($"ALTER TABLE {table} DISABLE TRIGGER USER; UPDATE {table} SET {set} WHERE {where}; ALTER TABLE {table} ENABLE TRIGGER USER");
        pending.Clear();
    }

    private async Task<long> PolicyRows() => await Sql<long>($"SELECT count(*) FROM {Pol.Table}");

    /// <summary>The provider's answer for a fresh both-modes submit (a refusal text, or null when it was accepted; the accepted draft is cancelled again).</summary>
    private async Task<string?> EvidenceNow()
    {
        var d = V(await Policy.CreateDraftAsync(Admin.Id, Company.Id, new FlowModeDraftInput(Sales, true, true, "probe", "accepted: RR-1")));
        var r = await Policy.SubmitAsync(Admin.Id, Company.Id, d.Id, d.Revision);
        if (r.IsOk) V(await Policy.CancelAsync(Admin.Id, Company.Id, d.Id, r.Value!.Revision));
        return Evidence.Last;
    }

    [PostgresFact]
    public async Task A_vacuously_empty_commercial_section_is_never_evidence_a_registry_with_an_executing_type_is_and_single_modes_never_ask_the_provider()
    {
        // the production composition: only purchase_order (role 0), no executing sales type
        var production = new CommercialDocumentTypeRegistry([PurchaseDocumentTypes.PurchaseOrder], null, null, [(PurchaseDocumentTypes.PurchaseOrder, PhysicalRole.None)]);
        await Prepare(production);
        Refused(await BothSubmit());
        Assert.Equal(ReconciliationFlowModeEvidence.VacuousCommercialTrack, Evidence.Last);
        Assert.Equal(0L, await PolicyRows());
        // the SAME company and data with a registry that declares executing types: the vacuity was the only reason
        var capture = new Capture(new ReconciliationFlowModeEvidence(new CommercialPhysicalEffectRegistry(RealEffects()), Reg2()));
        var real = new FlowModePolicyService(Resolver, AuditedTx, Clock, capture);
        Refused(await BothSubmit(real));                                                                       // D-331 L1 (S4d-4): executing types with NO approved mapping are not evidence either
        Assert.Equal(ReconciliationFlowModeEvidence.MappingNotEvidenced, capture.Last);
        await ApproveMapping();
        Assert.Equal(FlowModeDraftStatus.Submitted, V(await BothSubmit(real)).Status);
        Assert.Null(capture.Last);
        // a single-mode policy never asks the provider (a vacuous company may still choose one mode)
        capture.Last = "untouched";
        var one = V(await real.CreateDraftAsync(Admin.Id, Company.Id, new FlowModeDraftInput(Sales, true, false, "direct", null)));
        Assert.Equal(FlowModeDraftStatus.Submitted, V(await real.SubmitAsync(Admin.Id, Company.Id, one.Id, one.Revision)).Status);
        Assert.Equal("untouched", capture.Last);
    }

    [PostgresFact]
    public async Task Both_modes_are_refused_until_every_section_is_complete_and_empty_accepted_after_and_a_submitted_draft_is_judged_again_at_the_approval()
    {
        await Prepare();
        await ApproveMapping();                                                                                // D-331 L1 (S4d-4): every executing type has a line in the effective mapping, or nothing is evidence
        var journalsBefore = await Sql<long>($"SELECT count(*) FROM {JE.Table}");
        // nothing pending, consistent books, executing types registered: the evidence holds; this draft stays submitted (stale-evidence candidate)
        var stale = V(await BothSubmit());
        Assert.Null(Evidence.Last);
        Assert.Equal(journalsBefore, await Sql<long>($"SELECT count(*) FROM {JE.Table}"));   // the evaluation wrote no journal

        // an approved direct invoice: its stock journal is a draft (physical and valuation findings) and it has no accounting mapping (commercial finding)
        var invoice = await ApprovedOf(InvoiceType, 1, Item, Unit, 2m);
        Refused(await BothSubmit());
        Assert.Equal("reconciliation_not_empty:stock_valuation,physical_track,commercial_accounting", Evidence.Last);
        // stale evidence is refused: the draft submitted while clean is judged AGAIN at its approval, on the data of that moment
        Refused(await Policy.ApproveAsync(Approver.Id, Company.Id, stale.Id, stale.Revision));
        Assert.Equal(0L, await PolicyRows());

        await PostAllDraftJournals();   // physical and valuation are clean now
        Refused(await BothSubmit());
        Assert.Equal("reconciliation_not_empty:commercial_accounting", Evidence.Last);   // mapped, the effect was not created
        await KeyJournalPosted(invoice.Id);   // the S4d effect is not built: a posted journal under the event key stands in for it
        Assert.Null(await EvidenceNow());
        V(await Policy.ApproveAsync(Approver.Id, Company.Id, stale.Id, stale.Revision));
        Assert.Equal(1L, await PolicyRows());
        Assert.True(await Policy.EffectiveAsync(Company.Id, Sales) is { AllowDirect: true, AllowSeparate: true });
    }

    [PostgresFact]
    public async Task Every_executing_type_needs_a_line_in_the_effective_approved_mapping_or_a_clean_section_is_not_evidence_D331_L1()
    {
        await Prepare();
        Assert.Equal(ReconciliationFlowModeEvidence.MappingNotEvidenced, await EvidenceNow());   // clean books, executing types registered, NO approved mapping at all
        await ApproveMapping(invoiceOnly: true);
        Assert.Equal(ReconciliationFlowModeEvidence.MappingNotEvidenced, await EvidenceNow());   // the effective version has a line for the invoice type but none for the delivery type
        await ApproveMapping();                                                                  // version 2 (the effective one) covers both executing types
        Assert.Null(await EvidenceNow());
        Assert.Equal(0L, await PolicyRows());                                                    // the probes only evaluate: nothing was approved or stored
    }

    [PostgresFact]
    public async Task Each_section_alone_blocks_the_evidence_and_the_restore_of_the_tampering_makes_it_hold_again()
    {
        await Prepare();
        await ApproveMapping();
        var invoice = await ApprovedOf(InvoiceType, 1, Item, Unit, 2m);
        await PostAllDraftJournals();
        await KeyJournalPosted(invoice.Id);
        Assert.Null(await EvidenceNow());   // the baseline: clean and complete
        var line = Guid.Parse(await Sql<string>($"SELECT {CL.Id}::text FROM {CL.Table} WHERE {CL.DocumentId} = '{invoice.Id}'"));

        async Task Case(Func<Task> tamper, string expected)
        {
            try
            {
                await tamper();
                Assert.Equal(expected, await EvidenceNow());
                Refused(await BothSubmit());
            }
            finally { await Restore(); }
            Assert.Null(await EvidenceNow());
        }

        // physical track alone: the executed quantity of the line no longer matches
        await Case(() => Tamper(CL.Table, $"{CL.Quantity} = 1", $"{CL.Id} = '{line}'", $"{CL.Quantity} = 2"), "reconciliation_not_empty:physical_track");
        // commercial accounting alone: the journal under the event key is reversed (a reversed event is a failed effect)
        var key = CommercialAccountingEventKey.Of(invoice.Id, CommercialAccountingEventKey.Revenue);
        var journal = await Sql<string>($"SELECT {JE.Id}::text FROM {JE.Table} WHERE {JE.SourceKey} = '{key}'");
        await Case(() => Tamper(JE.Table, $"{JE.Status} = 5", $"{JE.Id} = '{journal}'", $"{JE.Status} = 4"), "reconciliation_not_empty:commercial_accounting");
        // stock valuation alone: a posted manual journal on the inventory account that the costing ledger does not know
        var stockAccount = Guid.Parse(await Sql<string>($"SELECT {CA.Id}::text FROM {CA.Table} WHERE {CA.Code} = '1301'"));
        V(await Journal.CreateAutomaticAsync(Admin.Id, Company.Id, new AutomaticJournalInput("evidence:valuation", Entry(stockAccount, Revenue)), false));
        await PostAllDraftJournals();
        Assert.Equal("reconciliation_not_empty:stock_valuation", await EvidenceNow());
        Refused(await BothSubmit());
        // review M1 of PR 376: a difference dated AFTER today is seen too (the valuation is open-ended, not as of the clock)
        var manual = await Sql<string>($"SELECT {JE.Id}::text FROM {JE.Table} WHERE {JE.SourceKey} = 'evidence:valuation'");
        var original = await Sql<string>($"SELECT {JE.Date}::text FROM {JE.Table} WHERE {JE.Id} = '{manual}'");
        try
        {
            await Tamper(JE.Table, $"{JE.Date} = '2099-01-01'", $"{JE.Id} = '{manual}'", $"{JE.Date} = '{original}'");
            Assert.Equal("reconciliation_not_empty:stock_valuation", await EvidenceNow());
            Refused(await BothSubmit());
        }
        finally { await Restore(); }
        Assert.Equal("reconciliation_not_empty:stock_valuation", await EvidenceNow());
    }
}
