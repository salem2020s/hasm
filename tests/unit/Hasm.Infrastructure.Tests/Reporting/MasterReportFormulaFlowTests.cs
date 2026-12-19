using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Reporting;
using Hasm.Infrastructure.Reporting.Designer;

namespace Hasm.Infrastructure.Tests.Reporting;

/// <summary>M-RPT-06: formula dependency analysis through the REAL save and run calls (validator, engine, service). Grammar, limits and money domains are unchanged; nothing here evaluates outside the engine.</summary>
public class MasterReportFormulaFlowTests
{
    private static readonly Guid Co = Guid.NewGuid(), Owner = Guid.NewGuid();
    private const string Gl = ReportDefinitions.GeneralLedger;

    private sealed class Access : IDesignerAccess { public Task<bool> HoldsAsync(Guid u, Guid c, string code, CancellationToken ct) => Task.FromResult(u == Owner && c == Co); }
    private sealed class Audit : IReportDesignAudit { public Task AppendAsync(Guid c, Guid u, DesignAuditKind k, Guid d, int v, CancellationToken ct) => Task.CompletedTask; }
    private sealed class Producer(params string[] currencies) : IReportProducer
    {
        public int Calls;
        public string DefinitionId => Gl;
        public Task<ConfigResult<ReportDocument>> ProduceAsync(Guid u, Guid c, DesignFilterValues f, CancellationToken ct)
        {
            Interlocked.Increment(ref Calls);
            var rows = currencies.Select((cur, i) => new ReportRow(ReportRowKind.Detail, 0, [new DateOnly(2026, 1, 1 + i), (i + 1).ToString(), "JV", "d", null, cur, 100m * (i + 1), 0m, 1m, 100m * (i + 1), 0m, 100m * (i + 1)])).ToList();
            return Task.FromResult(ConfigResult<ReportDocument>.Ok(new ReportDocument
            {
                ReportId = Gl, TitleAr = "أ", TitleEn = "Base", Columns = ReportDefinitions.GeneralLedgerColumns, RowCount = rows.Count, FiltersSummary = "f",
                Rows = _ => ToAsync(rows), OnDispose = () => ValueTask.CompletedTask,
            }));
        }
        private static async IAsyncEnumerable<ReportRow> ToAsync(IReadOnlyList<ReportRow> r) { foreach (var x in r) yield return x; await Task.CompletedTask; }
    }

    private readonly InMemoryReportDesignStore _store = new();
    private Producer _producer = new("USD");
    private ReportDesignService Svc() => new(_store, new Access(), new ReportProducerRegistry([_producer]), new Audit(), TimeProvider.System);

    private static string Body(string formulas, string columns) =>
        $"{{\"schemaVersion\":1,\"baseDefinitionId\":\"{Gl}\",\"nameAr\":\"ت\",\"nameEn\":\"T\",\"filters\":{{\"accountId\":\"{Guid.Parse("22222222-2222-2222-2222-222222222222")}\",\"from\":\"2026-01-01\",\"to\":\"2026-12-31\"}},\"formulas\":[{formulas}],\"columns\":[{columns}]}}";

    private static string F(string name, string expr) => $"{{\"name\":\"{name}\",\"titleAr\":\"ص\",\"titleEn\":\"{name}\",\"expression\":\"{expr}\"}}";
    private static string C(params string[] keys) => string.Join(",", keys.Select(k => $"{{\"key\":\"{k}\"}}"));

    [Fact] public async Task Two_formula_cycle_is_refused_on_save_as_formula_cycle_and_nothing_is_stored()
    {
        var r = await Svc().SaveAsync(Owner, Co, Body($"{F("aa", "bb+1")},{F("bb", "aa+1")}", C("number", "aa", "bb")), default);
        Assert.Equal(ConfigStatus.Invalid, r.Status);
        Assert.Contains(r.Fields!, f => f.Code == FormulaAnalyzer.Cycle && f.Field.StartsWith("formulas[") && f.Field.EndsWith("].expression"));
        Assert.Empty(await _store.ListAsync(Co, default));
    }

    [Fact] public async Task Self_reference_is_a_cycle_and_a_long_chain_cycle_is_found()
    {
        var self = await Svc().SaveAsync(Owner, Co, Body(F("aa", "aa+1"), C("number", "aa")), default);
        Assert.Contains(self.Fields!, f => f.Code == FormulaAnalyzer.Cycle);
        var chain = await Svc().SaveAsync(Owner, Co, Body($"{F("aa", "cc")},{F("bb", "aa")},{F("cc", "bb")}", C("number", "aa", "bb", "cc")), default);
        Assert.Contains(chain.Fields!, f => f.Code == FormulaAnalyzer.Cycle);
    }

