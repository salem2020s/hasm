using System.Reflection;
using System.Text.RegularExpressions;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CommercialAccounting;
using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.Taxes;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// Phase 3.13 S4d-6d, the parts of the unbilled reconciliation effect that need no database: the judge lifts the invoice side of the symmetric pair ONLY when told to (default fail closed) and changes no other cell; the effect and its record store write only the two 0053 record tables and touch no inventory, stock or ledger-posting table;
/// production never switches the reconciliation on; the journal-path protection of design 3.5a is called by exactly the six named methods (and the creation path), each BEFORE the first step the design forbids (reflection count on top: a new journal mutation method fails here); the new texts exist in both languages.
/// </summary>
public class CommercialReconciliationEffectUnitTests
{
    private static readonly Guid Counter = Guid.Parse("00000000-0000-0000-0000-0000000000c1");
    private static MappingLineView Line(string type, int revenue, bool unbilled = true, Guid? receivable = null) => new(type, revenue, 0, 2, Guid.NewGuid(), receivable ?? Guid.NewGuid(), unbilled ? Guid.NewGuid() : null, null, null, null);
    private static readonly TaxRecognitionSnapshot Untaxed = new(TaxRecognitionOperation.SalesOutput, true, [new(1, false, [])]);

    private static EffectJudgment Judge(CarrierDocumentRole role, CarrierFlowMode mode, MappingLineView? mine, MappingLineView? paired, bool reconciliation) =>
        CommercialEffectJudge.Judge(new EffectJudgeInput(role, mode, mine, paired, new InventoryIssueCounterState(true, Counter), Untaxed, ReconciliationEnabled: reconciliation));

