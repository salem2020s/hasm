using System.Text.Json;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CommercialAccounting;
using Hasm.Infrastructure.Ledger.FxRates;
using Hasm.Infrastructure.Pricing;
using Hasm.Infrastructure.Sales;
using Hasm.Infrastructure.Sales.Returns;
using Hasm.Infrastructure.Taxes;

namespace Hasm.Infrastructure.Tests.Sales;

/// <summary>N-8 (Cloud adapters of LB-MASTER-01): the sales-return snapshot mapper never fabricates a figure (null, never 0), the facts source never answers for another line, and the permission-backed authorities deny by default.</summary>
public class MasterSalesReturnAdaptersTests
{
    private static readonly DateOnly D = new(2026, 6, 1);

    private sealed record Sealed(string Tax, string TaxHash, string Rate, List<(string? Json, string? Hash, decimal? Net)> Lines);

    /// <summary>One sealed sales line: list price 10, discount 10 percent, quantity 2 -> net 18, discount 2, tax 16 percent = 2.88.</summary>
    private static Sealed Build(decimal list = 10m, decimal discountPercent = 10m, decimal qty = 2m, string rate = "base", PriceOverride? over = null)
    {
        var item = Guid.NewGuid(); var unit = Guid.NewGuid(); var taxId = Guid.NewGuid();
        var snap = PricingSnapshots.Create(new PricingPolicy(4, 2), new PricingRequest(D, "JOD", item, null, unit, qty), new ResolvedPricing(list, "rule", discountPercent, "drule", []), over);
        var tax = TaxSnapshots.Create(new TaxPolicy(2, TaxRoundingMode.HalfAwayFromZero, TaxRoundingLevel.PerLine),
            [new TaxLineInput(1, qty, snap.Result.NetUnitPrice, 0m, false, [new TaxComponent(taxId, "VAT", TaxTreatment.Standard, 16m, 1)])]);
        return new(JsonSerializer.Serialize(tax), tax.ContentHash, rate, [(JsonSerializer.Serialize(snap), snap.ContentHash, snap.Result.LineNet)]);
    }

    private static SealedQuoteRead Read(Sealed s) => SealedQuoteReader.Parse(s.Tax, s.TaxHash, s.Rate, s.Lines);

    [Fact]
    public void A_sealed_base_currency_line_maps_to_its_proved_net_tax_and_discount()
    {
        var a = SalesReturnSnapshotMapper.Map(Read(Build()), 1, 0, 2m, 2);
        Assert.NotNull(a);
        Assert.Equal(18m, a!.Net);
        Assert.Equal(2.88m, a.Tax);
        Assert.Equal(2m, a.Discount);
    }

    [Fact]
    public void Unreadable_or_absent_reads_answer_null_never_zero()
    {
        Assert.Null(SalesReturnSnapshotMapper.Map(null, 1, 0, 2m, 2));
        Assert.Null(SalesReturnSnapshotMapper.Map(new SealedQuoteRead(null, SealedQuoteReader.Unreadable), 1, 0, 2m, 2));
    }

