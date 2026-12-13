using System.Text;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Reporting;
using Hasm.Infrastructure.Reporting.Designer;
using Xunit;

namespace Hasm.Infrastructure.Tests;

public sealed class ReportDesignerServiceTests
{
    private static readonly Guid CompanyA = Guid.NewGuid(), CompanyB = Guid.NewGuid();
    private static readonly Guid Owner = Guid.NewGuid(), Other = Guid.NewGuid(), Admin = Guid.NewGuid();
    private const string Gl = ReportDefinitions.GeneralLedger;

    private sealed class FakeAccess : IDesignerAccess
    {
        public readonly HashSet<(Guid User, Guid Company, string Code)> Held = [];
        public void Grant(Guid user, Guid company, params string[] codes) { foreach (var c in codes) Held.Add((user, company, c)); }
        public Task<bool> HoldsAsync(Guid userId, Guid companyId, string code, CancellationToken ct) => Task.FromResult(Held.Contains((userId, companyId, code)));
    }

    private sealed class FakeAudit : IReportDesignAudit
    {
        public readonly List<(Guid User, DesignAuditKind Kind, Guid Design, int Version)> Events = [];
        public Task AppendAsync(Guid companyId, Guid userId, DesignAuditKind kind, Guid designId, int version, CancellationToken ct) { Events.Add((userId, kind, designId, version)); return Task.CompletedTask; }
    }

    /// <summary>A base producer that, like the real ones, authorizes the running user itself (only users in <see cref="Allowed"/> get a document).</summary>
    private sealed class FakeProducer(string id, Func<IReadOnlyList<ReportColumn>> columns, Func<IReadOnlyList<ReportRow>> rows) : IReportProducer
    {
        public readonly HashSet<Guid> Allowed = [];
        public readonly List<(Guid User, Guid Company, IReadOnlyDictionary<string, string> Filters)> Calls = [];
        public int Disposed;
        public string DefinitionId => id;
        public Task<ConfigResult<ReportDocument>> ProduceAsync(Guid userId, Guid companyId, DesignFilterValues f, CancellationToken ct)
        {
            Calls.Add((userId, companyId, f.Values));
            if (!Allowed.Contains(userId)) return Task.FromResult(ConfigResult<ReportDocument>.Fail(ConfigStatus.Forbidden, "forbidden"));
            var r = rows(); var c = columns();
            return Task.FromResult(ConfigResult<ReportDocument>.Ok(new ReportDocument
            {
                ReportId = id, TitleAr = "أساس", TitleEn = "Base", Columns = c, RowCount = r.Count, Rows = _ => ToAsync(r), OnDispose = () => { Disposed++; return ValueTask.CompletedTask; }, FiltersSummary = "f",
            }));
        }
        private static async IAsyncEnumerable<ReportRow> ToAsync(IReadOnlyList<ReportRow> r) { foreach (var x in r) yield return x; await Task.CompletedTask; }
    }

    private static ReportRow Line(string number, string description, string currency, decimal debit, decimal credit, decimal baseDebit, decimal baseCredit) =>
        new(ReportRowKind.Detail, 0, [new DateOnly(2026, 1, 5), number, "JV", description, null, currency, debit, credit, 1m, baseDebit, baseCredit, baseDebit - baseCredit]);

    private static List<ReportRow> SampleRows() =>
    [
        Line("2", "rent", "USD", 100m, 0m, 100m, 0m), Line("1", "sales", "USD", 0m, 300m, 0m, 300m), Line("3", "=cmd|' /C calc'!A0", "EUR", 50m, 0m, 55m, 0m), Line("4", "sales", "USD", 0m, 100m, 0m, 100m),
        new(ReportRowKind.Total, 0, [null, "TOTAL", null, null, null, null, 150m, 400m, null, 155m, 400m, null]),
    ];

