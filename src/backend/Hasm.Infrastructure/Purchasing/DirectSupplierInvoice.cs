using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.PurchaseAccounting;
namespace Hasm.Infrastructure.Purchasing;

/// <summary>Stable refusal codes of the direct-mode supplier invoice planning (Phase 3.15 S7). Persisted nowhere yet; part of the future API contract.</summary>
public static class DirectInvoiceRefusal
{
    /// <summary>Q-P13 a-A (D-313) is ANSWERED: an invoice-level discount is allocated by the landed-cost split (D-218, S10). That needs an approved charge type and contract version, which do not exist yet: refused until then.</summary>
    public const string InvoiceLevelDiscountNeedsLandedCostContract = "invoice_level_discount_requires_landed_cost_contract";
    /// <summary>Q-P13 c-A (D-313): a rounding difference is refused, permanently.</summary>
    public const string InvoiceRoundingDifferenceNotSupported = "invoice_rounding_difference_not_supported";
    public const string NetNotPositive = "net_amount_not_positive";
    public const string InvalidExchangeRate = ExchangeRateValidator.InvalidCode;
    public const string NoLines = "invoice_has_no_lines";
    public const string NonPositiveQuantity = "quantity_not_positive";
    public const string NegativeAmount = "amount_negative";
    public const string AmountNotInMinorUnits = "amount_not_in_minor_units";
    public const string TaxRecoverabilityUndeclared = "tax_recoverability_undeclared";
    public const string TaxRecoverabilityNotSupported = "tax_recoverability_not_supported";
    public const string TaxAccountMissing = "tax_account_missing";
    public const string InventoryAccountMissing = "inventory_account_missing";
    public const string SupplierControlAccountMissing = "supplier_control_account_missing";
    public const string SupplierControlAccountPartyMismatch = PurchaseAccountRefusal.SupplierControlAccountPartyMismatch;
    public const string FxDifferenceNotSupported = "fx_difference_not_supported";
}

/// <summary>A direct-mode invoice line in BASE currency (conversion at the dated rate belongs to the commercial snapshot). <c>BaseNet</c> is the line net after line discount; it is the receipt valuation of the line.</summary>
public sealed record DirectInvoiceLine(Guid ItemId, decimal Quantity, decimal BaseNet, decimal BaseTax, Guid? TaxId, ResolvedPurchaseInventoryAccount? InventoryAccount);

/// <summary>Invoice-level facts. <c>InvoiceLevelDiscount</c> and <c>RoundingDifference</c> are the amounts NOT already inside the line amounts (any non-zero value is refused, see the codes).</summary>
public sealed record DirectInvoiceInput(Guid SupplierId, string CurrencyCode, decimal? ExchangeRate, int MinorUnits, decimal InvoiceLevelDiscount, decimal RoundingDifference, IReadOnlyList<DirectInvoiceLine> Lines);

/// <summary>One stock valuation the physical event must carry: the item, quantity and the invoice net as the receipt valuation (D-205, "receipts cost from the invoice").</summary>
public sealed record DirectReceiptValuation(Guid ItemId, decimal Quantity, decimal Value);

/// <summary>
/// The plan keeps the two sides APART (S7-1 option B, D-571): <c>StockSide</c> is the stock engine's own journal (Dr inventory per line account, Cr the supplier control account for the net); it is what the engine posts from <c>Valuations</c> and purchasing
/// must NEVER post it. <c>InvoiceJournal</c> is the ONLY journal purchasing posts: Dr input tax, Cr supplier control account for the tax (empty when there is no tax) and it carries no inventory line. <c>Combined</c> is the sum of both, for balance checks only.
/// </summary>
public sealed record DirectInvoicePlan(IReadOnlyList<DirectReceiptValuation> Valuations, IReadOnlyList<JournalEntryLine> StockSide, IReadOnlyList<JournalEntryLine> InvoiceJournal)
{
    public IReadOnlyList<JournalEntryLine> Combined => [.. StockSide, .. InvoiceJournal];
}

public sealed record DirectInvoicePlanResult(DirectInvoicePlan? Plan, string? RefusalCode, int? RefusedLine)
{
    public bool Accepted => Plan is not null;
    public static DirectInvoicePlanResult Refuse(string code, int? line = null) => new(null, code, line);
}

