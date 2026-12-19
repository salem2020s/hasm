using System.Net;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Imports;
using Hasm.Infrastructure.Security;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// QA-029: GET /api/v1/company/imports/template-workbook/{importType}?lang= over real HTTP with the production adapters: authentication, company selection, authorization exactly like starting an import
/// (no oracle for an unknown type), strict query, headers, and a workbook whose headers equal the real adapter fields. The filled-row round trip through the real reader, mapping and normalizer is in
/// <c>ImportTemplateWorkbookTests</c> (unit).
/// </summary>
public class ImportTemplateWorkbookApiPgTests : ImportTestBase
{
    private const string Base = "/api/v1/company/imports/template-workbook";

    private async Task Start()
    {
        await StartApi(configure: b =>
        {
            b.UseSetting("Hasm:Imports:StorageDirectory", StorageDir);
            b.ConfigureServices(s => { s.AddSingleton<KekRing>(new InMemoryKekRing("k1", TestIdentityKeys.Master)); s.AddSingleton(TestEncryption); });
        });
        BuildImportFacade();
    }

    private async Task<(HttpStatusCode Status, byte[] Body, System.Net.Http.HttpResponseMessage Response)> Download(string path, string? cookie)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Add("X-Hasm-Request", "1");
        if (cookie is not null) request.Headers.Add("Cookie", $"{CookieName}={cookie}");
        var response = await client.SendAsync(request);
        return (response.StatusCode, await response.Content.ReadAsByteArrayAsync(), response);
    }

    private static IImportAdapter[] RealAdapters() =>
        [new ChartOfAccountsImportAdapter(null!), new InventoryUnitsImportAdapter(null!), new InventoryGroupsImportAdapter(null!), new InventoryItemsImportAdapter(null!), new PartyImportAdapter(null!)];

    [PostgresFact]
    public async Task Every_supported_import_type_downloads_a_blank_workbook_whose_headers_are_the_adapter_fields_in_both_languages()
    {
        await Start();
        var cookie = await SignIn(Admin);
        foreach (var a in RealAdapters())
            foreach (var lang in new[] { "ar", "en" })
            {
                var (status, body, response) = await Download($"{Base}/{a.Code}?lang={lang}", cookie);
                Assert.Equal(HttpStatusCode.OK, status);
                Assert.Equal(ImportTemplateWorkbook.XlsxContentType, response.Content.Headers.ContentType!.MediaType);
                Assert.Contains("no-store", response.Headers.CacheControl!.ToString());
                Assert.Equal($"hasm-import-{a.Code}-{lang}.xlsx", response.Content.Headers.ContentDisposition!.FileName!.Trim('"'));
                var sheet = ImportFileReader.Read("t.xlsx", body, new ImportOptions(), new ReadOptions());
                Assert.Equal(a.Fields.Select(f => lang == "ar" ? f.NameAr : f.NameEn), sheet.Headers);
                Assert.Empty(sheet.Rows);                                   // blank: no data of the company
            }
        var (_, englishDefault, _) = await Download($"{Base}/parties", cookie);
        Assert.Equal("Party code", ImportFileReader.Read("t.xlsx", englishDefault, new ImportOptions(), new ReadOptions()).Headers[0]);
    }

    [PostgresFact]
    public async Task The_download_needs_a_session_a_company_and_the_upload_permission_and_an_unknown_type_is_no_oracle()
    {
        await Start();
        Assert.Equal(HttpStatusCode.Unauthorized, (await Download($"{Base}/parties", null)).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Download($"{Base}/parties", "forged")).Status);
        var noCompany = await SignIn(Admin, selectCompany: false);
        var nc = await Download($"{Base}/parties", noCompany);
        Assert.Equal(HttpStatusCode.Conflict, nc.Status);
        // a viewer may see imports but may not start one: the same 403 for a real and an unknown type
        var (viewer, _) = await Member([PermissionCatalog.Codes.ImportsView], ScopeKind.Company, null);
        var vc = await SignIn(viewer);
        Assert.Equal(HttpStatusCode.Forbidden, (await Download($"{Base}/parties", vc)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await Download($"{Base}/no-such-type", vc)).Status);
        var admin = await SignIn(Admin);
        var unknown = await Download($"{Base}/no-such-type", admin);
        Assert.Equal(HttpStatusCode.NotFound, unknown.Status);
        Assert.Contains("unknown_adapter", System.Text.Encoding.UTF8.GetString(unknown.Body));
    }

    [PostgresFact]
    public async Task The_query_is_strict_and_the_route_is_read_only()
    {
        await Start();
        var cookie = await SignIn(Admin);
        Assert.Equal(HttpStatusCode.BadRequest, (await Download($"{Base}/parties?lang=fr", cookie)).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Download($"{Base}/parties?lang=en&company=x", cookie)).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Download($"{Base}/parties?lang=en&lang=ar", cookie)).Status);
        var post = await Send(HttpMethod.Post, $"{Base}/parties", new { }, cookie);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, post.Status);
    }
}
