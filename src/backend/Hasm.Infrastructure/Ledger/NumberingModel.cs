using System.Text.RegularExpressions;
using Hasm.Infrastructure.CompanyConfiguration;

namespace Hasm.Infrastructure.Ledger;

/// <summary>Document types that receive official numbers. A registry (not free text) so a rule can only exist for a document the system knows.</summary>
public static class DocumentTypes
{
    public const string JournalEntry = "journal_entry";
    public const string StockReceipt = "stock_receipt";
    public const string StockIssue = "stock_issue";
    public const string StockTransfer = "stock_transfer";
    /// <summary>Stocktake sheets (Phase 3.8B-1): numbered at approval like stock documents.</summary>
    public const string Stocktake = "stocktake";
    /// <summary>Stock adjustments generated from an approved stocktake (Phase 3.8B-2): numbered when they are generated (they are born approved).</summary>
    public const string StockAdjustment = "stock_adjustment";

    /// <summary>Purchase orders (Phase 3.15 S2): numbered at approval by the commercial document service; an order has no stock or ledger effect.</summary>
    public const string PurchaseOrder = "purchase_order";

    /// <summary>Tracking reassignments (Phase 3.8C S4b, CQ-14 (a)): numbered when the independent approver approves and posts them (quantity-only: no stock value, no journal).</summary>
    public const string TrackingReassignment = "tracking_reassignment";

    /// <summary>Cash and bank vouchers, receipts and payments (Phase 3.14 S2b, D-522): numbered when the independent approver approves them, in the same transaction as the voucher's journal entry; a voided voucher keeps its number and the number is never reused.</summary>
    public const string CashVoucher = "cash_voucher";

    /// <summary>Cash and bank transfers between two accounts of one branch (Phase 3.14 S3b): numbered when the independent approver approves them, in the same transaction as the transfer's two-sided journal entry; a voided transfer keeps its number and the number is never reused.</summary>
    public const string CashTransfer = "cash_transfer";

    // Sales document types (Phase 3.16 S2, docs/PHASE-3.16.md section 5): NAMES and DEFAULT PREFIXES only. They are deliberately NOT in <see cref="All"/>: listing a type in All is the ACTIVATION step (it exposes a numbering rule and the approval-policy
    // document type list), taken by the slice that registers the type in production. The commercial service numbers a registered type through IssueForRegisteredTypeAsync, which uses the default prefix below when no rule row exists.
    public const string Quotation = "quotation";
    public const string SalesOrder = "sales_order";
    public const string DeliveryNote = "delivery_note";
    public const string SalesInvoice = "sales_invoice";
    public const string SalesReturn = "sales_return";

    public static IReadOnlyList<string> All { get; } = [JournalEntry, StockReceipt, StockIssue, StockTransfer, Stocktake, StockAdjustment, PurchaseOrder, TrackingReassignment, CashVoucher, CashTransfer];

    /// <summary>Only journal entries run through the ordered approval-policy engine; stock documents use the independent-approver rule of their own service.</summary>
    public static bool UsesApprovalPolicies(string? docType) => docType == JournalEntry;

    /// <summary>PA-5 (D-545, D-212): cash vouchers and cash transfers consult the approval-policy engine for WHO may do their single approval step (never a multi-step flow); see <c>CashApprovalPolicy</c>.</summary>
    public static bool UsesSingleStepApprovalPolicies(string? docType) => docType is CashVoucher or CashTransfer;

    public static string DefaultPrefix(string docType) => docType switch { JournalEntry => "JV", StockReceipt => "SR", StockIssue => "SI", StockTransfer => "ST", Stocktake => "STK", StockAdjustment => "SA", PurchaseOrder => "PO", Quotation => "QT", SalesOrder => "SO", DeliveryNote => "DN", SalesInvoice => "INV", SalesReturn => "RTN", TrackingReassignment => "TR", CashVoucher => "CV", CashTransfer => "CT", _ => "" };

    public static bool IsKnown(string? docType) => docType is not null && All.Contains(docType, StringComparer.Ordinal);
}

/// <summary>A numbering rule. <c>Exists</c> false = documented defaults shown, nothing stored yet (a read never creates the row).</summary>
public sealed record NumberingRuleView(string DocType, string Prefix, string Separator, int Width, bool PerBranch, bool PerFiscalYear, long Revision, bool Exists, bool NumbersIssued)
{
    public static NumberingRuleView Default(string docType) => new(docType, DocumentTypes.DefaultPrefix(docType), "-", 6, false, true, 0, false, false);
}

public sealed record NumberingRuleInput(string? Prefix, string? Separator, int? Width, bool? PerBranch, bool? PerFiscalYear);

/// <summary>Scope of one issuance. Labels are what appears inside the number; ids select the counter.</summary>
public sealed record NumberScope(Guid? BranchId, string? BranchCode, Guid? FiscalYearId, string? FiscalYearLabel);

public sealed record IssuedNumber(string Number, long Value, Guid BranchId, Guid FiscalYearId);

public static partial class NumberingValidation
{
    [GeneratedRegex("^[A-Za-z0-9._-]{0,20}$")] private static partial Regex PrefixShape();
    [GeneratedRegex("^[A-Za-z0-9._/-]{0,3}$")] private static partial Regex SeparatorShape();

    public static bool TryNormalize(NumberingRuleInput? input, out string prefix, out string separator, out int width, out bool perBranch, out bool perYear, out List<FieldError> errors)
    {
        errors = [];
        prefix = separator = ""; width = 6; perBranch = perYear = false;
        if (input is null) { errors.Add(new("body", "required")); return false; }
        prefix = input.Prefix?.Trim() ?? "";
        separator = input.Separator?.Trim() ?? "";
        if (!PrefixShape().IsMatch(prefix)) errors.Add(new("prefix", "invalid_format"));
        if (!SeparatorShape().IsMatch(separator)) errors.Add(new("separator", "invalid_format"));
        if (input.Width is null) errors.Add(new("width", "required"));
        else if (input.Width is < 1 or > 12) errors.Add(new("width", "out_of_range"));
        else width = input.Width.Value;
        if (input.PerBranch is null) errors.Add(new("perBranch", "required")); else perBranch = input.PerBranch.Value;
        if (input.PerFiscalYear is null) errors.Add(new("perFiscalYear", "required")); else perYear = input.PerFiscalYear.Value;
        return errors.Count == 0;
    }
}