    private sealed class Rig
    {
        public readonly FakeAccess Access = new(); public readonly FakeAudit Audit = new(); public readonly InMemoryReportDesignStore Store = new(); public readonly FakeProducer Producer;
        public readonly ReportDesignService Service;
        public Rig(Func<IReadOnlyList<ReportColumn>>? columns = null, int maxRows = 50_000, Func<IReadOnlyList<ReportRow>>? rows = null)
        {
            Producer = new FakeProducer(Gl, columns ?? (() => ReportDefinitions.GeneralLedgerColumns), rows ?? (() => SampleRows()));
            Service = new ReportDesignService(Store, Access, new ReportProducerRegistry([Producer]), Audit, TimeProvider.System, new ReportDesignerOptions { MaxRows = maxRows });
            Access.Grant(Owner, CompanyA, ReportDesignerPermissions.Design, ReportDesignerPermissions.Run, ReportDesignerPermissions.Share);
            Producer.Allowed.Add(Owner);
        }
    }

    private static string Body(string? extra = null, string columns = "[{\"key\":\"number\"},{\"key\":\"description\"},{\"key\":\"currency\"},{\"key\":\"debit\"}]", string baseId = Gl) =>
        $"{{\"schemaVersion\":1,\"baseDefinitionId\":\"{baseId}\",\"nameAr\":\"تصميمي\",\"nameEn\":\"Mine\",\"filters\":{{\"accountId\":\"{Guid.NewGuid()}\",\"from\":\"2026-01-01\",\"to\":\"2026-12-31\"}},\"columns\":{columns}{(extra is null ? "" : "," + extra)}}}";

    // ------------------------------------------------------------------------------------------------------------- authorization and isolation

    [Fact]
    public async Task Saving_needs_the_design_permission_and_a_known_producer()
    {
        var rig = new Rig();
        Assert.Equal(ConfigStatus.Forbidden, (await rig.Service.SaveAsync(Other, CompanyA, Body(), default)).Status);
        var ok = await rig.Service.SaveAsync(Owner, CompanyA, Body(), default);
        Assert.True(ok.IsOk, ok.Code);
        Assert.Equal(ReportDesignVisibility.Private, ok.Value.Header.Visibility);
        Assert.Contains(rig.Audit.Events, e => e.Kind == DesignAuditKind.Saved && e.User == Owner);
        // a definition without an adapter cannot be designed
        var noAdapter = await rig.Service.SaveAsync(Owner, CompanyA, "{\"schemaVersion\":1,\"baseDefinitionId\":\"trial-balance\",\"nameAr\":\"أ\",\"nameEn\":\"A\",\"columns\":[{\"key\":\"code\"}]}", default);
        Assert.Equal("design_base_report_unavailable", noAdapter.Code);
    }

    [Fact]
    public async Task A_design_cannot_widen_rights_sharing_shares_the_design_not_the_data()
    {
        var rig = new Rig();
        var saved = (await rig.Service.SaveAsync(Owner, CompanyA, Body(), default)).Value;
        rig.Access.Grant(Other, CompanyA, ReportDesignerPermissions.Run);
        // private: invisible to another user, same answer as an unknown id
        Assert.Equal("design_not_found", (await rig.Service.RunAsync(Other, CompanyA, saved.Header.Id, null, null, default)).Code);
        Assert.Empty((await rig.Service.ListAsync(Other, CompanyA, default)).Value!);
        // sharing needs the share permission
        rig.Access.Grant(Admin, CompanyA, ReportDesignerPermissions.Design);
        var shared = await rig.Service.SetSharedAsync(Owner, CompanyA, saved.Header.Id, saved.Header.Revision, true, default);
        Assert.True(shared.IsOk, shared.Code);
        Assert.Single((await rig.Service.ListAsync(Other, CompanyA, default)).Value!);
        // the other user can SEE the design but the BASE producer refuses him: no data
        var run = await rig.Service.RunAsync(Other, CompanyA, saved.Header.Id, null, null, default);
        Assert.Equal(ConfigStatus.Forbidden, run.Status);
        Assert.Equal(Other, rig.Producer.Calls[^1].User);   // the producer saw the RUNNING user, never the owner
        // once the base report is allowed for him he gets the owner's design over HIS rights
        rig.Producer.Allowed.Add(Other);
        var run2 = await rig.Service.RunAsync(Other, CompanyA, saved.Header.Id, null, null, default);
        Assert.True(run2.IsOk, run2.Code);
        await run2.Value!.Source.DisposeAsync();
        // nobody but the owner edits, unshares or disables (even with the design permission)
        Assert.Equal(ConfigStatus.Forbidden, (await rig.Service.SetDisabledAsync(Admin, CompanyA, saved.Header.Id, shared.Value!.Revision, true, default)).Status);
        Assert.Equal(ConfigStatus.Forbidden, (await rig.Service.NewVersionAsync(Admin, CompanyA, saved.Header.Id, shared.Value.Revision, Body(), default)).Status);
        Assert.Equal(ConfigStatus.Forbidden, (await rig.Service.SetSharedAsync(Admin, CompanyA, saved.Header.Id, shared.Value.Revision, false, default)).Status);
    }

