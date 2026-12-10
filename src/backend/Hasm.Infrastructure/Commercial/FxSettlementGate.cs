namespace Hasm.Infrastructure.Commercial;

/// <summary>One side of a settlement or allocation: the document currency and the rate it was created or posted at (PHASE-3.13 s.6.2, row 12).</summary>
public sealed record FxSettlementSide(string? CurrencyCode, decimal? Rate);

/// <summary>
/// P-FX (interim gate, owner directive D-472, docs/OWNER-DECISIONS-FINAL-2026-12-10.md section 2a P10): refuses a settlement or allocation across DIFFERENT CURRENCIES ("not supported until 3.18", which will post exchange differences, IAS 21.28-29).
/// A same-currency settlement is allowed whatever rate each document carries: equality of exchange rates across different transaction dates is NOT a requirement (IAS 21.21-23) and no tolerance is applied. The rate on a side is
/// ignored here and is never copied onto a settlement. Fail closed: a missing side or a missing or blank currency is refused. Base-currency identity is an engineering rule of the caller (same currency, rate 1).
/// No exchange-difference entry is invented, nothing is persisted, and nothing calls it yet (3.15 S6, 3.16 S3/B3 and 3.17 R3 must).
/// </summary>
public static class FxSettlementGate
{
    public const string RefusalCode = "fx_settlement_not_supported";

    /// <summary>True when allowed; otherwise <paramref name="refusalCode"/> is <see cref="RefusalCode"/>.</summary>
    public static bool TryAllow(FxSettlementSide? left, FxSettlementSide? right, out string? refusalCode)
    {
        refusalCode = RefusalCode;
        if (left is null || right is null) return false;
        var lc = left.CurrencyCode?.Trim();
        var rc = right.CurrencyCode?.Trim();
        if (string.IsNullOrEmpty(lc) || string.IsNullOrEmpty(rc)) return false;
        if (!string.Equals(lc, rc, StringComparison.OrdinalIgnoreCase)) return false;
        refusalCode = null;
        return true;
    }
}
