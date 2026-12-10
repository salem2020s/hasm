using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CommercialAccounting;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Pricing;
using Hasm.Infrastructure.Taxes;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// Phase 3.13 S4d-4: the accounting seam without a database. The registry, the composition rules, the mapping of the sealed quote to planner lines (expectations written by hand from D-322 gross/discount/net: with a zero discount percent gross = net, with a discount gross = list unit price x quantity
/// and discount = gross - net, every amount a whole number of minor units, nothing rounded), the sealed tax snapshot as the matrix judges it, and the source facts that keep the seam inert and atomic: ONE call site, after the physical effect, none in submit.
/// </summary>
public class CommercialAccountingEffectTests
{
    private sealed class Stub(string docType) : ICommercialAccountingEffect
    {
        public string DocType => docType;
        public Task<AccountingEffectResult> ApplyAsync(CompanyAuditedWork work, CommercialDocumentView document, SealedAccountingQuote quote, Guid approver, CancellationToken ct = default) => Task.FromResult(AccountingEffectResult.None);
    }

    private sealed class StubPhysical(string docType) : ICommercialPhysicalEffect
    {
        public string DocType => docType;
        public Task<PhysicalEffectResult> ApplyAsync(CompanyAuditedWork work, CommercialDocumentView document, Guid approver, CancellationToken ct = default) => Task.FromResult(PhysicalEffectResult.None);
    }

    [Fact]
    public void The_registry_is_fail_closed_ordinal_and_ordered()
    {
        var empty = new CommercialAccountingEffectRegistry([]);
        Assert.Empty(empty.AccountingTypes);
        Assert.False(empty.HasAccountingEffect("invoice")); Assert.Null(empty.EffectOf("invoice")); Assert.False(empty.HasAccountingEffect(null!)); Assert.Null(empty.EffectOf(null!));
        var invoice = new Stub("invoice"); var delivery = new Stub("delivery");
        var r = new CommercialAccountingEffectRegistry([invoice, delivery]);
        Assert.Equal(["delivery", "invoice"], r.AccountingTypes);
        Assert.Same(invoice, r.EffectOf("invoice"));
        Assert.True(r.HasAccountingEffect("delivery"));
        Assert.False(r.HasAccountingEffect("Invoice"));   // ordinal: a differently cased name is another type
        Assert.Null(r.EffectOf("order"));
        Assert.Throws<ArgumentException>(() => new CommercialAccountingEffectRegistry([new Stub("invoice"), new Stub("invoice")]));   // one effect per type
    }

    [Fact]
    public void The_composition_refuses_an_accounting_effect_for_an_unregistered_or_role_0_type_and_adds_nothing_without_a_registry()
    {
        var types = new CommercialDocumentTypeRegistry(["invoice", "order"], null, null, [("invoice", PhysicalRole.ExecutesInDirectMode), ("order", PhysicalRole.None)]);
        var physical = new CommercialPhysicalEffectRegistry([new StubPhysical("invoice")]);
        Assert.Empty(CommercialComposition.Validate(types, physical, new CommercialAccountingEffectRegistry([new Stub("invoice")])));
        Assert.Empty(CommercialComposition.Validate(types, physical, new CommercialAccountingEffectRegistry([])));
        Assert.Empty(CommercialComposition.Validate(types, physical, null));
        Assert.Equal(["accounting_effect_for_role_0_type:order"], CommercialComposition.Validate(types, physical, new CommercialAccountingEffectRegistry([new Stub("order")])));
        Assert.Equal(["accounting_effect_for_unregistered_type:ghost"], CommercialComposition.Validate(types, physical, new CommercialAccountingEffectRegistry([new Stub("ghost")])));
        // the physical problems are still reported, in front
        var noPhysical = new CommercialPhysicalEffectRegistry([]);
        Assert.Equal(["executing_role_without_effect:invoice", "accounting_effect_for_role_0_type:order"], CommercialComposition.Validate(types, noPhysical, new CommercialAccountingEffectRegistry([new Stub("order")])));
        Assert.Equal(CommercialComposition.Validate(types, noPhysical), CommercialComposition.Validate(types, noPhysical, null));   // the two-argument form is unchanged
        var ex = Assert.Throws<CommercialCompositionException>(() => CommercialComposition.AssertValid(types, physical, new CommercialAccountingEffectRegistry([new Stub("ghost")])));
        Assert.Equal(["accounting_effect_for_unregistered_type:ghost"], ex.Problems);
        CommercialComposition.AssertValid(types, physical, new CommercialAccountingEffectRegistry([new Stub("invoice")]));
    }

