using System.Text;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Reporting;
using Hasm.Infrastructure.Reporting.Designer;

namespace Hasm.Infrastructure.Tests.Reporting;

/// <summary>M-RPT-07: authorized design export through the real service, the real CSV renderer and a recording stand-in for the file/audit gate (ReportExportService needs a database).</summary>
public class MasterReportExportFlowTests
{
    private static readonly Guid Co = Guid.NewGuid(), Owner = Guid.NewGuid(), Other = Guid.NewGuid();
    private const string Gl = ReportDefinitions.GeneralLedger;

    private sealed class Access : IDesignerAccess { public Task<bool> HoldsAsync(Guid u, Guid c, string code, CancellationToken ct) => Task.FromResult(c == Co && (u == Owner || (u == Other && code == ReportDesignerPermissions.Run))); }
    private sealed class Audit : IReportDesignAudit { public Task AppendAsync(Guid c, Guid u, DesignAuditKind k, Guid d, int v, CancellationToken ct) => Task.CompletedTask; }
    private sealed class Producer : IReportProducer
    {
        public readonly List<(Guid User, IReadOnlyDictionary<string, string> Filters)> Calls = [];
        public int Rows = 2; public int Disposed;
        public string DefinitionId => Gl;
        public Task<ConfigResult<ReportDocument>> ProduceAsync(Guid u, Guid c, DesignFilterValues f, CancellationToken ct)
        {
            lock (Calls) Calls.Add((u, f.Values));
            if (u == Other) return Task.FromResult(ConfigResult<ReportDocument>.Fail(ConfigStatus.Forbidden, "forbidden"));   // no base-report permission
            var rows = Enumerable.Range(0, Rows).Select(i => new ReportRow(ReportRowKind.Detail, 0, [new DateOnly(2026, 1, 5), (i + 1).ToString(), "JV", i == 0 ? "=cmd|' /C calc'!A0" : "مبيعات", null, "USD", 0.1m + i, 300.1234m, 1m, 0m, 300m, -300m])).ToList();
            return Task.FromResult(ConfigResult<ReportDocument>.Ok(new ReportDocument
            {
                ReportId = Gl, TitleAr = "أساس", TitleEn = "Base", Columns = ReportDefinitions.GeneralLedgerColumns, RowCount = rows.Count, FiltersSummary = "f",
                Rows = _ => ToAsync(rows), OnDispose = () => { Disposed++; return ValueTask.CompletedTask; },
            }));
        }
        private static async IAsyncEnumerable<ReportRow> ToAsync(IReadOnlyList<ReportRow> r) { foreach (var x in r) yield return x; await Task.CompletedTask; }
    }

    private sealed class Exporter : IReportDocumentExporter
    {
        public readonly List<ReportExportRequest> Requests = [];
        public Task<ConfigResult<ExportFile>> ExportAsync(ReportExportRequest r, CancellationToken ct) => Run(r, ct);
        private async Task<ConfigResult<ExportFile>> Run(ReportExportRequest r, CancellationToken ct)
        {
            Requests.Add(r);
            var ms = new MemoryStream(); var cols = r.Columns is { Count: > 0 } ? [.. r.Columns.Select(k => r.Document.Columns.ToList().FindIndex(c => c.Key == k))] : Enumerable.Range(0, r.Document.Columns.Count).ToList();
            await new CsvReportRenderer().RenderAsync(r.Document, cols, ms, ct, r.Language); ms.Position = 0;
            return ConfigResult<ExportFile>.Ok(new ExportFile(ms, r.FileStem + ".csv", "text/csv"));
        }
    }

    private readonly InMemoryReportDesignStore _store = new(); private readonly Producer _producer = new(); private readonly Exporter _exporter = new();
    private ReportDesignService Svc() => new(_store, new Access(), new ReportProducerRegistry([_producer]), new Audit(), TimeProvider.System);

