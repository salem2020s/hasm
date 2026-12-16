using System.Text;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Reporting;
using Hasm.Infrastructure.Reporting.Designer;
using UglyToad.PdfPig;
using Audit_ = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BusinessAudit;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// M2-RPT-05 LOCAL EVIDENCE (real PostgreSQL, migration 0077 installed in disposable company databases): the REAL SqlReportDesignStore through the real per-company runtime role, the real ReportDesignService,
/// MasterReportExportService, ReportExportService (audit through the real company transaction) and the real CSV/XLSX/PDF renderers. The base-report PRODUCER is a LABELLED TEST PRODUCER with a read counter (not a real ledger
/// producer: see NEEDS N-24); it is never counted as a real producer. Designer audit rows are not asserted (event ids 1114..1117 are unallocated, N-14); the EXPORT audit rows are real.
/// </summary>
public class Master2ReportDesignerAuthorizationPgTests : ChainPgTestBase
{
    private CompanyAuditedTransactions Tx => new(Resolver, Audit, Clock);
    private Task<long> Events(short type) => Sql<long>($"SELECT count(*) FROM {Audit_.Table} WHERE {Audit_.EventType} = {type}");
    private static readonly Guid Owner = Guid.NewGuid(), Other = Guid.NewGuid();
    private const string Gl = ReportDefinitions.GeneralLedger;

    private sealed class Access : IDesignerAccess
    {
        public Task<bool> HoldsAsync(Guid u, Guid c, string code, CancellationToken ct) => Task.FromResult(u == Owner || (u == Other && code == ReportDesignerPermissions.Run));
    }

    private sealed class NoDesignAudit : IReportDesignAudit { public Task AppendAsync(Guid c, Guid u, DesignAuditKind k, Guid d, int v, CancellationToken ct) => Task.CompletedTask; }

    /// <summary>LABELLED TEST PRODUCER: counts reads, returns a fixed document (typed amounts, Arabic text, a formula-injection cell).</summary>
    private sealed class CountingProducer : IReportProducer
    {
        public int Reads;
        public string DefinitionId => Gl;
        public Task<ConfigResult<ReportDocument>> ProduceAsync(Guid u, Guid c, DesignFilterValues f, CancellationToken ct)
        {
            Interlocked.Increment(ref Reads);
            var rows = Enumerable.Range(0, 2).Select(i => new ReportRow(ReportRowKind.Detail, 0, [new DateOnly(2026, 1, 5), (i + 1).ToString(), "JV", i == 0 ? "=cmd|' /C calc'!A0" : "مبيعات", null, "USD", 0.1m + i, 300.1234m, 1m, 0m, 300m, -300m])).ToList();
            return Task.FromResult(ConfigResult<ReportDocument>.Ok(new ReportDocument
            {
                ReportId = Gl, TitleAr = "أساس", TitleEn = "Base", Columns = ReportDefinitions.GeneralLedgerColumns, RowCount = rows.Count, FiltersSummary = "f",
                Rows = _ => ToAsync(rows),
            }));
        }
        private static async IAsyncEnumerable<ReportRow> ToAsync(IReadOnlyList<ReportRow> r) { foreach (var x in r) yield return x; await Task.CompletedTask; }
    }

    private static string Body() =>
        $"{{\"schemaVersion\":1,\"baseDefinitionId\":\"{Gl}\",\"nameAr\":\"تصميمي\",\"nameEn\":\"Mine\",\"filters\":{{\"accountId\":\"{Guid.Parse("33333333-3333-3333-3333-333333333333")}\",\"from\":\"2026-01-01\",\"to\":\"2026-12-31\"}},\"columns\":[{{\"key\":\"number\"}},{{\"key\":\"description\"}},{{\"key\":\"currency\"}},{{\"key\":\"credit\"}}]}}";