    // ---------------------------------------------------------------------------------------------------------------- the sealed quote as planner lines

    private static CommercialDocumentView Doc(params decimal[] quantities) => new(Guid.NewGuid(), "invoice", Guid.NewGuid(), Guid.NewGuid(), "JOD", new DateOnly(2026, 6, 15), CommercialMode.Direct, CommercialStatus.Approved, null, null, 1, Guid.NewGuid(),
        DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, [.. quantities.Select((q, i) => new CommercialLineView(i + 1, Guid.NewGuid(), Guid.NewGuid(), q, null))], []);

    private static PricingResult P(decimal list, decimal percent, decimal netUnit, decimal lineNet) => new(list, "rule", percent, percent > 0 ? "discount" : null, netUnit, lineNet, false, null, null, MarginStatus.NotEvaluated, false, []);

    private static TaxSnapshot T(params (decimal Net, decimal Tax)[] lines) => new("v1", new TaxPolicy(2, TaxRoundingMode.HalfAwayFromZero, TaxRoundingLevel.PerLine),
        [.. lines.Select((l, i) => new TaxLineInput(i + 1, 1m, 1m, 0m, false, []))], new TaxDocumentResult([.. lines.Select((l, i) => new TaxLineResult(i + 1, l.Net, l.Tax, l.Net + l.Tax, []))], [], lines.Sum(l => l.Net), lines.Sum(l => l.Tax), lines.Sum(l => l.Net + l.Tax)), "hash");

    private static (IReadOnlyList<RevenueEventLine>? Lines, string? Failure) Map(CommercialDocumentView d, IReadOnlyList<PricingResult> p, TaxSnapshot t, int minor = 3) => CommercialRevenueAccountingEffect.EventLines(d, new SealedAccountingQuote(p, t, true), minor);

    [Fact]
    public void The_sealed_amounts_map_to_gross_discount_and_net_by_hand_written_cases()
    {
        // no discount: gross = net, discount = 0, even when the list price has more decimals than the net (nothing is derived, nothing invented)
        var (a, fa) = Map(Doc(2m), [P(10m, 0m, 10m, 20m)], T((20m, 0m)));
        Assert.Null(fa);
        Assert.Equal([new RevenueEventLine("1", 2m, 20m, 0m, 20m, 0m, 2m, 0m, 0m, 0m)], a);
        var (b, _) = Map(Doc(2m), [P(10.0004m, 0m, 10.0004m, 20.001m)], T((20.001m, 0m)));
        Assert.Equal(new RevenueEventLine("1", 2m, 20.001m, 0m, 20.001m, 0m, 2m, 0m, 0m, 0m), Assert.Single(b!));
        // 10 % on 2 x 10: gross 20 (list x quantity, exact), discount 2, net 18
        var (c, fc) = Map(Doc(2m), [P(10m, 10m, 9m, 18m)], T((18m, 0m)));
        Assert.Null(fc);
        Assert.Equal(new RevenueEventLine("1", 2m, 20m, 2m, 18m, 0m, 2m, 0m, 0m, 0m), Assert.Single(c!));
        // two lines keep their own numbers, line keys are 1-based positions, the event is the whole quantity, tax passes through per line (the planner then refuses it before S4d-7)
        var (d, fd) = Map(Doc(1m, 3m), [P(5m, 0m, 5m, 5m), P(2m, 50m, 1m, 3m)], T((5m, 0.8m), (3m, 0m)));
        Assert.Null(fd);
        Assert.Equal([new RevenueEventLine("1", 1m, 5m, 0m, 5m, 0.8m, 1m, 0m, 0m, 0m), new RevenueEventLine("2", 3m, 6m, 3m, 3m, 0m, 3m, 0m, 0m, 0m)], d);
        // minor units are those of the base currency: 0.5 is whole at 1 decimal and not at 0
        Assert.Null(Map(Doc(1m), [P(0.5m, 0m, 0.5m, 0.5m)], T((0.5m, 0m)), 1).Failure);
        Assert.Equal(CommercialAccountingEffectCodes.SnapshotNotRepresentable, Map(Doc(1m), [P(0.5m, 0m, 0.5m, 0.5m)], T((0.5m, 0m)), 0).Failure);
    }