    [Fact]
    public void A_missing_unsealed_or_NULL_stored_value_makes_the_whole_answer_null()
    {
        var ok = Build();
        Assert.Null(SalesReturnSnapshotMapper.Map(SealedQuoteReader.Parse(null, ok.TaxHash, ok.Rate, ok.Lines), 1, 0, 2m, 2));                         // tax snapshot missing (unsealed)
        Assert.Null(SalesReturnSnapshotMapper.Map(SealedQuoteReader.Parse(ok.Tax, null, ok.Rate, ok.Lines), 1, 0, 2m, 2));                           // tax hash NULL
        Assert.Null(SalesReturnSnapshotMapper.Map(SealedQuoteReader.Parse(ok.Tax, ok.TaxHash, null, ok.Lines), 1, 0, 2m, 2));                        // exchange rate reference NULL
        Assert.Null(SalesReturnSnapshotMapper.Map(SealedQuoteReader.Parse(ok.Tax, ok.TaxHash, ok.Rate, []), 1, 0, 2m, 2));                           // no sealed lines
        Assert.Null(SalesReturnSnapshotMapper.Map(SealedQuoteReader.Parse(ok.Tax, ok.TaxHash, ok.Rate, [(ok.Lines[0].Json, ok.Lines[0].Hash, null)]), 1, 0, 2m, 2));   // line net NULL
        Assert.Null(SalesReturnSnapshotMapper.Map(SealedQuoteReader.Parse(ok.Tax, ok.TaxHash, ok.Rate, [(null, ok.Lines[0].Hash, ok.Lines[0].Net)]), 1, 0, 2m, 2));  // pricing snapshot NULL
        Assert.Null(SalesReturnSnapshotMapper.Map(SealedQuoteReader.Parse(ok.Tax, ok.TaxHash, ok.Rate, [(ok.Lines[0].Json, null, ok.Lines[0].Net)]), 1, 0, 2m, 2));  // pricing hash NULL
    }

    [Fact]
    public void A_tampered_snapshot_answers_null()
    {
        var ok = Build();
        Assert.Null(SalesReturnSnapshotMapper.Map(SealedQuoteReader.Parse(ok.Tax.Replace("\"TotalTax\"", "\"TotalTaz\""), ok.TaxHash, ok.Rate, ok.Lines), 1, 0, 2m, 2));
        Assert.Null(SalesReturnSnapshotMapper.Map(SealedQuoteReader.Parse(ok.Tax, new string('a', 64), ok.Rate, ok.Lines), 1, 0, 2m, 2));
        Assert.Null(SalesReturnSnapshotMapper.Map(SealedQuoteReader.Parse(ok.Tax, ok.TaxHash, ok.Rate, [(ok.Lines[0].Json!.Replace("\"LineNet\":18", "\"LineNet\":19"), ok.Lines[0].Hash, ok.Lines[0].Net)]), 1, 0, 2m, 2));
    }

    [Fact]
    public void A_foreign_currency_document_answers_null_because_no_base_conversion_policy_is_invented()
    {
        Assert.Null(SalesReturnSnapshotMapper.Map(Read(Build(rate: "ref-2026-06-01")), 1, 0, 2m, 2));
    }

    [Fact]
    public void An_overridden_price_a_wrong_line_or_a_wrong_quantity_answers_null()
    {
        Assert.Null(SalesReturnSnapshotMapper.Map(Read(Build(over: new PriceOverride(8m, null, "manager"))), 1, 0, 2m, 2));
        var ok = Read(Build());
        Assert.Null(SalesReturnSnapshotMapper.Map(ok, 2, 0, 2m, 2));      // line number differs from the sealed tax line
        Assert.Null(SalesReturnSnapshotMapper.Map(ok, 1, 1, 2m, 2));      // index outside the sealed lines
        Assert.Null(SalesReturnSnapshotMapper.Map(ok, 1, -1, 2m, 2));
        Assert.Null(SalesReturnSnapshotMapper.Map(ok, 1, 0, 3m, 2));      // quantity differs from the sealed quantity
        Assert.Null(SalesReturnSnapshotMapper.Map(ok, 1, 0, 0m, 2));
        Assert.Null(SalesReturnSnapshotMapper.Map(ok, 1, 0, 2m, 7));      // invalid minor units
    }

    [Fact]
    public void No_discount_is_a_proved_zero_not_a_missing_value()
    {
        var none = SalesReturnSnapshotMapper.Map(Read(Build(discountPercent: 0m)), 1, 0, 2m, 2);
        Assert.Equal(0m, none!.Discount);
        Assert.Equal(20m, none.Net);
    }

    [Fact]
    public void A_line_whose_exact_discount_is_not_whole_in_minor_units_answers_null_and_is_never_rounded()
    {
        // P1: list 1.2345, 10 percent, quantity 3: gross 3.7035 is not representable, the approved posting derivation refuses it, so the return does too
        Assert.Null(SalesReturnSnapshotMapper.Map(Read(Build(list: 1.2345m, discountPercent: 10m, qty: 3m)), 1, 0, 3m, 2));
    }