    private async Task<(ReportDesignService Svc, MasterReportExportService Export, CountingProducer Producer, Guid Id)> Setup()
    {
        await PrepareInventory();
        await using (await AsRuntime()) { }   // grants the company's runtime role and stores its credential
        var producer = new CountingProducer();
        var svc = new ReportDesignService(new SqlReportDesignStore(RealResolver()), new Access(), new ReportProducerRegistry([producer]), new NoDesignAudit(), TimeProvider.System);
        var export = new ReportExportService(Tx, new ReportOptions(), [new CsvReportRenderer(), new XlsxReportRenderer(), new PdfReportRenderer()]);
        var h = (await svc.SaveAsync(Owner, Company.Id, Body(), default)).Value.Header;
        return (svc, new MasterReportExportService(svc, new ReportExportServiceExporter(export)), producer, h.Id);
    }

    [PostgresRoleFact]
    public async Task A01_a_private_design_is_hidden_from_another_user_before_any_producer_read_and_sharing_opens_it()
    {
        var (svc, exp, p, id) = await Setup();
        var hidden = await exp.ExportAsync(Other, Company.Id, id, null, null, "csv", "en", null, default);
        Assert.Equal(ConfigStatus.NotFound, hidden.Status);
        Assert.Equal(0, p.Reads);
        var h = (await svc.ListAsync(Owner, Company.Id, default)).Value!.Single();
        Assert.True((await svc.SetSharedAsync(Owner, Company.Id, id, h.Revision, true, default)).IsOk);
        await using var file = (await exp.ExportAsync(Other, Company.Id, id, null, null, "csv", "en", null, default)).Value!;
        Assert.Equal(1, p.Reads);
    }

    [PostgresRoleFact]
    public async Task A02_a_user_without_the_run_permission_is_refused_before_any_producer_read()
    {
        var (_, exp, p, id) = await Setup();
        var r = await exp.ExportAsync(Guid.NewGuid(), Company.Id, id, null, null, "csv", "en", null, default);
        Assert.Equal(ConfigStatus.Forbidden, r.Status);
        Assert.Equal(0, p.Reads);
        Assert.Equal(0L, await Events(ReportAuditEvents.Exported));
    }

    [PostgresRoleFact]
    public async Task A03_a_disabled_design_is_refused_before_any_producer_read()
    {
        var (svc, exp, p, id) = await Setup();
        var h = (await svc.ListAsync(Owner, Company.Id, default)).Value!.Single();
        Assert.True((await svc.SetDisabledAsync(Owner, Company.Id, id, h.Revision, true, default)).IsOk);
        var r = await exp.ExportAsync(Owner, Company.Id, id, null, null, "csv", "en", null, default);
        Assert.Equal((ConfigStatus.Conflict, "design_disabled"), (r.Status, r.Code));
        Assert.Equal(0, p.Reads);
        Assert.Equal(0L, await Events(ReportAuditEvents.Exported));
    }

    [PostgresRoleFact]
    public async Task A04_another_company_never_sees_the_design_and_its_export_refuses_before_any_producer_read()
    {
        var (_, _, p, id) = await Setup();
        var b = await ReadyCompany();
        await new CompanyRuntimeProvisioner(Configured(useRoleAdmin: true), Registry).GrantAsync(b.Id);
        var pb = new CountingProducer();
        var svcB = new ReportDesignService(new SqlReportDesignStore(RealResolver()), new Access(), new ReportProducerRegistry([pb]), new NoDesignAudit(), TimeProvider.System);
        var expB = new MasterReportExportService(svcB, new ReportExportServiceExporter(new ReportExportService(Tx, new ReportOptions(), [new CsvReportRenderer()])));
        var r = await expB.ExportAsync(Owner, b.Id, id, null, null, "csv", "en", null, default);
        Assert.Equal(ConfigStatus.NotFound, r.Status);
        Assert.Equal(0, pb.Reads);
        Assert.Equal(0, p.Reads);
        Assert.Empty((await svcB.ListAsync(Owner, b.Id, default)).Value!);
        Assert.Equal(1, (await svcB.SaveAsync(Owner, b.Id, Body(), default)).Value.Header.CurrentVersion);
        Assert.Single((await svcB.ListAsync(Owner, b.Id, default)).Value!);
        Assert.NotEqual(id, (await svcB.ListAsync(Owner, b.Id, default)).Value!.Single().Id);
        Assert.Equal(0L, await Events(ReportAuditEvents.Exported));
    }

