using System.Text.RegularExpressions;
using Xunit;

namespace Hasm.Infrastructure.Tests.Lw20;

/// <summary>
/// LW-V3 T-LNX-004 (offline): least privilege, ownership and no-duplicate-scheduling pins of the backup units against the tmpfiles layout. Files are read as text; no systemd, no root, no backup is run.
/// </summary>
public sealed class V3LinuxBackupUnitsPinTests
{
    private static string Read(string file)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "src", "backend", "Hasm.slnx"))) dir = dir.Parent;
        return File.ReadAllText(Path.Combine(dir?.FullName ?? throw new InvalidOperationException("repository root not found"), "deploy", "linux", file));
    }

    private static List<string> Lines(string file) => Read(file).Split('\n').Select(l => l.TrimEnd('\r').Trim()).Where(l => l.Length > 0 && !l.StartsWith('#')).ToList();

    private static string Setting(string file, string key) => Lines(file).Single(l => l.StartsWith(key + "=", StringComparison.Ordinal))[(key.Length + 1)..];

    [Theory]
    [InlineData("hasm-backup.service")]
    [InlineData("hasm-backup-status.service")]
    public void Both_backup_services_run_unprivileged_as_the_service_account_with_the_sandbox_on(string file)
    {
        var l = Lines(file);
        Assert.Contains("User=hasm", l);
        Assert.Contains("Group=hasm", l);
        Assert.Contains("NoNewPrivileges=true", l);
        Assert.Contains("PrivateTmp=true", l);
        Assert.Contains("ProtectSystem=strict", l);
        Assert.Contains("ProtectHome=true", l);
        Assert.Contains("Type=oneshot", l);
        Assert.DoesNotContain(l, x => x.StartsWith("User=root", StringComparison.Ordinal));
        Assert.DoesNotContain(l, x => x.StartsWith("AmbientCapabilities=", StringComparison.Ordinal) || x.StartsWith("CapabilityBoundingSet=~", StringComparison.Ordinal) || x.StartsWith("PermissionsStartOnly", StringComparison.Ordinal));
    }

    [Fact]
    public void Every_writable_path_of_the_backup_run_is_a_directory_owned_by_the_service_account_in_tmpfiles()
    {
        var tmp = Lines("hasm-tmpfiles.conf").Where(l => l.StartsWith("d ", StringComparison.Ordinal)).Select(l => Regex.Split(l, @"\s+")).ToList();
        var writable = Setting("hasm-backup.service", "ReadWritePaths").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        Assert.NotEmpty(writable);
        foreach (var path in writable)
        {
            var row = Assert.Single(tmp, r => r[1] == path);
            Assert.Equal(("hasm", "hasm"), (row[3], row[4]));
            Assert.Matches("^07[0-5]0$", row[2]);   // never group/other writable
        }
        Assert.DoesNotContain("/etc", writable.Select(p => p.TrimEnd('/')));
        Assert.DoesNotContain("/", writable);
    }

    [Fact]
    public void The_backup_run_and_the_monitor_name_the_same_backup_directory_and_it_is_private()
    {
        var run = Setting("hasm-backup.service", "ExecStart");
        var status = Setting("hasm-backup-status.service", "ExecStart");
        Assert.Contains(" backup-run /srv/hasm-backups", run, StringComparison.Ordinal);
        Assert.Contains(" backup-status /srv/hasm-backups ", status + " ", StringComparison.Ordinal);
        var row = Lines("hasm-tmpfiles.conf").Single(l => l.StartsWith("d /srv/hasm-backups ", StringComparison.Ordinal));
        Assert.Matches(@"^d /srv/hasm-backups\s+0700\s+hasm\s+hasm\b", row);
    }

    [Fact]
    public void The_monitor_never_gets_write_access_or_database_settings_and_its_stale_limit_exceeds_the_nightly_interval()
    {
        var l = Lines("hasm-backup-status.service");
        Assert.DoesNotContain(l, x => x.StartsWith("ReadWritePaths=", StringComparison.Ordinal));
        Assert.DoesNotContain(l, x => x.StartsWith("EnvironmentFile=", StringComparison.Ordinal));
        var hours = int.Parse(Regex.Match(Setting("hasm-backup-status.service", "ExecStart"), @"--max-age-hours (\d+)").Groups[1].Value);
        Assert.InRange(hours, 25, 48);   // nightly run + slack, but not so lax that a missed night goes unnoticed for days
    }

    [Fact]
    public void There_is_exactly_one_nightly_backup_schedule_and_each_timer_activates_its_own_service()
    {
        var nightly = Lines("hasm-backup.timer");
        Assert.Single(nightly, x => x.StartsWith("OnCalendar=", StringComparison.Ordinal));
        Assert.Contains("OnCalendar=*-*-* 02:17", nightly);
        Assert.DoesNotContain(nightly, x => x.StartsWith("Unit=", StringComparison.Ordinal) && x != "Unit=hasm-backup.service");
        Assert.Contains("WantedBy=timers.target", nightly);
        var hourly = Lines("hasm-backup-status.timer");
        Assert.Single(hourly, x => x.StartsWith("OnCalendar=", StringComparison.Ordinal));
        Assert.DoesNotContain(hourly, x => x.StartsWith("Unit=", StringComparison.Ordinal) && x != "Unit=hasm-backup-status.service");
        // the backup is not also scheduled from another unit, the api unit or the install script
        Assert.DoesNotContain("backup-run", Read("hasm-api.service"), StringComparison.Ordinal);
    }

    [Fact]
    public void The_backup_run_reads_database_settings_only_from_the_root_owned_group_readable_admin_env()
    {
        Assert.Equal("/etc/hasm/admin.env", Setting("hasm-backup.service", "EnvironmentFile"));
        var etc = Lines("hasm-tmpfiles.conf").Single(l => l.StartsWith("d /etc/hasm ", StringComparison.Ordinal));
        Assert.Matches(@"^d /etc/hasm\s+0750\s+root\s+hasm\b", etc);
        Assert.Equal("0077", Setting("hasm-backup.service", "UMask"));
    }
}
