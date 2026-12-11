using Hasm.Api.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace Hasm.Api.Tests;

// Security audit 5.2 SA-09 / SA-10: a production composition refuses weakening opt-outs and a wildcard host filter (fail closed).
public class ProductionConfigGuardTests
{
    private static IConfiguration Cfg(params (string Key, string? Value)[] pairs) =>
        new ConfigurationBuilder().AddInMemoryCollection(pairs.Select(p => new KeyValuePair<string, string?>(p.Key, p.Value))).Build();

    [Fact]
    public void Non_strict_hosts_keep_every_existing_opt_out_and_wildcard() =>
        Assert.Empty(ProductionConfigGuard.Validate(Cfg(("AllowedHosts", "*"), ("Hasm:Database:AllowOverprivilegedSystemRuntime", "true")), serviceMode: false));

    [Theory]
    [InlineData("Hasm:Database:AllowOverprivilegedSystemRuntime")]
    [InlineData("Hasm:Database:AllowOverprivilegedCompanyRuntime")]
    [InlineData("Hasm:Encryption:AllowInsecureFilePermissions")]
    [InlineData("Hasm:Backup:AllowInsecureFilePermissions")]
    [InlineData("Hasm:Audit:AllowInsecureFilePermissions")]
    public void Strict_mode_refuses_each_opt_out(string key)
    {
        foreach (var value in new[] { "true", "TRUE", "yes", "garbage" })
        {
            var errors = ProductionConfigGuard.Validate(Cfg(("AllowedHosts", "hasm.example.com"), (key, value)), serviceMode: true);
            var error = Assert.Single(errors);
            Assert.Contains(key, error);
            Assert.DoesNotContain(value, error.Replace(key, ""), StringComparison.Ordinal);   // values are never echoed
        }
        Assert.Empty(ProductionConfigGuard.Validate(Cfg(("AllowedHosts", "hasm.example.com"), (key, "false")), serviceMode: true));
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("*", false)]
    [InlineData("a.example.com;*", false)]
    [InlineData("*:443", false)]
    [InlineData("0.0.0.0", false)]
    [InlineData("0.0.0.0:7241", false)]
    [InlineData("[::]", false)]
    [InlineData("[::]:443", false)]
    [InlineData("hasm.example.com;0.0.0.0", false)]
    [InlineData("*.", false)]
    [InlineData("hasm.example.com", true)]
    [InlineData("127.0.0.1:7241;[::1]:7241", true)]
    [InlineData("hasm.example.com;*.corp.example.com;localhost:7241;[::1]", true)]
    public void Allowed_hosts_wildcard_is_refused_in_strict_mode(string? hosts, bool valid)
    {
        var errors = ProductionConfigGuard.Validate(Cfg(("AllowedHosts", hosts)), serviceMode: true);
        Assert.Equal(valid, errors.Count == 0);
    }

    [Theory]
    [InlineData("Hasm:Backup:UnencryptedDevTestOnly", "I-ACCEPT")]
    [InlineData("Hasm:Attachments:Scanner:AllowRemoteHost", "true")]
    [InlineData("Hasm:Attachments:Scanner:AllowRemoteHost", "yes")]
    public void Strict_mode_refuses_the_further_weakening_settings(string key, string value) =>
        Assert.Contains(key, Assert.Single(ProductionConfigGuard.Validate(Cfg(("AllowedHosts", "h.example.com"), (key, value)), serviceMode: true)));

    [Theory]
    [InlineData("localhost", true)]
    [InlineData("127.0.0.1", true)]
    [InlineData("::1", true)]
    [InlineData("db.example.com", false)]
    [InlineData("10.0.0.5", false)]
    [InlineData(null, false)]
    public void Insecure_database_transport_is_tolerated_only_for_a_loopback_database(string? host, bool allowed)
    {
        var errors = ProductionConfigGuard.Validate(Cfg(("AllowedHosts", "h.example.com"), ("Hasm:Database:AllowInsecureTransport", "true"), ("Hasm:Database:Host", host)), serviceMode: true);
        Assert.Equal(allowed, errors.Count == 0);
        Assert.Empty(ProductionConfigGuard.Validate(Cfg(("AllowedHosts", "h.example.com"), ("Hasm:Database:Host", "db.example.com")), serviceMode: true));   // not set: nothing to refuse
    }

    [Theory]
    [InlineData("1")]
    [InlineData("yes")]
    [InlineData("tru")]
    public void An_unparsable_strict_flag_is_refused_and_still_strict(string value)
    {
        var cfg = Cfg((ProductionConfigGuard.StrictKey, value), ("AllowedHosts", "h.example.com"));
        Assert.True(ProductionConfigGuard.IsStrict(cfg, serviceMode: false));
        Assert.Contains(ProductionConfigGuard.StrictKey, Assert.Single(ProductionConfigGuard.Validate(cfg, serviceMode: false)));
    }

    [Fact]
    public async Task Strict_host_answers_a_foreign_Host_header_with_400_for_exact_hosts_and_refuses_to_start_for_every_wildcard_form()
    {
        using var good = new WebApplicationFactory<Program>().WithWebHostBuilder(b => { b.UseSetting(ProductionConfigGuard.StrictKey, "true"); b.UseSetting("AllowedHosts", "localhost"); });
        using var client = good.CreateClient();
        var evil = new HttpRequestMessage(HttpMethod.Get, "/api/v1/health"); evil.Headers.Host = "evil.example";
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, (await client.SendAsync(evil)).StatusCode);

        foreach (var wildcard in new[] { "0.0.0.0", "[::]", "*" })
        {
            using var bad = new WebApplicationFactory<Program>().WithWebHostBuilder(b => { b.UseSetting(ProductionConfigGuard.StrictKey, "true"); b.UseSetting("AllowedHosts", wildcard); });
            Assert.Contains("AllowedHosts", Assert.ThrowsAny<Exception>(() => bad.CreateClient()).ToString());
        }
    }

    [Fact]
    public void Strict_flag_enables_the_checks_outside_service_mode_and_service_mode_cannot_disable_them()
    {
        Assert.NotEmpty(ProductionConfigGuard.Validate(Cfg((ProductionConfigGuard.StrictKey, "true"), ("AllowedHosts", "*")), serviceMode: false));
        Assert.NotEmpty(ProductionConfigGuard.Validate(Cfg((ProductionConfigGuard.StrictKey, "false"), ("AllowedHosts", "*")), serviceMode: true));
    }

    [Fact]
    public void Strict_host_refuses_to_start_with_a_wildcard_and_starts_with_exact_hosts()
    {
        using var bad = new WebApplicationFactory<Program>().WithWebHostBuilder(b => { b.UseSetting(ProductionConfigGuard.StrictKey, "true"); b.UseSetting("AllowedHosts", "*"); });
        var ex = Assert.ThrowsAny<Exception>(() => bad.CreateClient());
        Assert.Contains("AllowedHosts", ex.ToString());

        using var good = new WebApplicationFactory<Program>().WithWebHostBuilder(b => { b.UseSetting(ProductionConfigGuard.StrictKey, "true"); b.UseSetting("AllowedHosts", "localhost"); });
        using var client = good.CreateClient();
        Assert.NotNull(client);
    }
}