    [Fact]
    public async Task Sharing_needs_the_share_permission()
    {
        var rig = new Rig();
        rig.Access.Grant(Admin, CompanyA, ReportDesignerPermissions.Design, ReportDesignerPermissions.Run);
        var saved = (await rig.Service.SaveAsync(Admin, CompanyA, Body(), default)).Value;
        Assert.Equal(ConfigStatus.Forbidden, (await rig.Service.SetSharedAsync(Admin, CompanyA, saved.Header.Id, saved.Header.Revision, true, default)).Status);
    }

    [Fact]
    public async Task A_design_of_another_company_is_invisible_even_with_every_permission()
    {
        var rig = new Rig();
        var saved = (await rig.Service.SaveAsync(Owner, CompanyA, Body(), default)).Value;
        rig.Access.Grant(Owner, CompanyB, ReportDesignerPermissions.Design, ReportDesignerPermissions.Run, ReportDesignerPermissions.Share);
        Assert.Equal("design_not_found", (await rig.Service.RunAsync(Owner, CompanyB, saved.Header.Id, null, null, default)).Code);
        Assert.Equal("design_not_found", (await rig.Service.GetAsync(Owner, CompanyB, saved.Header.Id, null, default)).Code);
        Assert.Equal("design_not_found", (await rig.Service.SetDisabledAsync(Owner, CompanyB, saved.Header.Id, 1, true, default)).Code);
        Assert.Empty((await rig.Service.ListAsync(Owner, CompanyB, default)).Value!);
        Assert.Empty(rig.Producer.Calls);
    }

    [Fact]
    public async Task Running_needs_the_run_permission_even_for_the_owner()
    {
        var rig = new Rig();
        rig.Access.Grant(Admin, CompanyA, ReportDesignerPermissions.Design);
        var saved = (await rig.Service.SaveAsync(Admin, CompanyA, Body(), default)).Value;
        Assert.Equal(ConfigStatus.Forbidden, (await rig.Service.RunAsync(Admin, CompanyA, saved.Header.Id, null, null, default)).Status);
        Assert.Empty(rig.Producer.Calls);
    }

    // ------------------------------------------------------------------------------------------------------------- run rules

    [Fact]
    public async Task A_stored_design_edited_outside_the_allow_list_is_refused_at_run_and_a_wrong_hash_is_corrupt()
    {
        var rig = new Rig();
        var saved = (await rig.Service.SaveAsync(Owner, CompanyA, Body(), default)).Value;
        rig.Store.TamperBody(saved.Header.Id, 1, Body(columns: "[{\"key\":\"secretColumn\"}]"), keepHash: false);
        Assert.Equal("design_stale_definition", (await rig.Service.RunAsync(Owner, CompanyA, saved.Header.Id, null, null, default)).Code);
        rig.Store.TamperBody(saved.Header.Id, 1, Body(), keepHash: true);
        Assert.Equal("design_corrupt", (await rig.Service.RunAsync(Owner, CompanyA, saved.Header.Id, null, null, default)).Code);
        Assert.Empty(rig.Producer.Calls);   // nothing was produced for a refused design
    }

    [Fact]
    public async Task A_base_report_that_lost_a_column_fails_closed_without_partial_output()
    {
        var rig = new Rig(columns: () => [.. ReportDefinitions.GeneralLedgerColumns.Where(c => c.Key != "debit")], rows: () => []);
        var saved = (await rig.Service.SaveAsync(Owner, CompanyA, Body(), default)).Value;
        var run = await rig.Service.RunAsync(Owner, CompanyA, saved.Header.Id, null, null, default);
        Assert.Equal("design_stale_definition", run.Code);
        Assert.Equal(1, rig.Producer.Disposed);     // the document is released even when refused
    }

