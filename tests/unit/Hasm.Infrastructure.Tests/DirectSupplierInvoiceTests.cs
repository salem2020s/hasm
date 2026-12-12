using Hasm.Infrastructure.PurchaseAccounting;
using Hasm.Infrastructure.Purchasing;

namespace Hasm.Infrastructure.Tests;

/// <summary>Phase 3.15 S7 pure direct-mode planning: balanced journal, valuation = invoice net, refusal matrix (Q-P13, Q-P7, LQ-12, fx). No database.</summary>
public class DirectSupplierInvoiceTests
{
    private static readonly Guid Sup = Guid.NewGuid(), Ctl = Guid.NewGuid(), Inv1 = Guid.NewGuid(), Inv2 = Guid.NewGuid(), TaxA = Guid.NewGuid(), TaxId = Guid.NewGuid(), ExId = Guid.NewGuid(), NrId = Guid.NewGuid();
    private static readonly Dictionary<Guid, TaxDeclaration> Taxes = new()
    {
        [TaxId] = new(TaxRecoverability.FullyRecoverable, TaxA), [ExId] = new(TaxRecoverability.ZeroRatedOrExempt, null), [NrId] = new(TaxRecoverability.NonRecoverable, null),
    };
    private static DirectInvoiceLine L(decimal net = 100m, decimal tax = 0m, Guid? taxId = null, Guid? acc = null, decimal qty = 2m) => new(Guid.NewGuid(), qty, net, tax, taxId, acc == Guid.Empty ? null : new ResolvedPurchaseInventoryAccount(acc ?? Inv1));
    private static DirectInvoiceInput I(params DirectInvoiceLine[] lines) => new(Sup, "USD", null, 2, 0m, 0m, lines);
    private static DirectInvoicePlanResult P(DirectInvoiceInput i, ValidatedSupplierLiabilityAccount? ctl = null) => DirectSupplierInvoicePlanner.Plan(i, Taxes, ctl ?? new ValidatedSupplierLiabilityAccount(Ctl, Sup, Guid.NewGuid()), "USD");

    [Fact]
    public void Journal_balances_and_valuation_is_the_invoice_net()
    {
        var r = P(I(L(100.01m, 15m, TaxId), L(50m, acc: Inv2), L(20m, acc: Inv1)));
        Assert.True(r.Accepted);
        var j = r.Plan!.Combined;
        Assert.Equal(j.Sum(x => x.Debit), j.Sum(x => x.Credit));
        Assert.Equal(120.01m, j.Single(x => x.AccountId == Inv1).Debit);
        Assert.Equal(15m, j.Single(x => x.AccountId == TaxA).Debit);
        Assert.Equal(185.01m, j.Where(x => x.AccountId == Ctl).Sum(x => x.Credit));
        Assert.Equal([100.01m, 50m, 20m], r.Plan.Valuations.Select(v => v.Value));
    }

    [Fact]
    public void Exempt_tax_with_zero_amount_is_accepted()
    {
        Assert.True(P(I(L(10m, 0m, ExId))).Accepted);
        Assert.Equal(DirectInvoiceRefusal.TaxRecoverabilityNotSupported, P(I(L(10m, 1m, ExId))).RefusalCode);
    }

    [Theory]
    [InlineData("5", "0", DirectInvoiceRefusal.InvoiceLevelDiscountNeedsLandedCostContract)]
    [InlineData("0", "-0.01", DirectInvoiceRefusal.InvoiceRoundingDifferenceNotSupported)]
    [InlineData("0.01", "0.01", DirectInvoiceRefusal.InvoiceRoundingDifferenceNotSupported)]
    public void Invoice_level_discount_or_rounding_is_refused_with_its_own_code(string disc, string round, string code) =>
        Assert.Equal(code, P(I(L()) with { InvoiceLevelDiscount = decimal.Parse(disc), RoundingDifference = decimal.Parse(round) }).RefusalCode);

    [Theory]
    [InlineData("0")]
    [InlineData("-5")]
    public void A_zero_or_negative_net_is_refused_O5A(string net) =>
        Assert.Equal(DirectInvoiceRefusal.NetNotPositive, P(I(L(net: decimal.Parse(net)))).RefusalCode);

    [Theory]
    [InlineData(null)]
    [InlineData("-1")]
    [InlineData("0")]
    [InlineData("0.00000000000000000001")]
    public void A_foreign_currency_document_needs_a_rate_valid_by_the_central_validator(string? rate) =>
        Assert.Equal(DirectInvoiceRefusal.InvalidExchangeRate, P(I(L()) with { CurrencyCode = "EUR", ExchangeRate = rate is null ? null : decimal.Parse(rate) }).RefusalCode);