    [Fact] public async Task A_forward_but_acyclic_reference_stays_refused_the_grammar_is_not_widened()
    {
        var r = await Svc().SaveAsync(Owner, Co, Body($"{F("bb", "aa+1")},{F("aa", "baseDebit*2")}", C("number", "bb", "aa")), default);
        Assert.Equal(ConfigStatus.Invalid, r.Status);
        Assert.DoesNotContain(r.Fields!, f => f.Code == FormulaAnalyzer.Cycle);
        Assert.Contains(r.Fields!, f => f.Field.EndsWith(".expression"));
        Assert.Empty(await _store.ListAsync(Co, default));
    }

    [Fact] public async Task A_chain_of_earlier_formulas_saves_and_runs_in_dependency_order()
    {
        var svc = Svc();
        var s = await svc.SaveAsync(Owner, Co, Body($"{F("aa", "baseDebit*2")},{F("bb", "aa+1")}", C("number", "bb")), default);
        Assert.True(s.IsOk, s.Code + string.Join(",", s.Fields?.Select(f => f.Field + ":" + f.Code) ?? []));
        var run = await svc.RunAsync(Owner, Co, s.Value.Header.Id, null, null, default);
        Assert.True(run.IsOk, run.Code); await using var src = run.Value!.Source;
        Assert.Equal(201m, run.Value.Result.Rows.Single(r => r.Kind == ReportRowKind.Detail).Cells[1]);
    }

    [Fact] public async Task Formula_budget_is_refused_through_save()
    {
        var big = string.Join("+", Enumerable.Repeat("1", 130));
        var r = await Svc().SaveAsync(Owner, Co, Body(F("aa", big), C("number", "aa")), default);
        Assert.Equal(ConfigStatus.Invalid, r.Status);
        Assert.Contains(r.Fields!, f => f.Code == "formula_too_complex");
        var deep = new string('(', 40) + "baseDebit" + new string(')', 40);
        Assert.Contains((await Svc().SaveAsync(Owner, Co, Body(F("aa", deep), C("number", "aa")), default)).Fields!, f => f.Code == "formula_too_deep");
    }

    [Fact] public async Task Money_domains_are_still_enforced_a_row_currency_amount_cannot_be_added_to_a_base_amount()
    {
        var r = await Svc().SaveAsync(Owner, Co, Body(F("aa", "debit+baseDebit"), C("number", "aa")), default);
        Assert.Equal(ConfigStatus.Invalid, r.Status); Assert.NotEmpty(r.Fields!);
    }

    [Fact] public async Task Run_refuses_mixed_currency_aggregation_and_division_by_zero_with_named_codes_and_no_partial_output()
    {
        _producer = new Producer("USD", "EUR"); var svc = Svc();
        var mixed = await svc.SaveAsync(Owner, Co, Body(F("tot", "sum(debit)"), C("number", "tot")), default);
        Assert.True(mixed.IsOk, mixed.Code);
        var rm = await svc.RunAsync(Owner, Co, mixed.Value.Header.Id, null, null, default);
        Assert.False(rm.IsOk); Assert.Equal("formula_mixed_currency", rm.Code); Assert.Null(rm.Value);
        var div = await svc.SaveAsync(Owner, Co, Body(F("zz", "baseDebit/(baseDebit-baseDebit)"), C("number", "zz")), default);
        Assert.True(div.IsOk, div.Code);
        var rd = await svc.RunAsync(Owner, Co, div.Value.Header.Id, null, null, default);
        Assert.Equal("formula_division_by_zero", rd.Code); Assert.Null(rd.Value);
    }

    [Fact] public async Task A_stored_design_with_a_cycle_is_stale_on_run_and_the_producer_is_never_called()
    {
        var svc = Svc();
        var ok = (await svc.SaveAsync(Owner, Co, Body(F("aa", "baseDebit*2"), C("number", "aa")), default)).Value.Header;
        var cyc = ReportDesignCodec.Canonical(ReportDesignCodec.TryParse(Body($"{F("aa", "bb+1")},{F("bb", "aa+1")}", C("number", "aa", "bb")), out _)!);
        _store.TamperBody(ok.Id, 1, cyc, keepHash: false);   // a hand-edited row whose hash was recomputed
        var run = await svc.RunAsync(Owner, Co, ok.Id, null, null, default);
        Assert.Equal("design_stale_definition", run.Code); Assert.Equal(0, _producer.Calls);
    }
}
