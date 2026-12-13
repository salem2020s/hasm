using System.Security.Cryptography;
using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.Diagnostics;
using Hasm.Infrastructure.Security;
using Xunit;

namespace Hasm.Infrastructure.Tests;

/// <summary>Phase 4.6 S7: key-rotation-check is a read-only dry run that never prints key material (canary in every path).</summary>
public sealed class KeyRotationCheckTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "hasm-krc-" + Guid.NewGuid().ToString("N"));
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 0, 0, 0, TimeSpan.Zero);
    private readonly List<string> canaries = [];
    private readonly List<string> keyTexts = [];

    public KeyRotationCheckTests() { Directory.CreateDirectory(root); }
    public void Dispose() { try { Directory.Delete(root, true); } catch (IOException) { } }

    private string Dir(string name)
    {
        var d = Path.Combine(root, name);
        if (OperatingSystem.IsWindows()) Directory.CreateDirectory(d); else Directory.CreateDirectory(d, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        return d;
    }

    private void Key(string dir, string id, string ext, int ageDays, int bytes = 32, UnixFileMode? mode = null)
    {
        var raw = RandomNumberGenerator.GetBytes(bytes);
        var b64 = Convert.ToBase64String(raw);
        var hex = Convert.ToHexString(raw);
        foreach (var t in new[] { b64, hex, hex.ToLowerInvariant() }) { canaries.Add(t); canaries.Add(t[..16]); canaries.Add(t[^16..]); }
        keyTexts.Add(b64);
        var path = Path.Combine(dir, id + ext);
        AuditFilePermissions.CreateOwnerOnlyFile(path, System.Text.Encoding.ASCII.GetBytes(b64 + "\n"));
        File.SetLastWriteTimeUtc(path, Now.UtcDateTime.AddDays(-ageDays));
        if (mode is { } m && !OperatingSystem.IsWindows()) File.SetUnixFileMode(path, m);
    }

    private (int Code, string Out, string Err) Run(string? dir, string? active, int maxAge = 365, string[]? previous = null, bool skipPerm = false)
    {
        var o = new StringWriter(); var e = new StringWriter();
        var code = KeyRotationCheck.Run([new("audit-mac-keys", dir, active, ".hkey", AuditKeyRing.IsValidKeyId, skipPerm, previous ?? [])], Now, maxAge, o, e);
        return (code, o.ToString(), e.ToString());
    }

    private void AssertNoMaterial(params string[] texts)
    {
        foreach (var t in texts) foreach (var c in canaries) Assert.DoesNotContain(c, t, StringComparison.OrdinalIgnoreCase);
        foreach (var t in texts) foreach (var k in keyTexts) for (var i = 0; i + 20 <= k.Length; i++) Assert.DoesNotContain(k.Substring(i, 20), t, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Canary_detector_catches_a_20_char_key_fragment_and_a_directory_path()
    {
        var d = Dir("m"); Key(d, "k1", ".hkey", 1);
        var leak1 = "x " + keyTexts[0][3..23] + " y";
        Assert.ThrowsAny<Xunit.Sdk.XunitException>(() => AssertNoMaterial(leak1));
        var (_, o, e) = Run(d, "k1");
        Assert.DoesNotContain(d, o + e);
        Assert.ThrowsAny<Xunit.Sdk.XunitException>(() => Assert.DoesNotContain(d, o + e + "dir " + d));
    }

    [Fact]
    public void Active_key_with_open_permissions_is_exit_3_but_a_retained_one_is_exit_8()
    {
        if (OperatingSystem.IsWindows()) return;
        var open = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.OtherRead;
        var d = Dir("n"); Key(d, "k1", ".hkey", 1, mode: open); Key(d, "k2", ".hkey", 1);
        var (code, o, _) = Run(d, "k1");
        Assert.Equal(KeyRotationCheck.BadConfig, code); Assert.Contains("active_key_unusable", o);
        var (code2, o2, _) = Run(d, "k2");
        Assert.Equal(KeyRotationCheck.Advisories, code2); Assert.Contains("Key k1:", o2); Assert.Contains("permissions_open", o2);
    }

    [Fact]
    public void Insecure_permissions_switch_is_an_advisory_not_ok()
    {
        var d = Dir("o"); Key(d, "k1", ".hkey", 1);
        var (code, o, _) = Run(d, "k1", skipPerm: true);
        Assert.Equal(KeyRotationCheck.Advisories, code); Assert.Contains("insecure_permissions_switch_set", o);
    }

    [Fact]
    public void Control_character_names_and_fifos_are_never_listed_or_opened()
    {
        if (OperatingSystem.IsWindows()) return;
        var d = Dir("p"); Key(d, "k1", ".hkey", 1);
        File.WriteAllText(Path.Combine(d, "k2\n.hkey"), "x");
        var psi = new System.Diagnostics.ProcessStartInfo("mkfifo", Path.Combine(d, "k3.hkey")) { RedirectStandardError = true };
        var made = false;
        try { using var pr = System.Diagnostics.Process.Start(psi)!; pr.WaitForExit(); made = pr.ExitCode == 0; } catch (Exception) { }
        var (code, o, _) = Run(d, "k1");
        Assert.DoesNotContain("k2", o);
        if (made) { Assert.Contains("Key k3:", o); Assert.Contains("unreadable_or_invalid", o); }
        Assert.Equal(KeyRotationCheck.Advisories, made ? code : KeyRotationCheck.Ok);
    }

    [Fact]
    public void Success_lists_ids_and_ages_and_no_material()
    {
        var d = Dir("a"); Key(d, "k1", ".hkey", 400); Key(d, "k2", ".hkey", 10);
        var (code, o, e) = Run(d, "k2");
        Assert.Equal(KeyRotationCheck.Ok, code);
        Assert.Contains("Key k1: age_days=400 role=retained status=ok", o);
        Assert.Contains("Key k2: age_days=10 role=active status=ok", o);
        Assert.Equal("", e);
        AssertNoMaterial(o, e);
    }

    [Fact]
    public void Old_active_key_is_an_advisory_exit_8()
    {
        var d = Dir("b"); Key(d, "k1", ".hkey", 400);
        var (code, o, _) = Run(d, "k1");
        Assert.Equal(KeyRotationCheck.Advisories, code);
        Assert.Contains("rotation_due", o);
        AssertNoMaterial(o);
    }

    [Fact]
    public void Missing_configuration_or_active_key_fails_closed_exit_3()
    {
        var d = Dir("c"); Key(d, "k1", ".hkey", 1);
        foreach (var (dir, active) in new (string?, string?)[] { (null, "k1"), (d, null), (d, "Bad Id!"), (d, "k9"), (Path.Combine(root, "nope"), "k1"), ("relative", "k1") })
        {
            var (code, o, e) = Run(dir, active);
            Assert.Equal(KeyRotationCheck.BadConfig, code);
            AssertNoMaterial(o, e);
            Assert.DoesNotContain(root, o + e);
        }
    }

    [Fact]
    public void Invalid_key_file_is_reported_without_content_or_name_and_active_one_fails_closed()
    {
        var d = Dir("d"); Key(d, "k1", ".hkey", 1);
        File.WriteAllText(Path.Combine(d, "k2.hkey"), "CANARY-NOT-BASE64-SECRET!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!");
        File.WriteAllText(Path.Combine(d, "WEIRD NAME CANARY.hkey"), "x");
        var (code, o, e) = Run(d, "k1");
        Assert.Equal(KeyRotationCheck.Advisories, code);
        Assert.Contains("Key k2: age_days=", o); Assert.Contains("status=unreadable_or_invalid", o);
        Assert.DoesNotContain("CANARY", o + e);
        var (code2, o2, e2) = Run(d, "k2");
        Assert.Equal(KeyRotationCheck.BadConfig, code2);
        Assert.DoesNotContain("CANARY", o2 + e2);
    }

    [Fact]
    public void Open_permissions_on_the_active_key_fail_closed()
    {
        if (OperatingSystem.IsWindows()) return;
        var d = Dir("e"); Key(d, "k1", ".hkey", 1, mode: UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.OtherRead);
        var (code, o, _) = Run(d, "k1");
        Assert.Equal(KeyRotationCheck.BadConfig, code);
        Assert.Contains("status=permissions_open", o);
        var (code2, o2, _) = Run(d, "k1", skipPerm: true);
        Assert.Equal(KeyRotationCheck.Advisories, code2);
        Assert.Contains("ok_permissions_not_checked", o2);
        AssertNoMaterial(o, o2);
    }

    [Fact]
    public void Missing_previous_identity_key_is_an_advisory()
    {
        var d = Dir("f"); Key(d, "k1", ".hkey", 1);
        var (code, o, _) = Run(d, "k1", previous: ["old1"]);
        Assert.Equal(KeyRotationCheck.Advisories, code);
        Assert.Contains("previous_key_file_missing id=old1", o);
    }

    [Fact]
    public void Linked_key_file_is_refused()
    {
        if (OperatingSystem.IsWindows()) return;
        var d = Dir("g"); var target = Dir("g-target"); Key(target, "k9", ".hkey", 1); Key(d, "k1", ".hkey", 1);
        File.CreateSymbolicLink(Path.Combine(d, "k2.hkey"), Path.Combine(target, "k9.hkey"));
        var (code, o, e) = Run(d, "k1");
        Assert.Equal(KeyRotationCheck.Advisories, code);
        Assert.Contains("Key k2:", o); Assert.Contains("link_refused", o);
        AssertNoMaterial(o, e);
    }

    [Fact]
    public void Unexpected_error_prints_a_fixed_code_only()
    {
        var o = new StringWriter(); var e = new StringWriter();
        var code = KeyRotationCheck.Run([new("x", Dir("h"), "k1", ".hkey", _ => throw new InvalidOperationException("CANARY-EXCEPTION-TEXT " + root), false, [])], Now, 365, o, e);
        Assert.Equal(KeyRotationCheck.Failed, code);
        Assert.Contains("key_rotation_check_failed", e.ToString());
        Assert.DoesNotContain("CANARY", o.ToString() + e.ToString());
    }

    [Fact]
    public void Dry_run_changes_nothing_in_the_directory()
    {
        var d = Dir("i"); Key(d, "k1", ".hkey", 500);
        string Snapshot() => string.Join("|", Directory.EnumerateFileSystemEntries(d).Order().Select(f => f + File.GetLastWriteTimeUtc(f).Ticks + new FileInfo(f).Length));
        var before = Snapshot();
        Run(d, "k1");
        Assert.Equal(before, Snapshot());
    }

    [Fact]
    public void Encryption_class_uses_the_encryption_id_rule_and_extension()
    {
        var d = Dir("j"); Key(d, "e1", ".ekey", 3);
        var o = new StringWriter();
        var code = KeyRotationCheck.Run([new("encryption-master-keys", d, "e1", FileKekRing.Extension, KekRing.IsValidKeyId, false, [])], Now, 365, o, new StringWriter());
        Assert.Equal(KeyRotationCheck.Ok, code);
        AssertNoMaterial(o.ToString());
    }

    [Fact]
    public void Fifo_swapped_over_a_key_file_between_listing_and_open_does_not_hang()
    {
        if (OperatingSystem.IsWindows()) return;
        var d = Dir("swap"); Key(d, "k1", ".hkey", 1); Key(d, "k2", ".hkey", 1);
        var p2 = Path.Combine(d, "k2.hkey");
        KeyRotationCheck.BeforeOpen[p2] = () =>
        {
            File.Delete(p2);
            using var pr = System.Diagnostics.Process.Start("mkfifo", p2)!; pr.WaitForExit();
        };
        var old = KeyRotationCheck.OpenTimeout; KeyRotationCheck.OpenTimeout = TimeSpan.FromMilliseconds(500);
        try
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var (code, o, e) = Run(d, "k1");
            Assert.True(sw.Elapsed < TimeSpan.FromSeconds(15));
            Assert.Equal(KeyRotationCheck.Advisories, code);
            Assert.Contains("Key k2:", o); Assert.Contains("status=open_timeout", o);
            AssertNoMaterial(o, e);
            var (code2, o2, _) = Run(d, "k2");
            Assert.Equal(KeyRotationCheck.BadConfig, code2); Assert.Contains("active_key_unusable", o2);
        }
        finally { KeyRotationCheck.OpenTimeout = old; KeyRotationCheck.BeforeOpen.TryRemove(p2, out _); }
    }

    [Fact]
    public void Utf8_bom_key_file_is_accepted()
    {
        var d = Dir("bom");
        var raw = RandomNumberGenerator.GetBytes(32);
        AuditFilePermissions.CreateOwnerOnlyFile(Path.Combine(d, "k1.hkey"), [0xEF, 0xBB, 0xBF, .. System.Text.Encoding.ASCII.GetBytes(Convert.ToBase64String(raw) + "\n")]);
        var (code, o, _) = Run(d, "k1");
        Assert.Equal(KeyRotationCheck.Ok, code);
        Assert.Contains("status=ok", o);
    }

    [Fact]
    public void Link_swapped_in_after_the_open_is_refused()
    {
        if (OperatingSystem.IsWindows()) return;
        var d = Dir("relink"); var target = Dir("relink-t"); Key(target, "k9", ".hkey", 1); Key(d, "k1", ".hkey", 1); Key(d, "k2", ".hkey", 1);
        var p2 = Path.Combine(d, "k2.hkey");
        KeyRotationCheck.AfterOpen[p2] = () => { File.Delete(p2); File.CreateSymbolicLink(p2, Path.Combine(target, "k9.hkey")); };
        try
        {
            var (code, o, _) = Run(d, "k1");
            Assert.Equal(KeyRotationCheck.Advisories, code);
            Assert.Contains("Key k2:", o); Assert.Contains("status=link_refused", o);
        }
        finally { KeyRotationCheck.AfterOpen.TryRemove(p2, out _); }
    }

    [Fact]
    public void Source_has_no_write_database_or_process_access()
    {
        var dir = AppContext.BaseDirectory; string? src = null;
        for (var d = new DirectoryInfo(dir); d is not null && src is null; d = d.Parent)
        { var p = Path.Combine(d.FullName, "src", "backend", "Hasm.Infrastructure", "Diagnostics", "KeyRotationCheck.cs"); if (File.Exists(p)) src = File.ReadAllText(p); }
        Assert.NotNull(src);
        foreach (var bad in new[] { "Npgsql", "File.Write", "File.Delete", "File.Create", "File.Move", "File.Copy", "Directory.Delete", "Directory.Create", "Process.", "ILogger", "Console." })
            Assert.DoesNotContain(bad, src);
    }
}
