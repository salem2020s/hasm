using System.Net;
using Hasm.Api.Company;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.DataMigration;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;

namespace Hasm.Database.IntegrationTests;

/// <summary>Pure tests (no database) of the template list body, the exact code match, the format parser and the file name.</summary>
public class MigrationTemplateEndpointBodyTests
{
    [Fact]
    public void The_list_names_the_four_v1_templates_with_columns_in_catalog_order_and_bilingual_help_for_every_column()
    {
        var json = System.Text.Json.JsonSerializer.SerializeToElement(MigrationTemplateEndpoints.ListBody());
        var templates = json.GetProperty("templates").EnumerateArray().ToArray();
        Assert.Equal(["opening_trial_balance", "opening_receivables", "opening_payables", "opening_stock"], templates.Select(t => t.GetProperty("code").GetString()));
        Assert.Equal(MigrationTemplates.All.Count, templates.Length);
        for (var i = 0; i < templates.Length; i++)
        {
            var t = MigrationTemplates.All[i];
            Assert.Equal(1, templates[i].GetProperty("version").GetInt32());
            Assert.Equal(t.Code, templates[i].GetProperty("kind").GetString());
            Assert.Equal(["csv", "xlsx"], templates[i].GetProperty("formats").EnumerateArray().Select(f => f.GetString()));
            var cols = templates[i].GetProperty("columns").EnumerateArray().ToArray();
            Assert.Equal(t.Columns.Select(c => c.Name), cols.Select(c => c.GetProperty("name").GetString()));
            Assert.Equal(t.Columns.Select(c => c.Required), cols.Select(c => c.GetProperty("required").GetBoolean()));
            Assert.Equal(t.Columns.Select(c => c.Type.ToString().ToLowerInvariant()), cols.Select(c => c.GetProperty("type").GetString()));
            Assert.All(cols, c => { Assert.False(string.IsNullOrWhiteSpace(c.GetProperty("help").GetProperty("en").GetString())); Assert.False(string.IsNullOrWhiteSpace(c.GetProperty("help").GetProperty("ar").GetString())); });
        }
    }

    [Theory]
    [InlineData("opening_trial_balance")] [InlineData("opening_receivables")] [InlineData("opening_payables")] [InlineData("opening_stock")]
    public void An_exact_code_finds_its_template_and_the_file_name_is_fixed_ascii(string code)
    {
        var t = MigrationTemplateEndpoints.FindTemplate(code)!;
        Assert.Equal(code, t.Code);
        foreach (var f in new[] { "csv", "xlsx" })
        {
            var name = MigrationTemplateEndpoints.FileName(t, f);
            Assert.Equal($"{code}-v1.{f}", name);
            Assert.Matches("^[a-z_0-9]+-v[0-9]+\\.(csv|xlsx)$", name);
        }
    }

    [Theory]
    [InlineData("OPENING_STOCK")] [InlineData("Opening_Stock")] [InlineData("opening_stock ")] [InlineData(" opening_stock")] [InlineData("")] [InlineData("..")] [InlineData("../opening_stock")]
    [InlineData("..%2fopening_stock")] [InlineData("opening_stock\r\nSet-Cookie: x=1")] [InlineData("opening_stock\0")] [InlineData("opening_stock-v1")] [InlineData("opening_stock.csv")] [InlineData("opening_stock;")]
    [InlineData("opening_stock%00")] [InlineData("opening-stock")] [InlineData("المخزون")]
    public void A_hostile_or_variant_code_finds_nothing(string code) => Assert.Null(MigrationTemplateEndpoints.FindTemplate(code));

    [Fact]
    public void A_very_long_code_finds_nothing_and_null_finds_nothing()
    {
        Assert.Null(MigrationTemplateEndpoints.FindTemplate(new string('a', 100_000)));
        Assert.Null(MigrationTemplateEndpoints.FindTemplate(null));
    }

    private static (string? Format, string? Bad) Parse(params (string Key, string[] Values)[] q) =>
        MigrationTemplateEndpoints.ParseDownloadQuery(new QueryCollection(q.ToDictionary(x => x.Key, x => new StringValues(x.Values))));

