using Hasm.Api.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Hasm.Api.Tests;

public class WindowsServiceHostTests
{
    private static IConfiguration Cfg(params (string k, string v)[] kv) =>
        new ConfigurationBuilder().AddInMemoryCollection(kv.ToDictionary(x => x.k, x => (string?)x.v)).Build();

    private static readonly (string, string)[] Good =
    [
        ("Kestrel:Endpoints:Https:Url", "https://localhost:8443"),
        ("Kestrel:Endpoints:Https:Certificate:Path", "cert.pfx"),
        ("Hasm:Service:LogDirectory", OperatingSystem.IsWindows() ? @"C:\ProgramData\HASM\logs" : "/var/log/hasm"),
    ];

    [Fact]
    public void Service_mode_is_off_under_tests()
        => Assert.False(WindowsServiceHost.IsServiceMode());

    [Fact]
    public void Console_mode_validates_nothing_even_for_empty_configuration()
        => Assert.Empty(WindowsServiceHost.Validate(Cfg(), serviceMode: false));

    [Fact]
    public void A_complete_service_configuration_is_valid()
        => Assert.Empty(WindowsServiceHost.Validate(Cfg(Good), true));

    [Fact]
    public void Missing_endpoint_certificate_and_log_directory_fail_closed()
    {
        var p = WindowsServiceHost.Validate(Cfg(), true);
        Assert.Contains(p, m => m.Contains("endpoint"));
        Assert.Contains(p, m => m.Contains("LogDirectory"));
    }

    [Fact]
    public void Plain_http_endpoint_is_refused()
        => Assert.Contains(WindowsServiceHost.Validate(Cfg(("Kestrel:Endpoints:Http:Url", "http://localhost:5000"), Good[2]), true), m => m.Contains("https"));

    [Fact]
    public void Https_endpoint_without_certificate_is_refused()
        => Assert.Contains(WindowsServiceHost.Validate(Cfg(("Kestrel:Endpoints:Https:Url", "https://localhost:8443"), Good[2]), true), m => m.Contains("certificate"));

    [Fact]
    public void A_default_certificate_satisfies_the_binding()
        => Assert.Empty(WindowsServiceHost.Validate(Cfg(("Kestrel:Endpoints:Https:Url", "https://localhost:8443"), ("Kestrel:Certificates:Default:Path", "c.pfx"), Good[2]), true));

    [Theory]
    [InlineData("URLS")]
    [InlineData("HTTP_PORTS")]
    [InlineData("HTTPS_PORTS")]
    public void Endpoint_overrides_outside_kestrel_section_are_refused(string key)
        => Assert.Contains(WindowsServiceHost.Validate(Cfg(Good.Append((key, "http://*:80")).ToArray()), true), m => m.Contains("not allowed"));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("logs")]
    [InlineData(@"..\logs")]
    [InlineData(@"\\server\share\logs")]
    [InlineData("/var/../log")]
    public void Unsafe_log_directories_are_refused(string? path)
        => Assert.NotEmpty(WindowsServiceHost.ValidateLogDirectory(path));

    [Fact]
    public void Messages_never_contain_configured_secrets()
    {
        var p = WindowsServiceHost.Validate(Cfg(("Kestrel:Endpoints:Http:Url", "http://localhost:5000"), ("Kestrel:Endpoints:Http:Certificate:Password", "TopSecret!")), true);
        Assert.DoesNotContain(p, m => m.Contains("TopSecret"));
    }

    [Fact]
    public void Acl_with_write_for_broad_groups_is_not_protected()
    {
        Assert.False(WindowsServiceHost.IsProtected([new("S-1-5-32-545", true, true)]));
        Assert.False(WindowsServiceHost.IsProtected([new("S-1-1-0", true, true)]));
        Assert.False(WindowsServiceHost.IsProtected([new("S-1-5-11", true, true)]));
    }

    [Fact]
    public void Acl_with_read_only_broad_groups_and_privileged_writers_is_protected()
        => Assert.True(WindowsServiceHost.IsProtected([new("S-1-5-32-545", true, false), new("S-1-5-18", true, true), new("S-1-5-32-544", true, true), new("S-1-1-0", false, true)]));

    [Fact]
    public void Service_name_defaults_and_can_be_configured()
    {
        Assert.Equal("HASM", WindowsServiceHost.ServiceName(Cfg()));
        Assert.Equal("HASM-Preview", WindowsServiceHost.ServiceName(Cfg(("Hasm:Service:ServiceName", " HASM-Preview "))));
    }

    [Fact]
    public void Daily_file_logger_writes_information_and_above_with_exception_type_only()
    {
        var dir = Path.Combine(Path.GetTempPath(), "hasm-svc-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            using var provider = new DailyFileLoggerProvider(dir);
            var log = provider.CreateLogger("T");
            log.LogDebug("hidden");
            log.LogError(new InvalidOperationException("password=abc"), "visible");
            var text = File.ReadAllText(Directory.GetFiles(dir, "hasm-*.log").Single());
            Assert.Contains("visible", text);
            Assert.DoesNotContain("hidden", text);
            Assert.DoesNotContain("password=abc", text);
            Assert.Contains("InvalidOperationException", text);
        }
        finally { Directory.Delete(dir, true); }
    }
}
