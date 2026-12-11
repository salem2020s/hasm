using System.Text.Json;
using Hasm.Licensing.Contracts;
using Hasm.Licensing.Service.Core;
using Hasm.Licensing.Service.Signing;
using Npgsql;

// Central License Management and Activation Service (slice L3a: core + /v1 API). Nothing here is deployed; Key Vault, Entra and hosting are separate slices.
var builder = WebApplication.CreateBuilder(args);
var cs = builder.Configuration["Licensing:Database"] ?? throw new InvalidOperationException("Licensing:Database is required.");
builder.Services.AddSingleton(NpgsqlDataSource.Create(cs));
builder.Services.AddSingleton(new LicensingOptions());
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IRateLimiter, InMemoryRateLimiter>();
// L3a offers no production pepper or signer: both are configured by a later, authorized slice. A development run may opt in to test material.
if (!builder.Environment.IsDevelopment()) throw new InvalidOperationException("No production pepper or signer is wired in slice L3a; run in Development with test material only.");
builder.Services.AddSingleton<IPepperProvider>(new StaticPepperProvider(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)));
builder.Services.AddSingleton<IEntitlementSigner>(new LocalTestSigner("test-" + Guid.NewGuid().ToString("N")[..8]));
builder.Services.AddSingleton<SignerRegistry>();
builder.Services.AddSingleton<KeyStore>();
builder.Services.AddSingleton<ActivationService>();
var app = builder.Build();
Endpoints.Map(app);
app.Run();

public static class Endpoints
{
    public static void Map(WebApplication app)
    {
        var v1 = app.MapGroup("/v1");
        v1.MapPost("/challenges", (ChallengeRequest r, HttpContext h, ActivationService s) => Run(() => s.CreateChallengeAsync(r, Src(h)), 200));
        v1.MapPost("/activations", (ActivationRequest r, HttpContext h, ActivationService s) => Run(() => s.ActivateAsync(r, Src(h)), 200));
        v1.MapPost("/activations/{id:guid}/refresh", (Guid id, RefreshRequest r, HttpContext h, ActivationService s) => Run(() => s.RefreshAsync(id, r, Src(h)), 200));
        v1.MapPost("/activations/{id:guid}/status", (Guid id, RefreshRequest r, HttpContext h, ActivationService s) => Run(() => s.StatusAsync(id, r, Src(h)), 200));
        v1.MapPost("/activations/{id:guid}/release", (Guid id, ReleaseRequest r, HttpContext h, ActivationService s) => Run(() => s.ReleaseAsync(id, r, Src(h)), 200));
        v1.MapGet("/keys", async (KeyStore k) =>
        {
            var list = await k.ListAsync();
            return Results.Json(new KeysResponse(list.Select(x => new KeyInfoDto(x.KeyId, x.State.ToString().ToLowerInvariant(), Canon.B64(x.Spki))).ToList()), new JsonSerializerOptions(JsonSerializerDefaults.Web));
        });
    }

    private static RequestSource Src(HttpContext h) => h.Connection.RemoteIpAddress is { } ip ? SourceKeys.From(ip) : RequestSource.Local;

    private static async Task<IResult> Run<T>(Func<Task<T>> f, int ok)
    {
        try { return Results.Json(await f(), new JsonSerializerOptions(JsonSerializerDefaults.Web), statusCode: ok); }
        catch (LicensingException e) { return Results.Json(new ErrorResponse(e.Code), new JsonSerializerOptions(JsonSerializerDefaults.Web), statusCode: e.Status); }
        catch (PostgresException) { return Results.Json(new ErrorResponse("service_error"), new JsonSerializerOptions(JsonSerializerDefaults.Web), statusCode: 500); }
    }
}

/// <summary>Truncated, hashed source key for rate limiting (never a full address stored). An IPv4-mapped IPv6 address (dual-stack listener) is first unmapped, so IPv4 clients are bucketed by their /24 and not all into one IPv6 bucket.</summary>
public static class SourceKeys
{
    public static Hasm.Licensing.Service.Core.RequestSource From(System.Net.IPAddress ip)
    {
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        var b = ip.GetAddressBytes(); var keep = b.Length == 4 ? 3 : 6;
        return new Hasm.Licensing.Service.Core.RequestSource(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(b[..keep]))[..16]);
    }
}