    [Fact]
    public void The_format_is_csv_by_default_exactly_csv_or_xlsx_and_everything_else_is_refused_not_coerced()
    {
        Assert.Equal(("csv", (string?)null), Parse());
        Assert.Equal(("csv", (string?)null), Parse(("format", ["csv"])));
        Assert.Equal(("xlsx", (string?)null), Parse(("format", ["xlsx"])));
        foreach (var bad in new[] { "", "CSV", "Xlsx", "XLSX", " csv", "csv ", "xls", "pdf", "json", "csv\r\n", "../csv", "csv;xlsx", "xlsx\0", "true", new string('c', 10_000) })
            Assert.Equal(("format", true), (Parse(("format", [bad])).Bad, true));
        Assert.Equal("format", Parse(("format", ["csv", "xlsx"])).Bad);          // repeated key
        Assert.Equal("format", Parse(("format", ["csv", "csv"])).Bad);
        Assert.Equal("query", Parse(("Format", ["csv"])).Bad);                   // case variant of the key is another key
        Assert.Equal("query", Parse(("filename", ["x"])).Bad);                   // a file name can never be requested
        Assert.Equal("query", Parse(("format", ["csv"]), ("x", ["1"])).Bad);
    }
}

/// <summary>Plain (no database) route tests: anonymous or forged callers are refused before anything else, a wrong method is 405.</summary>
public class MigrationTemplateRoutesNoDatabaseTests : IDisposable
{
    private readonly Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> factory = Lw13NoDb.Factory(_ => { }, app => app.MapMigrationTemplateEndpoints());
    public void Dispose() => factory.Dispose();

    [Theory]
    [InlineData("")] [InlineData("/opening_stock")] [InlineData("/opening_stock?format=xlsx")] [InlineData("/nope")] [InlineData("/..%2f..%2fetc")]
    public async Task Anonymous_and_forged_callers_get_401_and_nothing_else(string suffix)
    {
        var c = Lw13NoDb.Client(factory);
        var a = await c.SendAsync(Lw13NoDb.Request(HttpMethod.Get, MigrationTemplateEndpoints.Root + suffix));
        Assert.Equal(HttpStatusCode.Unauthorized, a.StatusCode);
        var f = await c.SendAsync(Lw13NoDb.Request(HttpMethod.Get, MigrationTemplateEndpoints.Root + suffix, cookie: "forged"));
        Assert.Equal(HttpStatusCode.Unauthorized, f.StatusCode);
    }

    [Theory]
    [InlineData("POST", "")] [InlineData("PUT", "/opening_stock")] [InlineData("DELETE", "/opening_stock")] [InlineData("POST", "/opening_stock")]
    public async Task A_wrong_method_is_405(string method, string suffix)
    {
        var r = await Lw13NoDb.Client(factory).SendAsync(Lw13NoDb.Request(new HttpMethod(method), MigrationTemplateEndpoints.Root + suffix, "{}"));
        Assert.Equal(HttpStatusCode.MethodNotAllowed, r.StatusCode);
    }
}

/// <summary>
/// The template download over real HTTP and PostgreSQL. Cross-company isolation is NOT APPLICABLE: the templates are static and global, no company data is read; the only company-bound decision is the permission, which is
/// judged on the session company (tested below for a member holding nothing).
/// </summary>
public class MigrationTemplateEndpointTests : Lw13HttpTestBase
{
    private const string Url = MigrationTemplateEndpoints.Root;
    private static readonly string[] Upload = [PermissionCatalog.Codes.ImportsUpload];

    private Task StartTemplates() => StartLw13(_ => { }, b => b.MapMigrationTemplateEndpoints());

