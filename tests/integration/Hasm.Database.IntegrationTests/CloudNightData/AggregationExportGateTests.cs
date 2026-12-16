using System.Net;

namespace Hasm.Database.IntegrationTests;

/// <summary>DATA-04: the aggregation export is fail closed (no export permission code exists in the catalogue): an authenticated caller gets 501 aggregation_export_not_enabled before any company is read, an anonymous one 401, an unknown parameter 400. Disposable cluster only; NOT RUN by the author.</summary>
public class AggregationExportGateTests : JournalTestBase
{
    private const string Path = "/api/v1/aggregation/trial-balance?from=2026-01-01&to=2026-12-31";

    private async Task<ApiResponse> Get(string pathAndQuery, string? cookie)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, pathAndQuery);
        request.Headers.Add("X-Hasm-Request", "1");
        if (cookie is not null) request.Headers.Add("Cookie", $"{CookieName}={cookie}");
        using var response = await client.SendAsync(request);
        return new ApiResponse(response.StatusCode, response.Headers, await response.Content.ReadAsStringAsync());
    }

    [PostgresFact]
    public async Task Export_parameters_answer_501_before_any_company_is_read_and_anonymous_and_unknown_parameters_keep_their_answers()
    {
        await StartApi();
        var cookie = await SignIn(Admin, selectCompany: false);
        foreach (var extra in new[] { "&format=csv", "&format=xlsx&columns=companyId", "&lang=ar" })
        {
            var r = await Get(Path + extra, cookie);
            Assert.Equal(HttpStatusCode.NotImplemented, r.Status);
            Assert.Equal("aggregation_export_not_enabled", r.Error);
            Assert.Equal("no-store", r.Headers.CacheControl?.ToString());
        }
        Assert.Equal(HttpStatusCode.Unauthorized, (await Get(Path + "&format=csv", null)).Status);
        var bogus = await Get(Path + "&companyIds=" + Guid.NewGuid(), cookie);
        Assert.Equal(HttpStatusCode.BadRequest, bogus.Status);
        Assert.Equal("invalid_request", bogus.Error);
    }
}
