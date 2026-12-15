using Hasm.Infrastructure.Cash;
using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.PrintTemplates.Documents;
using Hasm.Infrastructure.PrintTemplates.Sources;

namespace Hasm.Infrastructure.Tests;

/// <summary>DATA-05: journal and cash-voucher prints carry permission-aware labels for chart accounts and the voucher party instead of raw ids; the resolver is asked once per distinct id and a missing resolver keeps the id (no name is ever invented).</summary>
public sealed class PrintLabelsRealSourceTests
{
    private static readonly Guid A1 = Guid.Parse("11111111-1111-1111-1111-111111111111"), A2 = Guid.Parse("22222222-2222-2222-2222-222222222222"), P1 = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid Company = Guid.NewGuid(), User = Guid.NewGuid();

    private sealed class Resolver : IPrintLabelResolver
    {
        public readonly List<(PrintEntityKind Kind, Guid Id)> Calls = [];
        public Task<string> LabelAsync(Guid companyId, Guid userId, PrintEntityKind kind, Guid id, bool arabic, CancellationToken ct)
        {
            Calls.Add((kind, id));
            return Task.FromResult(id == A2 ? id.ToString("D") /* the caller may not view this account: the resolver answers the id */ : (arabic ? "حساب-" : "ACC-") + id.ToString("N")[..4]);
        }
    }

    private static JournalEntryView Journal() => new(
        new JournalEntrySummary(Guid.NewGuid(), "J-1", JournalStatus.Posted, default, default, null, new DateOnly(2026, 12, 1), "d", Guid.NewGuid(), "SYP", 10m, 1, User, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, null, null, null, null, null, false, null, null),
        true, 10m, 10m, 1,
        [new JournalLineView(Guid.NewGuid(), 1, A1, null, "SYP", 10m, 0m, 1m, null, null, 10m, 0m, Guid.NewGuid(), false, null, []),
         new JournalLineView(Guid.NewGuid(), 2, A2, null, "SYP", 0m, 10m, 1m, null, null, 0m, 10m, Guid.NewGuid(), false, null, []),
         new JournalLineView(Guid.NewGuid(), 3, A1, null, "SYP", 0m, 0m, 1m, null, null, 0m, 0m, Guid.NewGuid(), false, null, [])],
        [], []);

    private static CashVoucherView Voucher() => new(Guid.NewGuid(), CashVoucherKind.Receipt, Guid.NewGuid(), Guid.NewGuid(), "SYP", new DateOnly(2026, 12, 1), P1, null, null, default, null, User, 1, User, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch,
        10m, [new CashVoucherLineView(1, A1, 10m, null)], [], false,
        new CashVoucherApprovalView(User, DateTimeOffset.UnixEpoch, 1, "V-1", Guid.NewGuid(), 2, CashVoucherAccountingState.Posted, null));

    [Fact]
    public async Task Resolver_is_asked_once_per_distinct_account_of_the_one_document()
    {
        var r = new Resolver();
        var labels = await ServicePrintDocumentSource.ResolveAccountLabelsAsync(r, Company, User, Journal().Lines.Select(l => l.AccountId), false, default);
        Assert.Equal(2, r.Calls.Count);
        Assert.All(r.Calls, c => Assert.Equal(PrintEntityKind.Account, c.Kind));
        Assert.Equal(2, labels!.Count);
        Assert.Null(await ServicePrintDocumentSource.ResolveAccountLabelsAsync(null, Company, User, [A1], false, default));
    }

    [Fact]
    public async Task Journal_print_uses_labels_where_permitted_and_the_id_where_not()
    {
        var j = Journal();
        var labels = await ServicePrintDocumentSource.ResolveAccountLabelsAsync(new Resolver(), Company, User, j.Lines.Select(l => l.AccountId), true, default);
        var d = PrintDocumentDictionaries.FromJournal(j, true, labels);
        var accounts = d.Render.Lists["lines"].Select(l => l["account"]).ToArray();
        Assert.StartsWith("حساب-1111", accounts[0]);
        Assert.Equal(A2.ToString("D"), accounts[1]);          // not permitted: the id, never a guessed name
        Assert.Equal(accounts[0], accounts[2]);
        // without labels the previous behaviour (ids) is unchanged
        Assert.Equal(A1.ToString("D"), PrintDocumentDictionaries.FromJournal(j, false).Render.Lists["lines"][0]["account"]);
    }

    [Fact]
    public async Task Voucher_print_labels_lines_and_party_but_figures_and_number_are_untouched()
    {
        var v = Voucher();
        var labels = await ServicePrintDocumentSource.ResolveAccountLabelsAsync(new Resolver(), Company, User, v.Lines.Select(l => l.AccountId), false, default);
        var plain = PrintDocumentDictionaries.FromVoucher(v, false);
        var d = PrintDocumentDictionaries.FromVoucher(v, false, labels, "P1 - Party One");
        Assert.Equal("ACC-1111", d.Render.Lists["lines"][0]["account"]);
        Assert.Equal("P1 - Party One", d.Render.Scalars["doc.party"]);
        Assert.Equal(P1.ToString("D"), plain.Render.Scalars["doc.party"]);
        Assert.Equal(plain.Render.Scalars["doc.total"], d.Render.Scalars["doc.total"]);
        Assert.Equal(plain.Number, d.Number);
        Assert.Equal(plain.IsFinal, d.IsFinal);
        // a blank label falls back to the id
        Assert.Equal(P1.ToString("D"), PrintDocumentDictionaries.FromVoucher(v, false, null, "  ").Render.Scalars["doc.party"]);
    }
}
