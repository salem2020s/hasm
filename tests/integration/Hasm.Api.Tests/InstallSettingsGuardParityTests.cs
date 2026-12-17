using System.Text;
using Hasm.Api.Hosting;
using Hasm.Infrastructure.Configuration;
using Hasm.Infrastructure.Installer;
using Microsoft.Extensions.Configuration;

namespace Hasm.Api.Tests;

/// <summary>CLOUD-OPS-1 C22 (E4-SEC-1): the settings file the installer would write is accepted by the REAL start-up guards (strict production, Windows Service host, database options); pure, no database, no host started.</summary>
public class InstallSettingsGuardParityTests
{
    private static readonly InstallLayout Layout = InstallLayout.Resolve(new LayoutRequest(@"C:\Program Files\HASM", @"C:\ProgramData\HASM", ProgramFilesBases: [@"C:\Program Files"])).Layout!;

    private static IConfiguration Load(byte[] json) => new ConfigurationBuilder().AddJsonStream(new MemoryStream(json)).Build();

    private static byte[] Built(string sslMode = "VerifyFull") =>
        InstallSettingsBuilder.Build(Layout, new InstallSettingsRequest(["hasm.example.com", "hasm"], "0.0.0.0", 7241, "hasm.example.com", false, "db.example.com", 5432, "hasm_system", sslMode, null)).Bytes!;

    [Fact]
    public void The_written_settings_pass_the_strict_production_guard_and_the_service_host_validation()
    {
        var cfg = Load(Built());
        Assert.Empty(ProductionConfigGuard.Validate(cfg, serviceMode: true));
        Assert.True(ProductionConfigGuard.HasRestrictedHosts(cfg["AllowedHosts"]));
        Assert.Empty(WindowsServiceHost.Validate(cfg, serviceMode: true));
        Assert.Equal(Layout.ServiceName, WindowsServiceHost.ServiceName(cfg));
    }

    [Fact]
    public void The_database_section_loads_into_options_with_validated_transport_and_no_credential()
    {
        var opts = HasmDatabaseOptions.FromConfiguration(Load(Built()));
        Assert.Equal("db.example.com", opts.Host); Assert.Equal(5432, opts.Port); Assert.False(opts.AllowInsecureTransport);
        Assert.Null(opts.Password); Assert.Null(opts.AdminPassword); Assert.Null(opts.Username);
        Assert.DoesNotContain(opts.Validate(requireAdmin: false), e => e.Contains("SslMode", StringComparison.Ordinal));
    }

    [Fact]
    public void A_settings_file_with_a_wildcard_host_would_be_refused_by_the_guard_which_is_why_the_builder_never_emits_one()
    {
        var wild = Encoding.UTF8.GetString(Built()).Replace("hasm.example.com;hasm;localhost", "*");
        Assert.NotEmpty(ProductionConfigGuard.Validate(Load(Encoding.UTF8.GetBytes(wild)), serviceMode: true));
        Assert.Null(InstallSettingsBuilder.Build(Layout, new InstallSettingsRequest(["*"], "0.0.0.0", 7241, "x", false, "db.example.com", 5432, "hasm_system", "VerifyFull", null)).Bytes);
    }
}
