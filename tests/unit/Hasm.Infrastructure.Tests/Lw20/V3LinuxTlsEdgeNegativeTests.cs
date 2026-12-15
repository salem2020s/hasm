using System.Text.RegularExpressions;
using Xunit;

namespace Hasm.Infrastructure.Tests.Lw20;

/// <summary>
/// LW-V3 T-LNX-002 (offline): negative pins of the nginx TLS edge template. Nothing is executed and no network is used; real TLS behaviour on a host stays the operator's (NOT VERIFIED).
/// The template must offer no insecure bypass: no disabled verification, no legacy protocol, no public plain-HTTP backend, no shipped certificate or key, no version banner.
/// </summary>
public sealed class V3LinuxTlsEdgeNegativeTests
{
    private static string Template()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "src", "backend", "Hasm.slnx"))) dir = dir.Parent;
        var root = dir?.FullName ?? throw new InvalidOperationException("repository root not found");
        return File.ReadAllText(Path.Combine(root, "deploy", "linux", "nginx-hasm.conf.template"));
    }

    private static IEnumerable<string> Directives() => Template().Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith('#'));

    [Theory]
    [InlineData(@"ssl_verify_client\s+off")]
    [InlineData(@"proxy_ssl_verify\s+off")]
    [InlineData(@"ssl_protocols[^;]*(SSLv2|SSLv3|TLSv1(?![.\d])|TLSv1\.0|TLSv1\.1)")]
    [InlineData(@"ssl_ciphers[^;]*(NULL|aNULL|eNULL|EXPORT|RC4|MD5|DES)")]
    [InlineData(@"ssl_session_tickets\s+on")]
    [InlineData(@"server_tokens\s+on")]
    [InlineData(@"underscores_in_headers\s+on")]
    public void No_directive_weakens_tls_or_verification(string forbidden)
    {
        Assert.DoesNotContain(Directives(), d => Regex.IsMatch(d, forbidden));
    }

    [Fact]
    public void The_version_banner_is_off_and_hsts_is_sent_on_every_response()
    {
        Assert.Contains("server_tokens off;", Directives());
        Assert.Contains(Directives(), d => d.StartsWith("add_header Strict-Transport-Security ", StringComparison.Ordinal) && d.EndsWith(" always;", StringComparison.Ordinal));
    }

    [Fact]
    public void Only_loopback_is_proxied_to_and_only_http_80_and_https_443_are_listened_on()
    {
        var proxies = Directives().Where(d => d.StartsWith("proxy_pass ", StringComparison.Ordinal)).ToList();
        Assert.Single(proxies);
        Assert.Matches(@"^proxy_pass http://127\.0\.0\.1:\d+;$", proxies[0]);
        var listens = Directives().Where(d => d.StartsWith("listen ", StringComparison.Ordinal)).ToList();
        Assert.All(listens, l => Assert.Matches(@"^listen (\[::\]:)?(80|443 ssl);$", l));
    }

    [Fact]
    public void The_plain_http_server_only_redirects_and_proxies_nothing()
    {
        var text = Template();
        var firstServerEnd = text.IndexOf("\nserver {", text.IndexOf("server {", StringComparison.Ordinal) + 1, StringComparison.Ordinal);
        Assert.True(firstServerEnd > 0);
        var http = text[..firstServerEnd];
        Assert.DoesNotContain("proxy_pass", http, StringComparison.Ordinal);
        Assert.Contains("return 301 https://$host$request_uri;", http, StringComparison.Ordinal);
    }

    [Fact]
    public void Certificates_are_operator_supplied_placeholders_and_no_key_material_is_shipped()
    {
        var text = Template();
        Assert.DoesNotMatch("BEGIN (RSA |EC )?(PRIVATE KEY|CERTIFICATE)", text);
        foreach (var d in Directives().Where(d => d.StartsWith("ssl_certificate", StringComparison.Ordinal)))
            Assert.Contains("<public-host-name>", d, StringComparison.Ordinal);
        Assert.All(Directives().Where(d => d.StartsWith("ssl_certificate", StringComparison.Ordinal)), d => Assert.Contains("/etc/hasm/tls/", d, StringComparison.Ordinal));
    }

    [Fact]
    public void The_client_address_header_is_set_never_appended_and_the_scheme_is_forwarded()
    {
        var d = Directives().ToList();
        Assert.Contains("proxy_set_header X-Forwarded-For $remote_addr;", d);
        Assert.Contains("proxy_set_header X-Forwarded-Proto $scheme;", d);
        Assert.DoesNotContain(d, x => x.Contains("X-Real-IP", StringComparison.OrdinalIgnoreCase) && x.Contains("$http_", StringComparison.Ordinal));
        Assert.DoesNotContain(d, x => x.Contains("$http_x_forwarded_for", StringComparison.OrdinalIgnoreCase));
    }
}
