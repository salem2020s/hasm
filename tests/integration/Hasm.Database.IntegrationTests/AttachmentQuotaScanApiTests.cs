using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Security;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using LP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.LocalParty;

namespace Hasm.Database.IntegrationTests;

/// <summary>Phase 3.12 slice D-223 / D-412 over real HTTP: the usage view (authentication, company selection, permission, figures) and the status codes of a full quota (507), a detected file (422) and an unavailable scanner (503).</summary>
public class AttachmentQuotaScanApiTests : HttpApiTestBase
{
    private const string Base = "/api/v1/company/attachments";
    private static readonly byte[] Pdf = Encoding.ASCII.GetBytes("%PDF-1.4 api quota");   // 18 bytes
    private string dir = null!;
    private Guid party;
    private AttachmentQuotaScanTests.FakeClamd? daemon;

    private async Task Start(long quota, string? scannerMode = null, string? onUnavailable = null, int? port = null)
    {
        dir = Path.Combine(Path.GetTempPath(), "hasm-attq-api-" + Guid.NewGuid().ToString("N"));
        await StartApi(configure: b =>
        {
            b.UseSetting("Hasm:Attachments:StorageDirectory", dir);
            b.UseSetting("Hasm:Attachments:Quota:DefaultBytes", quota.ToString());
            if (scannerMode is not null) { b.UseSetting("Hasm:Attachments:Scanner:Mode", scannerMode); b.UseSetting("Hasm:Attachments:Scanner:Port", port!.Value.ToString()); b.UseSetting("Hasm:Attachments:Scanner:TimeoutSeconds", "5"); }
            if (onUnavailable is not null) b.UseSetting("Hasm:Attachments:Scanner:OnUnavailable", onUnavailable);
            b.ConfigureServices(s =>
            {
                s.AddSingleton<KekRing>(new InMemoryKekRing("k1", TestIdentityKeys.Master));
                s.AddSingleton(new EncryptionOptions { AllowInsecureFilePermissions = true });
            });
        });
        party = Guid.NewGuid();
        await Sql($"INSERT INTO {LP.Table} ({LP.Id}, {LP.Code}, {LP.DisplayName}, {LP.IsActive}, {LP.LinkState}, {LP.Revision}, {LP.CreatedBy}, {LP.CreatedAtUtc}, {LP.UpdatedAtUtc}) VALUES ('{party}', 'AQ', 'p', true, 1, 1, '{Admin.Id}', now(), now())");
    }

    public override async Task DisposeAsync()
    {
        await base.DisposeAsync();
        daemon?.Dispose();
        if (dir is not null && Directory.Exists(dir)) try { Directory.Delete(dir, true); } catch (IOException) { }
    }

    private async Task<ApiResponse> Upload(string cookie, byte[] bytes)
    {
        using var form = new MultipartFormDataContent { { new StringContent("local_party"), "subjectKind" }, { new StringContent(party.ToString()), "subjectId" }, { new StringContent("false"), "sensitive" } };
        var file = new ByteArrayContent(bytes); file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf"); form.Add(file, "file", "doc.pdf");
        using var request = new HttpRequestMessage(HttpMethod.Post, Base) { Content = form };
        request.Headers.Add("X-Hasm-Request", "1");
        request.Headers.Add("Cookie", $"{CookieName}={cookie}");
        using var response = await client.SendAsync(request);
        return new ApiResponse(response.StatusCode, response.Headers, await response.Content.ReadAsStringAsync());
    }

    [PostgresFact]
    public async Task The_usage_view_needs_authentication_a_company_and_the_administrator_permission_and_a_full_quota_is_507()
    {
        await Start(quota: Pdf.Length * 2L);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Get, $"{Base}/usage")).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Get, $"{Base}/usage", cookie: "forged")).Status);
        var noCompany = await SignIn(Admin, selectCompany: false);
        var nc = await Send(HttpMethod.Get, $"{Base}/usage", cookie: noCompany);
        Assert.Equal((HttpStatusCode.Conflict, "company_not_selected"), (nc.Status, nc.Error));
        var cookie = await SignIn(Admin);
        Assert.Equal(HttpStatusCode.OK, (await Upload(cookie, Pdf)).Status);
        Assert.Equal(HttpStatusCode.OK, (await Upload(cookie, Pdf)).Status);
        var full = await Upload(cookie, Pdf);
        Assert.Equal((HttpStatusCode)507, full.Status);
        Assert.Equal("quota_exceeded", full.Error);
        var u = await Send(HttpMethod.Get, $"{Base}/usage", cookie: cookie);
        Assert.Equal(HttpStatusCode.OK, u.Status);
        Assert.Equal((Pdf.Length * 2L, 2L, Pdf.Length * 2L, "critical", false), (u.Json.GetProperty("usedBytes").GetInt64(), u.Json.GetProperty("fileCount").GetInt64(), u.Json.GetProperty("quotaBytes").GetInt64(), u.Json.GetProperty("level").GetString(), u.Json.GetProperty("scanning").GetBoolean()));
        Assert.Equal("off", u.Json.GetProperty("scanner").GetProperty("mode").GetString());
        var (viewer, _) = await Member([PermissionCatalog.Codes.AttachmentsView, PermissionCatalog.Codes.AttachmentsUpload, PermissionCatalog.Codes.PartiesView], ScopeKind.Company, null);   // upload, but not the administrator capability
        var viewerCookie = await SignIn(viewer);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Get, $"{Base}/usage", cookie: viewerCookie)).Status);
    }

    [PostgresFact]
    public async Task A_detected_file_is_422_and_an_unavailable_scanner_is_503_and_neither_is_ever_uploaded()
    {
        daemon = new AttachmentQuotaScanTests.FakeClamd { Reply = "stream: Eicar-Test-Signature FOUND" };
        await Start(quota: 1L << 30, scannerMode: "Clamd", port: daemon.Port);
        var cookie = await SignIn(Admin);
        var bad = await Upload(cookie, Pdf);
        Assert.Equal((HttpStatusCode)422, bad.Status);
        Assert.Equal("malware_detected", bad.Error);
        daemon.Reply = "stream: OK";
        Assert.Equal(HttpStatusCode.OK, (await Upload(cookie, Pdf)).Status);
        var usage = await Send(HttpMethod.Get, $"{Base}/usage?probe=true", cookie: cookie);
        Assert.True(usage.Json.GetProperty("scanning").GetBoolean());
        Assert.True(usage.Json.GetProperty("scanner").GetProperty("reachable").GetBoolean());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, (await Send(HttpMethod.Get, $"{Base}/usage", cookie: cookie)).Json.GetProperty("scanner").GetProperty("reachable").ValueKind);   // no probe unless asked
        daemon.Dispose(); daemon = null;
        var down = await Upload(cookie, Pdf);
        Assert.Equal((HttpStatusCode)503, down.Status);
        Assert.Equal("scan_unavailable", down.Error);
        var after = await Send(HttpMethod.Get, $"{Base}/usage?probe=true", cookie: cookie);
        Assert.Equal(1L, after.Json.GetProperty("fileCount").GetInt64());                                   // only the one clean upload exists
        Assert.False(after.Json.GetProperty("scanner").GetProperty("reachable").GetBoolean());
    }
}
