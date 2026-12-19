using Hasm.Infrastructure.Cash;
using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.PrintTemplates;
using Hasm.Infrastructure.PrintTemplates.Documents;
using Xunit;

namespace Hasm.Infrastructure.Tests;

/// <summary>T-PRT-003 residual: the field dictionaries (allow-lists) and the data builders must agree exactly, so a template can never reference a field the builder does not fill and the builder can never leak a field outside the allow-list. Pure, no PostgreSQL.</summary>
public class V3PrintDictionaryCoverageTests
{
    private static JournalEntryView Journal(JournalStatus status, string? number = "JV-7")
    {
        var acc = Guid.NewGuid();
        var header = new JournalEntrySummary(Guid.NewGuid(), number, status, JournalType.Normal, DocumentSource.Manual, null, new DateOnly(2026, 3, 10), "d", Guid.NewGuid(), "JOD",
            1234.567m, 1, Guid.NewGuid(), DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, null, null, null, null, null, false, null, null);
        JournalLineView L(int n, decimal d, decimal c) => new(Guid.NewGuid(), n, acc, "x", "JOD", d, c, 1m, null, null, d, c, header.BranchId, false, null, []);
        return new(header, true, 1234.567m, 1234.567m, 0, [L(2, 0, 1234.567m), L(1, 1234.567m, 0)], [], []);
    }

    private static CashVoucherView Voucher(CashVoucherApprovalView? approval, Guid? party = null) => new(Guid.NewGuid(), CashVoucherKind.Receipt, Guid.NewGuid(), Guid.NewGuid(), "JOD", new DateOnly(2026, 3, 10), party, "ref", "note",
        CashVoucherStatus.Submitted, null, Guid.NewGuid(), 1, Guid.NewGuid(), DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, 30.5m,
        [new CashVoucherLineView(2, Guid.NewGuid(), 20m, "b"), new CashVoucherLineView(1, Guid.NewGuid(), 10.5m, "a")], [], false, approval);

    private static CashVoucherApprovalView Approved(CashVoucherAccountingState s) => new(Guid.NewGuid(), DateTimeOffset.UnixEpoch, 1, "CV-9", Guid.NewGuid(), 4, s, null);

    [Fact]
    public void Journal_builder_fills_exactly_the_dictionary_fields()
    {
        var data = PrintDocumentDictionaries.FromJournal(Journal(JournalStatus.Posted), false);
        Assert.Equal(PrintDocumentDictionaries.Journal.Scalars.OrderBy(x => x), data.Render.Scalars.Keys.OrderBy(x => x));
        var line = Assert.Single(data.Render.Lists, c => c.Key == "lines").Value[0];
        Assert.Equal(PrintDocumentDictionaries.Journal.Lists["lines"].OrderBy(x => x), line.Keys.OrderBy(x => x));
    }

    [Fact]
    public void Voucher_builder_fills_exactly_the_dictionary_fields()
    {
        var data = PrintDocumentDictionaries.FromVoucher(Voucher(Approved(CashVoucherAccountingState.Posted)), false);
        Assert.Equal(PrintDocumentDictionaries.Voucher.Scalars.OrderBy(x => x), data.Render.Scalars.Keys.OrderBy(x => x));
        var line = Assert.Single(data.Render.Lists, c => c.Key == "lines").Value[0];
        Assert.Equal(PrintDocumentDictionaries.Voucher.Lists["lines"].OrderBy(x => x), line.Keys.OrderBy(x => x));
    }

    [Fact]
    public void Journal_lines_are_ordered_and_figures_are_never_rounded()
    {
        var data = PrintDocumentDictionaries.FromJournal(Journal(JournalStatus.Posted), false);
        var lines = data.Render.Lists["lines"];
        Assert.Equal(["1", "2"], lines.Select(l => l["line_no"]));
        Assert.Equal("1,234.567", data.Render.Scalars["doc.total"]);
        Assert.Equal("1,234.567", lines[0]["debit"]);
        Assert.Equal("0.00", lines[0]["credit"]);
    }

    [Theory]
    [InlineData(JournalStatus.Posted, true, "Posted")]
    [InlineData(JournalStatus.Reversed, true, "REVERSED")]
    [InlineData(JournalStatus.Draft, false, null)]
    [InlineData(JournalStatus.PendingApproval, false, null)]
    [InlineData(JournalStatus.Approved, false, null)]
    [InlineData(JournalStatus.Cancelled, false, null)]
    public void Journal_is_final_and_status_follows_the_lifecycle(JournalStatus s, bool final, string? status)
    {
        var data = PrintDocumentDictionaries.FromJournal(Journal(s), false);
        Assert.Equal(final, data.IsFinal);
        Assert.Equal(status, data.Render.Scalars["doc.status"]);
    }

    [Fact]
    public void Voucher_without_approval_has_no_number_and_is_not_final()
    {
        var data = PrintDocumentDictionaries.FromVoucher(Voucher(null), true);
        Assert.False(data.IsFinal);
        Assert.Null(data.Render.Scalars["doc.number"]);
        Assert.Null(data.Render.Scalars["barcode_code128.number"]);
        Assert.Null(data.Render.Scalars["doc.status"]);
        Assert.Null(data.Render.Scalars["doc.party"]);
    }

    [Fact]
    public void Voucher_with_approval_is_final_and_lines_are_ordered()
    {
        var party = Guid.NewGuid();
        var data = PrintDocumentDictionaries.FromVoucher(Voucher(Approved(CashVoucherAccountingState.Pending), party), false);
        Assert.True(data.IsFinal);
        Assert.Equal("CV-9", data.Render.Scalars["doc.number"]);
        Assert.Equal(party.ToString("D"), data.Render.Scalars["doc.party"]);
        Assert.Equal("Receipt voucher", data.Render.Scalars["doc.kind"]);
        Assert.Equal(["1", "2"], data.Render.Lists["lines"].Select(l => l["line_no"]));
        Assert.Equal("30.50", data.Render.Scalars["doc.total"]);
    }

    [Fact]
    public void Unknown_document_type_has_no_dictionary()
    {
        var p = new PrintDocumentDictionaries();
        Assert.Null(p.For("sales_invoice"));
        Assert.Null(p.For(""));
    }
}