    [Fact]
    public void Anything_that_cannot_be_expressed_exactly_is_never_rounded_and_fails_closed()
    {
        const string F = CommercialAccountingEffectCodes.SnapshotNotRepresentable;
        Assert.Equal(F, Map(Doc(3m), [P(3.3333m, 10m, 3m, 9m)], T((9m, 0m))).Failure);                  // gross 9.9999 is not a whole number of minor units at 3 decimals: no rounding rule is invented
        Assert.Equal(F, Map(Doc(1m), [P(1m, 10m, 0.5m, 5m)], T((5m, 0m))).Failure);                      // net above gross: a negative discount
        Assert.Equal(F, Map(Doc(1m), [P(10m, 0m, 10m, 10m)], T((10.01m, 0m))).Failure);                  // the tax snapshot disagrees about the line net
        Assert.Equal(F, Map(Doc(1m), [P(10m, 0m, 10m, 10m)], T((10m, 0.0001m))).Failure);               // a tax amount that is not whole minor units
        Assert.Equal(F, Map(Doc(1m), [P(10m, 0m, 10m, 10m)], T((10m, -1m))).Failure);                    // a negative tax amount
        Assert.Equal(F, Map(Doc(1m, 1m), [P(10m, 0m, 10m, 10m)], T((10m, 0m))).Failure);                 // pricing results missing for a line
        Assert.Equal(F, Map(Doc(1m), [P(10m, 0m, 10m, 10m)], T((10m, 0m), (1m, 0m))).Failure);           // more tax lines than document lines
        Assert.Equal(F, Map(Doc(0m), [P(10m, 0m, 10m, 0m)], T((0m, 0m))).Failure);                       // a zero quantity
        Assert.Equal(F, Map(Doc(), [], T()).Failure);                                                    // no lines
        // the planner's 10^15 bounds are a stable REFUSAL code, checked before any exactness test (a valid document can reach them)
        const string R = CommercialAccountingEffectCodes.AmountOutOfRange;
        Assert.Equal(R, Map(Doc(800m, 800m), [P(1e12m, 0m, 1e12m, 8e14m), P(1e12m, 0m, 1e12m, 8e14m)], T((8e14m, 0m), (8e14m, 0m))).Failure);   // two lines of 8 x 10^14: total 1.6 x 10^15
        Assert.Null(Map(Doc(1m, 1m), [P(5e14m, 0m, 5e14m, 5e14m), P(5e14m, 0m, 5e14m, 5e14m)], T((5e14m, 0m), (5e14m, 0m))).Failure);          // exactly 10^15 is allowed
        Assert.Equal(R, Map(Doc(1m), [P(1e15m + 1m, 0m, 1e15m + 1m, 1e15m + 1m)], T((1e15m + 1m, 0m))).Failure);                          // one line above
        Assert.Equal(R, Map(Doc(1e15m + 1m), [P(0m, 0m, 0m, 0m)], T((0m, 0m))).Failure);                                                  // quantity above
        Assert.Equal(R, Map(Doc(1m), [P(1m, 0m, 1m, 1m)], T((1m, 1e15m + 1m))).Failure);                                                  // tax above
        // PR 396 review 3 L7: the PER-LINE boundary is inclusive for every bounded input (a single line of exactly 10^15 is allowed, one minor unit above is refused)
        Assert.Null(Map(Doc(1m), [P(1e15m, 0m, 1e15m, 1e15m)], T((1e15m, 0m))).Failure);                                                  // net = gross = 10^15
        Assert.Equal(R, Map(Doc(1m), [P(1e15m + 0.001m, 0m, 1e15m + 0.001m, 1e15m + 0.001m)], T((1e15m + 0.001m, 0m))).Failure);
        Assert.Null(Map(Doc(1e15m), [P(0m, 0m, 0m, 0m)], T((0m, 0m))).Failure);                                                            // quantity exactly 10^15
        Assert.Null(Map(Doc(1m), [P(1m, 0m, 1m, 1m)], T((1m, 1e15m))).Failure);                                                            // tax exactly 10^15
        Assert.Null(Map(Doc(1m), [P(1e15m, 50m, 5e14m, 5e14m)], T((5e14m, 0m))).Failure);                                                 // gross exactly 10^15 with a discount (net 5 x 10^14)
        Assert.Equal(R, Map(Doc(1m), [P(1e15m + 0.001m, 50m, 5e14m, 5e14m)], T((5e14m, 0m))).Failure);                                    // gross just above, net within the bound
    }

