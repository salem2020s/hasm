using System.Globalization;
using Hasm.Infrastructure.Cheques;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.PrintTemplates.Documents;
using Hasm.Infrastructure.PrintTemplates.Sources;
using Hasm.Infrastructure.Reporting;

namespace Hasm.Infrastructure.PrintTemplates.CommercialSources;

/// <summary>
/// B-4: the cheque as a printable source, READ-ONLY. The cheque is loaded ONLY through <see cref="ChequeReadService.GetAsync"/> as the user (view permission, branch scope, permissions re-read on every call); the register service is never
/// used. Any non-OK answer of the read service (forbidden, hidden branch, unknown id), a null value and an id mismatch are the same answer, null, so a caller never learns whether a cheque exists; an exception of the read service or the label resolver is NOT swallowed (it propagates, no document is produced). Amounts are the exact stored decimals (never rounded);
/// names come only from the label resolver (ids unless the caller may view the master data). The document is NEVER final: <see cref="PrintDocumentData.IsFinal"/> stays false until the owner decides what a final cheque print is
/// (open decision), so the print engine can neither seal nor issue it. Registered as an <see cref="IExtendedPrintSource"/> by <c>AddHasmPrintSources</c> (M3 wiring); nothing here seals, activates or posts.
/// </summary>
public sealed class ChequePrintSource : IExtendedPrintSource
{
    /// <summary>The document type string of this source (the shared <see cref="ExtendedPrintDocumentTypes.Cheque"/>).</summary>
    public const string ChequeDocumentType = ExtendedPrintDocumentTypes.Cheque;

    public static readonly PrintDataDictionary Layout = new(
        ["doc.number", "doc.direction", "doc.state", "doc.bank", "doc.party", "doc.branch", "doc.currency", "doc.amount", "doc.issue_date", "doc.due_date", "doc.status"],
        new Dictionary<string, IReadOnlySet<string>> { ["lines"] = new HashSet<string>(["line_no", "from_state", "to_state", "occurred_on"], StringComparer.Ordinal) });

    private readonly Func<Guid, Guid, Guid, CancellationToken, Task<ConfigResult<ChequeDetail>>> _read;
    private readonly IPrintLabelResolver _labels;

    public ChequePrintSource(ChequeReadService reader, IPrintLabelResolver? labels = null)
        : this(Bind(reader), labels) { }

    private static Func<Guid, Guid, Guid, CancellationToken, Task<ConfigResult<ChequeDetail>>> Bind(ChequeReadService reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        return (user, company, id, ct) => reader.GetAsync(user, company, id, ct);
    }

    public ChequePrintSource(Func<Guid, Guid, Guid, CancellationToken, Task<ConfigResult<ChequeDetail>>> read, IPrintLabelResolver? labels = null)
    {
        _read = read ?? throw new ArgumentNullException(nameof(read));
        _labels = labels ?? new NullPrintLabelResolver();
    }

    public string DocumentType => ChequeDocumentType;
    public PrintDataDictionary Dictionary => Layout;

    private static string Day(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public async Task<PrintDocumentData?> LoadAsync(Guid companyId, Guid userId, Guid documentId, bool arabic, CancellationToken ct)
    {
        if (companyId == Guid.Empty || userId == Guid.Empty || documentId == Guid.Empty) return null;
        var r = await _read(userId, companyId, documentId, ct);
        if (!r.IsOk || r.Value is not { } detail || detail.Cheque.Id != documentId) return null;
        var c = detail.Cheque;
        var status = arabic ? "غير نهائي" : "Not final";
        var lines = new List<IReadOnlyDictionary<string, string?>>();
        var n = 0;
        foreach (var t in detail.Transitions.OrderBy(x => x.OccurredAtUtc).ThenBy(x => x.Id))
            lines.Add(new Dictionary<string, string?>
            {
                ["line_no"] = (++n).ToString(CultureInfo.InvariantCulture),
                ["from_state"] = ChequeReportDocuments.StateText(t.FromState).For(arabic),
                ["to_state"] = ChequeReportDocuments.StateText(t.ToState).For(arabic),
                ["occurred_on"] = Day(DateOnly.FromDateTime(t.OccurredAtUtc.UtcDateTime)),
            });
        var scalars = new Dictionary<string, string?>
        {
            ["doc.number"] = c.ChequeNumber,
            ["doc.direction"] = ChequeReportDocuments.DirectionText(c.Direction).For(arabic),
            ["doc.state"] = ChequeReportDocuments.StateText(c.State).For(arabic),
            ["doc.bank"] = c.BankName,
            ["doc.party"] = c.PartyId is { } p ? await _labels.LabelAsync(companyId, userId, PrintEntityKind.Party, p, arabic, ct) : null,
            ["doc.branch"] = await _labels.LabelAsync(companyId, userId, PrintEntityKind.Branch, c.BranchId, arabic, ct),
            ["doc.currency"] = c.CurrencyCode,
            ["doc.amount"] = PdfReportRenderer.FormatMoney(c.Amount, 2),
            ["doc.issue_date"] = Day(c.IssueDate),
            ["doc.due_date"] = Day(c.DueDate),
            ["doc.status"] = status,
        };
        return new(DocumentType, c.Id, c.ChequeNumber, false, PrintFormat.Data(scalars, lines), status);
    }
}