    [Fact]
    public async Task A_column_whose_type_changed_in_the_base_report_is_stale()
    {
        var rig = new Rig(columns: () => [.. ReportDefinitions.GeneralLedgerColumns.Select(c => c.Key == "debit" ? c with { Type = ReportColumnType.Text } : c)]);
        var saved = (await rig.Service.SaveAsync(Owner, CompanyA, Body(), default)).Value;
        Assert.Equal("design_stale_definition", (await rig.Service.RunAsync(Owner, CompanyA, saved.Header.Id, null, null, default)).Code);
    }

    [Fact]
    public async Task Row_cap_refuses_and_never_truncates()
    {
        var rig = new Rig(maxRows: 3, rows: () => [.. Enumerable.Range(0, 4).Select(i => Line(i.ToString(), "x", "USD", 1m, 0m, 1m, 0m))]);
        var saved = (await rig.Service.SaveAsync(Owner, CompanyA, Body(), default)).Value;
        Assert.Equal("report_too_large", (await rig.Service.RunAsync(Owner, CompanyA, saved.Header.Id, null, null, default)).Code);
        Assert.Equal(1, rig.Producer.Disposed);
    }

    [Fact]
    public async Task Default_run_equals_the_base_report_detail_rows_for_the_same_filters()
    {
        var rig = new Rig();
        var allKeys = string.Join(',', ReportDefinitions.GeneralLedgerColumns.Select(c => $"{{\"key\":\"{c.Key}\"}}"));
        var saved = (await rig.Service.SaveAsync(Owner, CompanyA, Body(columns: $"[{allKeys}]"), default)).Value;
        var run = await rig.Service.RunAsync(Owner, CompanyA, saved.Header.Id, null, new Dictionary<string, string> { ["to"] = "2026-06-30" }, default);
        Assert.True(run.IsOk, run.Code);
        await using var source = run.Value!.Source;
        var expected = SampleRows().Where(r => r.Kind == ReportRowKind.Detail).ToList();
        Assert.Equal(expected.Count, run.Value.Result.Rows.Count);
        for (var i = 0; i < expected.Count; i++) Assert.Equal(expected[i].Cells, run.Value.Result.Rows[i].Cells);   // same base order, same exact cells
        Assert.Equal("2026-06-30", rig.Producer.Calls[^1].Filters["to"]);                                         // an override reached the producer, validated
        Assert.Equal(Owner, rig.Producer.Calls[^1].User);
    }

    [Fact]
    public async Task Overrides_may_only_name_the_base_reports_own_parameters()
    {
        var rig = new Rig();
        var saved = (await rig.Service.SaveAsync(Owner, CompanyA, Body(), default)).Value;
        Assert.Equal("design_unknown_filter", (await rig.Service.RunAsync(Owner, CompanyA, saved.Header.Id, null, new Dictionary<string, string> { ["sql"] = "1=1" }, default)).Fields![0].Code);
        Assert.Equal("design_invalid_filter", (await rig.Service.RunAsync(Owner, CompanyA, saved.Header.Id, null, new Dictionary<string, string> { ["from"] = "2026-13-40" }, default)).Fields![0].Code);
        Assert.Equal("design_invalid_filter", (await rig.Service.RunAsync(Owner, CompanyA, saved.Header.Id, null, new Dictionary<string, string> { ["branchId"] = "not-a-guid" }, default)).Fields![0].Code);
        Assert.Empty(rig.Producer.Calls);
    }

    [Fact]
    public async Task A_required_filter_missing_at_run_is_refused()
    {
        var rig = new Rig();
        var noAccount = "{\"schemaVersion\":1,\"baseDefinitionId\":\"general-ledger\",\"nameAr\":\"أ\",\"nameEn\":\"A\",\"columns\":[{\"key\":\"number\"}]}";
        var saved = (await rig.Service.SaveAsync(Owner, CompanyA, noAccount, default)).Value;   // saving without the filter is fine (defaults)
        var run = await rig.Service.RunAsync(Owner, CompanyA, saved.Header.Id, null, null, default);
        Assert.Equal("design_filter_required", run.Fields![0].Code);
    }

    // ------------------------------------------------------------------------------------------------------------- versions

