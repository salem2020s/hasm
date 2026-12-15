using Hasm.Infrastructure.DataMigration;
using Hasm.Infrastructure.DataMigration.Apply;
using static Hasm.Infrastructure.Tests.MigrationTestData;

namespace Hasm.Infrastructure.Tests;

/// <summary>DATA-13: non-posting reference history import with source identity, repeat detection, whole-batch refusal and company scope. Fake store (the persistence SQL is not authorized).</summary>
public sealed class ReferenceHistoryImportTests
{
    private static readonly Guid CompanyA = Guid.NewGuid(), CompanyB = Guid.NewGuid(), Stage = Guid.NewGuid();

    private sealed class Store : IReferenceHistoryStore
    {
        public readonly Dictionary<(Guid Company, string Identity), ReferenceHistoryRecord> Rows = [];
        public int Appends;
        public Task<IReadOnlyDictionary<string, string>> ExistingHashesAsync(Guid companyId, IReadOnlyCollection<string> identities, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyDictionary<string, string>>(identities.Where(i => Rows.ContainsKey((companyId, i))).ToDictionary(i => i, i => Rows[(companyId, i)].ContentHash));
        public Task AppendAsync(Guid companyId, IReadOnlyList<ReferenceHistoryRecord> records, CancellationToken ct = default)
        {
            Appends++;
            foreach (var r in records) if (!Rows.TryAdd((companyId, r.Identity), r)) throw new InvalidOperationException("duplicate identity");
            return Task.CompletedTask;
        }
        public Task<ReferenceHistoryPage> ReadAsync(Guid companyId, ReferenceHistoryQuery q, CancellationToken ct = default)
        {
            var all = Rows.Where(r => r.Key.Company == companyId).Select(r => r.Value)
                .Where(r => (q.PartyCode is null || r.Entry.PartyCode == q.PartyCode) && (q.From is null || r.Entry.Date >= q.From) && (q.To is null || r.Entry.Date <= q.To))
                .OrderBy(r => r.Entry.Date).ThenBy(r => r.Identity, StringComparer.Ordinal).ToList();
            return Task.FromResult(new ReferenceHistoryPage([.. all.Skip(q.Offset).Take(q.Limit)], all.Count));   // filter BEFORE paging
        }
    }

    private static ReferenceHistoryEntry E(string src = "R1", string party = "C1", decimal amount = 10.5m, string cur = "SYP", DateOnly? date = null) =>
        new("legacy-erp", src, "invoice", date ?? new DateOnly(2026, 6, 1), party, "INV-" + src, cur, amount, "note", "VAT 10%");

    [Fact]
    public async Task Import_writes_new_entries_and_a_repeat_is_an_idempotent_no_op()
    {
        var store = new Store(); var imp = new ReferenceHistoryImporter(store);
        var first = await imp.ImportAsync(CompanyA, Stage, Ctx(), [E("R1"), E("R2")]);
        Assert.Equal((true, 2, 0), (first.IsOk, first.Imported, first.AlreadyImported));
        var again = await imp.ImportAsync(CompanyA, Stage, Ctx(), [E("R1"), E("R2"), E("R3")]);
        Assert.Equal((true, 1, 2), (again.IsOk, again.Imported, again.AlreadyImported));
        Assert.Equal(3, store.Rows.Count);
        var onlyRepeat = await imp.ImportAsync(CompanyA, Stage, Ctx(), [E("R1")]);
        Assert.Equal((0, 1), (onlyRepeat.Imported, onlyRepeat.AlreadyImported));
        Assert.Equal(2, store.Appends);                       // no append for an all-repeat batch
    }