    [Fact]
    public void Refusal_matrix()
    {
        Assert.Equal(DirectInvoiceRefusal.SupplierControlAccountMissing, DirectSupplierInvoicePlanner.Plan(I(L()), Taxes, null, "USD").RefusalCode);
        Assert.Equal(DirectInvoiceRefusal.NoLines, P(I()).RefusalCode);
        Assert.Equal(DirectInvoiceRefusal.NonPositiveQuantity, P(I(L(qty: 0m))).RefusalCode);
        Assert.Equal(DirectInvoiceRefusal.NegativeAmount, P(I(L(tax: -1m))).RefusalCode);
        Assert.Equal(DirectInvoiceRefusal.AmountNotInMinorUnits, P(I(L(net: 1.005m))).RefusalCode);
        Assert.Equal(DirectInvoiceRefusal.InventoryAccountMissing, P(I(L(acc: Guid.Empty))).RefusalCode);
        Assert.Equal(DirectInvoiceRefusal.TaxRecoverabilityUndeclared, P(I(L(10m, 1m, null))).RefusalCode);
        Assert.Equal(DirectInvoiceRefusal.TaxRecoverabilityUndeclared, P(I(L(10m, 1m, Guid.NewGuid()))).RefusalCode);
        Assert.Equal(DirectInvoiceRefusal.TaxRecoverabilityNotSupported, P(I(L(10m, 1m, NrId))).RefusalCode);
                Assert.Equal(2, P(I(L(), L(qty: -1m))).RefusedLine);
    }

    [Fact]
    public void A_fully_recoverable_tax_without_an_account_is_refused() =>
        Assert.Equal(DirectInvoiceRefusal.TaxAccountMissing,
            DirectSupplierInvoicePlanner.Plan(I(L(10m, 1m, TaxId)), new Dictionary<Guid, TaxDeclaration> { [TaxId] = new(TaxRecoverability.FullyRecoverable, null) }, new ValidatedSupplierLiabilityAccount(Ctl, Sup, Guid.NewGuid()), "USD").RefusalCode);

    [Fact]
    public void Invoice_journal_carries_no_inventory_line_so_inventory_is_debited_once_by_the_engine_side_only()
    {
        var r = P(I(L(100.01m, 15m, TaxId), L(50m, acc: Inv2)));
        var p = r.Plan!;
        Assert.DoesNotContain(p.InvoiceJournal, x => x.AccountId == Inv1 || x.AccountId == Inv2);
        Assert.Equal(15m, p.InvoiceJournal.Single(x => x.AccountId == TaxA).Debit);
        Assert.Equal(15m, p.InvoiceJournal.Single(x => x.AccountId == Ctl).Credit);
        Assert.Equal(p.InvoiceJournal.Sum(x => x.Debit), p.InvoiceJournal.Sum(x => x.Credit));
        Assert.Equal(150.01m, p.StockSide.Sum(x => x.Debit));
        Assert.Equal(p.Valuations.Sum(v => v.Value), p.StockSide.Where(x => x.AccountId != Ctl).Sum(x => x.Debit));
        Assert.Equal(p.StockSide.Sum(x => x.Debit), p.StockSide.Sum(x => x.Credit));
        Assert.Equal(p.Valuations.Sum(v => v.Value), P(I(L(100.01m, 15m, TaxId), L(50m, acc: Inv2))).Plan!.Combined.Where(x => x.AccountId == Inv1 || x.AccountId == Inv2).Sum(x => x.Debit));
        Assert.Empty(P(I(L(10m))).Plan!.InvoiceJournal);
    }

    [Fact]
    public void A_control_account_validated_for_another_supplier_is_refused()
    {
        var other = new ValidatedSupplierLiabilityAccount(Ctl, Guid.NewGuid(), Guid.NewGuid());
        Assert.Equal(DirectInvoiceRefusal.SupplierControlAccountPartyMismatch, P(I(L()), other).RefusalCode);
    }

    [Fact]
    public void A_foreign_currency_document_is_detected_from_the_base_currency_not_from_a_caller_flag()
    {
        var foreign = I(L()) with { CurrencyCode = "EUR", ExchangeRate = null };
        Assert.Equal(DirectInvoiceRefusal.InvalidExchangeRate, DirectSupplierInvoicePlanner.Plan(foreign, Taxes, new ValidatedSupplierLiabilityAccount(Ctl, Sup, Guid.NewGuid()), "USD").RefusalCode);
        Assert.True(DirectSupplierInvoicePlanner.Plan(foreign with { ExchangeRate = 1.1m }, Taxes, new ValidatedSupplierLiabilityAccount(Ctl, Sup, Guid.NewGuid()), "USD").Accepted);
        Assert.True(DirectSupplierInvoicePlanner.Plan(foreign, Taxes, new ValidatedSupplierLiabilityAccount(Ctl, Sup, Guid.NewGuid()), "EUR").Accepted);
    }
}