    [Fact]
    public void The_sealed_tax_snapshot_is_mapped_to_the_matrix_input_with_the_compound_flag_from_the_input_components()
    {
        var vat = Guid.NewGuid(); var lux = Guid.NewGuid();
        var snapshot = new TaxSnapshot("v1", new TaxPolicy(2, TaxRoundingMode.HalfAwayFromZero, TaxRoundingLevel.PerLine),
            [new TaxLineInput(1, 1m, 10m, 0m, false, [new TaxComponent(vat, "VAT", TaxTreatment.Standard, 16m, 1), new TaxComponent(lux, "LUX", TaxTreatment.Standard, 5m, 2, [vat])]), new TaxLineInput(2, 1m, 1m, 0m, true, [])],
            new TaxDocumentResult([new TaxLineResult(1, 10m, 2.3m, 12.3m, [new TaxAmount(vat, "VAT", TaxTreatment.Standard, 16m, 10m, 1.6m), new TaxAmount(lux, "LUX", TaxTreatment.Standard, 5m, 11.6m, 0.7m)]), new TaxLineResult(2, 1m, 0m, 1m, [])], [], 11m, 2.3m, 13.3m), "h");
        var m = CommercialRevenueAccountingEffect.ToTaxRecognition(snapshot, isBaseCurrency: false);
        Assert.Equal((TaxRecognitionOperation.SalesOutput, false, 2), (m.Operation, m.IsBaseCurrency, m.Lines.Count));
        Assert.Equal([(vat, "VAT", 1.6m, false), (lux, "LUX", 0.7m, true)], m.Lines[0].Components.Select(c => (c.TaxId, c.Code, c.Amount, c.IsCompound)));
        Assert.Equal((false, true), (m.Lines[0].PriceIncludesTax, m.Lines[1].PriceIncludesTax));
        Assert.Empty(m.Lines[1].Components);
        // an untaxed document is judged untaxed by the matrix; a taxed one under tax trigger 0 is not supported (the document stays pending)
        Assert.True(TaxRecognitionMatrix.JudgeDocument(0, CommercialRevenueAccountingEffect.ToTaxRecognition(T((10m, 0m)), true), null, false, null).Supported);
        Assert.False(TaxRecognitionMatrix.JudgeDocument(0, m, null, false, null).Supported);
    }

    // ---------------------------------------------------------------------------------------------------------------- source facts