    [PostgresFact]
    public async Task Sessions_and_the_company_wide_import_upload_permission_are_required()
    {
        await StartTemplates();
        foreach (var path in new[] { Url, Url + "/opening_stock", Url + "/opening_stock?format=xlsx" })
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Get, path)).Status);
            Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Get, path, cookie: "forged")).Status);
            var nc = await Send(HttpMethod.Get, path, cookie: await SignIn(Admin, selectCompany: false));
            Assert.Equal(HttpStatusCode.Conflict, nc.Status); Assert.Equal("company_not_selected", nc.Error);
        }
        var viewOnly = await CookieOf([PermissionCatalog.Codes.ImportsView]);
        var branch = await NewBranchId("MT1");
        var branchGrant = await CookieOf(Upload, ScopeKind.Branch, branch);
        var none = await CookieOf([PermissionCatalog.Codes.ProfileView]);
        foreach (var cookie in new[] { viewOnly, branchGrant, none })
            foreach (var path in new[] { Url, Url + "/opening_stock", Url + "/opening_stock?format=xlsx", Url + "/nope", Url + "/opening_stock?format=bogus" })
            {
                var r = await Send(HttpMethod.Get, path, cookie: cookie);
                Assert.Equal(HttpStatusCode.Forbidden, r.Status);                          // 403 before 404 and 400: a caller without the permission learns nothing about the catalog
                Assert.Equal("forbidden", r.Error);
                Assert.Contains("no-store", r.Headers.CacheControl!.ToString());
            }
    }

    [PostgresFact]
    public async Task A_holder_lists_the_templates_and_downloads_header_only_files_in_both_formats_without_reading_any_company_data()
    {
        await StartTemplates();
        var cookie = await CookieOf(Upload);
        var before = await Footprint();
        var list = await Send(HttpMethod.Get, Url, cookie: cookie);
        Assert.Equal(HttpStatusCode.OK, list.Status);
        Assert.Contains("no-store", list.Headers.CacheControl!.ToString());
        Assert.Equal(["opening_trial_balance", "opening_receivables", "opening_payables", "opening_stock"], list.Json.GetProperty("templates").EnumerateArray().Select(t => t.GetProperty("code").GetString()));
        foreach (var t in MigrationTemplates.All)
        {
            var csv = await SendRaw(HttpMethod.Get, $"{Url}/{t.Code}", null, cookie: cookie);
            Assert.Equal(HttpStatusCode.OK, csv.Status);
            Assert.Equal(MigrationTemplates.All.First(x => x.Code == t.Code).Columns.Select(c => c.Name), csv.Body.TrimEnd('\n').Split(','));
            Assert.Equal("text/csv; charset=utf-8", csv.ContentHeaders.ContentType!.ToString());
            Assert.Equal($"attachment; filename=\"{t.Code}-v1.csv\"", csv.ContentHeaders.ContentDisposition?.ToString() ?? string.Join("", csv.Headers.GetValues("Content-Disposition")));
            Assert.Contains("no-store", csv.CacheControl); Assert.Equal("nosniff", csv.Headers.GetValues("X-Content-Type-Options").Single());
            Assert.False(csv.Bytes.Take(3).SequenceEqual(new byte[] { 0xEF, 0xBB, 0xBF }));                                 // no BOM
            var explicitCsv = await SendRaw(HttpMethod.Get, $"{Url}/{t.Code}?format=csv", null, cookie: cookie);
            Assert.Equal(csv.Bytes, explicitCsv.Bytes);
            var x = await SendRaw(HttpMethod.Get, $"{Url}/{t.Code}?format=xlsx", null, cookie: cookie);
            Assert.Equal(HttpStatusCode.OK, x.Status);
            Assert.Equal(MigrationTemplateEndpoints.XlsxType, x.ContentHeaders.ContentType!.MediaType);
            Assert.Equal((byte)'P', x.Bytes[0]); Assert.Equal((byte)'K', x.Bytes[1]);                                      // a zip package
            // the package is not byte-stable between two builds (zip metadata), so the content is judged, not the length: a spreadsheet package with exactly one worksheet
            using (var zip = new System.IO.Compression.ZipArchive(new MemoryStream(x.Bytes)))
                Assert.Single(zip.Entries, e => e.FullName.StartsWith("xl/worksheets/sheet", StringComparison.Ordinal) && e.FullName.EndsWith(".xml", StringComparison.Ordinal));
            Assert.Contains($"filename=\"{t.Code}-v1.xlsx\"", string.Join("", x.ContentHeaders.GetValues("Content-Disposition")));
            Assert.Contains("no-store", x.CacheControl);
        }
        Assert.Equal(before, await Footprint());                                                                              // nothing of the company was read into a write
    }

    [PostgresFact]
    public async Task An_unknown_code_is_404_and_a_bad_or_repeated_format_or_unknown_query_key_is_400_never_coerced()
    {
        await StartTemplates();
        var cookie = await CookieOf(Upload);
        foreach (var path in new[] { "/nope", "/OPENING_STOCK", "/opening_stock-v1", "/opening_stock.csv", "/..", "/%2e%2e", "/..%2fopening_stock","/" + new string('a', 5000) })
        {
            var r = await SendRaw(HttpMethod.Get, Url + path, null, cookie: cookie);
            Assert.True(r.Status is HttpStatusCode.NotFound or HttpStatusCode.BadRequest, path + " " + r.Status);
            if (r.Status == HttpStatusCode.NotFound && r.Bytes.Length > 0 && r.Body.StartsWith('{')) Assert.Equal("template_not_found", r.Error);
            NoLeak(r.Body);
            Assert.DoesNotContain("nope", r.Body.Replace("template_not_found", ""));                                         // the unknown code is never echoed
        }
        var nf = await SendRaw(HttpMethod.Get, Url + "/nope", null, cookie: cookie);
        Assert.Equal(HttpStatusCode.NotFound, nf.Status); Assert.Equal("template_not_found", nf.Error);
        foreach (var q in new[] { "?format=", "?format=CSV", "?format=xls", "?format=pdf", "?format=csv&format=xlsx", "?format=csv%0d%0aX-Evil:1", "?format=" + new string('x', 4000) })
        {
            var r = await SendRaw(HttpMethod.Get, Url + "/opening_stock" + q, null, cookie: cookie);
            Assert.True(r.Status == HttpStatusCode.BadRequest, q + " " + r.Status);
            Assert.Equal("validation_failed", r.Error); Assert.Equal("format", r.Json.GetProperty("fields")[0].GetProperty("field").GetString());
            Assert.False(r.Headers.Contains("X-Evil"));
            NoLeak(r.Body);
        }
        // a NUL is refused by the host-wide input guard before the endpoint (InputHardening): invalid_request naming the query key
        var nul = await SendRaw(HttpMethod.Get, Url + "/opening_stock?format=%00", null, cookie: cookie);
        Assert.Equal(HttpStatusCode.BadRequest, nul.Status); Assert.Equal("invalid_request", nul.Error);
        Assert.Equal("format", nul.Json.GetProperty("fields")[0].GetProperty("field").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, (await SendRaw(HttpMethod.Get, Url + "/opening_stock?filename=evil.csv", null, cookie: cookie)).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendRaw(HttpMethod.Get, Url + "?format=csv", null, cookie: cookie)).Status);     // the list takes no query
    }

    [PostgresFact]
    public async Task A_member_of_another_company_holding_the_permission_only_there_is_refused_here_and_there_is_no_write_route()
    {
        await StartTemplates();
        var holder = await Member([PermissionCatalog.Codes.ProfileView], ScopeKind.Company, null);
        var otherCompany = await ReadyCompany();
        var otherAdmin = await NewAdminOf(otherCompany);
        Assert.True((await Access.GrantMembershipAsync(otherAdmin.Id, otherCompany.Id, holder.User.Login)).IsOk);
        var cookie = await SignIn(holder.User);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Get, Url, cookie: cookie)).Status);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await Send(HttpMethod.Post, Url, new { }, cookie)).Status);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await Send(HttpMethod.Put, Url + "/opening_stock", new { }, cookie)).Status);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await Send(HttpMethod.Delete, Url + "/opening_stock", null, cookie)).Status);
    }
}
