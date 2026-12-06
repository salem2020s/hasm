using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Inventory;
using Hasm.Infrastructure.Pricing;
using Hasm.Infrastructure.Taxes;
using CD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// PKG-FIN-08a (F-310, D-457): the pricing engine seals the line net (half away from zero, pricing money decimals) and the tax engine re-rounds the same quantity under the TAX policy (its mode and decimals). When the two disagree the
/// document would reach approval with a header total that differs from its line nets and stall Pending (<c>accounting_snapshot_not_representable</c>); the quote now refuses it early with <c>rounding_policy_mismatch</c> naming the line.
/// Which rounding should GOVERN the net is the owner's open decision OD-FIN-E (PKG-FIN-08b); nothing here changes a rounding rule. Disposable cluster only.
/// </summary>
public class CommercialRoundingPolicyTests : CommercialTestBase
{
    private static readonly DateOnly Jan = new(2026, 1, 1);
    private long pricingVersion;

    private async Task Policies(int priceDecimals, int pricingMoney, int taxMoney, TaxRoundingMode taxMode)
    {
        Ok(await Pricing.SavePolicyAsync(Admin.Id, Company.Id, pricingVersion++, new PricingPolicyInput(priceDecimals, pricingMoney, null, (int)MarginAction.Warn, (int)PriceListPrecedence.ScopeThenPriority, (int)DiscountPrecedence.SpecificityThenPriority)));
        Ok(await Tax.AddPolicyAsync(Admin.Id, Company.Id, new TaxPolicyInput(taxMoney, taxMode, TaxRoundingLevel.PerLine)));
        var vat = Ok(await Tax.CreateTaxAsync(Admin.Id, Company.Id, new TaxInput("VAT", "ضريبة", "VAT")));
        Ok(await Tax.AddRateAsync(Admin.Id, Company.Id, vat.Id, new TaxRateInput(Jan, TaxTreatment.Standard, 15m)));
        Ok(await Tax.CreateRuleAsync(Admin.Id, Company.Id, new TaxRuleInput(CommercialTestType.Name, CommercialDefaults.TaxOperation, null, null, vat.Id, 10, [], Jan, null)));
    }

    /// <summary>An item whose general list price is <paramref name="price"/> (the entry replaces the fixed 10 of the shared helper).</summary>
    private async Task<(Guid Branch, Guid Party, Guid Item, Guid Unit)> Priced(string code, decimal price)
    {
        var branch = await NewBranchId("B" + code); var party = await NewCustomerId("C" + code);
        var u = Ok(await CInv.CreateUnitAsync(Admin.Id, Company.Id, new UnitInput("PCS-" + code, "وحدة", "Piece", 3)));
        var g = Ok(await CInv.CreateGroupAsync(Admin.Id, Company.Id, new ItemGroupInput("G-" + code, "مجموعة", "Group", null, 1)));
        var item = Ok(await CInv.CreateItemAsync(Admin.Id, Company.Id, new ItemInput(code, "صنف", "Item", 1, g.Id, u.Id, null, null, false, false, false, null, [])));
        var list = Ok(await Pricing.CreatePriceListAsync(Admin.Id, Company.Id, new PriceListInput("PL-" + code, "قائمة", "List", 10, "JOD", Jan, null, true, null)));
        Ok(await Pricing.CreateEntryAsync(Admin.Id, Company.Id, list.Id, new PriceEntryInput(item.Id, null, u.Id, 0m, price, null)));
        return (branch, party, item.Id, u.Id);
    }

    [PostgresFact]
    public async Task Quote_HalfEvenTax_MidpointLine_RefusedWithRoundingPolicyMismatch()
    {
        await Prepare();
        await Policies(3, 2, 2, TaxRoundingMode.HalfEven);
        var (b, p, item, unit) = await Priced("RP1", 0.835m);
        var d = await NewDraft(b, p, item, unit, "rp-key-000001", qty: 3m);                         // exact 2.505: pricing half away -> 2.51, tax half even -> 2.50
        Invalid(await Docs.SubmitAsync(Admin.Id, Company.Id, d.Id, d.Revision), "lines[0]", "rounding_policy_mismatch");
        Assert.Equal((short)1, await Sql<short>($"SELECT {CD.Status} FROM {CD.Table} WHERE {CD.Id} = '{d.Id}'"));   // still a draft: nothing sealed
    }

    [PostgresFact]
    public async Task Quote_TaxDecimalsDifferFromPricing_RefusedWithRoundingPolicyMismatch()
    {
        await Prepare();
        await Policies(3, 3, 2, TaxRoundingMode.HalfAwayFromZero);                                  // a three-decimal base currency, the tax policy still at two
        var (b, p, item, unit) = await Priced("RP2", 10.125m);
        var d = await NewDraft(b, p, item, unit, "rp-key-000002", qty: 1m);
        Invalid(await Docs.SubmitAsync(Admin.Id, Company.Id, d.Id, d.Revision), "lines[0]", "rounding_policy_mismatch");
    }

    [PostgresFact]
    public async Task Quote_CompatiblePolicies_TotalNetEqualsSumOfLineNets()
    {
        await Prepare();
        await Policies(3, 2, 2, TaxRoundingMode.HalfAwayFromZero);                                  // the same midpoint line, both engines half away: 2.51 in both
        var (b, p, item, unit) = await Priced("RP3", 0.835m);
        var d = await NewDraft(b, p, item, unit, "rp-key-000003", qty: 3m);
        var s = Ok(await Docs.SubmitAsync(Admin.Id, Company.Id, d.Id, d.Revision));
        Assert.Equal(2.51m, s.Lines[0].LineNet);
        Assert.Equal(s.Lines.Sum(l => l.LineNet!.Value), s.TotalNet);
    }
}
