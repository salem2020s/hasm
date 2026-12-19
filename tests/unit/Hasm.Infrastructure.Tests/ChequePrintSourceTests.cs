using Hasm.Infrastructure.Cheques;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.PrintTemplates;
using Hasm.Infrastructure.PrintTemplates.CommercialSources;
using Hasm.Infrastructure.PrintTemplates.Documents;
using Hasm.Infrastructure.PrintTemplates.Sources;

namespace Hasm.Infrastructure.Tests;

/// <summary>B-4: the cheque print source over a fake of the read service function (the real read service is covered by the runtime-role PG test).</summary>
public sealed class ChequePrintSourceTests
{
    private static readonly Guid Company = Guid.Parse("10000000-0000-0000-0000-000000000001");
    private static readonly Guid User = Guid.Parse("20000000-0000-0000-0000-000000000001");
    private static readonly Guid ChequeId = Guid.Parse("50000000-0000-0000-0000-000000000001");
    private static readonly Guid Branch = Guid.Parse("40000000-0000-0000-0000-000000000001");
    private static readonly Guid Party = Guid.Parse("60000000-0000-0000-0000-000000000001");

    private static ChequeView View(decimal amount = 1234.5m, ChequeState state = ChequeState.Deposited, Guid? party = null, string number = "000123") =>
        new(ChequeId, ChequeDirection.Incoming, state, Branch, "Bank <X> & Co", number, party, "SAR", amount, new DateOnly(2026, 1, 5), new DateOnly(2026, 3, 1), 3, User, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch);

    private static ChequeTransitionView Tr(ChequeState from, ChequeState to, int day, string? note = null) =>
        new(Guid.NewGuid(), ChequeId, from, to, User, new DateTimeOffset(2026, 2, day, 10, 0, 0, TimeSpan.Zero), note);

    private static ChequePrintSource Source(ConfigResult<ChequeDetail> result, List<(Guid User, Guid Company, Guid Id)>? calls = null, IPrintLabelResolver? labels = null) =>
        new((u, c, i, _) => { calls?.Add((u, c, i)); return Task.FromResult(result); }, labels);

    private static ConfigResult<ChequeDetail> Ok(ChequeView v, params ChequeTransitionView[] t) => ConfigResult<ChequeDetail>.Ok(new ChequeDetail(v, t));

    private sealed class FakeLabels : IPrintLabelResolver
    {
        public int Calls;
        public Task<string> LabelAsync(Guid companyId, Guid userId, PrintEntityKind kind, Guid id, bool arabic, CancellationToken ct) { Calls++; return Task.FromResult($"{kind}:{id:N}".Substring(0, 12)); }
    }

    [Fact]
    public async Task A_visible_cheque_maps_to_the_dictionary_with_the_exact_amount_and_is_never_final()
    {
        var calls = new List<(Guid, Guid, Guid)>();
        var doc = await Source(Ok(View(123456.123456789m, party: Party)), calls).LoadAsync(Company, User, ChequeId, false, default);
        Assert.NotNull(doc);
        Assert.False(doc!.IsFinal);
        Assert.Equal("cheque", doc.DocumentType);
        Assert.Equal((ChequeId, "000123"), (doc.DocumentId, doc.Number));
        Assert.Equal([(User, Company, ChequeId)], calls);
        var s = doc.Render.Scalars;
        Assert.Equal("123,456.123456789", s["doc.amount"]);   // exact, never rounded
        Assert.Equal(("Incoming", "Deposited", "SAR", "2026-01-05", "2026-03-01"), (s["doc.direction"], s["doc.state"], s["doc.currency"], s["doc.issue_date"], s["doc.due_date"]));
        Assert.Equal("Not final", s["doc.status"]);
        Assert.Equal("Not final", doc.Status);
        Assert.Equal(Branch.ToString("D"), s["doc.branch"]);   // the default resolver prints ids only
        Assert.Equal(Party.ToString("D"), s["doc.party"]);
        // every produced scalar is in the dictionary and vice versa
        Assert.Equal(ChequePrintSource.Layout.Scalars.OrderBy(x => x, StringComparer.Ordinal), s.Keys.OrderBy(x => x, StringComparer.Ordinal));
    }

    [Fact]
    public async Task Small_and_whole_amounts_keep_at_least_two_decimals_and_a_missing_party_is_null()
    {
        var doc = (await Source(Ok(View(5m))).LoadAsync(Company, User, ChequeId, true, default))!;
        Assert.Equal("5.00", doc.Render.Scalars["doc.amount"]);
        Assert.Null(doc.Render.Scalars["doc.party"]);
        Assert.Equal("وارد", doc.Render.Scalars["doc.direction"]);
        Assert.Equal("غير نهائي", doc.Render.Scalars["doc.status"]);
        Assert.Equal("0.0001", (await Source(Ok(View(0.0001m))).LoadAsync(Company, User, ChequeId, false, default))!.Render.Scalars["doc.amount"]);
    }

    [Theory]
    [InlineData(ConfigStatus.Forbidden, "forbidden")]
    [InlineData(ConfigStatus.NotFound, "cheque_not_found")]
    [InlineData(ConfigStatus.Invalid, "invalid")]
    [InlineData(ConfigStatus.Conflict, "conflict")]
    public async Task Every_refusal_of_the_read_service_is_the_same_null_answer(ConfigStatus status, string code)
    {
        var labels = new FakeLabels();
        Assert.Null(await Source(ConfigResult<ChequeDetail>.Fail(status, code), labels: labels).LoadAsync(Company, User, ChequeId, false, default));
        Assert.Equal(0, labels.Calls);   // nothing about a refused cheque is even looked up
    }

