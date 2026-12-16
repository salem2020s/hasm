namespace Hasm.Infrastructure.PrintTemplates.Sources;

using Hasm.Infrastructure.PrintTemplates.Documents;

/// <summary>LW-M14 M-C: the document types added to the print engine without editing the merged <see cref="PrintDocumentTypes"/>.</summary>
public static class ExtendedPrintDocumentTypes
{
    public const string StockDocument = "stock_document";
    public const string Stocktake = "stocktake";
    public const string CashTransfer = "cash_transfer";
    public const string CommercialDocument = "commercial_document";
    /// <summary>Read-only cheque print source (M3 wiring). Never final (see <c>ChequePrintSource</c>); not a standard-template type.</summary>
    public const string Cheque = "cheque";
}

/// <summary>One printable family added next to the merged journal and voucher sources. Loads AS THE USER through the family's management service (its own permission and scope apply); null for a document the user may not see, a missing one, or one that is not of this type.</summary>
public interface IExtendedPrintSource
{
    string DocumentType { get; }
    PrintDataDictionary Dictionary { get; }
    Task<PrintDocumentData?> LoadAsync(Guid companyId, Guid userId, Guid documentId, bool arabic, CancellationToken ct);
}

/// <summary>The master-data kinds a printed document refers to by id.</summary>
public enum PrintEntityKind { Account, Party, Item, Warehouse, Branch, Unit }

/// <summary>Turns an entity id referenced by the printed document into the text printed for it. Bounded to the ids of the ONE document being printed (never a search or a listing).</summary>
public interface IPrintLabelResolver
{
    Task<string> LabelAsync(Guid companyId, Guid userId, PrintEntityKind kind, Guid id, bool arabic, CancellationToken ct);
}

/// <summary>Default: prints the entity id only (no names): nothing is revealed that the document's own permission does not cover (assumption N-326-10, fail closed).</summary>
public sealed class NullPrintLabelResolver : IPrintLabelResolver
{
    public Task<string> LabelAsync(Guid companyId, Guid userId, PrintEntityKind kind, Guid id, bool arabic, CancellationToken ct) => Task.FromResult(id.ToString("D"));
}

/// <summary>Routes the extended types to their sources and everything else to the previously registered production source (journal and voucher).</summary>
public sealed class CompositePrintDocumentSource : IPrintDocumentSource
{
    private readonly IPrintDocumentSource _inner;
    private readonly IReadOnlyDictionary<string, IExtendedPrintSource> _sources;

    public CompositePrintDocumentSource(IPrintDocumentSource inner, IEnumerable<IExtendedPrintSource> sources)
    {
        _inner = inner;
        var map = new Dictionary<string, IExtendedPrintSource>(StringComparer.Ordinal);
        foreach (var s in sources)
        {
            if (PrintDocumentTypes.All.Contains(s.DocumentType) || !map.TryAdd(s.DocumentType, s)) throw new InvalidOperationException("A print document type is registered twice: " + s.DocumentType);
        }
        _sources = map;
    }

    public Task<PrintDocumentData?> LoadAsync(Guid companyId, Guid userId, string documentType, Guid documentId, bool arabic, CancellationToken ct)
    {
        if (userId == Guid.Empty) return Task.FromResult<PrintDocumentData?>(null);
        return _sources.TryGetValue(documentType, out var s) ? s.LoadAsync(companyId, userId, documentId, arabic, ct) : _inner.LoadAsync(companyId, userId, documentType, documentId, arabic, ct);
    }
}

/// <summary>The dictionaries of the extended types next to the previously registered provider.</summary>
public sealed class CompositePrintDataDictionaryProvider : IPrintDataDictionaryProvider
{
    private readonly IPrintDataDictionaryProvider _inner;
    private readonly IReadOnlyDictionary<string, PrintDataDictionary> _dictionaries;

    public CompositePrintDataDictionaryProvider(IPrintDataDictionaryProvider inner, IEnumerable<IExtendedPrintSource> sources)
    {
        _inner = inner;
        _dictionaries = sources.GroupBy(s => s.DocumentType, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First().Dictionary, StringComparer.Ordinal);
    }

    public PrintDataDictionary? For(string documentType) => _dictionaries.TryGetValue(documentType, out var d) ? d : _inner.For(documentType);
}