    [Fact]
    public async Task Versions_are_immutable_revisions_are_optimistic_and_a_disabled_design_keeps_its_history()
    {
        var rig = new Rig();
        var v1 = (await rig.Service.SaveAsync(Owner, CompanyA, Body(), default)).Value;
        var v2 = await rig.Service.NewVersionAsync(Owner, CompanyA, v1.Header.Id, v1.Header.Revision, Body(columns: "[{\"key\":\"number\"}]"), default);
        Assert.True(v2.IsOk, v2.Code);
        Assert.Equal(2, v2.Value.Version.Number);
        Assert.Equal(ConfigStatus.PreconditionFailed, (await rig.Service.NewVersionAsync(Owner, CompanyA, v1.Header.Id, v1.Header.Revision, Body(), default)).Status);   // stale revision
        var old = (await rig.Service.GetAsync(Owner, CompanyA, v1.Header.Id, 1, default)).Value;
        Assert.Equal(v1.Version.Sha256, old.Version.Sha256);                                                                                                           // version 1 untouched
        Assert.Equal(ReportDesignCodec.Sha256(v2.Value.Version.BodyJson), v2.Value.Version.Sha256);
        var off = await rig.Service.SetDisabledAsync(Owner, CompanyA, v1.Header.Id, v2.Value.Header.Revision, true, default);
        Assert.True(off.IsOk);
        Assert.Equal("design_disabled", (await rig.Service.RunAsync(Owner, CompanyA, v1.Header.Id, null, null, default)).Code);
        Assert.Equal(2, (await rig.Store.ListVersionsAsync(CompanyA, v1.Header.Id, default)).Count);
        Assert.Contains(rig.Audit.Events, e => e.Kind == DesignAuditKind.Disabled);
    }

    // ------------------------------------------------------------------------------------------------------------- strict body

    [Theory]
    [InlineData("{\"schemaVersion\":1,\"baseDefinitionId\":\"general-ledger\",\"nameAr\":\"أ\",\"nameEn\":\"A\",\"columns\":[{\"key\":\"number\"}],\"sql\":\"select 1\"}", "design_invalid_json")]
    [InlineData("{\"schemaVersion\":1,\"schemaVersion\":1,\"baseDefinitionId\":\"general-ledger\",\"nameAr\":\"أ\",\"nameEn\":\"A\",\"columns\":[{\"key\":\"number\"}]}", "design_invalid_json")]
    [InlineData("{\"schemaVersion\":\"1\",\"baseDefinitionId\":\"general-ledger\",\"nameAr\":\"أ\",\"nameEn\":\"A\",\"columns\":[{\"key\":\"number\"}]}", "design_invalid_json")]
    [InlineData("[1,2]", "design_invalid_json")]
    [InlineData("not json", "design_invalid_json")]
    public async Task Unknown_duplicate_or_mistyped_properties_are_refused(string json, string code)
    {
        var rig = new Rig();
        Assert.Equal(code, (await rig.Service.SaveAsync(Owner, CompanyA, json, default)).Code);
    }

    [Fact]
    public async Task Oversize_unknown_names_and_control_characters_are_refused()
    {
        var rig = new Rig();
        Assert.Equal("design_too_large", (await rig.Service.SaveAsync(Owner, CompanyA, Body() + new string(' ', 70_000), default)).Code);
        Assert.Equal("design_unknown_base_report", (await rig.Service.SaveAsync(Owner, CompanyA, Body(baseId: "nope"), default)).Fields![0].Code);
        Assert.Contains((await rig.Service.SaveAsync(Owner, CompanyA, Body().Replace("Mine", "M\\u202Ene"), default)).Fields!, f => f.Code == "design_invalid_name");
        Assert.Contains((await rig.Service.SaveAsync(Owner, CompanyA, Body(columns: "[{\"key\":\"number\"},{\"key\":\"number\"}]"), default)).Fields!, f => f.Code == "design_duplicate_column");
        Assert.Contains((await rig.Service.SaveAsync(Owner, CompanyA, Body(columns: "[{\"key\":\"description\",\"subtotal\":true}]"), default)).Fields!, f => f.Code == "design_subtotal_not_additive");
        Assert.Contains((await rig.Service.SaveAsync(Owner, CompanyA, Body(extra: "\"groupBy\":[\"debit\"]"), default)).Fields!, f => f.Code == "design_invalid_group_column");
        Assert.Contains((await rig.Service.SaveAsync(Owner, CompanyA, Body(extra: "\"groupBy\":[\"currency\",\"number\",\"type\",\"description\"]"), default)).Fields!, f => f.Code == "design_too_many_groups");
        Assert.Contains((await rig.Service.SaveAsync(Owner, CompanyA, Body(extra: "\"sort\":[{\"key\":\"zzz\"}]"), default)).Fields!, f => f.Code == "design_unknown_column");
        Assert.Contains((await rig.Service.SaveAsync(Owner, CompanyA, Body().Replace("\"accountId\"", "\"password\""), default)).Fields!, f => f.Code == "design_unknown_filter");
    }

