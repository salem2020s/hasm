using System.IO.Compression;
using System.Text;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Reporting;
using Hasm.Infrastructure.Reporting.Designer;

namespace Hasm.Infrastructure.Tests.Reporting;

/// <summary>N2-T4: read-only export of a design run over the EXISTING producers and renderers: nothing is written to the design store, the running user is the producer's user, formula injection is neutralised by the renderers, the source is disposed.</summary>
public class ReportDesignExportTests
{
    private static readonly Guid Co = Guid.NewGuid(), Owner = Guid.NewGuid(), Other = Guid.NewGuid();
    private const string Gl = ReportDefinitions.GeneralLedger;

    private sealed class Access : IDesignerAccess
    {
        public readonly HashSet<(Guid, string)> Held = [];
        public Task<bool> HoldsAsync(Guid userId, Guid companyId, string code, CancellationToken ct) => Task.FromResult(companyId == Co && Held.Contains((userId, code)));
    }

    private sealed class Audit : IReportDesignAudit
    {
        public int Count;
        public Task AppendAsync(Guid companyId, Guid userId, DesignAuditKind kind, Guid designId, int version, CancellationToken ct) { Count++; return Task.CompletedTask; }
    }

    private sealed class Producer : IReportProducer
    {
        public readonly HashSet<Guid> Allowed = [];
        public readonly List<Guid> Users = [];
        public int Disposed;
        public string DefinitionId => Gl;
        public Task<ConfigResult<ReportDocument>> ProduceAsync(Guid userId, Guid companyId, DesignFilterValues f, CancellationToken ct)
        {
            Users.Add(userId);
            if (!Allowed.Contains(userId)) return Task.FromResult(ConfigResult<ReportDocument>.Fail(ConfigStatus.Forbidden, "forbidden"));
            var rows = new List<ReportRow>
            {
                new(ReportRowKind.Detail, 0, [new DateOnly(2026, 1, 5), "1", "JV", "sales", null, "USD", 0m, 300m, 1m, 0m, 300m, -300m]),
                new(ReportRowKind.Detail, 0, [new DateOnly(2026, 1, 6), "2", "JV", "=cmd|' /C calc'!A0", null, "USD", 100m, 0m, 1m, 100m, 0m, 100m]),
            };
            return Task.FromResult(ConfigResult<ReportDocument>.Ok(new ReportDocument
            {
                ReportId = Gl, TitleAr = "أساس", TitleEn = "Base", Columns = ReportDefinitions.GeneralLedgerColumns, RowCount = rows.Count, FiltersSummary = "f",
                Rows = _ => ToAsync(rows), OnDispose = () => { Disposed++; return ValueTask.CompletedTask; },
            }));
        }
        private static async IAsyncEnumerable<ReportRow> ToAsync(IReadOnlyList<ReportRow> r) { foreach (var x in r) yield return x; await Task.CompletedTask; }
    }

    private readonly Access _access = new(); private readonly Audit _audit = new(); private readonly InMemoryReportDesignStore _store = new(); private readonly Producer _producer = new();
    private readonly ReportDesignService _svc;

    public ReportDesignExportTests()
    {
        _svc = new ReportDesignService(_store, _access, new ReportProducerRegistry([_producer]), _audit, TimeProvider.System);
        foreach (var c in new[] { ReportDesignerPermissions.Design, ReportDesignerPermissions.Run, ReportDesignerPermissions.Share }) _access.Held.Add((Owner, c));
        _access.Held.Add((Other, ReportDesignerPermissions.Run)); _producer.Allowed.Add(Owner);
    }

    private static string BodyJson() =>
        $"{{\"schemaVersion\":1,\"baseDefinitionId\":\"{Gl}\",\"nameAr\":\"تصميمي\",\"nameEn\":\"Mine\",\"filters\":{{\"accountId\":\"{Guid.NewGuid()}\",\"from\":\"2026-01-01\",\"to\":\"2026-12-31\"}},\"columns\":[{{\"key\":\"number\"}},{{\"key\":\"description\"}},{{\"key\":\"currency\"}},{{\"key\":\"debit\"}}]}}";

    private async Task<ReportDesignHeader> Saved() { var s = await _svc.SaveAsync(Owner, Co, BodyJson(), default); Assert.True(s.IsOk, s.Code); return s.Value.Header; }

    private static async Task<(string Csv, int Columns)> Csv(ReportDocument doc)
    {
        using var ms = new MemoryStream(); var cols = Enumerable.Range(0, doc.Columns.Count).ToList();
        await new CsvReportRenderer().RenderAsync(doc, cols, ms, default); return (Encoding.UTF8.GetString(ms.ToArray()), cols.Count);
    }

