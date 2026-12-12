using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Hasm.Infrastructure.Updates;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// The <c>Hasm.Admin update-verify</c> and <c>update-preflight</c> command lines (M-3 and L-1 of the batch 9 review), run as the real binary in its own process. No database is used: the
/// configuration points at a closed loopback port, so every fact that cannot be read must end in a refusal, and nothing may be written.
/// </summary>
public sealed class UpdateAdminCliTests : IDisposable
{
    private readonly string temp = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "hasm-cli-" + Guid.NewGuid().ToString("N"))).FullName;
    private readonly (string Id, ECDsa Key, string Pem) publisher = UpdateSigningKeys.Generate();
    public void Dispose() { publisher.Key.Dispose(); try { Directory.Delete(temp, true); } catch (Exception) { } }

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

    private (string Package, string Trust) Files()
    {
        var payload = Encoding.UTF8.GetBytes("backend-binary-bytes");
        var manifest = new Dictionary<string, object>
        {
            ["formatVersion"] = 1, ["product"] = "hasm", ["version"] = "1.2.0", ["buildId"] = "b1", ["createdUtc"] = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero), ["signingKeyId"] = publisher.Id,
            ["upgradeFrom"] = new { min = "1.0.0", max = "1.1.9" }, ["platforms"] = new[] { "win-x64" },
            ["database"] = new { systemLevel = 1, companyLevel = 2, migrations = new[] { new { database = "system", name = "s1", checksum = "aa" }, new { database = "company", name = "c1", checksum = "bb" }, new { database = "company", name = "c2", checksum = "cc" } } },
            ["postgresMajorVersions"] = new[] { 16, 17 },
            ["apiCompatibility"] = new { level = 3, desktopClients = new { min = "1.0.0", max = "1.2.0" } },
            ["trust"] = new { version = 2, keys = new[] { new { keyId = publisher.Id, publicKeyPem = publisher.Pem, status = "active" } } },
            ["entries"] = new[] { new { path = "payload/win-x64/api.bin", size = (long)payload.Length, sha256 = Convert.ToHexStringLower(SHA256.HashData(payload)), platform = "win-x64" } },
        };
        var json = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
        var manifestBytes = JsonSerializer.SerializeToUtf8Bytes(manifest, json);
        var package = Path.Combine(temp, "p.hup");
        using (var fs = File.Create(package))
        using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
        {
            void Add(string n, byte[] b) { using var s = zip.CreateEntry(n, CompressionLevel.Optimal).Open(); s.Write(b); }
            Add(UpdatePackageVerifier.ManifestName, manifestBytes);
            Add(UpdatePackageVerifier.SignatureName, UpdateSigningKeys.Sign(publisher.Key, publisher.Id, manifestBytes).ToBytes());
            Add("payload/win-x64/api.bin", payload);
        }
        var trust = Path.Combine(temp, "trust.json");
        File.WriteAllBytes(trust, JsonSerializer.SerializeToUtf8Bytes(new { version = 1, keys = new[] { new { keyId = publisher.Id, publicKeyPem = publisher.Pem, status = "active" } } }, json));
        return (package, trust);
    }

    private string[] Snapshot() => [.. Directory.EnumerateFileSystemEntries(temp, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal).Select(f => f + "|" + (File.Exists(f) ? new FileInfo(f).Length : -1))];

    [Fact]
    public void Update_verify_rejects_the_preflight_only_options()
    {
        var (pkg, trust) = Files();
        var install = Path.Combine(temp, "install");
        foreach (var extra in new[] { new[] { "--install-dir", install }, ["--db-space-ack", "yes, 10 GB free"] })
        {
            var r = Run(["update-verify", pkg, "--trust", trust, .. extra]);
            Assert.Equal(2, r.Exit);
            Assert.Contains("Usage:", r.Err);
        }
        Assert.False(Directory.Exists(install));
    }

    [Fact]
    public void Update_verify_still_verifies_with_stated_facts()
    {
        var (pkg, trust) = Files();
        var r = Run("update-verify", pkg, "--trust", trust, "--platform", "win-x64", "--postgres-major", "16");
        Assert.Equal(0, r.Exit);
        Assert.Contains("Verified: package version 1.2.0", r.Out);
    }

    [Fact]
    public void Update_preflight_usage_errors_exit_2_and_the_usage_names_the_new_options()
    {
        var (pkg, trust) = Files();
        var bad = new[]
        {
            new[] { "update-preflight" }, ["update-preflight", pkg], ["update-preflight", "relative.hup", "--trust", trust],
            ["update-preflight", pkg, "--trust", "relative-trust.json"],
            ["update-preflight", pkg, "--trust", trust, "--install-dir", "relative"],
            ["update-preflight", pkg, "--trust", trust, "--install-dir"],
            ["update-preflight", pkg, "--trust", trust, "--db-space-ack", " "],
            ["update-preflight", pkg, "--trust", trust, "--install-dir", Path.Combine(temp, "a"), "--install-dir", Path.Combine(temp, "b")],
            ["update-preflight", pkg, "--trust", trust, "--unknown", "x"],
        };
        foreach (var args in bad)
        {
            var r = Run(args);
            Assert.Equal(2, r.Exit);
            Assert.Contains("Usage:", r.Err);
            Assert.Contains("--install-dir", r.Err);
            Assert.Contains("--db-space-ack", r.Err);
        }
    }

    [Fact]
    public void An_unreadable_trust_file_or_package_is_refused_without_touching_anything()
    {
        var (pkg, trust) = Files();
        var install = Path.Combine(temp, "install");
        var before = Snapshot();
        var noTrust = Run("update-preflight", pkg, "--trust", Path.Combine(temp, "missing-trust.json"), "--install-dir", install, "--db-space-ack", "ok");
        Assert.Equal(1, noTrust.Exit);
        Assert.Contains("Refused: file_unreadable. Nothing was changed.", noTrust.Err);
        var noPkg = Run("update-preflight", Path.Combine(temp, "missing.hup"), "--trust", trust, "--install-dir", install);
        Assert.Equal(1, noPkg.Exit);
        Assert.Contains("Refused:", noPkg.Err);
        Assert.Contains("Nothing was changed.", noPkg.Err);
        Assert.False(Directory.Exists(install));
        Assert.Equal(before, Snapshot());
    }

    [Fact]
    public void Unreadable_live_facts_are_a_refusal_never_a_pass_and_nothing_is_written()
    {
        var (pkg, trust) = Files();
        var install = Path.Combine(temp, "install");
        var before = Snapshot();
        foreach (var extra in new[] { Array.Empty<string>(), ["--install-dir", install, "--db-space-ack", "ok"] })
        {
            var r = Run(["update-preflight", pkg, "--trust", trust, .. extra]);
            Assert.Equal(1, r.Exit);
            Assert.Contains("Refused:", r.Err);
            Assert.DoesNotContain("Preflight ok", r.Out);
            Assert.Contains("Nothing was changed.", r.Out + r.Err);
        }
        Assert.False(Directory.Exists(install));
        Assert.Equal(before, Snapshot());
    }
}
