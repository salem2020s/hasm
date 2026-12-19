using Hasm.Infrastructure.Ledger.Fx;
using Hasm.Infrastructure.Ledger.FxRates;

namespace Hasm.Infrastructure.Tests.FxRates;

public class FxMonetaryClassificationDeriverTests
{
    private static FxDerivation D(FxAccountFacts f) => FxMonetaryClassificationDeriver.Derive(f);

    [Fact] public void Receivable_payable_is_monetary() { Assert.Equal(FxAccountClass.Monetary, D(new(IsReceivableOrPayable: true)).Class); }
    [Fact] public void Foreign_cash_bank_is_monetary() { Assert.Equal(FxAccountClass.Monetary, D(new(IsForeignCashOrBank: true)).Class); }
    [Fact] public void Advance_for_goods_is_non_monetary() { Assert.Equal(FxAccountClass.NonMonetary, D(new(IsAdvanceForGoodsOrServices: true)).Class); }
    [Fact] public void Advance_beats_receivable_payable_precedence() { var d = D(new(IsReceivableOrPayable: true, IsAdvanceForGoodsOrServices: true)); Assert.Equal(FxAccountClass.NonMonetary, d.Class); Assert.Equal("advance_for_goods", d.Basis); }
    [Fact] public void Type_fact_beats_audited_attribute() { var d = D(new(IsReceivableOrPayable: true, UsedByManualForeignJournals: true, AuditedAttribute: FxAccountClass.NonMonetary)); Assert.Equal(FxAccountClass.Monetary, d.Class); }
    [Fact] public void Audited_attribute_applies_to_manual_journal_account() { var d = D(new(UsedByManualForeignJournals: true, AuditedAttribute: FxAccountClass.NonMonetary)); Assert.Equal(FxAccountClass.NonMonetary, d.Class); Assert.Equal("audited_attribute", d.Basis); }
    [Fact] public void Attribute_without_manual_journal_use_is_ignored() { var d = D(new(AuditedAttribute: FxAccountClass.Monetary)); Assert.False(d.Derived); }
    [Fact] public void Excluded_attribute_is_not_accepted() { Assert.False(D(new(UsedByManualForeignJournals: true, AuditedAttribute: FxAccountClass.Excluded)).Derived); }
    [Fact] public void Unclassified_refused_with_code() { var d = D(new()); Assert.False(d.Derived); Assert.Equal("fx_account_unclassified", d.Code); Assert.Null(d.Class); }
    [Theory] [InlineData("Cash USD receivable bank")] [InlineData("نقدية")] [InlineData("Accounts Payable")]
    public void Monetary_looking_name_is_ignored(string name) { Assert.Equal("fx_account_unclassified", D(new(DisplayName: name)).Code); }
}
