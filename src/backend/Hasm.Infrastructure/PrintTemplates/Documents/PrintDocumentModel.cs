using Hasm.Infrastructure.CompanyConfiguration;

namespace Hasm.Infrastructure.PrintTemplates.Documents;

public static class PrintDocumentTypes
{
    public const string JournalEntry = "journal_entry";
    public const string CashVoucher = "cash_voucher";
    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal) { JournalEntry, CashVoucher };
}

/// <summary>A document ready to print: the figures are the source service's, already formatted to strings (exact decimals, no rounding). <see cref="IsFinal"/> is false for drafts: only final documents are printed and sealed (assumption N-326-9, fail closed).</summary>
public sealed record PrintDocumentData(string DocumentType, Guid DocumentId, string? Number, bool IsFinal, PrintRenderData Render);

/// <summary>Where the figures come from. Production: <see cref="ServicePrintDocumentSource"/> over <c>JournalService</c> and <c>CashVoucherService</c>; tests may use a fake.</summary>
public interface IPrintDocumentSource
{
    Task<PrintDocumentData?> LoadAsync(Guid companyId, string documentType, Guid documentId, bool arabic, CancellationToken ct);
}

/// <summary>Templates of a company for a document type (the part of <see cref="PrintTemplateService"/> the print service needs besides <see cref="IPrintTemplatePort"/>).</summary>
public interface IPrintTemplateCatalog
{
    Task<IReadOnlyList<PrintTemplateView>> ListAsync(Guid companyId, string? documentType, CancellationToken ct);
}

public sealed class PrintTemplateServiceCatalog(PrintTemplateService service) : IPrintTemplateCatalog
{
    public Task<IReadOnlyList<PrintTemplateView>> ListAsync(Guid companyId, string? documentType, CancellationToken ct) => service.ListAsync(companyId, documentType, ct);
}

/// <summary>The printed document: the PDF bytes and which template version produced it. <see cref="FirstPrint"/> is true when this call sealed the version to the document.</summary>
public sealed record PrintedDocument(byte[] Pdf, string FileName, Guid TemplateId, int Version, bool FirstPrint);
