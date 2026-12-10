using Hasm.Infrastructure.PurchaseAccounting;

namespace Hasm.Infrastructure.Tests;

/// <summary>Phase 3.15 S4: the pure account choice of the dormant purchase journal builder.</summary>
public class PurchaseCounterGateTests
{
    [Fact]
    public void The_account_choice_is_GRNI_for_a_receipt_return_clearing_for_an_issue_and_nothing_else()
    {
        var g = Guid.NewGuid(); var r = Guid.NewGuid();
        Assert.Equal((g, (string?)null), PurchaseCounterGate.Choose(true, false, g, r));
        Assert.Equal((r, (string?)null), PurchaseCounterGate.Choose(false, true, g, r));
        Assert.Equal(((Guid?)null, PurchaseCounterRefusals.ReturnClearingNotConfigured), PurchaseCounterGate.Choose(false, true, g, null));
        Assert.Equal(((Guid?)null, PurchaseCounterRefusals.VariantUnsupported), PurchaseCounterGate.Choose(false, false, g, r));
    }

    [Fact]
    public void The_refusal_codes_are_stable_lower_snake_tokens()
    {
        string[] codes = [PurchaseCounterRefusals.MappingNotConfigured, PurchaseCounterRefusals.AccountInvalid, PurchaseCounterRefusals.ReturnClearingNotConfigured, PurchaseCounterRefusals.VersionChanged, PurchaseCounterRefusals.VariantUnsupported];
        Assert.Equal(codes.Length, codes.Distinct().Count());
        Assert.All(codes, c => Assert.Matches("^[a-z]+(_[a-z]+)+$", c));
    }
}
