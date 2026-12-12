using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Builder;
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
        ("Hasm:Service:LogDirectory", @"C:\ProgramData\HASM\logs"),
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
    [InlineData(@"C:\a\..\logs")]
    [InlineData(@"C:logs")]                       // drive-relative
    [InlineData(@"\logs")]                        // root-relative
    [InlineData(@"\\server\share\logs")]          // UNC
    [InlineData("//server/share/logs")]
    [InlineData(@"\\?\C:\logs")]                  // device prefixes
    [InlineData(@"\\.\C:\logs")]
    [InlineData(@"\??\C:\logs")]
    [InlineData(@"\??\UNC\server\share\logs")]
    [InlineData(@"C:\logs:stream")]               // ADS
    [InlineData("/var/log/hasm")]
    [InlineData("C:\\logs\nx")]
    [InlineData(@"ab\logs")]                      // no drive colon
    [InlineData(@"1:\logs")]
    [InlineData(@"C:\ProgramData\CON")]          // legacy device names
    [InlineData(@"C:\ProgramData\nul.txt")]
    [InlineData(@"C:\ProgramData\Com1\logs")]
    [InlineData(@"C:\ProgramData\LPT9.log\x")]
    [InlineData(@"C:\ProgramData\aux ")]
    [InlineData(@"C:\ProgramData\logs.")]
    public void Unsafe_log_directories_are_refused(string? path)
        => Assert.NotEmpty(WindowsServiceHost.ValidateLogDirectory(path));

    [Theory]
    [InlineData(@"C:\ProgramData\HASM\logs")]
    [InlineData("D:/HASM/logs")]
    public void Local_fully_qualified_log_directories_are_accepted(string path)
        => Assert.Empty(WindowsServiceHost.ValidateLogDirectory(path));

    [Fact]
    public void Endpoint_defaults_certificate_is_not_a_binding_because_kestrel_ignores_it()
        => Assert.Contains(WindowsServiceHost.Validate(Cfg(("Kestrel:Endpoints:Https:Url", "https://localhost:8443"), ("Kestrel:EndpointDefaults:Certificate:Path", "c.pfx"), Good[2]), true), m => m.Contains("certificate"));

    [Theory]
    [InlineData("https://localhost")]
    [InlineData("https://*")]
    [InlineData("https://localhost:0")]
    [InlineData("https://localhost:70000")]
    public void Https_url_without_a_valid_explicit_port_is_refused(string url)
        => Assert.Contains(WindowsServiceHost.Validate(Cfg(("Kestrel:Endpoints:Https:Url", url), ("Kestrel:Endpoints:Https:Certificate:Path", "c.pfx"), Good[2]), true), m => m.Contains("explicit port"));

    [Theory]
    [InlineData("https://localhost:8443")]
    [InlineData("https://*:8443")]
    [InlineData("https://[::1]:8443")]
    public void Https_url_with_a_port_is_accepted(string url) => Assert.True(WindowsServiceHost.HasExplicitPort(url));

    [Fact]
    public void Log_limits_must_be_positive_numbers()
    {
        Assert.NotEmpty(WindowsServiceHost.Validate(Cfg(Good.Append(("Hasm:Service:LogRetainedDays", "0")).ToArray()), true));
        Assert.NotEmpty(WindowsServiceHost.Validate(Cfg(Good.Append(("Hasm:Service:LogMaxFileMegabytes", "x")).ToArray()), true));
        Assert.Empty(WindowsServiceHost.Validate(Cfg(Good.Append(("Hasm:Service:LogRetainedDays", "7")).ToArray()), true));
    }

    [Fact]
    public void Service_mode_disables_configuration_reload_so_endpoints_cannot_change_after_validation()
    {
        var dir = Path.Combine(Path.GetTempPath(), "hasm-svc-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllText(Path.Combine(dir, "appsettings.json"), "{}");
            static bool Reloads(string[] args, string dir)
            {
                var b = WebApplication.CreateBuilder(new WebApplicationOptions { Args = args, ContentRootPath = dir });
                var json = ((IConfigurationRoot)b.Configuration).Providers.OfType<Microsoft.Extensions.Configuration.Json.JsonConfigurationProvider>().ToList();
                Assert.NotEmpty(json);
                return json.Any(p => p.Source.ReloadOnChange);
            }
            Assert.True(Reloads([], dir));                                           // console default is unchanged
            Assert.False(Reloads(WindowsServiceHost.ServiceArgs([]), dir));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void Reparse_point_on_the_directory_or_any_parent_is_detected_string_level()
    {
        var path = @"C:\ProgramData\HASM\logs";
        Assert.Equal([path, @"C:\ProgramData\HASM", @"C:\ProgramData", @"C:\"], WindowsServiceHost.SelfAndAncestors(path));
        Assert.False(WindowsServiceHost.HasReparsePoint(path, _ => false));
        Assert.True(WindowsServiceHost.HasReparsePoint(path, d => d == path));
        Assert.True(WindowsServiceHost.HasReparsePoint(path, d => d == @"C:\ProgramData"));
        Assert.True(WindowsServiceHost.HasReparsePoint(path, d => d == @"C:\"));
    }

    [Fact]
    public void Messages_never_contain_configured_secrets()
    {
        var p = WindowsServiceHost.Validate(Cfg(("Kestrel:Endpoints:Http:Url", "http://localhost:5000"), ("Kestrel:Endpoints:Http:Certificate:Password", "TopSecret!")), true);
        Assert.DoesNotContain(p, m => m.Contains("TopSecret"));
    }

    private const int Write = 0x2, Read = 0x1 | 0x20, GenericWrite = 0x40000000, GenericAll = 0x10000000, WriteDac = 0x40000, Delete = 0x10000, Append = 0x4;
    private const string System_ = "S-1-5-18", Admins = "S-1-5-32-544", Svc = "S-1-5-21-1-2-3-1001";

    private static bool Protected(string owner, params (string sid, bool allow, int mask)[] e) => WindowsServiceHost.IsProtected(e.Select(x => new WindowsServiceHost.AclEntry(x.sid, x.allow, x.mask)), owner, Svc);

    [Fact]
    public void Acl_with_only_allowed_writers_and_read_only_others_is_protected()
        => Assert.True(Protected(Admins, (System_, true, Write), (Admins, true, Write | WriteDac), (Svc, true, Write | Append),
            ("S-1-5-32-545", true, Read), ("S-1-1-0", true, Read), ("S-1-1-0", false, Write), ("S-1-3-0", true, Write)));

    [Theory]
    [InlineData("S-1-1-0")]                      // Everyone
    [InlineData("S-1-5-11")]                     // Authenticated Users
    [InlineData("S-1-5-32-545")]                 // Users
    [InlineData("S-1-5-32-547")]                 // Power Users
    [InlineData("S-1-5-32-555")]                 // Remote Desktop Users
    [InlineData("S-1-5-21-9-8-7-513")]           // Domain Users
    [InlineData("S-1-15-2-1")]                   // ALL APPLICATION PACKAGES
    [InlineData("S-1-5-3")]                      // Batch
    [InlineData("S-1-5-13")]                     // Terminal Server Users
    [InlineData("S-1-5-7")]                      // Anonymous
    [InlineData("S-1-5-4")]                      // Interactive
    [InlineData("S-1-5-2")]                      // Network
    [InlineData("S-1-5-21-1-2-3-1002")]          // a single non-allowed local user
    public void Any_principal_outside_the_allow_list_with_write_is_refused(string sid)
        => Assert.False(Protected(Admins, (System_, true, Write), (sid, true, Write)));

    [Theory]
    [InlineData(GenericWrite)]
    [InlineData(GenericAll)]
    [InlineData(WriteDac)]
    [InlineData(Delete)]
    [InlineData(Append)]
    public void Generic_and_permission_changing_rights_count_as_write(int mask)
        => Assert.False(Protected(Admins, ("S-1-5-32-545", true, mask)));

    [Fact]
    public void Deny_entries_and_read_rights_of_other_principals_do_not_make_the_directory_unprotected()
        => Assert.True(Protected(System_, ("S-1-5-32-545", false, Write | GenericAll), ("S-1-5-32-545", true, Read)));

    [Theory]
    [InlineData("S-1-5-32-545")]
    [InlineData("S-1-5-21-1-2-3-1002")]
    [InlineData("S-1-3-0")]
    [InlineData("")]
    [InlineData(null)]
    public void Owner_must_be_system_administrators_or_the_service_account(string? owner)
        => Assert.False(WindowsServiceHost.IsProtected([new WindowsServiceHost.AclEntry(System_, true, Write)], owner, Svc));

    [Theory]
    [InlineData("S-1-5-18")]
    [InlineData("S-1-5-32-544")]
    [InlineData(Svc)]
    public void Allowed_owners_are_accepted(string owner)
        => Assert.True(WindowsServiceHost.IsProtected([new WindowsServiceHost.AclEntry(System_, true, Write)], owner, Svc));

    [Fact]
    public void The_service_account_is_allowed_only_when_it_is_the_configured_one()
        => Assert.False(WindowsServiceHost.IsProtected([new WindowsServiceHost.AclEntry(Svc, true, Write)], Admins, null));

    [Fact]
    public void Service_name_defaults_and_can_be_configured()
    {
        Assert.Equal("HASM", WindowsServiceHost.ServiceName(Cfg()));
        Assert.Equal("HASM-Preview", WindowsServiceHost.ServiceName(Cfg(("Hasm:Service:ServiceName", " HASM-Preview "))));
    }

    private static string TempDir() { var d = Path.Combine(Path.GetTempPath(), "hasm-svc-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(d); return d; }

    [Fact]
    public void Daily_file_logger_redacts_planted_secrets_in_messages_before_they_reach_the_file()
    {
        var dir = TempDir();
        try
        {
            using (var provider = new DailyFileLoggerProvider(dir))
            {
                var log = provider.CreateLogger("T");
                log.LogError("db failed Host=db;Password=Cnry-Pwd-7f3a91c2d8; auth Bearer Cnry-Tok-b81e44a9f0 {Q}", "?api_key=Cnry-Key-0d52c7e6aa");
                log.LogInformation("{Body}", "{\"password\":\"Cnry-Pwd-7f3a91c2d8\"}\r\nFAKE line");
            }
            var text = File.ReadAllText(Directory.GetFiles(dir, "hasm-*.log").Single());
            foreach (var c in new[] { "Cnry-Pwd-7f3a91c2d8", "Cnry-Tok-b81e44a9f0", "Cnry-Key-0d52c7e6aa" }) Assert.DoesNotContain(c, text);
            Assert.Equal(2, text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void Daily_file_logger_writes_information_and_above_with_exception_type_only_and_neutralises_line_breaks()
    {
        var dir = TempDir();
        try
        {
            using (var provider = new DailyFileLoggerProvider(dir))
            {
                var log = provider.CreateLogger("T");
                log.LogDebug("hidden");
                log.LogError(new InvalidOperationException("password=abc"), "visible\r\nFORGED line");
            }
            var text = File.ReadAllText(Directory.GetFiles(dir, "hasm-*.log").Single());
            Assert.Contains("visible\\r\\nFORGED line", text);   // S2: the central redactor escapes CR/LF visibly (still one physical line, asserted below)
            Assert.Single(text.Split('\n', StringSplitOptions.RemoveEmptyEntries));
            Assert.DoesNotContain("hidden", text);
            Assert.DoesNotContain("password=abc", text);
            Assert.Contains("InvalidOperationException", text);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void Daily_file_logger_caps_the_file_size()
    {
        var dir = TempDir();
        try
        {
            using (var provider = new DailyFileLoggerProvider(dir, maxFileBytes: 400))
            {
                var log = provider.CreateLogger("T");
                for (var i = 0; i < 50; i++) log.LogInformation("event number {I} with some padding text", i);
            }
            var f = Directory.GetFiles(dir, "hasm-*.log").Single();
            Assert.True(new FileInfo(f).Length < 800);
            Assert.Contains("LogCapped", File.ReadAllText(f));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void Daily_file_logger_prunes_old_files_but_only_matching_names()
    {
        var dir = TempDir();
        try
        {
            File.WriteAllText(Path.Combine(dir, "hasm-20000101.log"), "old");
            File.WriteAllText(Path.Combine(dir, "other.log"), "keep");
            using (var provider = new DailyFileLoggerProvider(dir, retainedDays: 14)) provider.CreateLogger("T").LogInformation("x");
            Assert.False(File.Exists(Path.Combine(dir, "hasm-20000101.log")));
            Assert.True(File.Exists(Path.Combine(dir, "other.log")));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void Daily_file_logger_stops_writing_when_revalidation_fails()
    {
        var dir = TempDir();
        try
        {
            using (var provider = new DailyFileLoggerProvider(dir, revalidate: () => throw new WindowsServiceConfigurationException("x")))
                provider.CreateLogger("T").LogInformation("x");
            Assert.Empty(Directory.GetFiles(dir));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Theory]
    [InlineData("CON", true)] [InlineData("con.txt", true)] [InlineData("Lpt1", true)] [InlineData("COM9.x.y", true)] [InlineData("CONOUT$", true)]
    [InlineData("name ", true)] [InlineData("name.", true)]
    [InlineData("console", false)] [InlineData("COM10", false)] [InlineData("logs", false)] [InlineData("my.com1", false)]
    public void Legacy_device_names_are_unsafe_segments_at_string_level(string seg, bool unsafeSegment)
        => Assert.Equal(unsafeSegment, WindowsServiceHost.IsUnsafeSegment(seg));

    [Fact]
    public void Ancestor_rule_checks_owner_and_removal_or_permission_rights_but_allows_create_rights()
    {
        bool A(string owner, params (string sid, bool allow, int mask)[] e) =>
            WindowsServiceHost.IsProtectedAncestor(e.Select(x => new WindowsServiceHost.AclEntry(x.sid, x.allow, x.mask)), owner, Svc);
        Assert.True(A(System_, ("S-1-5-32-545", true, Write | Append), (Admins, true, 0x1F01FF), ("S-1-5-32-545", true, Read)));   // Users may create, not remove
        Assert.False(A("S-1-5-21-1-2-3-1002", (System_, true, Write)));                 // squatted: owned by a user
        Assert.False(A(System_, ("S-1-5-21-1-2-3-1002", true, 0x40)));                  // DELETE_CHILD
        Assert.False(A(System_, ("S-1-5-32-545", true, Delete)));
        Assert.False(A(System_, ("S-1-5-32-545", true, WriteDac)));
        Assert.False(A(System_, ("S-1-5-32-545", true, 0x80000)));                      // WRITE_OWNER
        Assert.False(A(System_, ("S-1-5-32-545", true, GenericWrite)));
        Assert.False(A(System_, ("S-1-5-32-545", true, GenericAll)));
        Assert.True(A(System_, ("S-1-5-32-545", false, Delete | GenericAll)));          // deny ignored
        Assert.False(A("S-1-3-0", (System_, true, Write)));
    }

    private static bool CanSymlink(string dir)
    {
        try { Directory.CreateSymbolicLink(Path.Combine(dir, "probe"), dir); return true; } catch (Exception) { return false; }
    }

    [Fact]
    public void Ensure_refuses_a_symlinked_parent_before_creating_anything_and_a_symlinked_leaf()
    {
        var root = TempDir(); var real = TempDir();
        try
        {
            if (!CanSymlink(root)) return;
            var link = Path.Combine(root, "parent"); Directory.CreateSymbolicLink(link, real);
            Assert.Throws<WindowsServiceConfigurationException>(() => WindowsServiceHost.EnsureProtectedLogDirectory(Path.Combine(link, "logs"), null));
            Assert.Empty(Directory.GetFileSystemEntries(real));                       // nothing created in the target
            var leaf = Path.Combine(root, "leaf"); Directory.CreateSymbolicLink(leaf, real);
            Assert.Throws<WindowsServiceConfigurationException>(() => WindowsServiceHost.EnsureProtectedLogDirectory(leaf, null));
            WindowsServiceHost.EnsureProtectedLogDirectory(Path.Combine(root, "plain", "logs"), null);   // a plain path is created
            Assert.True(Directory.Exists(Path.Combine(root, "plain", "logs")));
        }
        finally { Directory.Delete(root, true); Directory.Delete(real, true); }
    }

    [Fact]
    public void A_symlinked_log_file_disables_logging_once_and_writes_nothing_to_the_target()
    {
        var dir = TempDir(); var targetDir = TempDir();
        try
        {
            if (!CanSymlink(dir)) return;
            var target = Path.Combine(targetDir, "victim.txt");
            File.CreateSymbolicLink(Path.Combine(dir, $"hasm-{DateTime.UtcNow:yyyyMMdd}.log"), target);
            var reasons = new List<string>();
            using (var provider = new DailyFileLoggerProvider(dir) { OnDisabled = reasons.Add })
            {
                var log = provider.CreateLogger("T");
                log.LogInformation("a"); log.LogInformation("b");
            }
            Assert.False(File.Exists(target));
            Assert.Single(reasons);
        }
        finally { Directory.Delete(dir, true); Directory.Delete(targetDir, true); }
    }

    [Fact]
    public void Failed_revalidation_is_surfaced_exactly_once_and_logging_stops()
    {
        var dir = TempDir();
        try
        {
            var reasons = new List<string>();
            using (var provider = new DailyFileLoggerProvider(dir, revalidate: () => throw new WindowsServiceConfigurationException("x")) { OnDisabled = reasons.Add })
            {
                var log = provider.CreateLogger("T");
                log.LogInformation("a"); log.LogInformation("b");
            }
            Assert.Single(reasons);
            Assert.Contains("no longer protected", reasons[0]);
            Assert.Empty(Directory.GetFiles(dir));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void Service_logging_keeps_only_the_protected_file_provider()
    {
        var dir = TempDir();
        try
        {
            var services = new Microsoft.Extensions.DependencyInjection.ServiceCollection();
            services.AddLogging(l =>
            {
                l.AddDebug(); l.AddConsole();                                           // stand-ins for the Event Log and other default providers
                using var provider = new DailyFileLoggerProvider(dir);
                WindowsServiceHost.ConfigureLogging(l, provider);
            });
            var descriptors = services.Where(d => d.ServiceType == typeof(ILoggerProvider)).ToList();
            Assert.Single(descriptors);
            Assert.Equal(typeof(DailyFileLoggerProvider), (descriptors[0].ImplementationInstance ?? throw new Xunit.Sdk.XunitException("instance")).GetType());
        }
        finally { Directory.Delete(dir, true); }
    }
}