    private static string Root()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "backend"))) dir = dir.Parent;
        Assert.NotNull(dir);
        return dir!.FullName;
    }

    private static string Source(params string[] parts) => File.ReadAllText(Path.Combine([Root(), "src", "backend", "Hasm.Infrastructure", .. parts]));

    /// <summary>The code of a source file without its comment lines (the rules below are about statements, not about prose).</summary>
    private static string Code(string text) => string.Join("\n", text.Split('\n').Where(l => !l.TrimStart().StartsWith("//", StringComparison.Ordinal)));

    [Fact]
    public void The_judge_lifts_the_invoice_side_of_a_symmetric_pair_only_when_the_reconciliation_is_enabled_and_no_other_cell_changes()
    {
        var invoice = Line("sales_invoice", 2); var delivery = Line("sales_delivery", 2);
        var off = Judge(CarrierDocumentRole.Invoice, CarrierFlowMode.Separate, invoice, delivery, false);
        Assert.Equal((EffectJudgmentKind.Pending, CommercialEffectReasons.DeliveryRevenueDisabled), (off.Kind, off.Reason));          // the default: still disabled
        var on = Judge(CarrierDocumentRole.Invoice, CarrierFlowMode.Separate, invoice, delivery, true);
        Assert.True(on.IsOk);
        Assert.Equal(CarrierKind.UnbilledReconciliation, on.Carrier!.Revenue.Kind);
        // Q10: the receivable is the invoice type's, the unbilled account the delivery type's: either missing is Pending (a missing configuration), never an Ok
        Assert.Equal(CommercialEventCarrierReasons.ConfigurationMissing, Judge(CarrierDocumentRole.Invoice, CarrierFlowMode.Separate, invoice, Line("sales_delivery", 2, unbilled: false), true).Reason);
        Assert.Equal(CommercialEventCarrierReasons.ConfigurationMissing, Judge(CarrierDocumentRole.Invoice, CarrierFlowMode.Separate, invoice, null, true).Reason);
        Assert.Equal(CommercialEventCarrierReasons.ConfigurationMissing, Judge(CarrierDocumentRole.Invoice, CarrierFlowMode.Separate, invoice with { ReceivableAccountId = Guid.Empty }, delivery, true).Reason);
        // every other cell is unchanged by the switch: the separate (1,1) invoice stays refused, an asymmetric pair stays unresolved, the direct invoice and the delivery are judged as before
        foreach (var (role, mode, mine, paired) in new (CarrierDocumentRole, CarrierFlowMode, MappingLineView?, MappingLineView?)[]
                 {
                     (CarrierDocumentRole.Invoice, CarrierFlowMode.Separate, Line("sales_invoice", 1, false), Line("sales_delivery", 1, false)),
                     (CarrierDocumentRole.Invoice, CarrierFlowMode.Separate, Line("sales_invoice", 1, false), Line("sales_delivery", 2)),
                     (CarrierDocumentRole.Invoice, CarrierFlowMode.Separate, Line("sales_invoice", 2), Line("sales_delivery", 1, false)),
                     (CarrierDocumentRole.Invoice, CarrierFlowMode.Direct, Line("sales_invoice", 1, false), null),
                     (CarrierDocumentRole.Invoice, CarrierFlowMode.Direct, Line("sales_invoice", 2), Line("sales_delivery", 2)),
                     (CarrierDocumentRole.Delivery, CarrierFlowMode.Separate, Line("sales_delivery", 2), Line("sales_invoice", 2)),
                     (CarrierDocumentRole.Delivery, CarrierFlowMode.Separate, Line("sales_delivery", 1, false), Line("sales_invoice", 1, false)),
                     (CarrierDocumentRole.Delivery, CarrierFlowMode.Direct, Line("sales_delivery", 2), null),
                 })
        {
            var a = Judge(role, mode, mine, paired, false); var b = Judge(role, mode, mine, paired, true);
            Assert.Equal((a.Kind, a.Reason), (b.Kind, b.Reason));
        }
        Assert.Equal(CommercialEffectReasons.CogsRevenueTimingUnproven, Judge(CarrierDocumentRole.Invoice, CarrierFlowMode.Separate, Line("sales_invoice", 1, false), Line("sales_delivery", 1, false), true).Reason);
    }

    [Fact]
    public void The_reconciliation_is_off_by_default_and_no_production_source_switches_it_on()
    {
        var ctor = typeof(CommercialRevenueAccountingEffect).GetConstructors().Single();
        var flag = ctor.GetParameters().Single(p => p.Name == "reconcileSeparateInvoices");
        Assert.True(flag.HasDefaultValue); Assert.Equal(false, flag.DefaultValue);
        Assert.Equal(false, typeof(EffectJudgeInput).GetConstructors().Single().GetParameters().Single(p => p.Name == "ReconciliationEnabled").DefaultValue);
        var src = Path.Combine(Root(), "src", "backend");
        foreach (var f in Directory.GetFiles(src, "*.cs", SearchOption.AllDirectories).Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")))
        {
            var text = Code(File.ReadAllText(f));
            Assert.DoesNotMatch(@"reconcileSeparateInvoices\s*:\s*true", text);
            if (Path.GetFileName(f) is not ("CommercialRevenueAccountingEffect.cs" or "CommercialReconciliationEffect.cs")) Assert.DoesNotContain("CommercialRevenueAccountingEffect(", text);   // production composes no accounting effect: the one constructor call site is a test composition
            if (Path.GetFileName(f) is not "CommercialEffectJudge.cs" and not "CommercialRevenueAccountingEffect.cs") Assert.DoesNotMatch(@"ReconciliationEnabled\s*:\s*true", text);
        }
        Assert.Empty(new CommercialAccountingEffectRegistry([]).AccountingTypes);   // the registry the API composes is empty (CommercialEndpoints): nothing is reached
        Assert.Contains("new CommercialAccountingEffectRegistry([])", File.ReadAllText(Path.Combine(src, "Hasm.Api", "Company", "CommercialEndpoints.cs")));
    }

    [Fact]
    public void The_effect_and_its_store_write_only_the_two_record_tables_and_touch_no_inventory_stock_or_posting_table()
    {
        foreach (var name in new[] { "CommercialReconciliationEffect.cs", "RevenueRecognitionRecordStore.cs", "RevenueJournalProtection.cs" })
        {
            var text = Code(Source("CommercialAccounting", name));
            foreach (var banned in new[] { "StockPosting", "StockDocument", "DocumentPhysicalEvent", "IssueLineRecord", "InventoryAccounting", "CostOperation", "PostingLine", "UPDATE ", "DELETE ", "TRUNCATE" })
                Assert.DoesNotContain(banned, text, StringComparison.Ordinal);
            foreach (var m in Regex.Matches(text, @"INSERT INTO \{(\w+)\.Table\}").Cast<Match>()) Assert.Contains(m.Groups[1].Value, new[] { "RR", "RRL" });
        }
        var store = Code(Source("CommercialAccounting", "RevenueRecognitionRecordStore.cs"));
        Assert.Equal(3, Regex.Matches(store, "INSERT INTO").Count);                       // the header, the kind 2 line and (S4d-5b) the kind 1 line, nothing else
        var effect = Code(Source("CommercialAccounting", "CommercialReconciliationEffect.cs"));
        Assert.DoesNotContain("INSERT", effect); Assert.DoesNotContain("SELECT", effect); // the effect itself speaks SQL only through the store and the journal service
        // order of the steps: replay and judgment first (in the caller), then amounts, links, plan, the per-line judge, the period gate, and only then the first write
        string[] order = ["ReplayAsync(", "LineIdsAsync(", "InvoiceLinksAsync(", "RecognitionsAsync(", "HistoryAsync(", "CommercialReconciliationPlanner.Plan(", "CommercialReconciliationJudge.Judge(", "FiscalPeriodGate.CheckAsync(", "NextAttemptAsync(", "journal.CreateInWorkAsync(", "InsertHeaderAsync(", "InsertReconciliationLineAsync(", "AppendAuditAsync("];
        var at = order.Select(o => effect.IndexOf(o, StringComparison.Ordinal)).ToArray();
        Assert.DoesNotContain(-1, at);
        Assert.Equal(at.OrderBy(x => x), at);
        // one journal per event, the key is the reconciliation key and the date is the DOCUMENT date
        Assert.Contains("DocumentSource.Automatic", effect); Assert.Contains("document.DocumentDate", effect);
        Assert.Equal(1, Regex.Matches(effect, @"catch \(").Count);
        Assert.DoesNotContain("catch (ArgumentException", effect); Assert.DoesNotContain("catch (Exception", effect);   // malformed input is never swallowed
    }

    private static readonly string[] Mutations =
    [
        "CancelAsync", "CancelInWorkAsync", "CreateAsync", "CreateAutomaticAsync", "CreateDraftAsync", "CreateInWorkAsync", "DecideAsync", "PostAsync", "ReverseAsync", "ReverseInWorkAsync", "SubmitAsync", "UpdateDraftAsync", "WithdrawAsync",
    ];

    [Fact]
    public void The_journal_service_has_exactly_the_known_mutation_methods_and_the_named_paths_call_the_protection_right_after_the_row_lock()
    {
        // a reflection count ON TOP of the named list: a new journal mutation method fails here and must be reviewed against design 3.5a
        var methods = typeof(JournalService).GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(m => m.ReturnType.IsGenericType && m.ReturnType.GetGenericTypeDefinition() == typeof(Task<>) && m.ReturnType.GetGenericArguments()[0].ToString().Contains("JournalEntryView")).Select(m => m.Name).Where(n => n is not ("GetAsync" or "FindBySourceKeyAsync")).Order(StringComparer.Ordinal).ToList();   // the two readers are the only non-mutating methods of that shape
        Assert.Equal(Mutations.Order(StringComparer.Ordinal), methods);
        var text = Source("Ledger", "JournalService.cs");
        string Body(string name)
        {
            var start = Regex.Match(text, $@"(public|internal) async Task<[^>]*(<[^>]*>)?> {name}\(");
            if (!start.Success) start = Regex.Match(text, $@"(public|internal) Task<[^>]*(<[^>]*>)?> {name}\(");
            Assert.True(start.Success, name);
            var next = Regex.Match(text[(start.Index + 10)..], @"\n    (public|internal|private) ");
            return text[start.Index..(start.Index + 10 + (next.Success ? next.Index : text.Length - start.Index - 10))];
        }
        // the six named paths of 3.5a (the guard sits between RequireAsync and the first later step) ...
        foreach (var (name, firstLater) in new[] { ("UpdateDraftAsync", "PrepareHeaderAsync("), ("WithdrawAsync", "ReturnToDraftAsync("), ("CancelInWorkAsync", "SetStatusAsync("), ("DecideAsync", "DocumentApprovals.PlanAsync("), ("ReverseInWorkAsync", "LoadViewAsync("), ("PostAsync", "FiscalPeriodGate.CheckAsync(") })
        {
            var b = Body(name);
            var require = b.IndexOf("RequireAsync(", StringComparison.Ordinal); var guard = b.IndexOf("RevenueJournalProtection.Guard", StringComparison.Ordinal); var later = b.IndexOf(firstLater, StringComparison.Ordinal);
            Assert.True(require >= 0 && guard > require && later > guard, $"{name}: RequireAsync < guard < {firstLater}");
            Assert.DoesNotContain("AppendAuditAsync(", b[..guard]); Assert.DoesNotContain("RecordAsync(", b[..guard]); Assert.DoesNotContain("AddEventAsync(", b[..guard]);   // never an audit append before the delivery locks (the audit stream lock is LAST)
        }
        // ... a rejection only for DecideAsync, the reversal branch and the other branch for PostAsync, creation guarded before any write
        Assert.Contains("if (!approve) await RevenueJournalProtection.GuardMutationAsync", Body("DecideAsync"));
        Assert.Contains("RevenueJournalProtection.GuardMutationAsync(work, cur, ct)", Body("PostAsync")); Assert.Contains("RevenueJournalProtection.GuardPostAsync(work, cur, ct)", Body("PostAsync"));
        var create = Body("CreateInWorkAsync");
        Assert.True(create.IndexOf("RevenueJournalProtection.GuardCreateAsync", StringComparison.Ordinal) is > 0 && create.IndexOf("RevenueJournalProtection.GuardCreateAsync", StringComparison.Ordinal) < create.IndexOf("PrepareHeaderAsync(", StringComparison.Ordinal));
        // the protection file: the locks, in the order of 0030/0045, BEFORE the dependents are read; scoped to a revenue key (a no-op for every other journal)
        var guard2 = Source("CommercialAccounting", "RevenueJournalProtection.cs");
        Assert.True(guard2.IndexOf("FOR SHARE", StringComparison.Ordinal) < guard2.IndexOf("FOR NO KEY UPDATE", StringComparison.Ordinal));
        Assert.True(guard2.IndexOf("FOR NO KEY UPDATE", StringComparison.Ordinal) < guard2.IndexOf("SELECT EXISTS (SELECT 1 FROM {RRL.Table} l2", StringComparison.Ordinal));
        Assert.Contains(":accounting:revenue$", guard2); Assert.DoesNotContain("LIKE ", guard2);
    }

    [Fact]
    public void The_new_texts_exist_in_both_languages()
    {
        string Text(string file) => File.ReadAllText(Path.Combine(Root(), "src", "frontend", "apps", "web", "src", file));
        foreach (var (file, key) in new[] { ("messages.ledger.ts", "jrn.error.accounting_journal_has_dependents"), ("messages.ledger.ts", "jrn.error.accounting_record_journal_conflict"), ("messages.commercial.ts", "commdoc.links.error.document_already_reconciled") })
            Assert.Equal(2, Regex.Matches(Text(file), $"\"{Regex.Escape(key)}\": \"[^\"]{{10,}}\"").Count);   // Arabic and English
        Assert.Equal("accounting_journal_has_dependents", RevenueJournalProtectionCodes.JournalHasDependents);
        Assert.Equal("accounting_record_journal_conflict", RevenueJournalProtectionCodes.RecordJournalConflict);
        Assert.Equal((short)2316, CommercialAccountingAuditEvents.ZeroValueRecorded);
        var zero = AccountingEffectResult.ZeroValue("k", true);
        Assert.Equal((AccountingEffectKind.ZeroValueRecorded, true, null, "k", true), (zero.Kind, zero.Replayed, zero.JournalId, zero.EventKey, zero.IsZeroValueRecorded));
        Assert.False(zero.IsRefused); Assert.False(zero.IsPending);
    }
}
