using System.Diagnostics;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// Command-line wiring of <c>identity-tag</c> (reviewed form), <c>identity-retag</c> and <c>identity-verify</c> (review L-11), run as the real binary against an unreachable database and NO key directory: a usage error prints
/// the usage text; a well-formed command passes argument parsing and stops at the missing key directory before anything is read or written. No PostgreSQL is involved.
/// </summary>
public sealed class IdentityAdminCliTests
{
    private static string AdminDll()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        var configuration = dir.Parent!.Name;
        for (var d = dir; d is not null; d = d.Parent)
        {
            var candidate = Path.Combine(d.FullName, "src", "backend", "Hasm.Admin", "bin", configuration, dir.Name, "Hasm.Admin.dll");
            if (File.Exists(candidate)) return candidate;
        }
        throw new FileNotFoundException("Hasm.Admin.dll was not built.");
    }

    private static (int Exit, string Out, string Err) Run(params string[] args)
    {
        var info = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        info.ArgumentList.Add(AdminDll());
        foreach (var a in args) info.ArgumentList.Add(a);
        foreach (var key in info.Environment.Keys.Where(k => k.StartsWith("Hasm__", StringComparison.OrdinalIgnoreCase)).ToList()) info.Environment.Remove(key);
        // A configuration that is valid but unreachable (nothing listens on loopback port 1): no real database or credential is involved.
        info.Environment["Hasm__Database__Host"] = "127.0.0.1";
        info.Environment["Hasm__Database__Port"] = "1";
        info.Environment["Hasm__Database__SystemDatabaseName"] = "hasm_cli_test_system";
        info.Environment["Hasm__Database__Username"] = "hasm_cli_test_rt";
        info.Environment["Hasm__Database__Password"] = "x";
        info.Environment["Hasm__Database__AdminUsername"] = "hasm_cli_test_admin";
        info.Environment["Hasm__Database__AdminPassword"] = "x";
        info.Environment["Hasm__Database__RoleAdminUsername"] = "hasm_cli_test_roleadmin";
        info.Environment["Hasm__Database__RoleAdminPassword"] = "x";
        info.Environment["Hasm__Database__AllowInsecureTransport"] = "true";
        info.Environment["Hasm__Database__SslMode"] = "Disable";
        using var p = Process.Start(info)!;
        var o = p.StandardOutput.ReadToEndAsync();
        var e = p.StandardError.ReadToEndAsync();
        Assert.True(p.WaitForExit(120_000), "Hasm.Admin did not exit");
        return (p.ExitCode, o.Result, e.Result);
    }


    private static readonly string Hash = new('a', 64);
    private const string KeyDirectory = "KeyDirectory is required";

    [Fact]
    public void The_bare_and_confirm_reviewed_identity_tag_are_refused_with_the_pinned_words()
    {
        foreach (var args in new[] { new[] { "identity-tag" }, ["identity-tag", "--confirm-reviewed"] })
        {
            var r = Run(args);
            Assert.NotEqual(0, r.Exit);
            Assert.Contains("OD-3", r.Err); Assert.Contains("S-2c", r.Err); Assert.Contains("--report-hash", r.Err);
        }
    }

    [Fact]
    public void The_reviewed_identity_tag_needs_the_hash_the_file_and_the_named_operator_and_then_stops_at_the_missing_key_directory()
    {
        Assert.Contains(KeyDirectory, Run("identity-tag", "--report-hash", Hash, "--dispositions", "/tmp/d.txt", "--operator", "ops.reviewer").Err);
        foreach (var bad in new[]
        {
            new[] { "identity-tag", "--report-hash", Hash, "--dispositions", "/tmp/d.txt" },                                           // no operator
            ["identity-tag", "--report-hash", Hash, "--dispositions", "/tmp/d.txt", "--operator"],
            ["identity-tag", "--report-hash", Hash, "--dispositions", "/tmp/d.txt", "--operator", " "],
            ["identity-tag", "--report-hash", new string('a', 63), "--dispositions", "/tmp/d.txt", "--operator", "x"],               // malformed hash
            ["identity-tag", "--report-hash", new string('g', 64), "--dispositions", "/tmp/d.txt", "--operator", "x"],
            ["identity-tag", "--dispositions", "/tmp/d.txt", "--report-hash", Hash, "--operator", "x"],                              // wrong order
        })
        {
            var r = Run(bad);
            Assert.NotEqual(0, r.Exit);
            Assert.DoesNotContain(KeyDirectory, r.Err);
        }
    }

    [Fact]
    public void Identity_retag_requires_the_named_operator_and_identity_verify_takes_no_argument()
    {
        Assert.Contains(KeyDirectory, Run("identity-retag", "--operator", "ops.rotator").Err);
        foreach (var bad in new[] { new[] { "identity-retag" }, ["identity-retag", "--operator"], ["identity-retag", "--operator", " "], ["identity-retag", "ops.rotator"], ["identity-verify", "extra"] })
        {
            var r = Run(bad);
            Assert.NotEqual(0, r.Exit);
            Assert.DoesNotContain(KeyDirectory, r.Err);
        }
        Assert.Contains(KeyDirectory, Run("identity-verify").Err);
    }
}