    [Fact]
    public async Task Same_identity_with_different_content_refuses_the_whole_batch_and_mutates_nothing()
    {
        var store = new Store(); var imp = new ReferenceHistoryImporter(store);
        await imp.ImportAsync(CompanyA, Stage, Ctx(), [E("R1", amount: 10m)]);
        var r = await imp.ImportAsync(CompanyA, Stage, Ctx(), [E("R9"), E("R1", amount: 11m)]);
        Assert.False(r.IsOk);
        Assert.Equal("source_identity_conflict", r.Issues.Single().Code);
        Assert.Equal(1, store.Rows.Count);                    // R9 was not written either
        Assert.Equal(10m, store.Rows.Values.Single().Entry.Amount);
    }

    [Fact]
    public async Task Source_identity_is_per_company()
    {
        var store = new Store(); var imp = new ReferenceHistoryImporter(store);
        await imp.ImportAsync(CompanyA, Stage, Ctx(), [E("R1", amount: 10m)]);
        var other = await imp.ImportAsync(CompanyB, Stage, Ctx(), [E("R1", amount: 99m)]);
        Assert.True(other.IsOk);
        Assert.Equal(2, store.Rows.Count);
        Assert.Single((await imp.ReadAsync(CompanyB, new ReferenceHistoryQuery())).Items);
    }

    [Fact]
    public async Task Validation_refuses_the_whole_batch_with_row_level_codes()
    {
        var imp = new ReferenceHistoryImporter(new Store());
        var r = await imp.ImportAsync(CompanyA, Stage, Ctx(), [E("A", date: Cutover), E("B", cur: "EUR"), E("C", amount: 1.234m), E(" D"), E("E") with { Description = new string('x', 501) }, E("F") with { TaxDetail = "a\u0001b" }, E("G"), E("G")]);
        Assert.False(r.IsOk);
        var codes = r.Issues.Select(i => (i.Code, i.RowNo)).ToArray();
        Assert.Contains(("history_on_or_after_cutover", 1), codes);
        Assert.Contains(("currency_not_enabled", 2), codes);
        Assert.Contains(("amount_precision_exceeds_currency", 3), codes);
        Assert.Contains(("whitespace_ambiguous", 4), codes);
        Assert.Contains(("text_too_long", 5), codes);
        Assert.Contains(("text_invalid_character", 6), codes);
        Assert.Contains(("duplicate_source_ref", 8), codes);
        Assert.Equal(("empty_file", false), ((await imp.ImportAsync(CompanyA, Stage, Ctx(), [])).Issues.Single().Code, (await imp.ImportAsync(CompanyA, Stage, Ctx(), [])).IsOk));
    }

    [Fact]
    public async Task Read_filters_before_paging_is_company_scoped_and_bounded()
    {
        var store = new Store(); var imp = new ReferenceHistoryImporter(store);
        await imp.ImportAsync(CompanyA, Stage, Ctx(), [.. Enumerable.Range(1, 5).Select(i => E("A" + i, party: i % 2 == 0 ? "C2" : "C1", date: new DateOnly(2026, i, 1)))]);
        await imp.ImportAsync(CompanyB, Stage, Ctx(), [E("B1", party: "C1")]);
        var page = await imp.ReadAsync(CompanyA, new ReferenceHistoryQuery(PartyCode: "C1", Offset: 1, Limit: 1));
        Assert.Equal(3, page.Total);                                       // total of the FILTERED set, never of the company
        Assert.Equal(["A3"], page.Items.Select(i => i.Entry.SourceRef));
        Assert.Equal(5, (await imp.ReadAsync(CompanyA, new ReferenceHistoryQuery(Limit: 100000))).Items.Count);
        Assert.Single((await imp.ReadAsync(CompanyA, new ReferenceHistoryQuery(Limit: 0))).Items);   // clamped to at least one
    }

    [Fact]
    public void Reference_history_is_not_counted_and_has_no_posting_content_kind()
    {
        Assert.Equal(MigrationContentKind.ReferenceHistory, ReferenceHistoryImporter.ContentKind);
        Assert.False(MigrationTrialCounting.CountsTowardTransactionLimit(ReferenceHistoryImporter.ContentKind));
    }
}