    [Fact] public async Task Csv_export_carries_the_design_columns_and_neutralises_formula_injection()
    {
        var h = await Saved(); var run = await _svc.RunAsync(Owner, Co, h.Id, null, null, default); Assert.True(run.IsOk, run.Code);
        await using var doc = ReportDesignExport.ToDocument(run.Value!);
        var (csv, n) = await Csv(doc);
        var lines = csv.TrimStart('﻿').Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(1 + 2, lines.Length); Assert.Equal(4, n);
        Assert.Contains("sales", lines[1]);
        Assert.DoesNotContain(lines, l => l.Contains(",=cmd") || l.StartsWith("=cmd"));   // never a live formula
        Assert.Contains("'=cmd", lines[2]);
        Assert.StartsWith("design:" + Gl, doc.ReportId);
    }

    [Fact] public async Task Xlsx_export_has_no_formula_cell_and_a_neutralised_text_cell()
    {
        var h = await Saved(); var run = await _svc.RunAsync(Owner, Co, h.Id, null, null, default);
        await using var doc = ReportDesignExport.ToDocument(run.Value!);
        using var ms = new MemoryStream(); await new XlsxReportRenderer().RenderAsync(doc, Enumerable.Range(0, doc.Columns.Count).ToList(), ms, default);
        ms.Position = 0; using var zip = new ZipArchive(ms, ZipArchiveMode.Read);
        var sheet = new StreamReader(zip.GetEntry("xl/worksheets/sheet1.xml")!.Open()).ReadToEnd();
        Assert.DoesNotContain("<f>", sheet); Assert.DoesNotContain("<f ", sheet);
        Assert.DoesNotContain(">=cmd", sheet); Assert.Contains("cmd", sheet);
    }

    [Fact] public async Task Export_writes_nothing_to_the_design_store_or_audit_and_the_producer_sees_the_running_user()
    {
        var h = await Saved(); var shared = (await _svc.SetSharedAsync(Owner, Co, h.Id, h.Revision, true, default)).Value!;
        var auditBefore = _audit.Count; var versionsBefore = (await _store.ListVersionsAsync(Co, h.Id, default)).Count;
        _producer.Allowed.Add(Other);
        var run = await _svc.RunAsync(Other, Co, h.Id, null, null, default); Assert.True(run.IsOk, run.Code);
        await using (var doc = ReportDesignExport.ToDocument(run.Value!)) await Csv(doc);
        Assert.Equal(shared, await _store.GetAsync(Co, h.Id, default));
        Assert.Equal(versionsBefore, (await _store.ListVersionsAsync(Co, h.Id, default)).Count); Assert.Equal(auditBefore, _audit.Count);
        Assert.Equal(Other, _producer.Users[^1]);   // never the owner
    }

    [Fact] public async Task A_producer_refusal_yields_no_document_and_a_hidden_design_is_not_found()
    {
        var h = await Saved();
        Assert.Equal("design_not_found", (await _svc.RunAsync(Other, Co, h.Id, null, null, default)).Code);   // private to its owner
        await _svc.SetSharedAsync(Owner, Co, h.Id, h.Revision, true, default);
        var refused = await _svc.RunAsync(Other, Co, h.Id, null, null, default);   // sees the design, but the base producer refuses him
        Assert.Equal(ConfigStatus.Forbidden, refused.Status); Assert.Null(refused.Value);
    }

    [Fact] public async Task Run_without_the_run_permission_and_a_disabled_design_export_nothing()
    {
        var h = await Saved();
        Assert.Equal(ConfigStatus.Forbidden, (await _svc.RunAsync(Guid.NewGuid(), Co, h.Id, null, null, default)).Status);
        await _svc.SetDisabledAsync(Owner, Co, h.Id, h.Revision, true, default);
        Assert.Equal("design_disabled", (await _svc.RunAsync(Owner, Co, h.Id, null, null, default)).Code);
        Assert.Empty(_producer.Users);   // the producer is never reached
    }

    [Fact] public async Task Disposing_the_export_document_disposes_the_base_document_once()
    {
        var h = await Saved(); var run = await _svc.RunAsync(Owner, Co, h.Id, null, null, default);
        var doc = ReportDesignExport.ToDocument(run.Value!);
        await Csv(doc); Assert.Equal(0, _producer.Disposed);
        await doc.DisposeAsync(); Assert.Equal(1, _producer.Disposed);
    }

    [Fact] public async Task A_tampered_stored_body_is_refused_before_any_export()
    {
        var h = await Saved(); _store.TamperBody(h.Id, 1, "{\"schemaVersion\":1}", keepHash: true);
        Assert.Equal("design_corrupt", (await _svc.RunAsync(Owner, Co, h.Id, null, null, default)).Code); Assert.Empty(_producer.Users);
    }

    [Fact] public async Task A_design_over_a_definition_without_an_adapter_cannot_be_saved_so_cannot_be_exported()
    {
        var body = BodyJson().Replace(Gl, "trial-balance").Replace("\"filters\":{", "\"x\":0,\"filters\":{").Replace("\"x\":0,", "");
        var r = await _svc.SaveAsync(Owner, Co, body, default);
        Assert.False(r.IsOk); Assert.Empty(await _store.ListAsync(Co, default));
    }
}
