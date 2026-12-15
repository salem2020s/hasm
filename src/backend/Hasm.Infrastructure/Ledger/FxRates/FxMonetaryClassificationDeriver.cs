using Hasm.Infrastructure.Ledger.Fx;

namespace Hasm.Infrastructure.Ledger.FxRates;

/// <summary>
/// Caller-supplied facts about an account. Everything is a contractual fact (registered document type, foreign cash/bank, advance for goods) or an audited attribute.
/// <see cref="DisplayName"/> exists only so tests can prove it is ignored; it is never read.
/// </summary>
public sealed record FxAccountFacts(
    bool IsReceivableOrPayable = false, bool IsForeignCashOrBank = false, bool IsAdvanceForGoodsOrServices = false,
    bool UsedByManualForeignJournals = false, FxAccountClass? AuditedAttribute = null, string? DisplayName = null);

public sealed record FxDerivation(bool Derived, FxAccountClass? Class, string? Code, string Basis);

/// <summary>
/// B2-FXS-3 (PHASE-3.18 F7, IFRIC 22): derives the monetary class from contractual facts, never names or signs. Precedence (pinned by tests):
/// 1 advance for goods/services = NonMonetary; 2 receivable/payable or foreign cash/bank = Monetary; 3 an explicit AUDITED attribute, only for a GL account used by manual foreign journals; 4 anything else is refused (fx_account_unclassified).
/// </summary>
public static class FxMonetaryClassificationDeriver
{
    public const string Unclassified = "fx_account_unclassified";

    public static FxDerivation Derive(FxAccountFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        if (facts.IsAdvanceForGoodsOrServices) return new(true, FxAccountClass.NonMonetary, null, "advance_for_goods");
        if (facts.IsReceivableOrPayable) return new(true, FxAccountClass.Monetary, null, "receivable_payable");
        if (facts.IsForeignCashOrBank) return new(true, FxAccountClass.Monetary, null, "foreign_cash_bank");
        if (facts.UsedByManualForeignJournals && facts.AuditedAttribute is { } a && a is FxAccountClass.Monetary or FxAccountClass.NonMonetary) return new(true, a, null, "audited_attribute");
        return new(false, null, Unclassified, "none");
    }
}
