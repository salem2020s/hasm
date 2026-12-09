using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Purchasing;
using Hasm.Infrastructure.Taxes;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// P1-9 (D-520): a line without a tax rule is refused (<c>no_tax_rule</c>), so the fixtures that exercise documents without any tax make that EXPLICIT: one company tax code with a NotApplicable rule per
/// document type and operation (rate 0, no dated rate needed). Tests that configure real rules for a type switch the default of that type off.
/// </summary>
public static class ExplicitUntaxedRules
{
    public const string Code = "UNTAXED";
    public static readonly DateOnly From = new(2000, 1, 1);
    public static readonly string[] SaleTypes = [CommercialTestType.Name, CommercialTestType.Other, "s3h_order", "s3h_return", "s4b_invoice_two", "s4b_delivery_two"];

    public static async Task<Dictionary<(string Type, string Op), (Guid Id, long Revision)>> AddAsync(TaxConfigService tax, Guid admin, Guid company, IEnumerable<(string Type, string Op)>? pairs = null, TaxTreatment treatment = TaxTreatment.NotApplicable)
    {
        var t = Check(await tax.CreateTaxAsync(admin, company, new TaxInput(Code, "غير خاضع", "Untaxed")));
        var rules = new Dictionary<(string, string), (Guid, long)>();
        pairs ??= [.. SaleTypes.Select(x => (x, CommercialDefaults.TaxOperation)), .. PurchaseDocumentTypes.All.Select(x => (x, CommercialDefaults.PurchaseTaxOperation)), (CommercialTestType.Name, CommercialDefaults.PurchaseTaxOperation)];
        foreach (var (type, op) in pairs.Distinct())
        {
            var r = Check(await tax.CreateRuleAsync(admin, company, new TaxRuleInput(type, op, null, null, t.Id, 99, [], From, null, null, treatment)));
            rules[(type, op)] = (r.Rule.Id, r.Revision);
        }
        return rules;
    }

    public static async Task DeactivateAsync(TaxConfigService tax, Guid admin, Guid company, Dictionary<(string Type, string Op), (Guid Id, long Revision)> rules, string type, string op)
    {
        var (id, rev) = rules[(type, op)];
        var current = (await tax.ListRulesAsync(company)).Single(x => x.Rule.Id == id);
        var r = current.Rule;
        Check(await tax.UpdateRuleAsync(admin, company, id, current.Revision, new TaxRuleInput(r.DocumentType, r.Operation, r.ItemClassId, r.PartyClassId, r.TaxId, r.Priority, r.IncludesTaxIds, r.ValidFrom, r.ValidTo, false, r.TreatmentOverride)));
    }

    private static T Check<T>(ConfigResult<T> r) { Xunit.Assert.True(r.IsOk, $"{r.Status} {r.Code}"); return r.Value!; }
}