    [Fact]
    public async Task Formulas_are_validated_at_save_with_the_formula_codes()
    {
        var rig = new Rig();
        string F(string expr, string name = "net") => Body(columns: "[{\"key\":\"" + name + "\"}]", extra: "\"formulas\":[{\"name\":\"" + name + "\",\"titleAr\":\"ص\",\"titleEn\":\"Net\",\"expression\":\"" + expr + "\"}]");
        Assert.True((await rig.Service.SaveAsync(Owner, CompanyA, F("debit - credit"), default)).IsOk);
        Assert.Contains((await rig.Service.SaveAsync(Owner, CompanyA, F("debit + baseDebit"), default)).Fields!, f => f.Code == "formula_mixed_currency");
        Assert.Contains((await rig.Service.SaveAsync(Owner, CompanyA, F("debit * credit"), default)).Fields!, f => f.Code == "formula_type");
        Assert.Contains((await rig.Service.SaveAsync(Owner, CompanyA, F("description + 1"), default)).Fields!, f => f.Code == "formula_unknown_reference");   // text columns are not in the formula symbol table
        Assert.Contains((await rig.Service.SaveAsync(Owner, CompanyA, F("Environment"), default)).Fields!, f => f.Code == "formula_unknown_reference");
        Assert.Contains((await rig.Service.SaveAsync(Owner, CompanyA, F("1", "debit"), default)).Fields!, f => f.Code == "design_invalid_formula_name");
        Assert.Contains((await rig.Service.SaveAsync(Owner, CompanyA, F("1; drop"), default)).Fields!, f => f.Code == "formula_invalid_character");
    }

    // ------------------------------------------------------------------------------------------------------------- engine: grouping, subtotals, chart

    private static async Task<ConfigResult<DesignRunOutput>> RunBody(Rig rig, string body, IReadOnlyDictionary<string, string>? overrides = null)
    {
        var saved = await rig.Service.SaveAsync(Owner, CompanyA, body, default);
        Assert.True(saved.IsOk, string.Join(',', saved.Fields?.Select(f => f.Field + ":" + f.Code) ?? [saved.Code!]));
        return await rig.Service.RunAsync(Owner, CompanyA, saved.Value.Header.Id, null, overrides, default);
    }

    [Fact]
    public async Task Grouping_by_currency_gives_exact_subtotals_and_a_grand_total_of_base_money_only()
    {
        var rig = new Rig();
        var body = Body(columns: "[{\"key\":\"currency\"},{\"key\":\"number\"},{\"key\":\"debit\",\"subtotal\":true},{\"key\":\"baseDebit\",\"subtotal\":true}]", extra: "\"groupBy\":[\"currency\"],\"sort\":[{\"key\":\"number\"}]");
        var run = await RunBody(rig, body);
        Assert.True(run.IsOk, run.Code);
        await using var _ = run.Value!.Source;
        var rows = run.Value.Result.Rows;
        // EUR group first (ordinal), then USD; each group's detail rows are sorted by number, then its subtotal
        Assert.Equal(["Detail", "Subtotal", "Detail", "Detail", "Detail", "Subtotal", "Total"], rows.Select(r => r.Kind.ToString()));
        Assert.Equal(50m, rows[1].Cells[2]);                  // EUR debit subtotal
        Assert.Equal(100m, rows[5].Cells[2]);                 // USD debit subtotal
        Assert.Equal("1", rows[2].Cells[1]); Assert.Equal("2", rows[3].Cells[1]); Assert.Equal("4", rows[4].Cells[1]);
        Assert.Equal(155m, rows[^1].Cells[3]);                // grand total of the BASE column
        Assert.Null(rows[^1].Cells[2]);                       // the grand total of mixed-currency amounts is omitted, never added
        Assert.IsType<LocalizedText>(rows[1].Cells[1] ?? rows[1].Cells[0]);
    }

