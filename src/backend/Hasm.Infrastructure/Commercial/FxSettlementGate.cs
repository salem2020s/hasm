using Hasm.Infrastructure.Ledger;

namespace Hasm.Infrastructure.Commercial;

/// <summary>One side of a settlement or allocation: the document currency and the sealed rate it was created or posted at (PHASE-3.13 s.6.2, row 12). A side that carries no rate (a cash voucher) has <c>Rate</c> null.</summary>
public sealed record FxSettlementSide(string? CurrencyCode, decimal? Rate);

/// <summary>
/// P-FX interim gate (fail closed, temporary and reversible; lead resolution of review finding H-1, ROADMAP 3.17 acceptance "allocation across different currencies or rates refused until 3.18", PHASE-3.15 S6 "any cross-rate match is refused").
/// Semantics: (1) a missing side or a missing or blank currency is refused, and different currencies are refused (<see cref="RefusalCode"/>, not supported until 3.18); (2) the BASE currency is always allowed (both sides rate 1 or none, validated by the central
/// <see cref="ExchangeRateValidator"/>: an unusable rate is refused with its code <c>invalid_exchange_rate</c>); (3) in the same NON-base currency both sides must carry a valid rate and the rates must be EQUAL, otherwise <see cref="DifferenceCode"/>
/// (a genuine exchange difference would arise, supported only after Phase 3.18); a side without a rate in a non-base currency (a voucher) is refused with the same code. This is an "unsupported scenario fails closed" rule, NOT a permanent accounting
/// equality requirement (IAS 21.21-23, 28-29: different rates are legitimate once 3.18 posts the difference). No tolerance, nothing is persisted, no rate is copied onto a settlement, no exchange-difference entry is invented.
/// </summary>
public static class FxSettlementGate
{
    public const string RefusalCode = "fx_settlement_not_supported";
    public const string DifferenceCode = "fx_difference_not_supported";

    /// <summary>True when allowed; otherwise <paramref name="refusalCode"/> names the refusal.</summary>
    public static bool TryAllow(FxSettlementSide? left, FxSettlementSide? right, string? baseCurrency, out string? refusalCode)
    {
        refusalCode = RefusalCode;
        if (left is null || right is null) return false;
        var lc = left.CurrencyCode?.Trim();
        var rc = right.CurrencyCode?.Trim();
        if (string.IsNullOrEmpty(lc) || string.IsNullOrEmpty(rc) || string.IsNullOrWhiteSpace(baseCurrency)) return false;
        if (!string.Equals(lc, rc, StringComparison.OrdinalIgnoreCase)) return false;
        if (string.Equals(lc, baseCurrency.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            if (ExchangeRateValidator.CheckForCurrency(lc, baseCurrency, left.Rate) != ExchangeRateCheck.Ok || ExchangeRateValidator.CheckForCurrency(rc, baseCurrency, right.Rate) != ExchangeRateCheck.Ok) { refusalCode = ExchangeRateValidator.InvalidCode; return false; }
            refusalCode = null;
            return true;
        }
        if (left.Rate is null || right.Rate is null) { refusalCode = DifferenceCode; return false; }
        if (!ExchangeRateValidator.IsValid(left.Rate) || !ExchangeRateValidator.IsValid(right.Rate)) { refusalCode = ExchangeRateValidator.InvalidCode; return false; }
        if (left.Rate != right.Rate) { refusalCode = DifferenceCode; return false; }
        refusalCode = null;
        return true;
    }
}
