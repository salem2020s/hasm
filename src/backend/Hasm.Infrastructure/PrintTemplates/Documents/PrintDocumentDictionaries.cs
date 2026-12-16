using System.Globalization;
using Hasm.Infrastructure.Cash;
using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.Reporting;

namespace Hasm.Infrastructure.PrintTemplates.Documents;

/// <summary>The two data dictionaries (field allow-lists) of the printable document types and the data builders that fill them. Every printed figure is formatted from the source decimal by <see cref="PdfReportRenderer.FormatMoney"/> (grouped, at least 2 decimals, never rounded).</summary>
public sealed class PrintDocumentDictionaries : IPrintDataDictionaryProvider
{
    private static readonly string[] JournalScalars = ["doc.number", "doc.date", "doc.description", "doc.currency", "doc.total", "doc.debit_total", "doc.credit_total", "doc.status", "barcode_code128.number"];
    private static readonly string[] JournalLineFields = ["line_no", "account", "description", "currency", "debit", "credit", "rate", "base_debit", "base_credit"];
    private static readonly string[] VoucherScalars = ["doc.number", "doc.kind", "doc.date", "doc.currency", "doc.account", "doc.party", "doc.reference", "doc.note", "doc.total", "doc.status", "barcode_code128.number"];
    private static readonly string[] VoucherLineFields = ["line_no", "account", "description", "amount"];

    public static readonly PrintDataDictionary Journal = new(JournalScalars, new Dictionary<string, IReadOnlySet<string>> { ["lines"] = new HashSet<string>(JournalLineFields) });
    public static readonly PrintDataDictionary Voucher = new(VoucherScalars, new Dictionary<string, IReadOnlySet<string>> { ["lines"] = new HashSet<string>(VoucherLineFields) });

    public PrintDataDictionary? For(string documentType) => documentType switch { PrintDocumentTypes.JournalEntry => Journal, PrintDocumentTypes.CashVoucher => Voucher, _ => null };