    private static string Body(bool subtotal = false) =>
        $"{{\"schemaVersion\":1,\"baseDefinitionId\":\"{Gl}\",\"nameAr\":\"تصميمي\",\"nameEn\":\"Mine\",\"filters\":{{\"accountId\":\"{Guid.Parse("33333333-3333-3333-3333-333333333333")}\",\"from\":\"2026-01-01\",\"to\":\"2026-12-31\"}},\"columns\":[{{\"key\":\"number\"}},{{\"key\":\"description\"}},{{\"key\":\"currency\"}},{{\"key\":\"credit\"{(subtotal ? ",\"subtotal\":true" : "")}}}]}}";

    private async Task<(MasterReportExportService Export, Guid Id)> Setup(bool subtotal = false, int max = ReportDesignEngine.DefaultMaxRows)
    {
        var svc = Svc(); var h = (await svc.SaveAsync(Owner, Co, Body(subtotal), default)).Value.Header;
        return (new MasterReportExportService(svc, _exporter, max), h.Id);
    }

    private static async Task<string> Read(ExportFile f) { await using var _ = f; using var r = new StreamReader(f.Content, Encoding.UTF8); return await r.ReadToEndAsync(); }

    [Fact] public async Task Csv_export_carries_exact_decimals_neutralised_text_and_english_titles_and_disposes_the_source()
    {
        var (exp, id) = await Setup();
        var file = await exp.ExportAsync(Owner, Co, id, null, null, "csv", "en", null, default);
        Assert.True(file.IsOk, file.Code);
        var text = await Read(file.Value!);
        Assert.Contains("Credit", text); Assert.Contains("300.1234", text); Assert.Contains("'=cmd", text); Assert.DoesNotContain(",=cmd", text);
        Assert.Equal(1, _producer.Disposed); Assert.Single(_exporter.Requests);
        Assert.Equal("en", _exporter.Requests[0].Language); Assert.Equal(Co, _exporter.Requests[0].CompanyId); Assert.Equal(Owner, _exporter.Requests[0].UserId);
    }

    [Fact] public async Task Arabic_export_uses_arabic_titles_and_keeps_arabic_text_exactly()
    {
        var (exp, id) = await Setup();
        var text = await Read((await exp.ExportAsync(Owner, Co, id, null, null, "csv", "ar", null, default)).Value!);
        Assert.Contains("دائن", text); Assert.Contains("مبيعات", text);
    }

    [Fact] public async Task Base_permission_is_preserved_a_user_without_it_gets_no_file_and_the_exporter_is_not_called()
    {
        var (exp, id) = await Setup();
        // Other may not see the private design at all; share it so the refusal is the base-report one
        var svc = Svc(); var h = (await _store.ListAsync(Co, default)).Single(); await svc.SetSharedAsync(Owner, Co, id, h.Revision, true, default);
        var r = await new MasterReportExportService(svc, _exporter).ExportAsync(Other, Co, id, null, null, "csv", "en", null, default);
        Assert.Equal(ConfigStatus.Forbidden, r.Status); Assert.Empty(_exporter.Requests); Assert.Equal(Other, _producer.Calls[^1].User);
        Assert.Equal(ConfigStatus.Forbidden, (await exp.ExportAsync(Guid.NewGuid(), Co, id, null, null, "csv", "en", null, default)).Status);   // no run permission at all
        Assert.Single(_producer.Calls);   // the second refusal never reached the producer
    }

    [Fact] public async Task The_design_runs_exactly_once_with_the_callers_overrides_never_twice_and_never_widened()
    {
        var (exp, id) = await Setup();
        var overrides = new Dictionary<string, string> { ["to"] = "2026-06-30" };
        await Read((await exp.ExportAsync(Owner, Co, id, null, overrides, "csv", "en", null, default)).Value!);
        Assert.Single(_producer.Calls); Assert.Equal("2026-06-30", _producer.Calls[0].Filters["to"]);
        var bad = await exp.ExportAsync(Owner, Co, id, null, new Dictionary<string, string> { ["secretFilter"] = "x" }, "csv", "en", null, default);
        Assert.Equal(ConfigStatus.Invalid, bad.Status); Assert.Single(_producer.Calls);   // refused before the producer
    }

    [Fact] public async Task Row_limit_refuses_and_never_truncates()
    {
        _producer.Rows = 3; var (exp, id) = await Setup(max: 2);
        var r = await exp.ExportAsync(Owner, Co, id, null, null, "csv", "en", null, default);
        Assert.Equal(ConfigStatus.Conflict, r.Status); Assert.Equal(MasterReportExportService.TooManyRows, r.Code);
        Assert.Empty(_exporter.Requests); Assert.Equal(1, _producer.Disposed);
    }

    [Fact] public async Task Subtotal_label_is_resolved_per_language_in_the_grid_and_pdf_has_no_neutralised_grid()
    {
        var (exp, id) = await Setup(subtotal: true);
        await using (var en = (await exp.PrepareAsync(Owner, Co, id, null, null, "xlsx", "en", default)).Value!)
        {
            var total = en.Grid!.Rows.Single(r => r.Kind == ReportRowKind.Total);
            Assert.Contains(total.Cells, c => c is { Kind: ExportCellKind.Text, Text: "Total" });
            Assert.Contains(total.Cells, c => c.Kind == ExportCellKind.Decimal && c.Number == 600.2468m);
            Assert.Equal(["number", "description", "currency", "credit"], en.Grid.Columns.Select(c => c.Key));
            Assert.Contains(en.Grid.Rows[0].Cells, c => c.Kind == ExportCellKind.Text && c.Text == "'=cmd|' /C calc'!A0");   // spreadsheet grid neutralised
        }
        await using (var ar = (await exp.PrepareAsync(Owner, Co, id, null, null, "xlsx", "ar", default)).Value!)
            Assert.Contains(ar.Grid!.Rows.Single(r => r.Kind == ReportRowKind.Total).Cells, c => c is { Kind: ExportCellKind.Text, Text: "الإجمالي" });
        await using var pdf = (await exp.PrepareAsync(Owner, Co, id, null, null, "pdf", "en", default)).Value!;
        Assert.Null(pdf.Grid);   // the neutralisation is spreadsheet-only: PDF has no grid and its document text is the raw value
        Assert.Contains(pdf.Run.Result.Rows, r => r.Cells.Contains("=cmd|' /C calc'!A0"));
    }

    [Fact] public async Task Unsupported_format_or_language_is_refused_before_the_design_runs()
    {
        var (exp, id) = await Setup();
        Assert.Equal(MasterReportExportService.UnsupportedFormat, (await exp.PrepareAsync(Owner, Co, id, null, null, "docx", "en", default)).Fields![0].Code);
        Assert.Equal(MasterReportExportService.UnsupportedLanguage, (await exp.PrepareAsync(Owner, Co, id, null, null, "csv", "fr", default)).Fields![0].Code);
        Assert.Equal(ConfigStatus.Invalid, (await exp.PrepareAsync(Owner, Co, id, null, null, null, "en", default)).Status);
        Assert.Empty(_producer.Calls);
    }
}