    [Fact]
    public void A_zero_discount_line_has_discount_zero_by_the_approved_derivation_even_when_list_times_quantity_differs_from_the_rounded_net()
    {
        // P2: no discount percent: gross = net and discount = 0 (no derivation from the list price)
        var read = Read(Build(list: 4.115m, discountPercent: 0m, qty: 3m));
        Assert.Null(read.Failure);
        var a = SalesReturnSnapshotMapper.Map(read, 1, 0, 3m, 2);
        Assert.NotNull(a);
        Assert.Equal(0m, a!.Discount);
        Assert.Equal(read.Quote!.Pricing[0].LineNet, a.Net);
    }

    [Fact]
    public void A_negative_derived_discount_and_a_read_carrying_both_a_quote_and_a_failure_answer_null()
    {
        var ok = Read(Build());
        var bad = ok.Quote! with { Pricing = [ok.Quote.Pricing[0] with { ListUnitPrice = 1m }] };   // gross 2 < net 18 with a 10 percent discount: discount would be negative
        Assert.Null(SalesReturnSnapshotMapper.Map(new SealedQuoteRead(bad, null), 1, 0, 2m, 2));
        Assert.Null(SalesReturnSnapshotMapper.Map(new SealedQuoteRead(ok.Quote, SealedQuoteReader.Unreadable), 1, 0, 2m, 2));   // P5: a failure always wins
    }

    private static SalesReturnFactsSource Source(SalesReturnAmounts? snapshot, IReadOnlyList<SalesLotFact>? lots, Guid company, Guid doc, Guid item)
    {
        var original = new SalesReturnOriginal(doc, 1, Guid.NewGuid(), "JOD", true, 2m, 0m, true);
        return new SalesReturnFactsSource(company, doc, 1, original, item, snapshot, new SalesReturnAmounts(0m, 0m, 0m), [], [new SalesSerialFact(item, "S1", false, null, null)], lots, 2);
    }

    [Fact]
    public void The_facts_source_answers_only_for_its_own_company_document_and_line()
    {
        Guid c = Guid.NewGuid(), d = Guid.NewGuid(), i = Guid.NewGuid();
        var s = Source(new SalesReturnAmounts(18m, 2.88m, 2m), [new SalesLotFact(i, "L1", null, 1m)], c, d, i);
        Assert.NotNull(s.ReadOriginal(c, d, 1));
        Assert.Null(s.ReadOriginal(Guid.NewGuid(), d, 1));
        Assert.Null(s.ReadOriginal(c, Guid.NewGuid(), 1));
        Assert.Null(s.ReadOriginal(c, d, 2));
        Assert.Null(s.ReadOriginalSnapshot(c, d, 2));
        Assert.Equal(Guid.Empty, s.ReadItemId(c, Guid.NewGuid(), 1));
        Assert.Empty(s.ReadDeliveredIdentities(c, d, 2));
        Assert.Empty(s.ReadSerials(Guid.NewGuid(), i));
        Assert.Empty(s.ReadSerials(c, Guid.NewGuid()));
        Assert.Null(s.ReadLots(Guid.NewGuid(), i));
        Assert.Null(s.ReadLots(c, Guid.NewGuid()));
        Assert.Equal(2, s.BaseMinorUnits);
    }

    [Fact]
    public void Unknown_lot_facts_stay_null_and_a_lot_without_an_expiry_stays_a_nullable_fact_for_the_consumer()
    {
        Guid c = Guid.NewGuid(), d = Guid.NewGuid(), i = Guid.NewGuid();
        Assert.Null(Source(null, null, c, d, i).ReadLots(c, i));
        var lots = Source(null, [new SalesLotFact(i, "L1", null, 1m), new SalesLotFact(i, "L2", new DateOnly(2026, 1, 1), 1m)], c, d, i).ReadLots(c, i)!;
        Assert.Null(lots[0].ExpiresOn);
        Assert.NotNull(lots[1].ExpiresOn);
    }

