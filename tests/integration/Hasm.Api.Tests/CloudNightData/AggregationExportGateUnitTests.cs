using System.Reflection;
using Hasm.Api.Auth;
using Hasm.Api.Company;
using Hasm.Infrastructure.Identity;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Xunit;

namespace Hasm.Api.Tests.CloudNightData;

/// <summary>
/// DATA-04 (review L-3): the aggregation EXPORT is not enabled (no export permission code exists). The 501 gate is pinned WITHOUT a database: the handler is invoked with a session and an export parameter, and the answer is 501
/// <c>aggregation_export_not_enabled</c> BEFORE any service is touched (the services passed are null, so any read would throw); an unknown parameter keeps 400 and an anonymous caller 401. Removing the gate line fails this fact.
/// </summary>
public class AggregationExportGateUnitTests
{
    private static readonly AuthenticatedSession Session = new(Guid.NewGuid(), Guid.NewGuid(), "u", "U", false, default, DateTimeOffset.UtcNow.AddHours(1), DateTimeOffset.UtcNow.AddHours(8));

    private static async Task<(int? Status, string Json)> Call(string query, bool signedIn)
    {
        var http = new DefaultHttpContext();
        http.Request.QueryString = new QueryString(query);
        if (signedIn) http.Items[AuthDefaults.SessionItemKey] = Session;
        var m = typeof(AggregationEndpoints).GetMethod("TrialBalance", BindingFlags.NonPublic | BindingFlags.Static)!;
        var result = (IResult)await (Task<IResult>)m.Invoke(null, [(DateOnly?)new DateOnly(2026, 1, 1), (DateOnly?)new DateOnly(2026, 12, 31), http, null, null])!;
        return ((result as IStatusCodeHttpResult)?.StatusCode, System.Text.Json.JsonSerializer.Serialize((result as dynamic)?.Value));
    }

    [Theory]
    [InlineData("?from=2026-01-01&to=2026-12-31&format=csv")]
    [InlineData("?from=2026-01-01&to=2026-12-31&format=xlsx&columns=companyId")]
    [InlineData("?from=2026-01-01&to=2026-12-31&lang=ar")]
    public async Task An_export_parameter_answers_501_before_any_company_is_read(string query)
    {
        var (status, json) = await Call(query, signedIn: true);
        Assert.Equal(501, status);
        Assert.Contains("aggregation_export_not_enabled", json);
    }

    [Fact]
    public async Task Anonymous_is_401_and_an_unknown_parameter_stays_400()
    {
        Assert.Equal(401, (await Call("?format=csv", signedIn: false)).Status);
        Assert.Equal(400, (await Call("?from=2026-01-01&to=2026-12-31&companyIds=x", signedIn: true)).Status);
    }
}
