namespace Hasm.Infrastructure.Receivables;

/// <summary>
/// One open item (Phase 3.17 R1, docs/PHASE-3.17.md): a DERIVED view row over an APPROVED receivable or payable document: the document amount (sealed gross total), its sealed due date (null when the document type does not seal one:
/// it is then NEVER aged, Q-R11), party, branch, currency and the allocated total. Nothing is stored and no balance is kept. The sign (receivable or payable, invoice or credit note) is NOT decided here: the document type
/// classification belongs to the 3.15/3.16 type registrations and is not built; every amount is the document's own positive total.
/// </summary>
public sealed record OpenItem(Guid DocumentId, string DocType, string? OfficialNumber, Guid PartyId, Guid BranchId, string Currency, DateOnly DocumentDate, DateOnly? DueDate, decimal Amount, decimal Allocated)
{
    /// <summary>Document amount minus the active allocations (R3 is not built: until it is, the allocated total is zero and says so in <see cref="OpenItemAllocations.None"/>).</summary>
    public decimal OpenAmount => Amount - Allocated;
}

/// <summary>Stable refusal codes of the open-item rules (fail closed: a row that breaks one is never silently corrected).</summary>
public static class OpenItemRules
{
    public const string NegativeAmount = "open_item_negative_amount";
    public const string NegativeAllocation = "open_item_negative_allocation";
    public const string AllocationExceedsAmount = "allocation_exceeds_open_amount";
    public const string CurrencyInvalid = "open_item_currency_invalid";

    /// <summary>The refusal code of an inconsistent item, or null when it is consistent.</summary>
    public static string? Check(OpenItem item)
    {
        if (string.IsNullOrWhiteSpace(item.Currency) || item.Currency.Trim().Length != 3) return CurrencyInvalid;
        if (item.Amount < 0m) return NegativeAmount;
        if (item.Allocated < 0m) return NegativeAllocation;
        if (item.Allocated > item.Amount) return AllocationExceedsAmount;
        return null;
    }
}

/// <summary>Source of the allocated total per document (R3, NOT built). The only implementation today reports nothing allocated.</summary>
public interface IOpenItemAllocations
{
    Task<IReadOnlyDictionary<Guid, decimal>> TotalsAsync(Guid companyId, IReadOnlyCollection<Guid> documentIds, CancellationToken ct = default);

    /// <summary>A SQL scalar expression (numeric) of the allocated total of the document whose id is the SQL expression <paramref name="documentIdSql"/>, equal to what <see cref="TotalsAsync"/> reports (V-19: lets the reader page and filter in SQL). Null = not expressible in SQL: the reader then falls back to the in-memory read.</summary>
    string? AllocatedSql(string documentIdSql) => null;
}

/// <summary>No allocation record exists in the product (R3 is unbuilt): every document has an allocated total of zero.</summary>
public sealed class OpenItemAllocations : IOpenItemAllocations
{
    public static readonly OpenItemAllocations None = new();
    private OpenItemAllocations() { }
    public string? AllocatedSql(string documentIdSql) => "0::numeric";
    public Task<IReadOnlyDictionary<Guid, decimal>> TotalsAsync(Guid companyId, IReadOnlyCollection<Guid> documentIds, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyDictionary<Guid, decimal>>(new Dictionary<Guid, decimal>());
}