    [Fact]
    public void The_return_application_refuses_with_the_cost_code_when_the_adapter_snapshot_is_null_and_never_plans_from_zeros()
    {
        Guid c = Guid.NewGuid(), d = Guid.NewGuid(), i = Guid.NewGuid();
        var original = new SalesReturnOriginal(d, 1, Guid.NewGuid(), "JOD", true, 2m, 0m, false);
        var source = new SalesReturnFactsSource(c, d, 1, original, i, null, new SalesReturnAmounts(0m, 0m, 0m), [], [], [], 2);
        var result = new MasterSalesReturnApplication(source).Plan(new SalesReturnApplicationRequest(c, d, 1, new SalesReturnRequest(original.CustomerId, "JOD", true, 1m), []));
        Assert.False(result.Accepted);
        Assert.Equal(SalesReturnProportionalPlan.CostNotProvable, result.RefusalCode);
    }

    [Fact]
    public void The_return_application_accepts_a_proved_snapshot()
    {
        Guid c = Guid.NewGuid(), d = Guid.NewGuid(), i = Guid.NewGuid();
        var original = new SalesReturnOriginal(d, 1, Guid.NewGuid(), "JOD", true, 2m, 0m, false);
        var snap = SalesReturnSnapshotMapper.Map(Read(Build()), 1, 0, 2m, 2);
        var source = new SalesReturnFactsSource(c, d, 1, original, i, snap, new SalesReturnAmounts(0m, 0m, 0m), [], [], [], 2);
        var result = new MasterSalesReturnApplication(source).Plan(new SalesReturnApplicationRequest(c, d, 1, new SalesReturnRequest(original.CustomerId, "JOD", true, 1m), []));
        Assert.True(result.Accepted);
        Assert.Equal(9m, result.Plan!.Amounts.Net);
        Assert.Equal(1.44m, result.Plan.Amounts.Tax);
        Assert.Equal(1m, result.Plan.Amounts.Discount);
    }

    [Fact]
    public void Already_returned_is_answered_only_for_the_own_line_and_is_null_when_earlier_returns_are_unproven()
    {
        Guid c = Guid.NewGuid(), d = Guid.NewGuid(), i = Guid.NewGuid();
        var original = new SalesReturnOriginal(d, 1, Guid.NewGuid(), "JOD", true, 2m, 1m, false);
        var proven = new SalesReturnFactsSource(c, d, 1, original, i, new SalesReturnAmounts(18m, 2.88m, 2m), new SalesReturnAmounts(0m, 0m, 0m), [], [], [], 2);
        Assert.Equal(new SalesReturnAmounts(0m, 0m, 0m), proven.ReadAlreadyReturned(c, d, 1));
        Assert.Null(proven.ReadAlreadyReturned(c, d, 2)); Assert.Null(proven.ReadAlreadyReturned(Guid.NewGuid(), d, 1));
        var unknown = new SalesReturnFactsSource(c, d, 1, original, i, null, null, [], [], [], 2);
        Assert.Null(unknown.ReadAlreadyReturned(c, d, 1));
    }

    [Fact]
    public void Unknown_cumulative_returns_refuse_with_the_cost_code_even_when_the_snapshot_is_proved_and_never_plan()
    {
        Guid c = Guid.NewGuid(), d = Guid.NewGuid(), i = Guid.NewGuid();
        var original = new SalesReturnOriginal(d, 1, Guid.NewGuid(), "JOD", true, 2m, 1m, false);
        var snap = SalesReturnSnapshotMapper.Map(Read(Build()), 1, 0, 2m, 2);
        var source = new SalesReturnFactsSource(c, d, 1, original, i, snap, null, [], [], [], 2);
        var r = new MasterSalesReturnApplication(source).Plan(new SalesReturnApplicationRequest(c, d, 1, new SalesReturnRequest(original.CustomerId, "JOD", true, 1m), []));
        Assert.False(r.Accepted); Assert.Null(r.Plan);
        Assert.Equal(SalesReturnProportionalPlan.CostNotProvable, r.RefusalCode);
    }