/// <summary>
/// Pure planning of a direct-mode supplier invoice (Phase 3.15 S7): ONE physical event valued at the invoice net, two journals kept apart (stock side for the engine: Dr inventory per line account, Cr supplier control account for the net; invoice journal for purchasing: Dr input tax FULLY recoverable only, Cr supplier control account for the tax, never an inventory line) (credit
/// purchase only, Q-P7 A). No GRNI is involved (the goods and the invoice arrive together). INERT: no caller, no persistence, creates no stock itself. A non-positive net is refused (O5-A). Q-P13 is ANSWERED (D-313: a-A landed-cost split, c-A rounding refused): an invoice-level discount outside the line amounts is still REFUSED, with its own code, until the
/// landed-cost contract version exists to allocate it; a rounding difference is refused. A foreign-currency document needs a valid rate by the central <c>ExchangeRateValidator</c> (D-556); the rate is never re-derived here and
/// any rate difference waits for 3.18. Amounts must already be in the base minor units (rounding is the snapshot's job, never done here).
/// </summary>
public static class DirectSupplierInvoicePlanner
{
    public static DirectInvoicePlanResult Plan(DirectInvoiceInput inv, IReadOnlyDictionary<Guid, TaxDeclaration> taxes, ValidatedSupplierLiabilityAccount? supplierControlAccount, string baseCurrency)
    {
        if (supplierControlAccount is null) return DirectInvoicePlanResult.Refuse(DirectInvoiceRefusal.SupplierControlAccountMissing);
        if (supplierControlAccount.PartyId != inv.SupplierId) return DirectInvoicePlanResult.Refuse(DirectInvoiceRefusal.SupplierControlAccountPartyMismatch);
        if (inv.Lines.Count == 0) return DirectInvoicePlanResult.Refuse(DirectInvoiceRefusal.NoLines);
        if (inv.RoundingDifference != 0m) return DirectInvoicePlanResult.Refuse(DirectInvoiceRefusal.InvoiceRoundingDifferenceNotSupported);
        if (inv.InvoiceLevelDiscount != 0m) return DirectInvoicePlanResult.Refuse(DirectInvoiceRefusal.InvoiceLevelDiscountNeedsLandedCostContract);
        if (!string.Equals(inv.CurrencyCode, baseCurrency, StringComparison.Ordinal) && !ExchangeRateValidator.IsValid(inv.ExchangeRate)) return DirectInvoicePlanResult.Refuse(DirectInvoiceRefusal.InvalidExchangeRate);
        var inventory = new Dictionary<Guid, decimal>();
        var inputTax = new Dictionary<Guid, decimal>();
        var vals = new List<DirectReceiptValuation>();
        decimal net = 0m, tax = 0m;
        for (var i = 0; i < inv.Lines.Count; i++)
        {
            var l = inv.Lines[i]; var no = i + 1;
            if (l.Quantity <= 0m) return DirectInvoicePlanResult.Refuse(DirectInvoiceRefusal.NonPositiveQuantity, no);
            if (l.BaseNet <= 0m) return DirectInvoicePlanResult.Refuse(DirectInvoiceRefusal.NetNotPositive, no);
            if (l.BaseTax < 0m) return DirectInvoicePlanResult.Refuse(DirectInvoiceRefusal.NegativeAmount, no);
            if (Math.Round(l.BaseNet, inv.MinorUnits, MidpointRounding.AwayFromZero) != l.BaseNet || Math.Round(l.BaseTax, inv.MinorUnits, MidpointRounding.AwayFromZero) != l.BaseTax)
                return DirectInvoicePlanResult.Refuse(DirectInvoiceRefusal.AmountNotInMinorUnits, no);
            if (l.InventoryAccount is null) return DirectInvoicePlanResult.Refuse(DirectInvoiceRefusal.InventoryAccountMissing, no);
            if (l.BaseTax > 0m || l.TaxId is not null)
            {
                if (l.TaxId is null || !taxes.TryGetValue(l.TaxId.Value, out var d)) return DirectInvoicePlanResult.Refuse(DirectInvoiceRefusal.TaxRecoverabilityUndeclared, no);
                if (d.Recoverability == TaxRecoverability.FullyRecoverable)
                {
                    if (l.BaseTax > 0m)
                    {
                        if (d.InputTaxAccountId is null) return DirectInvoicePlanResult.Refuse(DirectInvoiceRefusal.TaxAccountMissing, no);
                        inputTax[d.InputTaxAccountId.Value] = inputTax.GetValueOrDefault(d.InputTaxAccountId.Value) + l.BaseTax;
                    }
                }
                else if (d.Recoverability != TaxRecoverability.ZeroRatedOrExempt || l.BaseTax != 0m)
                    return DirectInvoicePlanResult.Refuse(DirectInvoiceRefusal.TaxRecoverabilityNotSupported, no);
            }
            inventory[l.InventoryAccount.AccountId] = inventory.GetValueOrDefault(l.InventoryAccount.AccountId) + l.BaseNet;
            vals.Add(new(l.ItemId, l.Quantity, l.BaseNet));
            net += l.BaseNet; tax += l.BaseTax;
        }
        var stock = new List<JournalEntryLine>();
        stock.AddRange(inventory.OrderBy(k => k.Key).Select(k => new JournalEntryLine(k.Key, k.Value, 0m)));
        stock.Add(new(supplierControlAccount.AccountId, 0m, net));
        var invoice = new List<JournalEntryLine>();
        if (tax > 0m)
        {
            invoice.AddRange(inputTax.OrderBy(k => k.Key).Select(k => new JournalEntryLine(k.Key, k.Value, 0m)));
            invoice.Add(new(supplierControlAccount.AccountId, 0m, tax));
        }
        return new(new DirectInvoicePlan(vals, stock, invoice), null, null);
    }
}