    [Fact]
    public async Task Subtotal_of_a_mixed_currency_group_is_refused()
    {
        var rig = new Rig();
        var run = await RunBody(rig, Body(columns: "[{\"key\":\"number\"},{\"key\":\"debit\",\"subtotal\":true}]", extra: "\"groupBy\":[\"type\"]"));
        Assert.Equal("design_mixed_currency", run.Code);
        Assert.Equal(1, rig.Producer.Disposed);
    }

    [Fact]
    public async Task Aggregate_formulas_use_the_group_and_refuse_mixed_currency_division_by_zero_and_overflow()
    {
        var rig = new Rig();
        string F(string expr, string extra) => Body(columns: "[{\"key\":\"number\"},{\"key\":\"share\"}]", extra: "\"formulas\":[{\"name\":\"share\",\"titleAr\":\"ص\",\"titleEn\":\"Share\",\"expression\":\"" + expr + "\"}]" + extra);
        var byCurrency = await RunBody(rig, F("round(baseDebit / sum(baseDebit), 4)", ",\"groupBy\":[\"type\"]"));
        Assert.True(byCurrency.IsOk, byCurrency.Code);
        await using (byCurrency.Value!.Source) Assert.Equal(new[] { 0.6452m, 0.0m, 0.3548m, 0m }.Order(),byCurrency.Value.Result.Rows.Select(r => (decimal)r.Cells[1]!).Order());
        // sum of amounts in the rows' own currency across two currencies: refused
        Assert.Equal("formula_mixed_currency", (await RunBody(rig, F("debit / sum(debit)", ""))).Code);
        // a zero in the data
        Assert.Equal("formula_division_by_zero", (await RunBody(rig, F("baseDebit / baseCredit", ""))).Code);
        var big = new Rig(rows: () => [Line("1", "x", "USD", 1m, 0m, 7922816251426433759354395033m, 0m), Line("2", "x", "USD", 1m, 0m, 7922816251426433759354395033m, 0m)]);
        Assert.Equal("formula_overflow", (await RunBody(big, F("baseDebit * 100", ""))).Code);
    }

    [Fact]
    public async Task Sort_descending_is_stable_and_deterministic()
    {
        var rig = new Rig();
        var body = Body(columns: "[{\"key\":\"description\"},{\"key\":\"number\"}]", extra: "\"sort\":[{\"key\":\"description\",\"descending\":true}]");
        var a = await RunBody(rig, body); var b = await RunBody(rig, body);
        await using var sa = a.Value!.Source; await using var sb = b.Value!.Source;
        Assert.Equal(a.Value.Result.Rows.Select(r => r.Cells[1]), b.Value.Result.Rows.Select(r => r.Cells[1]));
        Assert.Equal(["sales", "sales", "rent", "=cmd|' /C calc'!A0"], a.Value.Result.Rows.Select(r => r.Cells[0]));
        Assert.Equal(["1", "4", "2", "3"], a.Value.Result.Rows.Select(r => r.Cells[1]));   // ties keep the base order
    }