    // ---- authorities ----
    private static EffectivePermissions Grants(ScopeKind scope, Guid? scopeId, params string[] codes) =>
        new(PermissionCatalog.Default, [new GrantedRole(Guid.NewGuid(), Guid.NewGuid(), scope, scopeId, new HashSet<string>(codes))]);

    private static MasterReadAuthorityAdapters Adapter(EffectivePermissions p) => new((_, _, _) => Task.FromResult(p));

    [Fact]
    public async Task All_scope_answers_need_a_company_wide_grant_of_an_existing_code()
    {
        var company = Adapter(Grants(ScopeKind.Company, null, "company.sales.view", "company.purchasing.view", "company.exchangerates.view", "company.recurring.view"));
        var u = Guid.NewGuid(); var c = Guid.NewGuid();
        Assert.True(await company.MayReadAllBranchesAsync(u, c));
        Assert.True(await company.MayReadAllSuppliersAsync(u, c));
        Assert.True(await company.MayReadClosingRatesAsync(u, c, default));
        Assert.True(await company.MayReadAsync(u, c, default));

        var branchOnly = Adapter(Grants(ScopeKind.Branch, Guid.NewGuid(), "company.sales.view", "company.purchasing.view"));
        Assert.False(await branchOnly.MayReadAllBranchesAsync(u, c));
        Assert.False(await branchOnly.MayReadAllSuppliersAsync(u, c));
        var none = Adapter(Grants(ScopeKind.Company, null));
        Assert.False(await none.MayReadAllBranchesAsync(u, c));
        Assert.False(await none.MayReadAsync(u, c, default));
    }

    [Fact]
    public async Task Empty_identities_and_a_failing_evaluator_deny()
    {
        var all = Adapter(Grants(ScopeKind.Company, null, "company.sales.view"));
        Assert.False(await all.MayReadAllBranchesAsync(Guid.Empty, Guid.NewGuid()));
        Assert.False(await all.MayReadAllBranchesAsync(Guid.NewGuid(), Guid.Empty));
        var broken = new MasterReadAuthorityAdapters((_, _, _) => throw new InvalidOperationException("boom"));
        Assert.False(await broken.MayReadAllBranchesAsync(Guid.NewGuid(), Guid.NewGuid()));
        var unknownCode = new MasterReadAuthorityAdapters((_, _, _) => Task.FromResult(Grants(ScopeKind.Company, null, "company.not.a.code")), new MasterReadAuthorityAdapters.Codes("company.not.a.code", "x", "y", "z"));
        Assert.False(await unknownCode.MayReadAllBranchesAsync(Guid.NewGuid(), Guid.NewGuid()));
    }

    [Fact]
    public async Task The_fx_approval_holder_is_bound_to_one_company_and_the_unregistered_fxq6_codes_are_never_held()
    {
        var seen = new List<Guid>();
        var granted = Grants(ScopeKind.Company, null, FxQ6Permissions.ClassificationApprove);
        var holder = new FxApprovalCodeHolderAdapter(Guid.Parse("11111111-1111-1111-1111-111111111111"), (u, c, _) => { seen.Add(c); return Task.FromResult(granted); });
        var actor = Guid.NewGuid();
        Assert.False(await holder.HoldsAsync(actor, FxQ6Action.ClassificationApprove, default));   // the FXQ-6 code is not in the catalogue until the owner answers: never held
        Assert.False(await holder.HoldsAsync(actor, FxQ6Action.SpotRateConfirm, default));
        Assert.False(await holder.HoldsAsync(actor, FxQ6Action.EstimatedRateConfirm, default));
        Assert.All(seen, c => Assert.Equal(Guid.Parse("11111111-1111-1111-1111-111111111111"), c));
        Assert.False(await holder.HoldsAsync(Guid.Empty, FxQ6Action.ClassificationApprove, default));
    }
}
