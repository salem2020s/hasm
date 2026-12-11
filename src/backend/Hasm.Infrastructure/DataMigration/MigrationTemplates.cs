namespace Hasm.Infrastructure.DataMigration;

/// <summary>The canonical opening templates of Phase 3.27 (owner decision 2026-12-11, topic 1: canonical XLSX/CSV first, no format detection). See <c>docs/PHASE-3.27-DATA-MIGRATION-DESIGN.md</c> section 3.</summary>
public enum MigrationTemplateKind : short { OpeningTrialBalance = 1, OpeningReceivables = 2, OpeningPayables = 3, OpeningStock = 4 }

public enum MigrationColumnType { Text, Code, Reference, Currency, Side, Amount, Quantity, Date }

public sealed record MigrationColumn(string Name, MigrationColumnType Type, bool Required);

/// <summary>One versioned canonical template: its code, version and exact column contract. The caller names the template and version; nothing is inferred from the file.</summary>
public sealed record MigrationTemplate(MigrationTemplateKind Kind, string Code, int Version, IReadOnlyList<MigrationColumn> Columns)
{
    public MigrationColumn? Column(string name) => Columns.FirstOrDefault(c => c.Name == name);
}

/// <summary>A machine-readable refusal or finding. <c>RowNo</c> is the 1-based source row (0 = file level); <c>Column</c> the template column, when one applies.</summary>
public sealed record MigrationIssue(string Code, int RowNo = 0, string? Column = null, string? Detail = null);

public static class MigrationTemplates
{
    public const int CurrentVersion = 1;

    private static MigrationColumn R(string n, MigrationColumnType t) => new(n, t, true);
    private static MigrationColumn O(string n, MigrationColumnType t) => new(n, t, false);

    public static readonly MigrationTemplate OpeningTrialBalanceV1 = new(MigrationTemplateKind.OpeningTrialBalance, "opening_trial_balance", 1,
    [
        R("source_ref", MigrationColumnType.Reference), R("account_code", MigrationColumnType.Code), O("branch_code", MigrationColumnType.Code), R("currency", MigrationColumnType.Currency),
        R("side", MigrationColumnType.Side), R("amount_fc", MigrationColumnType.Amount), R("amount_base", MigrationColumnType.Amount),
    ]);

    private static IReadOnlyList<MigrationColumn> OpenItemColumns() =>
    [
        R("source_ref", MigrationColumnType.Reference), R("party_code", MigrationColumnType.Code), R("control_account_code", MigrationColumnType.Code), O("branch_code", MigrationColumnType.Code),
        R("document_date", MigrationColumnType.Date), O("due_date", MigrationColumnType.Date), O("document_ref", MigrationColumnType.Reference), R("currency", MigrationColumnType.Currency),
        R("amount_fc", MigrationColumnType.Amount), R("amount_base", MigrationColumnType.Amount),
    ];

    public static readonly MigrationTemplate OpeningReceivablesV1 = new(MigrationTemplateKind.OpeningReceivables, "opening_receivables", 1, OpenItemColumns());
    public static readonly MigrationTemplate OpeningPayablesV1 = new(MigrationTemplateKind.OpeningPayables, "opening_payables", 1, OpenItemColumns());

    public static readonly MigrationTemplate OpeningStockV1 = new(MigrationTemplateKind.OpeningStock, "opening_stock", 1,
    [
        R("source_ref", MigrationColumnType.Reference), R("item_code", MigrationColumnType.Code), R("warehouse_code", MigrationColumnType.Code), R("unit_code", MigrationColumnType.Code),
        R("inventory_account_code", MigrationColumnType.Code), O("branch_code", MigrationColumnType.Code), R("layer_date", MigrationColumnType.Date),
        R("quantity", MigrationColumnType.Quantity), R("value_base", MigrationColumnType.Amount),
    ]);

    public static IReadOnlyList<MigrationTemplate> All { get; } = [OpeningTrialBalanceV1, OpeningReceivablesV1, OpeningPayablesV1, OpeningStockV1];

    /// <summary>The exact template for a kind and version, or a refusal (<c>template_unknown</c>, <c>template_version_unsupported</c>).</summary>
    public static MigrationTemplate? Find(MigrationTemplateKind kind, int version, out MigrationIssue? issue)
    {
        issue = null;
        var byKind = All.Where(t => t.Kind == kind).ToList();
        if (byKind.Count == 0) { issue = new MigrationIssue("template_unknown"); return null; }
        var t = byKind.FirstOrDefault(x => x.Version == version);
        if (t is null) issue = new MigrationIssue("template_version_unsupported", Detail: version.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return t;
    }
}

public enum BalanceSide : short { Debit = 1, Credit = 2 }

/// <summary>One opening trial-balance line: both the source transaction-currency amount and the source base carrying value (owner topic 5; no conversion).</summary>
public sealed record TrialBalanceLine(int RowNo, string SourceRef, string AccountCode, string? BranchCode, string Currency, BalanceSide Side, decimal AmountFc, decimal AmountBase);

/// <summary>One opening open item (receivable: debit balance; payable: credit balance). Strictly positive: advances and unapplied credits are not representable (Q-R3-13).</summary>
public sealed record OpenItemLine(int RowNo, string SourceRef, string PartyCode, string ControlAccountCode, string? BranchCode, DateOnly DocumentDate, DateOnly? DueDate, string? DocumentRef,
    string Currency, decimal AmountFc, decimal AmountBase);

/// <summary>One opening cost layer: quantity and base carrying value as given (no unit cost is derived, so nothing is rounded).</summary>
public sealed record StockLayerLine(int RowNo, string SourceRef, string ItemCode, string WarehouseCode, string UnitCode, string InventoryAccountCode, string? BranchCode, DateOnly LayerDate,
    decimal Quantity, decimal ValueBase);

/// <summary>The result of reading one canonical file. When <c>IsOk</c> is false <c>Lines</c> is empty (whole-file refusal). <c>FileSha256</c> is the hash of the exact bytes and is present whenever bytes were supplied.</summary>
public sealed record MigrationFileResult<T>(bool IsOk, MigrationTemplate? Template, string? FileSha256, IReadOnlyList<T> Lines, IReadOnlyList<MigrationIssue> Issues);