    [Fact]
    public async Task Chart_series_come_from_level_one_subtotals_and_pie_refuses_negative_values()
    {
        var rig = new Rig();
        var chart = "\"chart\":{\"type\":\"bar\",\"category\":\"currency\",\"series\":[\"baseDebit\",\"baseCredit\"]}";
        var cols = "[{\"key\":\"currency\"},{\"key\":\"baseDebit\",\"subtotal\":true},{\"key\":\"baseCredit\",\"subtotal\":true}]";
        var run = await RunBody(rig, Body(columns: cols, extra: "\"groupBy\":[\"currency\"]," + chart));
        Assert.True(run.IsOk, run.Code);
        await using var _ = run.Value!.Source;
        var c = run.Value.Result.Chart!;
        Assert.Equal(["EUR", "USD"], c.Categories);
        Assert.Equal([55m, 100m], c.Series[0].Values);
        Assert.Equal([0m, 400m], c.Series[1].Values);
        // chart needs sums over a group: a series column without subtotal is refused at save
        var bad = await rig.Service.SaveAsync(Owner, CompanyA, Body(columns: "[{\"key\":\"currency\"},{\"key\":\"baseDebit\"}]", extra: "\"groupBy\":[\"currency\"],\"chart\":{\"type\":\"bar\",\"category\":\"currency\",\"series\":[\"baseDebit\"]}"), default);
        Assert.Contains(bad.Fields!, f => f.Code == "design_chart_series_needs_subtotal");
        // a pie of a column with negative values
        var neg = new Rig(rows: () => [Line("1", "x", "USD", 1m, 0m, -5m, 0m), Line("2", "y", "USD", 1m, 0m, 3m, 0m)]);
        var pie = await RunBody(neg, Body(columns: "[{\"key\":\"number\"},{\"key\":\"baseDebit\"}]", extra: "\"chart\":{\"type\":\"pie\",\"category\":\"number\",\"series\":[\"baseDebit\"]}"));
        Assert.Equal("chart_negative_value", pie.Code);
    }

    [Fact]
    public async Task An_ungrouped_chart_of_row_currency_money_with_two_currencies_is_refused()
    {
        var rig = new Rig();
        var run = await RunBody(rig, Body(columns: "[{\"key\":\"number\"},{\"key\":\"debit\"}]", extra: "\"chart\":{\"type\":\"line\",\"category\":\"number\",\"series\":[\"debit\"]}"));
        Assert.Equal("design_mixed_currency", run.Code);
    }

    // ------------------------------------------------------------------------------------------------------------- export

    [Fact]
    public async Task Export_document_escapes_hostile_cells_and_renders_both_languages_in_every_format()
    {
        var rig = new Rig();
        var run = await RunBody(rig, Body(columns: "[{\"key\":\"number\"},{\"key\":\"description\",\"titleAr\":\"البيان\",\"titleEn\":\"Memo\"},{\"key\":\"baseDebit\"}]"));
        Assert.True(run.IsOk, run.Code);
        await using var doc = ReportDesignExport.ToDocument(run.Value!);
        Assert.Equal("design:general-ledger", doc.ReportId);
        Assert.Equal(4, doc.RowCount);
        foreach (var lang in new[] { "en", "ar" })
        {
            using var csv = new MemoryStream();
            await new CsvReportRenderer().RenderAsync(doc, [0, 1, 2], csv, default, lang);
            var text = Encoding.UTF8.GetString(csv.ToArray());
            Assert.Contains(lang == "ar" ? "البيان" : "Memo", text);
            Assert.Contains("\"'=cmd|' /C calc'!A0\"", text);      // formula injection neutralised by the existing exporter
            Assert.DoesNotContain(",=cmd", text);
            using var xlsx = new MemoryStream();
            await new XlsxReportRenderer().RenderAsync(doc, [0, 1, 2], xlsx, default, lang);
            Assert.True(xlsx.Length > 100); Assert.Equal((byte)'P', xlsx.ToArray()[0]);
            using var pdf = new MemoryStream();
            await new PdfReportRenderer().RenderAsync(doc, [0, 1, 2], pdf, default, lang);
            Assert.StartsWith("%PDF", Encoding.ASCII.GetString(pdf.ToArray(), 0, 4));
        }
        Assert.Equal(0, rig.Producer.Disposed);
    }

    [Fact]
    public async Task Disposing_the_export_document_releases_the_base_document()
    {
        var rig = new Rig();
        var run = await RunBody(rig, Body());
        await ReportDesignExport.ToDocument(run.Value!).DisposeAsync();
        Assert.Equal(1, rig.Producer.Disposed);
    }

    [Fact]
    public void Discovery_lists_only_definitions_with_an_adapter()
    {
        var rig = new Rig();
        var list = rig.Service.DiscoverAsync(Owner, CompanyA, default).GetAwaiter().GetResult();
        Assert.Equal([Gl], list.Value!.Select(d => d.Id));
        Assert.Equal(ConfigStatus.Forbidden, rig.Service.DiscoverAsync(Other, CompanyA, default).GetAwaiter().GetResult().Status);
    }
}