    [PostgresRoleFact]
    public async Task A05_csv_bytes_come_from_the_single_authorized_run_with_exact_decimals_bilingual_labels_and_neutralised_cells()
    {
        var (_, exp, p, id) = await Setup();
        await using var en = (await exp.ExportAsync(Owner, Company.Id, id, null, null, "csv", "en", null, default)).Value!;
        var textEn = await new StreamReader(en.Content, Encoding.UTF8).ReadToEndAsync();
        Assert.Contains("Credit", textEn); Assert.Contains("300.1234", textEn); Assert.Contains("'=cmd", textEn); Assert.DoesNotContain(",=cmd", textEn);
        Assert.Equal(1, p.Reads);
        await using var ar = (await exp.ExportAsync(Owner, Company.Id, id, null, null, "csv", "ar", null, default)).Value!;
        var textAr = await new StreamReader(ar.Content, Encoding.UTF8).ReadToEndAsync();
        Assert.Contains("دائن", textAr); Assert.Contains("مبيعات", textAr);
        Assert.Equal(2, p.Reads);   // one run per export, never two
        Assert.Equal(2L, await Events(ReportAuditEvents.Exported));
    }

    [PostgresRoleFact]
    public async Task A06_xlsx_carries_typed_amounts_and_neutralised_text_from_one_run()
    {
        var (_, exp, p, id) = await Setup();
        await using var file = (await exp.ExportAsync(Owner, Company.Id, id, null, null, "xlsx", "en", null, default)).Value!;
        var rows = ExcelExportTests.ReadRows(file.Content);
        Assert.Equal(1, p.Reads);
        Assert.Contains(rows, r => r.Contains("300.1234"));
        Assert.Contains(rows, r => r.Any(c => c.StartsWith("'=cmd")));
        Assert.DoesNotContain(rows, r => r.Any(c => c.StartsWith("=cmd")));
        Assert.Equal(1L, await Events(ReportAuditEvents.Exported));
    }

    [PostgresRoleFact]
    public async Task A07_pdf_is_produced_from_one_run_in_both_languages_and_audited()
    {
        var (_, exp, p, id) = await Setup();
        foreach (var lang in new[] { "en", "ar" })
        {
            await using var file = (await exp.ExportAsync(Owner, Company.Id, id, null, null, "pdf", lang, null, default)).Value!;
            var ms = new MemoryStream(); await file.Content.CopyToAsync(ms);
            using var pdf = PdfDocument.Open(ms.ToArray());
            var text = string.Join(" ", Enumerable.Range(1, pdf.NumberOfPages).Select(n => pdf.GetPage(n).Text));
            Assert.Contains("300.1234", text.Replace(",", ""));
        }
        Assert.Equal(2, p.Reads);
        Assert.Equal(2L, await Events(ReportAuditEvents.Exported));
    }

    [PostgresRoleFact]
    public async Task A08_an_unsupported_format_or_filter_override_is_refused_before_any_producer_read()
    {
        var (_, exp, p, id) = await Setup();
        Assert.Equal(MasterReportExportService.UnsupportedFormat, (await exp.ExportAsync(Owner, Company.Id, id, null, null, "docx", "en", null, default)).Fields![0].Code);
        var bad = await exp.ExportAsync(Owner, Company.Id, id, null, new Dictionary<string, string> { ["secretFilter"] = "x" }, "csv", "en", null, default);
        Assert.Equal(ConfigStatus.Invalid, bad.Status);
        Assert.Equal(0, p.Reads);
        Assert.Equal(0L, await Events(ReportAuditEvents.Exported));
    }
}