    private static string Money(decimal d) => PdfReportRenderer.FormatMoney(d, 2);
    private static string Date(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>Printed text of an entity id. Default: the id itself (nothing is revealed that the document's own permission does not cover).</summary>
    private static string Label(IReadOnlyDictionary<Guid, string>? labels, Guid id) => labels is not null && labels.TryGetValue(id, out var t) && !string.IsNullOrWhiteSpace(t) ? t : id.ToString("D");

    public static PrintDocumentData FromJournal(JournalEntryView v, bool arabic, IReadOnlyDictionary<Guid, string>? accountLabels = null)
    {
        var h = v.Header;
        var lines = v.Lines.OrderBy(l => l.LineNo).Select(l => (IReadOnlyDictionary<string, string?>)new Dictionary<string, string?>
        {
            ["line_no"] = l.LineNo.ToString(CultureInfo.InvariantCulture), ["account"] = Label(accountLabels, l.AccountId), ["description"] = l.Description, ["currency"] = l.Currency,
            ["debit"] = Money(l.Debit), ["credit"] = Money(l.Credit), ["rate"] = PdfReportRenderer.FormatValue(l.Rate, ReportColumnType.Rate, arabic),
            ["base_debit"] = Money(l.BaseDebit), ["base_credit"] = Money(l.BaseCredit),
        }).ToList();
        var status = h.Status == JournalStatus.Reversed ? (arabic ? "معكوس" : "REVERSED") : h.Status == JournalStatus.Posted ? (arabic ? "مرحّل" : "Posted") : null;
        var scalars = new Dictionary<string, string?>
        {
            ["doc.number"] = h.Number, ["doc.date"] = Date(h.EntryDate), ["doc.description"] = h.Description, ["doc.currency"] = h.BaseCurrency, ["doc.total"] = Money(h.BaseTotal),
            ["doc.debit_total"] = Money(v.BaseDebitTotal), ["doc.credit_total"] = Money(v.BaseCreditTotal), ["doc.status"] = status, ["barcode_code128.number"] = h.Number,
        };
        var data = new PrintRenderData(scalars, new Dictionary<string, IReadOnlyList<IReadOnlyDictionary<string, string?>>> { ["lines"] = lines });
        return new(PrintDocumentTypes.JournalEntry, h.Id, h.Number, h.Number is not null && h.Status is JournalStatus.Posted or JournalStatus.Reversed, data, status);
    }

    /// <summary>The printed status of a voucher from its DERIVED accounting state (review L-3 of LW-M12): voided and reversed are marked, a reversal still pending or an inconsistent state is marked as such and never printed as valid.</summary>
    internal static string? VoucherStatus(CashVoucherApprovalView? approval, string? number, bool arabic) => approval?.AccountingState switch
    {
        CashVoucherAccountingState.Voided => arabic ? "ملغى" : "VOID",
        CashVoucherAccountingState.Reversed => arabic ? "معكوس" : "REVERSED",
        CashVoucherAccountingState.ReversalPending => arabic ? "العكس قيد الانتظار" : "REVERSAL PENDING",
        CashVoucherAccountingState.Inconsistent => arabic ? "قيد المراجعة" : "UNDER REVIEW",
        CashVoucherAccountingState.Pending or CashVoucherAccountingState.Posted => arabic ? "معتمد" : "Approved",
        _ => approval?.Void is { } voided ? (voided.Kind == 1 ? (arabic ? "ملغى" : "VOID") : (arabic ? "معكوس" : "REVERSED")) : number is not null ? (arabic ? "معتمد" : "Approved") : null,
    };

    public static PrintDocumentData FromVoucher(CashVoucherView v, bool arabic, IReadOnlyDictionary<Guid, string>? accountLabels = null, string? partyLabel = null)
    {
        var number = v.Approval?.OfficialNumber;
        var lines = v.Lines.OrderBy(l => l.LineNo).Select(l => (IReadOnlyDictionary<string, string?>)new Dictionary<string, string?>
        {
            ["line_no"] = l.LineNo.ToString(CultureInfo.InvariantCulture), ["account"] = Label(accountLabels, l.AccountId), ["description"] = l.Description, ["amount"] = Money(l.Amount),
        }).ToList();
        var status = VoucherStatus(v.Approval, number, arabic);
        var kind = v.Kind == CashVoucherKind.Receipt ? (arabic ? "سند قبض" : "Receipt voucher") : (arabic ? "سند صرف" : "Payment voucher");
        var scalars = new Dictionary<string, string?>
        {
            ["doc.number"] = number, ["doc.kind"] = kind, ["doc.date"] = Date(v.VoucherDate), ["doc.currency"] = v.Currency, ["doc.account"] = v.CashAccountId.ToString("D"), ["doc.party"] = v.PartyId is null ? null : string.IsNullOrWhiteSpace(partyLabel) ? v.PartyId.Value.ToString("D") : partyLabel,
            ["doc.reference"] = v.Reference, ["doc.note"] = v.Note, ["doc.total"] = Money(v.Total), ["doc.status"] = status, ["barcode_code128.number"] = number,
        };
        var data = new PrintRenderData(scalars, new Dictionary<string, IReadOnlyList<IReadOnlyDictionary<string, string?>>> { ["lines"] = lines });
        return new(PrintDocumentTypes.CashVoucher, v.Id, number, number is not null, data, status);
    }
}

/// <summary>
/// Production source: loads through the MANAGEMENT services, so the document's own view permission and the voucher's branch scope are enforced (review H-1 of LW-M12); the only source of printed figures.
/// DATA-05: with a label resolver the printed chart accounts and the voucher party carry their code and name instead of the raw id. The resolver decides per CALLER (permission-aware: <c>PermissionAwarePrintLabelResolver</c>
/// falls back to the id for a master record the caller may not view), is asked once per distinct id of the ONE document being printed, and never fails the print. Without a resolver (the previous registration) the ids are printed as before.
/// The cash account of a voucher stays an id (the label resolver has no cash-account kind; recorded limitation).
/// </summary>
public sealed class ServicePrintDocumentSource(JournalManagementService journals, CashVoucherManagementService vouchers, Sources.IPrintLabelResolver? labels = null) : IPrintDocumentSource
{
    public async Task<PrintDocumentData?> LoadAsync(Guid companyId, Guid userId, string documentType, Guid documentId, bool arabic, CancellationToken ct)
    {
        if (userId == Guid.Empty) return null;
        switch (documentType)
        {
            case PrintDocumentTypes.JournalEntry:
                {
                    var r = await journals.GetAsync(userId, companyId, documentId, ct);
                    if (!r.IsOk || r.Value is not { } v) return null;
                    return PrintDocumentDictionaries.FromJournal(v, arabic, await AccountLabelsAsync(companyId, userId, v.Lines.Select(l => l.AccountId), arabic, ct));
                }
            case PrintDocumentTypes.CashVoucher:
                {
                    var r = await vouchers.GetAsync(userId, companyId, documentId, ct);
                    if (!r.IsOk || r.Value is not { } v) return null;
                    var party = v.PartyId is { } p && labels is not null ? await labels.LabelAsync(companyId, userId, Sources.PrintEntityKind.Party, p, arabic, ct) : null;
                    return PrintDocumentDictionaries.FromVoucher(v, arabic, await AccountLabelsAsync(companyId, userId, v.Lines.Select(l => l.AccountId), arabic, ct), party);
                }
            default: return null;
        }
    }

    private Task<IReadOnlyDictionary<Guid, string>?> AccountLabelsAsync(Guid companyId, Guid userId, IEnumerable<Guid> ids, bool arabic, CancellationToken ct) =>
        ResolveAccountLabelsAsync(labels, companyId, userId, ids, arabic, ct);

    /// <summary>One resolver call per DISTINCT chart account id of the one document (never a listing or a search); null without a resolver.</summary>
    public static async Task<IReadOnlyDictionary<Guid, string>?> ResolveAccountLabelsAsync(Sources.IPrintLabelResolver? labels, Guid companyId, Guid userId, IEnumerable<Guid> ids, bool arabic, CancellationToken ct)
    {
        if (labels is null) return null;
        var map = new Dictionary<Guid, string>();
        foreach (var id in ids.Distinct()) map[id] = await labels.LabelAsync(companyId, userId, Sources.PrintEntityKind.Account, id, arabic, ct);
        return map;
    }
}
