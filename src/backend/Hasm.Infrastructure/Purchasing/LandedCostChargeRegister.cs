namespace Hasm.Infrastructure.Purchasing;

public enum ChargeOpenItemState { Open = 1, Cleared = 2 }

/// <summary>A register row. <see cref="Amount"/> is always positive; the sign comes from <see cref="Sign"/>. <see cref="SourceStatedTotal"/> is the stated total of the source document.</summary>
public sealed record LandedCostChargeRow(
    Guid RowId, string ChargeType, string SourceDocumentKey, decimal SourceStatedTotal, Guid LandedCostDocumentId, decimal Amount, LandedChargeSign Sign,
    ChargeOpenItemState State, string? ClearedByInvoice)
{
    public decimal SignedAmount => Sign == LandedChargeSign.Reduction ? -Amount : Amount;
}

public static class LandedCostChargeRegisterCodes
{
    public const string SourceDuplicate = "charge_source_duplicate";
    public const string ExceedsSource = LandedCostRefusal.SourceAlreadyUsedBeyondTotal;
    public const string Invalid = "charge_register_row_invalid";
    public const string SourceTotalMismatch = "charge_source_total_mismatch";
    public const string RowNotFound = "charge_register_row_not_found";
    public const string AlreadyCleared = "charge_register_row_already_cleared";
}

/// <summary>
/// B2-PUR-2 (contract section 5, K14): append-only, thread-safe in-memory charge register. A source document is registered at most once per charge type; the amounts drawn from one source document over ALL landed-cost
/// documents never exceed its stated total. Open-item state moves forward only (Open to Cleared by a named invoice). No persistence, no posting.
/// </summary>
public sealed class LandedCostChargeRegister
{
    private readonly object _gate = new();
    private readonly List<LandedCostChargeRow> _rows = [];

    public (LandedCostChargeRow? Row, string? Code) Register(string? chargeType, string? sourceDocumentKey, decimal sourceStatedTotal, Guid landedCostDocumentId, decimal amount, LandedChargeSign sign)
    {
        if (string.IsNullOrWhiteSpace(chargeType) || string.IsNullOrWhiteSpace(sourceDocumentKey) || landedCostDocumentId == Guid.Empty || amount <= 0m || sourceStatedTotal <= 0m || !Enum.IsDefined(sign))
            return (null, LandedCostChargeRegisterCodes.Invalid);
        lock (_gate)
        {
            if (_rows.Any(r => r.ChargeType == chargeType && r.SourceDocumentKey == sourceDocumentKey)) return (null, LandedCostChargeRegisterCodes.SourceDuplicate);
            var same = _rows.Where(r => r.SourceDocumentKey == sourceDocumentKey).ToList();
            if (same.Any(r => r.SourceStatedTotal != sourceStatedTotal)) return (null, LandedCostChargeRegisterCodes.SourceTotalMismatch);
            if (same.Sum(r => r.Amount) + amount > sourceStatedTotal) return (null, LandedCostChargeRegisterCodes.ExceedsSource);
            var row = new LandedCostChargeRow(Guid.NewGuid(), chargeType, sourceDocumentKey, sourceStatedTotal, landedCostDocumentId, amount, sign, ChargeOpenItemState.Open, null);
            _rows.Add(row);
            return (row, null);
        }
    }

    /// <summary>Open to Cleared by a named supplier or carrier invoice. A second clear (or any move back) is refused.</summary>
    public string? Clear(Guid rowId, string? invoiceReference)
    {
        if (string.IsNullOrWhiteSpace(invoiceReference)) return LandedCostChargeRegisterCodes.Invalid;
        lock (_gate)
        {
            var i = _rows.FindIndex(r => r.RowId == rowId);
            if (i < 0) return LandedCostChargeRegisterCodes.RowNotFound;
            if (_rows[i].State == ChargeOpenItemState.Cleared) return LandedCostChargeRegisterCodes.AlreadyCleared;
            _rows[i] = _rows[i] with { State = ChargeOpenItemState.Cleared, ClearedByInvoice = invoiceReference.Trim() };
            return null;
        }
    }

    public IReadOnlyList<LandedCostChargeRow> Snapshot() { lock (_gate) return [.. _rows]; }

    /// <summary>Signed sum of the OPEN items of one charge type (input of the K13 reconciliation).</summary>
    public decimal OpenSignedSum(string chargeType) { lock (_gate) return _rows.Where(r => r.ChargeType == chargeType && r.State == ChargeOpenItemState.Open).Sum(r => r.SignedAmount); }

    public IReadOnlyList<LandedCostOpenItem> OpenItems() { lock (_gate) return _rows.Where(r => r.State == ChargeOpenItemState.Open).Select(r => new LandedCostOpenItem(r.ChargeType, r.SignedAmount)).ToList(); }
}
