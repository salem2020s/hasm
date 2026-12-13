using System.Globalization;
using Hasm.Infrastructure.Cash;
using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.Reporting;

namespace Hasm.Infrastructure.PrintTemplates.Documents;

/// <summary>The two data dictionaries (field allow-lists) of the printable document types and the data builders that fill them. Every printed figure is formatted from the source decimal by <see cref="PdfReportRenderer.FormatMoney"/> (grouped, at least 2 decimals, never rounded).</summary>
public sealed class PrintDocumentDictionaries : IPrintDataDictionaryProvider
{
    private static readonly string[] JournalScalars = ["doc.number", "doc.date", "doc.description", "doc.currency", "doc.total", "doc.debit_total", "doc.credit_total", "barcode_code128.number"];
    private static readonly string[] JournalLineFields = ["line_no", "account", "description", "currency", "debit", "credit", "rate", "base_debit", "base_credit"];
    private static readonly string[] VoucherScalars = ["doc.number", "doc.kind", "doc.date", "doc.currency", "doc.account", "doc.party", "doc.reference", "doc.note", "doc.total", "barcode_code128.number"];
    private static readonly string[] VoucherLineFields = ["line_no", "account", "description", "amount"];

    public static readonly PrintDataDictionary Journal = new(JournalScalars, new Dictionary<string, IReadOnlySet<string>> { ["lines"] = new HashSet<string>(JournalLineFields) });
    public static readonly PrintDataDictionary Voucher = new(VoucherScalars, new Dictionary<string, IReadOnlySet<string>> { ["lines"] = new HashSet<string>(VoucherLineFields) });

    public PrintDataDictionary? For(string documentType) => documentType switch { PrintDocumentTypes.JournalEntry => Journal, PrintDocumentTypes.CashVoucher => Voucher, _ => null };

    private static string Money(decimal d) => PdfReportRenderer.FormatMoney(d, 2);
    private static string Date(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static PrintDocumentData FromJournal(JournalEntryView v, bool arabic)
    {
        var h = v.Header;
        var lines = v.Lines.OrderBy(l => l.LineNo).Select(l => (IReadOnlyDictionary<string, string?>)new Dictionary<string, string?>
        {
            ["line_no"] = l.LineNo.ToString(CultureInfo.InvariantCulture), ["account"] = l.AccountId.ToString("D"), ["description"] = l.Description, ["currency"] = l.Currency,
            ["debit"] = Money(l.Debit), ["credit"] = Money(l.Credit), ["rate"] = PdfReportRenderer.FormatValue(l.Rate, ReportColumnType.Rate, arabic),
            ["base_debit"] = Money(l.BaseDebit), ["base_credit"] = Money(l.BaseCredit),
        }).ToList();
        var scalars = new Dictionary<string, string?>
        {
            ["doc.number"] = h.Number, ["doc.date"] = Date(h.EntryDate), ["doc.description"] = h.Description, ["doc.currency"] = h.BaseCurrency, ["doc.total"] = Money(h.BaseTotal),
            ["doc.debit_total"] = Money(v.BaseDebitTotal), ["doc.credit_total"] = Money(v.BaseCreditTotal), ["barcode_code128.number"] = h.Number,
        };
        var data = new PrintRenderData(scalars, new Dictionary<string, IReadOnlyList<IReadOnlyDictionary<string, string?>>> { ["lines"] = lines });
        return new(PrintDocumentTypes.JournalEntry, h.Id, h.Number, h.Number is not null && h.Status is JournalStatus.Posted or JournalStatus.Reversed, data);
    }

    public static PrintDocumentData FromVoucher(CashVoucherView v, bool arabic)
    {
        var number = v.Approval?.OfficialNumber;
        var lines = v.Lines.OrderBy(l => l.LineNo).Select(l => (IReadOnlyDictionary<string, string?>)new Dictionary<string, string?>
        {
            ["line_no"] = l.LineNo.ToString(CultureInfo.InvariantCulture), ["account"] = l.AccountId.ToString("D"), ["description"] = l.Description, ["amount"] = Money(l.Amount),
        }).ToList();
        var kind = v.Kind == CashVoucherKind.Receipt ? (arabic ? "سند قبض" : "Receipt voucher") : (arabic ? "سند صرف" : "Payment voucher");
        var scalars = new Dictionary<string, string?>
        {
            ["doc.number"] = number, ["doc.kind"] = kind, ["doc.date"] = Date(v.VoucherDate), ["doc.currency"] = v.Currency, ["doc.account"] = v.CashAccountId.ToString("D"), ["doc.party"] = v.PartyId?.ToString("D"),
            ["doc.reference"] = v.Reference, ["doc.note"] = v.Note, ["doc.total"] = Money(v.Total), ["barcode_code128.number"] = number,
        };
        var data = new PrintRenderData(scalars, new Dictionary<string, IReadOnlyList<IReadOnlyDictionary<string, string?>>> { ["lines"] = lines });
        return new(PrintDocumentTypes.CashVoucher, v.Id, number, number is not null, data);
    }
}

/// <summary>Production source over the existing services (the only source of printed figures).</summary>
public sealed class ServicePrintDocumentSource(JournalService journals, CashVoucherService vouchers) : IPrintDocumentSource
{
    public async Task<PrintDocumentData?> LoadAsync(Guid companyId, string documentType, Guid documentId, bool arabic, CancellationToken ct)
    {
        switch (documentType)
        {
            case PrintDocumentTypes.JournalEntry:
                { var v = await journals.GetAsync(companyId, documentId, ct); return v is null ? null : PrintDocumentDictionaries.FromJournal(v, arabic); }
            case PrintDocumentTypes.CashVoucher:
                { var v = await vouchers.GetAsync(companyId, documentId, ct); return v is null ? null : PrintDocumentDictionaries.FromVoucher(v, arabic); }
            default: return null;
        }
    }
}
