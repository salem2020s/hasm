using System.Text;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Reporting;
using Hasm.Infrastructure.Reporting.Designer;
using Audit_ = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BusinessAudit;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// M2-QA-07 LOCAL EVIDENCE (real PostgreSQL, 0077 designer through the per-company runtime role, the real export service and renderers, REAL audit rows): a design whose name carries a secret-like token, exported from a LABELLED TEST PRODUCER (N-24) whose cells are formula-injection payloads
/// (leading =, +, -, @, tab) and a bearer-token-looking text. Asserted: no produced CSV or XLSX cell keeps a raw formula start for those payloads (they are neutralised with a leading apostrophe); the artifacts (CSV, XLSX, PDF bytes) never contain the real runtime role password of the company (read from the credential store, never printed);
/// and the audit rows that really exist after the exports (BusinessAudit rows of the export event, whole rows as text, not source strings) contain neither the cell payloads, nor the secret-like design name, nor that password.
/// </summary>
public class Master2ArtifactRedactionInvariantTests : ChainPgTestBase
{
    private CompanyAuditedTransactions Tx => new(Resolver, Audit, Clock);
    private static readonly Guid Owner = Guid.NewGuid();
    private const string Gl = ReportDefinitions.GeneralLedger;
    private const string SecretName = "password=hunter2-SECRET-NAME";
    private static readonly string[] Payloads = ["=cmd|' /C calc'!A0", "+1+1", "-2+3", "@SUM(A1:A9)", "\t=1+1", "Bearer sk-live-TOKEN123"];

    private sealed class Access : IDesignerAccess { public Task<bool> HoldsAsync(Guid u, Guid c, string code, CancellationToken ct) => Task.FromResult(u == Owner); }
    private sealed class NoDesignAudit : IReportDesignAudit { public Task AppendAsync(Guid c, Guid u, DesignAuditKind k, Guid d, int v, CancellationToken ct) => Task.CompletedTask; }

    /// <summary>LABELLED TEST PRODUCER: fixed rows whose description cells are the malicious payloads.</summary>
    private sealed class Producer : IReportProducer
    {
        public string DefinitionId => Gl;
        public Task<ConfigResult<ReportDocument>> ProduceAsync(Guid u, Guid c, DesignFilterValues f, CancellationToken ct)
        {
            var rows = Payloads.Select((p, i) => new ReportRow(ReportRowKind.Detail, 0, [new DateOnly(2026, 1, 5), (i + 1).ToString(), "JV", p, null, "USD", 1m, 10.5m, 1m, 0m, 10m, -10m])).ToList();
            return Task.FromResult(ConfigResult<ReportDocument>.Ok(new ReportDocument
            {
                ReportId = Gl, TitleAr = "أساس", TitleEn = "Base", Columns = ReportDefinitions.GeneralLedgerColumns, RowCount = rows.Count, FiltersSummary = "f", Rows = _ => ToAsync(rows),
            }));
        }
        private static async IAsyncEnumerable<ReportRow> ToAsync(IReadOnlyList<ReportRow> r) { foreach (var x in r) yield return x; await Task.CompletedTask; }
    }

    private static string Body() =>
        $"{{\"schemaVersion\":1,\"baseDefinitionId\":\"{Gl}\",\"nameAr\":\"تصميمي\",\"nameEn\":\"{SecretName}\",\"filters\":{{\"accountId\":\"{Guid.Parse("33333333-3333-3333-3333-333333333333")}\",\"from\":\"2026-01-01\",\"to\":\"2026-12-31\"}},\"columns\":[{{\"key\":\"number\"}},{{\"key\":\"description\"}},{{\"key\":\"currency\"}},{{\"key\":\"credit\"}}]}}";

    private async Task<(MasterReportExportService Export, Guid Id, string Password)> Setup()
    {
        await PrepareInventory();
        await using (await AsRuntime()) { }
        var password = (await new FileCompanyCredentialStore(CredentialDirectory).GetAsync(Company.Id))!.Password;
        var svc = new ReportDesignService(new SqlReportDesignStore(RealResolver()), new Access(), new ReportProducerRegistry([new Producer()]), new NoDesignAudit(), TimeProvider.System);
        var export = new ReportExportService(Tx, new ReportOptions(), [new CsvReportRenderer(), new XlsxReportRenderer(), new PdfReportRenderer()]);
        var id = (await svc.SaveAsync(Owner, Company.Id, Body(), default)).Value.Header.Id;
        return (new MasterReportExportService(svc, new ReportExportServiceExporter(export)), id, password);
    }

    private async Task<byte[]> Bytes(MasterReportExportService exp, Guid id, string format)
    {
        await using var file = (await exp.ExportAsync(Owner, Company.Id, id, null, null, format, "en", null, default)).Value!;
        var ms = new MemoryStream(); await file.Content.CopyToAsync(ms);
        return ms.ToArray();
    }

    [PostgresRoleFact]
    public async Task X01_csv_and_xlsx_cells_with_formula_payloads_are_neutralised_and_no_artifact_holds_the_runtime_password()
    {
        var (exp, id, password) = await Setup();
        var csvBytes = await Bytes(exp, id, "csv");
        var csv = Encoding.UTF8.GetString(csvBytes);
        foreach (var p in new[] { "=cmd", "+1+1", "-2+3", "@SUM" })
        {
            Assert.Contains("'" + p, csv);                                   // neutralised with a leading apostrophe
            Assert.DoesNotContain("," + p, csv);                             // never a raw formula start after a separator
        }
        Assert.DoesNotContain("\n" + "=cmd", csv);

        var xlsxBytes = await Bytes(exp, id, "xlsx");
        var rows = ExcelExportTests.ReadRows(new MemoryStream(xlsxBytes));
        foreach (var p in new[] { "=cmd", "+1+1", "-2+3", "@SUM" })
        {
            Assert.Contains(rows, r => r.Any(c => c.StartsWith("'" + p)));
            Assert.DoesNotContain(rows, r => r.Any(c => c.StartsWith(p)));
        }
        var pdfBytes = await Bytes(exp, id, "pdf");
        foreach (var b in new[] { csvBytes, xlsxBytes, pdfBytes })
            Assert.False(Contains(b, Encoding.UTF8.GetBytes(password)), "an artifact contains the runtime role password");
    }

    [PostgresRoleFact]
    public async Task X02_the_audit_rows_that_exist_after_exports_contain_no_cell_payload_no_secret_like_design_name_and_no_password()
    {
        var (exp, id, password) = await Setup();
        foreach (var f in new[] { "csv", "xlsx", "pdf" }) _ = await Bytes(exp, id, f);
        Assert.Equal(3L, await Sql<long>($"SELECT count(*) FROM {Audit_.Table} WHERE {Audit_.EventType} = {ReportAuditEvents.Exported}"));
        var text = await Sql<string>($"SELECT coalesce(string_agg(a::text, '|'), '') FROM {Audit_.Table} a");   // WHOLE rows of every audit event, not only the export ones
        foreach (var forbidden in new[] { "=cmd", "+1+1", "-2+3", "@SUM", "TOKEN123", "sk-live", "hunter2", SecretName, password })
            Assert.DoesNotContain(forbidden, text);
    }

    private static bool Contains(byte[] haystack, byte[] needle)
    {
        if (needle.Length == 0) return false;
        return haystack.AsSpan().IndexOf(needle) >= 0;
    }
}
