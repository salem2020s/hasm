using System.Text.RegularExpressions;
using Xunit;

namespace Hasm.Infrastructure.Tests.Lw20;

/// <summary>
/// LW-M20 M-E/M-F: static pins of the Linux deployment templates (deploy/linux) and scripts (scripts/linux). Files are read as text; nothing is executed (no systemd, no root, no network).
/// Real behaviour on a Linux server is NOT VERIFIED (T-LNX-006 is the owner's or Cloud's).
/// </summary>
public sealed class LinuxDeploymentFilesTests
{
    private static string Root()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "src", "backend", "Hasm.slnx"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("repository root not found");
    }

    private static string Read(params string[] parts) => File.ReadAllText(Path.Combine([Root(), .. parts]));

    [Theory]
    [InlineData("NoNewPrivileges=true")]
    [InlineData("PrivateTmp=true")]
    [InlineData("ProtectSystem=strict")]
    [InlineData("ProtectHome=true")]
    [InlineData("User=hasm")]
    [InlineData("EnvironmentFile=/etc/hasm/api.env")]
    [InlineData("Environment=ASPNETCORE_URLS=http://127.0.0.1:5000")]
    [InlineData("Restart=on-failure")]
    [InlineData("UMask=0077")]
    public void Api_unit_has_the_hardening_and_loopback_binding(string line)
    {
        var lines = Read("deploy", "linux", "hasm-api.service").Split('\n').Select(l => l.TrimEnd('\r'));
        Assert.Contains(line, lines);
    }

    [Fact]
    public void Api_unit_never_binds_a_public_address_and_holds_no_secret()
    {
        var unit = Read("deploy", "linux", "hasm-api.service");
        Assert.DoesNotContain("0.0.0.0", unit, StringComparison.Ordinal);
        var settings = string.Join('\n', unit.Split('\n').Where(l => !l.TrimStart().StartsWith('#')));   // comments may say "secrets"; settings must carry none
        Assert.DoesNotMatch(new Regex("(?i)password|secret|token"), settings);
        Assert.DoesNotContain("ASPNETCORE_FORWARDEDHEADERS_ENABLED", unit, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("api.env.example")]
    [InlineData("admin.env.example")]
    public void Env_examples_carry_placeholders_only_and_require_a_validating_tls_mode(string file)
    {
        var text = Read("deploy", "linux", file);
        foreach (var l in text.Split('\n').Select(x => x.TrimEnd('\r')).Where(x => Regex.IsMatch(x, "^Hasm__Database__(Admin)?Password=")))
            Assert.Matches("=<[^>]+>$", l);
        Assert.Contains("Hasm__Database__SslMode=VerifyFull", text, StringComparison.Ordinal);
        Assert.DoesNotContain("AllowInsecureTransport=true", text, StringComparison.Ordinal);
        Assert.DoesNotMatch("BEGIN (RSA |EC )?PRIVATE KEY", text);
    }

    [Fact]
    public void Api_env_example_does_not_contain_the_privileged_database_account()
    {
        var text = Read("deploy", "linux", "api.env.example");
        Assert.DoesNotContain("AdminUsername", text, StringComparison.Ordinal);
        Assert.DoesNotContain("AdminPassword", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Nginx_template_sets_the_client_address_redirects_http_and_limits_tls()
    {
        var text = Read("deploy", "linux", "nginx-hasm.conf.template");
        Assert.Contains("proxy_set_header X-Forwarded-For $remote_addr;", text, StringComparison.Ordinal);
        Assert.DoesNotContain("$proxy_add_x_forwarded_for", text, StringComparison.Ordinal);
        Assert.Contains("return 301 https://$host$request_uri;", text, StringComparison.Ordinal);
        Assert.Contains("ssl_protocols       TLSv1.2 TLSv1.3;", text, StringComparison.Ordinal);
        Assert.Contains("proxy_pass http://127.0.0.1:5000;", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Backup_units_run_the_admin_commands_of_the_reference_and_the_monitor_is_read_only()
    {
        Assert.Contains("backup-run /srv/hasm-backups", Read("deploy", "linux", "hasm-backup.service"), StringComparison.Ordinal);
        Assert.Contains("Persistent=true", Read("deploy", "linux", "hasm-backup.timer"), StringComparison.Ordinal);
        var status = Read("deploy", "linux", "hasm-backup-status.service");
        Assert.Contains("backup-status /srv/hasm-backups", status, StringComparison.Ordinal);
        Assert.Contains("ReadOnlyPaths=/srv/hasm-backups", status, StringComparison.Ordinal);
        Assert.DoesNotContain("EnvironmentFile", status, StringComparison.Ordinal);   // backup-status needs no database settings
    }

    [Fact]
    public void Backup_unit_wants_the_network_it_is_ordered_after()
    {
        var lines = Read("deploy", "linux", "hasm-backup.service").Split('\n').Select(l => l.TrimEnd('\r')).ToList();
        Assert.Contains("After=network-online.target", lines);
        Assert.Contains("Wants=network-online.target", lines);
    }

    [Fact]
    public void Package_builder_writes_a_nul_safe_sorted_manifest_and_refuses_unrepresentable_files()
    {
        var text = Read("scripts", "linux", "build-package.sh");
        Assert.Contains("-print0 | LC_ALL=C sort -z | xargs -0", text, StringComparison.Ordinal);
        Assert.DoesNotContain("xargs sha256sum", text, StringComparison.Ordinal);
        Assert.Contains("a file name contains a newline", text, StringComparison.Ordinal);
        Assert.Contains("symlink or special file", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Install_script_verifies_the_manifest_before_the_first_action_and_is_not_authenticity()
    {
        var text = Read("scripts", "linux", "install-layout.sh");
        var verifyCall = text.IndexOf("\nverify_package\n", StringComparison.Ordinal);
        Assert.True(verifyCall > 0, "verify_package must be called");
        foreach (var action in new[] { "\nrun() {", "id -u", "useradd", "run install", "run rm", "run cp" })
            Assert.True(text.IndexOf(action, StringComparison.Ordinal) > verifyCall, $"'{action}' must come after verification");
        Assert.Contains("sha256sum --check --strict", text, StringComparison.Ordinal);
        Assert.Contains("NOT authenticity", text, StringComparison.Ordinal);
        Assert.Contains("exit 4", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Tmpfiles_keeps_every_secret_directory_private_to_the_service_account()
    {
        var rows = Read("deploy", "linux", "hasm-tmpfiles.conf").Split('\n').Select(l => l.Trim()).Where(l => l.StartsWith("d ", StringComparison.Ordinal)).ToList();
        foreach (var dir in new[] { "/var/lib/hasm/keys", "/var/lib/hasm/keys/encryption", "/var/lib/hasm/keys/audit", "/var/lib/hasm/keys/backup-signing", "/var/lib/hasm/attachments", "/var/lib/hasm/company-credentials", "/srv/hasm-backups" })
            Assert.Contains(rows, r => Regex.IsMatch(r, $"^d {Regex.Escape(dir)} +0700 +hasm +hasm"));
        Assert.Contains(rows, r => Regex.IsMatch(r, "^d /etc/hasm +0750 +root +hasm"));
    }

    [Fact]
    public void Env_directory_settings_match_the_tmpfiles_directories()
    {
        var env = Read("deploy", "linux", "api.env.example");
        var tmp = Read("deploy", "linux", "hasm-tmpfiles.conf");
        foreach (Match m in Regex.Matches(env, @"^Hasm__(?:Attachments__StorageDirectory|Encryption__KeyDirectory|Audit__KeyDirectory|Audit__CheckpointDirectory|Database__CompanyCredentialDirectory)=(/\S+)$", RegexOptions.Multiline))
            Assert.Contains($" {m.Groups[1].Value} ", tmp, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("build-package.sh")]
    [InlineData("install-layout.sh")]
    [InlineData("check-postgres.sh")]
    public void Scripts_fail_on_error_never_eval_and_never_touch_the_network(string file)
    {
        var text = Read("scripts", "linux", file);
        Assert.Contains("set -euo pipefail", text, StringComparison.Ordinal);
        Assert.DoesNotMatch(@"(?m)^\s*(eval|source)\s", text);
        Assert.DoesNotMatch(@"\b(curl|wget|nc|ssh|scp)\b", text);
    }

    [Fact]
    public void Install_script_never_starts_or_enables_a_service_and_never_overwrites_a_real_env_file()
    {
        var text = Read("scripts", "linux", "install-layout.sh");
        Assert.DoesNotMatch(@"(?m)^\s*run systemctl (enable|start|restart)", text);
        Assert.Contains("kept existing /etc/hasm/$real", text, StringComparison.Ordinal);
        Assert.DoesNotMatch(@"install[^\n]*""/etc/hasm/\$real""", text);
    }

    [Fact]
    public void Check_script_reads_env_lines_as_data_and_refuses_non_validating_tls()
    {
        var text = Read("scripts", "linux", "check-postgres.sh");
        Assert.Contains("postgres-preflight", text, StringComparison.Ordinal);
        Assert.Contains("VerifyFull|VerifyCA", text, StringComparison.Ordinal);
        Assert.Contains("AllowInsecureTransport", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Package_script_refuses_secret_looking_files()
    {
        var text = Read("scripts", "linux", "build-package.sh");
        Assert.Contains("secret-looking file", text, StringComparison.Ordinal);
        Assert.Contains("--no-restore", text, StringComparison.Ordinal);
    }
}