    private static string Backend(params string[] parts)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "backend"))) dir = dir.Parent;
        Assert.NotNull(dir);
        return Path.Combine([dir!.FullName, "src", "backend", .. parts]);
    }

    [Fact]
    public void No_production_code_constructs_the_shape_1_cogs_reclass_effect_until_the_activation_slice_registers_it()
    {
        // S4d3-5h review D-2: the effect is registered nowhere in production (S4d-8 does it, with ClearingEnabled and the owner-approved prerequisites); only tests construct it
        var sep = Path.DirectorySeparatorChar;
        var offenders = Directory.GetFiles(Backend(), "*.cs", SearchOption.AllDirectories).Where(f => !f.Contains($"{sep}obj{sep}") && !f.Contains($"{sep}bin{sep}"))
            .Where(f => File.ReadAllText(f).Contains("new CommercialCogsReclassEffect(", StringComparison.Ordinal)).ToList();
        Assert.Empty(offenders);
    }

    [Fact]
    public void The_seam_has_exactly_one_call_site_after_the_physical_effect_and_none_in_submit_or_anywhere_else()
    {
        var sep = Path.DirectorySeparatorChar;
        var all = Directory.GetFiles(Backend(), "*.cs", SearchOption.AllDirectories).Where(f => !f.Contains($"{sep}obj{sep}") && !f.Contains($"{sep}bin{sep}")).ToList();
        // no source other than the document service ever resolves an effect from the registry or applies one
        foreach (var f in all.Where(f => Path.GetFileName(f) != "CommercialDocumentService.cs"))
        {
            var text = File.ReadAllText(f);
            Assert.DoesNotContain("accounting?.EffectOf(", text); Assert.DoesNotContain("accountingEffect.ApplyAsync(", text);
            if (Path.GetFileName(f) is not ("CommercialAccountingEffect.cs" or "CommercialRevenueAccountingEffect.cs" or "CommercialCogsReclassEffect.cs" or "CommercialEffectJudge.cs" or "CommercialDocumentService.cs" or "RecoveryRecheck.cs" or "CommercialComposition.cs" or "CommercialEndpoints.cs"))
                Assert.DoesNotContain("ICommercialAccountingEffect", text);
        }
        var svc = File.ReadAllText(Backend("Hasm.Infrastructure", "Commercial", "CommercialDocumentService.cs"));
        Assert.Equal(1, svc.Split("accountingEffect.ApplyAsync(").Length - 1);
        Assert.Equal(1, svc.Split("accounting?.EffectOf(").Length - 1);
        var physical = svc.IndexOf("physical?.EffectOf(cur.DocType)", StringComparison.Ordinal);
        var accounting = svc.IndexOf("accounting?.EffectOf(cur.DocType)", StringComparison.Ordinal);
        Assert.True(physical > 0 && accounting > physical, "the accounting seam runs AFTER the physical effect");
        // inside ApproveAsync, after the status update and the Approved audit event, and never in submit
        var approve = svc.IndexOf("public Task<ConfigResult<CommercialDocumentView>> ApproveAsync(", StringComparison.Ordinal);
        var reject = svc.IndexOf("public Task<ConfigResult<CommercialDocumentView>> RejectAsync(", StringComparison.Ordinal);
        Assert.True(approve > 0 && accounting > approve && accounting < reject);
        Assert.True(svc.IndexOf("CommercialAuditEvents.Approved", approve, StringComparison.Ordinal) is var audit && audit > 0 && audit < accounting);
        var submit = svc.IndexOf("public Task<ConfigResult<CommercialDocumentView>> SubmitAsync(", StringComparison.Ordinal);
        var withdraw = svc.IndexOf("public Task<ConfigResult<CommercialDocumentView>> WithdrawAsync(", StringComparison.Ordinal);
        Assert.True(submit > 0 && withdraw > submit);
        Assert.DoesNotContain("accounting", svc[submit..withdraw]);   // RULE of the plan: no independent accounting refusal in submit
        // a refusal or an inconsistency aborts the approval; a Pending outcome does not (no throw on it)
        var block = svc[accounting..svc.IndexOf("}, ct, work => LockBranchFirstAsync", accounting, StringComparison.Ordinal)];
        Assert.Contains("booked.IsRefused", block); Assert.Contains("booked.Replayed", block); Assert.DoesNotContain("IsPending", block);
    }

    [Fact]
    public void The_effect_class_never_commits_rolls_back_or_audits_on_its_own_and_reaches_the_ledger_only_through_the_journal_service()
    {
        var text = File.ReadAllText(Backend("Hasm.Infrastructure", "CommercialAccounting", "CommercialRevenueAccountingEffect.cs"));
        foreach (var banned in new[] { "CommitAsync", "RollbackAsync", "BeginTransaction", "AppendAuditAsync", "INSERT ", "UPDATE ", "DELETE ", "DateTime.", "TimeProvider", "Guid.NewGuid" }) Assert.DoesNotContain(banned, text);
        Assert.Contains("journal.CreateInWorkAsync(", text);
        Assert.DoesNotContain("catch (ArgumentException", text); Assert.DoesNotContain("catch (Exception", text);   // H1: malformed input is never swallowed, it aborts the approval
        Assert.Equal(1, text.Split("catch (").Length - 1);   // the only catch is the journal service's own refusal
        Assert.Contains("DocumentSource.Automatic", text);
        Assert.Contains("document.DocumentDate", text);                                           // dated the DOCUMENT date
        Assert.Equal(1, text.Split("CommercialRevenuePlanner.Plan(").Length - 1);
        Assert.Equal(1, text.Split("CommercialEffectJudge.Judge(").Length - 1);
        // a journal under the key is looked up BEFORE anything is judged (replay), and the period gate runs before the journal is created
        Assert.True(text.IndexOf("FindJournalAsync(work, key", StringComparison.Ordinal) < text.IndexOf("CommercialEffectJudge.Judge(", StringComparison.Ordinal));
        Assert.True(text.IndexOf("FiscalPeriodGate.CheckAsync(", StringComparison.Ordinal) < text.IndexOf("journal.CreateInWorkAsync(", StringComparison.Ordinal));
    }

    [Fact]
    public void The_planner_pending_codes_and_the_seam_codes_are_stable_and_distinct_from_the_judge_refusals()
    {
        Assert.Equal("accounting_amount_out_of_range", CommercialAccountingEffectCodes.AmountOutOfRange);
        var texts = File.ReadAllText(Backend("..", "frontend", "apps", "web", "src", "messages.commercialaccounting.ts"));
        Assert.Equal(2, texts.Split("\"ca.error.accounting_amount_out_of_range\"").Length - 1);   // AR and EN
        Assert.Equal("accounting_effect_inconsistent", CommercialAccountingEffectCodes.EffectInconsistent);
        Assert.Equal("accounting_snapshot_not_representable", CommercialAccountingEffectCodes.SnapshotNotRepresentable);
        Assert.Equal("accounting_zero_value_event", CommercialAccountingEffectCodes.ZeroValueEvent);
        string[] seam = [CommercialAccountingEffectCodes.EffectInconsistent, CommercialAccountingEffectCodes.SnapshotNotRepresentable, CommercialAccountingEffectCodes.ZeroValueEvent, CommercialAccountingEffectCodes.AmountOutOfRange];
        Assert.Equal(4, seam.Distinct().Count());
        Assert.Empty(seam.Intersect(CommercialEffectReasons.Refusals)); Assert.Empty(seam.Intersect(CommercialEffectReasons.Pendings));
        Assert.Empty(seam.Intersect(CommercialAccountingPendingReasons.All));
        Assert.Equal((AccountingEffectKind.None, false), (AccountingEffectResult.None.Kind, AccountingEffectResult.None.IsRefused));
        Assert.True(AccountingEffectResult.Refused("x").IsRefused); Assert.True(AccountingEffectResult.Pending("x").IsPending);
        var j = AccountingEffectResult.Journaled("k", Guid.NewGuid(), true);
        Assert.Equal((AccountingEffectKind.Journaled, true, "k"), (j.Kind, j.Replayed, j.EventKey));
    }
}
