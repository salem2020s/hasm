namespace Hasm.Infrastructure.Commercial;

/// <summary>One side of a settlement or allocation: the document currency and the rate it was created or posted at (PHASE-3.13 s.6.2, row 12).</summary>
public sealed record FxSettlementSide(string? CurrencyCode, decimal? Rate);

/// <summary>
/// P-FX: the single pure gate that refuses a settlement or allocation across different currencies or different rates, until 3.18.
/// Same currency AND same rate is allowed. It is fail closed: a missing, blank or non-positive currency or rate is refused.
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
        if (left.Rate is not > 0m || right.Rate is not > 0m) return false;
        if (left.Rate.Value != right.Rate.Value) return false;   // numeric equality: 1.0 equals 1.00
        refusalCode = null;
        return true;
    }
}