    [Fact]
    public async Task Empty_ids_never_reach_the_read_service_and_a_foreign_cheque_in_the_result_is_refused()
    {
        var calls = new List<(Guid, Guid, Guid)>();
        var src = Source(Ok(View()), calls);
        Assert.Null(await src.LoadAsync(Guid.Empty, User, ChequeId, false, default));
        Assert.Null(await src.LoadAsync(Company, Guid.Empty, ChequeId, false, default));
        Assert.Null(await src.LoadAsync(Company, User, Guid.Empty, false, default));
        Assert.Empty(calls);
        Assert.Null(await src.LoadAsync(Company, User, Guid.NewGuid(), false, default));   // the id asked is not the id answered
    }

    [Fact]
    public async Task Transitions_are_listed_in_order_without_actor_or_free_text_note()
    {
        var doc = (await Source(Ok(View(), Tr(ChequeState.Deposited, ChequeState.UnderCollection, 9, "secret note"), Tr(ChequeState.Portfolio, ChequeState.Deposited, 2, "other secret"))).LoadAsync(Company, User, ChequeId, false, default))!;
        var lines = doc.Render.Lists["lines"];
        Assert.Equal(["1", "2"], lines.Select(l => l["line_no"]));
        Assert.Equal(["Portfolio", "Deposited"], lines.Select(l => l["from_state"] switch { "In portfolio" => "Portfolio", var x => x }));
        Assert.Equal(["2026-02-02", "2026-02-09"], lines.Select(l => l["occurred_on"]));
        Assert.All(lines, l => Assert.Equal(ChequePrintSource.Layout.Lists["lines"].OrderBy(x => x, StringComparer.Ordinal), l.Keys.OrderBy(x => x, StringComparer.Ordinal)));
        Assert.DoesNotContain(doc.Render.Scalars.Values.Concat(lines.SelectMany(l => l.Values)), v => v is not null && v.Contains("secret", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_label_resolver_is_used_for_party_and_branch_only()
    {
        var labels = new FakeLabels();
        var doc = (await Source(Ok(View(party: Party)), labels: labels).LoadAsync(Company, User, ChequeId, false, default))!;
        Assert.Equal(2, labels.Calls);
        Assert.StartsWith("Party:", doc.Render.Scalars["doc.party"]);
        Assert.StartsWith("Branch:", doc.Render.Scalars["doc.branch"]);
    }

    [Fact]
    public async Task The_document_renders_through_the_existing_renderer_and_user_text_is_encoded()
    {
        var body = "{\"v\":1,\"nodes\":[{\"t\":\"el\",\"tag\":\"p\",\"nodes\":[{\"t\":\"text\",\"text\":\"{{doc.number}} {{doc.bank}} {{doc.amount}} {{doc.status}}\"}]}," +
                   "{\"t\":\"each\",\"over\":\"lines\",\"nodes\":[{\"t\":\"el\",\"tag\":\"p\",\"nodes\":[{\"t\":\"text\",\"text\":\"{{item.from_state}}\"}]}]}]}";
        var src = Source(Ok(View(), Tr(ChequeState.Portfolio, ChequeState.Deposited, 2)));
        Assert.Empty(PrintTemplateValidator.Validate(body, src.Dictionary));
        var doc = (await src.LoadAsync(Company, User, ChequeId, false, default))!;
        var r = PrintTemplateRenderer.RenderHtml(body, src.Dictionary, doc.Render);
        Assert.True(r.IsOk, r.Error);
        Assert.Contains("Bank &lt;X&gt; &amp; Co", r.Output, StringComparison.Ordinal);
        Assert.Contains("1,234.50", r.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("<X>", r.Output, StringComparison.Ordinal);
        // a path outside the dictionary is refused
        Assert.NotEmpty(PrintTemplateValidator.Validate("{\"v\":1,\"nodes\":[{\"t\":\"text\",\"text\":\"{{doc.total}}\"}]}", src.Dictionary));
    }

    [Fact]
    public void The_source_declares_its_own_type_registers_nothing_and_has_no_barcode()
    {
        var src = Source(ConfigResult<ChequeDetail>.Fail(ConfigStatus.NotFound, "x"));
        Assert.Equal("cheque", src.DocumentType);
        Assert.DoesNotContain(src.DocumentType, PrintDocumentTypes.All);
        Assert.NotEqual(src.DocumentType, ExtendedPrintDocumentTypes.CommercialDocument);
        Assert.DoesNotContain(src.Dictionary.Scalars, p => p.StartsWith("barcode", StringComparison.Ordinal));
        Assert.Throws<ArgumentNullException>(() => new ChequePrintSource((ChequeReadService)null!));
        Assert.Throws<ArgumentNullException>(() => new ChequePrintSource((Func<Guid, Guid, Guid, CancellationToken, Task<ConfigResult<ChequeDetail>>>)null!));
    }

    [Fact]
    public async Task Cancellation_is_not_swallowed()
    {
        var src = new ChequePrintSource((_, _, _, ct) => { ct.ThrowIfCancellationRequested(); return Task.FromResult(Ok(View())); });
        using var cts = new CancellationTokenSource(); cts.Cancel();
        await Assert.ThrowsAsync<OperationCanceledException>(() => src.LoadAsync(Company, User, ChequeId, false, cts.Token));
    }
}
