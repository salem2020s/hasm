using System.Net;
using System.Text.Json;
using Hasm.Infrastructure.Cash;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Hasm.Api.Tests;

/// <summary>UI19 handoff rows: the new read routes are authenticated (401 before anything is read), and a JSON number reaches a decimal money field exactly (H-16). Company scope and permission behaviour over a real database: AccessApiTests, AggregationEndpointTests, UI19 PG classes.</summary>
public class Ui19HandoffRouteTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    [Theory]
    [InlineData("/api/v1/access/actors?ids=00000000-0000-0000-0000-000000000001")]
    [InlineData("/api/v1/company/accounts/templates/generic")]
    [InlineData("/api/v1/company/journal?adjustsId=00000000-0000-0000-0000-000000000001")]
    [InlineData("/api/v1/company/journal?reversesId=00000000-0000-0000-0000-000000000001")]
    [InlineData("/api/v1/company/statements/profit-and-loss?from=2026-01-01&to=2026-12-31&hideZero=true")]
    public async Task The_new_read_routes_answer_401_without_a_session(string path)
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(path)).StatusCode);
    }

    [Theory]
    [InlineData("{\"amount\":0.1}", "0.1")]
    [InlineData("{\"amount\":1234567890123.4567}", "1234567890123.4567")]
    [InlineData("{\"amount\":\"0.30\"}", "0.30")]
    public void A_json_number_or_numeric_string_reaches_the_decimal_amount_exactly(string json, string expected)
    {
        var o = new JsonSerializerOptions(JsonSerializerDefaults.Web) { NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowReadingFromString };   // as configured in Program.cs
        Assert.Equal(decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), JsonSerializer.Deserialize<CashVoucherLineInput>(json, o)!.Amount);
    }
}
