using Hasm.Infrastructure.Cash;
using Hasm.Infrastructure.PrintTemplates;
using Hasm.Infrastructure.PrintTemplates.Documents;
using Hasm.Infrastructure.PrintTemplates.Sources;

namespace Hasm.Infrastructure.Tests.Lw14;

public class PrintSourcesUnitTests
{
    private sealed class Fake(string type, PrintDataDictionary dict, bool returnsData = true) : IExtendedPrintSource
    {
        public int Calls;
        public string DocumentType => type;
        public PrintDataDictionary Dictionary => dict;
        public Task<PrintDocumentData?> LoadAsync(Guid companyId, Guid userId, Guid documentId, bool arabic, CancellationToken ct)
        {
            Calls++;
            return Task.FromResult<PrintDocumentData?>(returnsData ? new PrintDocumentData(type, documentId, "N1", true, new PrintRenderData(new Dictionary<string, string?>(), new Dictionary<string, IReadOnlyList<IReadOnlyDictionary<string, string?>>>())) : null);
        }
    }

    private sealed class Inner : IPrintDocumentSource
    {
        public int Calls;
        public Task<PrintDocumentData?> LoadAsync(Guid companyId, Guid userId, string documentType, Guid documentId, bool arabic, CancellationToken ct)
        {
            Calls++;
            return Task.FromResult<PrintDocumentData?>(documentType == PrintDocumentTypes.JournalEntry ? new PrintDocumentData(documentType, documentId, "J1", true, new PrintRenderData(new Dictionary<string, string?>(), new Dictionary<string, IReadOnlyList<IReadOnlyDictionary<string, string?>>>())) : null);
        }
    }

    [Fact]
    public async Task Composite_routes_extended_types_to_their_source_and_the_rest_to_the_inner_source()
    {
        var inner = new Inner();
        var ext = new Fake(ExtendedPrintDocumentTypes.StockDocument, StockDocumentPrintSource.Layout);
        var c = new CompositePrintDocumentSource(inner, [ext]);
        var user = Guid.NewGuid();
        Assert.Equal("N1", (await c.LoadAsync(Guid.NewGuid(), user, ExtendedPrintDocumentTypes.StockDocument, Guid.NewGuid(), false, default))!.Number);
        Assert.Equal(1, ext.Calls); Assert.Equal(0, inner.Calls);
        Assert.Equal("J1", (await c.LoadAsync(Guid.NewGuid(), user, PrintDocumentTypes.JournalEntry, Guid.NewGuid(), false, default))!.Number);
        Assert.Equal(1, inner.Calls);
        Assert.Null(await c.LoadAsync(Guid.NewGuid(), user, "sales_invoice", Guid.NewGuid(), false, default));          // unknown type: null
        Assert.Null(await c.LoadAsync(Guid.NewGuid(), Guid.Empty, ExtendedPrintDocumentTypes.StockDocument, Guid.NewGuid(), false, default));   // no user: null, nothing called
        Assert.Equal(1, ext.Calls);
    }

    [Fact]
    public void Composite_refuses_duplicates_and_the_merged_types()
    {
        var a = new Fake(ExtendedPrintDocumentTypes.Stocktake, StocktakePrintSource.Layout);
        Assert.Throws<InvalidOperationException>(() => new CompositePrintDocumentSource(new Inner(), [a, new Fake(ExtendedPrintDocumentTypes.Stocktake, StocktakePrintSource.Layout)]));
        Assert.Throws<InvalidOperationException>(() => new CompositePrintDocumentSource(new Inner(), [new Fake(PrintDocumentTypes.JournalEntry, StocktakePrintSource.Layout)]));
    }

    [Fact]
    public void Dictionary_provider_answers_extended_and_merged_types_and_null_for_unknown()
    {
        var p = new CompositePrintDataDictionaryProvider(new PrintDocumentDictionaries(), [new StockDocumentPrintSource(null!), new StocktakePrintSource(null!), new CashTransferPrintSource(null!)]);
        Assert.Same(StockDocumentPrintSource.Layout, p.For("stock_document"));
        Assert.Same(StocktakePrintSource.Layout, p.For("stocktake"));
        Assert.Same(CashTransferPrintSource.Layout, p.For("cash_transfer"));
        Assert.Same(PrintDocumentDictionaries.Journal, p.For(PrintDocumentTypes.JournalEntry));
        Assert.Same(PrintDocumentDictionaries.Voucher, p.For(PrintDocumentTypes.CashVoucher));
        Assert.Null(p.For("nope"));
    }

    [Fact]
    public void Every_dictionary_carries_the_barcode_number_and_the_common_fields_and_a_lines_list()
    {
        foreach (var d in new[] { StockDocumentPrintSource.Layout, StocktakePrintSource.Layout, CashTransferPrintSource.Layout })
        {
            Assert.Contains("barcode_code128.number", d.Scalars);
            Assert.Contains("doc.number", d.Scalars);
            Assert.Contains("doc.date", d.Scalars);
            Assert.Contains("doc.status", d.Scalars);
            Assert.Contains("line_no", d.Lists["lines"]);
        }
    }

    [Fact]
    public async Task Null_label_resolver_prints_the_id_only()
    {
        var id = Guid.NewGuid();
        foreach (var kind in Enum.GetValues<PrintEntityKind>())
            Assert.Equal(id.ToString("D"), await new NullPrintLabelResolver().LabelAsync(Guid.NewGuid(), Guid.NewGuid(), kind, id, true, default));
    }

    [Fact]
    public void Status_and_kind_texts_follow_the_language()
    {
        Assert.Equal("Stock issue", StockDocumentPrintSource.Kind(2, false));
        Assert.NotEqual("Stock issue", StockDocumentPrintSource.Kind(2, true));
        Assert.Equal("", StockDocumentPrintSource.Kind(99, false));
        Assert.Null(CashTransferPrintSource.Status(null, false));
        var ap = new CashTransferApprovalView(Guid.NewGuid(), DateTimeOffset.UtcNow, 1, "CT-1", Guid.NewGuid(), 1, CashVoucherAccountingState.Pending, null);
        Assert.Equal("Approved", CashTransferPrintSource.Status(ap, false));
        Assert.Equal("VOID", CashTransferPrintSource.Status(ap with { Void = new CashTransferVoidView(1, "r", Guid.NewGuid(), DateTimeOffset.UtcNow, null) }, false));
        Assert.Equal("REVERSED", CashTransferPrintSource.Status(ap with { Void = new CashTransferVoidView(2, "r", Guid.NewGuid(), DateTimeOffset.UtcNow, Guid.NewGuid()) }, false));
    }

}
