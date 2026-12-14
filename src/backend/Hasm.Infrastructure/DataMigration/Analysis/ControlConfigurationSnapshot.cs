namespace Hasm.Infrastructure.DataMigration.Analysis;

/// <summary>Which side of the party a role describes (the classifier never infers it from names or signs).</summary>
public enum ControlPartyRole : short { Customer = 1, Supplier = 2 }

/// <summary>One party role as configured (customer or supplier). The control account is referenced by its chart CODE (the future read slice resolves ids to codes); null when none is set.</summary>
public sealed record PartyRoleConfig(string PartyCode, ControlPartyRole Role, bool IsActive, string? ControlAccountCode);

/// <summary>One line of a commercial accounting mapping version. <c>CreatesCustomerReceivable</c> is the allocation allow-list fact (Q-R3-5, 3.17) supplied by the reader; this type never decides it.</summary>
public sealed record MappingLineConfig(string DocumentType, bool CreatesCustomerReceivable, string? ReceivableAccountCode, string? UnbilledReceivableAccountCode);

public sealed record CommercialMappingVersionConfig(long Version, bool IsCurrent, IReadOnlyList<MappingLineConfig> Lines);

/// <summary>One inventory accounting configuration version (3.7A). Issue, adjustment and variance accounts are listed only so tests and the classifier can prove they are NOT register-bound (design 2, review H-A).
/// <c>CommercialIssueCounterAccountCode</c> (KC) cannot be set while COGS clearing is refused; it is carried so a later activation is reviewed before it is treated as ordinary GL.</summary>
public sealed record InventoryAccountingVersionConfig(long Version, bool IsCurrent, string? DefaultInventoryAccountCode, IReadOnlyList<string> GroupAccountCodes, string? ObligationAccountCode,
    string? ReceiptCounterAccountCode, string? IssueCounterAccountCode, string? AdjustmentCounterAccountCode, string? VarianceAccountCode, string? CommercialIssueCounterAccountCode);

/// <summary>One cheque policy version: its three accounts carry the cheque register (status, holder, due date per cheque) that the v1 templates cannot populate.</summary>
public sealed record ChequePolicyVersionConfig(long Version, string? ReceivableAccountCode, string? UnderCollectionAccountCode, string? ReturnedAccountCode);

/// <summary>
/// Read snapshot of the explicit configuration that assigns control accounts (design 2). Pure data, no I/O. Account references are chart codes compared ordinally and exactly. Every list is
/// copied, so a caller cannot change the snapshot after construction, and nothing here depends on the order of the input lists.
/// </summary>
public sealed class ControlConfigurationSnapshot
{
    public IReadOnlyList<PartyRoleConfig> PartyRoles { get; }
    public IReadOnlyList<CommercialMappingVersionConfig> MappingVersions { get; }
    public IReadOnlyList<InventoryAccountingVersionConfig> InventoryVersions { get; }
    public IReadOnlyList<ChequePolicyVersionConfig> ChequePolicies { get; }

    public ControlConfigurationSnapshot(IEnumerable<PartyRoleConfig>? partyRoles = null, IEnumerable<CommercialMappingVersionConfig>? mappingVersions = null,
        IEnumerable<InventoryAccountingVersionConfig>? inventoryVersions = null, IEnumerable<ChequePolicyVersionConfig>? chequePolicies = null)
    {
        PartyRoles = [.. partyRoles ?? []];
        MappingVersions = [.. mappingVersions ?? []];
        InventoryVersions = [.. inventoryVersions ?? []];
        ChequePolicies = [.. chequePolicies ?? []];
    }

    public static ControlConfigurationSnapshot Empty { get; } = new();
}
