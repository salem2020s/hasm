using System.Text.Json.Nodes;
using Hasm.Infrastructure.Licensing;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// Runs the application-side verifier over the SHARED golden vector file <c>tests/licensing/vectors/entitlement-v2.json</c> (copied to the output directory, no code reference to the licensing service).
/// The central service's Contracts verifier runs the identical file; both must reach the same code for every case (D-566 4.2, one format).
/// </summary>
public class EntitlementGoldenVectorTests
{
    private static string? Str(JsonNode? n) => n?.GetValue<string>();

    private static DateTimeOffset Time(string s) => DateTimeOffset.Parse(s, null, System.Globalization.DateTimeStyles.AssumeUniversal | System.Globalization.DateTimeStyles.AdjustToUniversal);

    private static EntitlementExpectation Expectation(JsonNode e) => new(Str(e["product"])!, Str(e["edition"])!, Str(e["deployment"])!, Str(e["installationId"])!, Str(e["installationKeyThumbprint"])!, Str(e["activationId"]),
        e["minSerial"]!.GetValue<long>(), Str(e["highWater"]) is { } h ? Time(h) : null);

    private static byte[] FromB64(string s) { var t = s.Replace('-', '+').Replace('_', '/'); return Convert.FromBase64String(t.PadRight(t.Length + (4 - t.Length % 4) % 4, '=')); }

    [Fact]
    public void Every_shared_golden_vector_gets_the_expected_code_from_the_application_verifier()
    {
        var doc = JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "vectors", "entitlement-v2.json")))!;
        var now = Time(Str(doc["now"])!);
        var keys = doc["keys"]!.AsArray().Select(k => new EntitlementPublicKey(Str(k!["keyId"])!, FromB64(Str(k["spki"])!), k["compromised"]!.GetValue<bool>())).ToList();
        var cases = doc["cases"]!.AsArray();
        Assert.True(cases.Count >= 60);
        var failures = new List<string>();
        foreach (var c in cases)
        {
            var allow = c!["allowList"]?.AsArray().Select(a => a!.GetValue<string>()).ToHashSet();
            var v = EntitlementVerifier.Verify(Str(c["file"]), Expectation(c["expectation"] ?? doc["expectation"]!), keys, now, allow);
            if (v.Code != Str(c["expect"])) failures.Add($"{Str(c["name"])}: expected {Str(c["expect"])} got {v.Code}");
        }
        Assert.Empty(failures);
    }
}
