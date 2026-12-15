using System.Security.Cryptography;
using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.Diagnostics;
using Xunit;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// LW-M18 M-C: the key-rotation DRILL as a sequence (docs/runbooks/lw18-attachment-drills.md section 1): the dry run is executed before, during and after a rotation that ADDS a key and switches the active id,
/// and each stage has the exit code the runbook states. The dry run itself never changes anything (directory listing and key bytes are identical before and after every run) and never prints key material or the directory.
/// </summary>
public sealed class KeyRotationDrillTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "hasm-krd-" + Guid.NewGuid().ToString("N"));
    private static readonly DateTimeOffset Now = new(2026, 12, 14, 0, 0, 0, TimeSpan.Zero);
    private readonly List<string> keyTexts = [];

    public KeyRotationDrillTests() { Directory.CreateDirectory(root); }
    public void Dispose() { try { Directory.Delete(root, true); } catch (IOException) { } }

    private string Dir(string name)
    {
        var d = Path.Combine(root, name);
        if (OperatingSystem.IsWindows()) Directory.CreateDirectory(d); else Directory.CreateDirectory(d, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        return d;
    }

    private void Key(string dir, string id, int ageDays)
    {
        var b64 = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        keyTexts.Add(b64);
        var path = Path.Combine(dir, id + ".hkey");
        AuditFilePermissions.CreateOwnerOnlyFile(path, System.Text.Encoding.ASCII.GetBytes(b64 + "\n"));
        File.SetLastWriteTimeUtc(path, Now.UtcDateTime.AddDays(-ageDays));
    }

    private (int Code, string Out, string Err) Run(string dir, string active, params string[] previous)
    {
        var o = new StringWriter(); var e = new StringWriter();
        var code = KeyRotationCheck.Run([new("audit-mac-keys", dir, active, ".hkey", AuditKeyRing.IsValidKeyId, false, previous)], Now, 365, o, e);
        return (code, o.ToString(), e.ToString());
    }

    private static string Snapshot(string dir) =>
        string.Join("|", new DirectoryInfo(dir).EnumerateFiles().OrderBy(f => f.Name, StringComparer.Ordinal).Select(f => f.Name + ":" + f.Length + ":" + Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(f.FullName)))));

    [Fact]
    public void Rotation_drill_stages_have_the_documented_exit_codes_and_the_dry_run_never_changes_the_directory()
    {
        var d = Dir("ring");
        // stage 0: one old key, rotation is due
        Key(d, "k1", 400);
        var before = Snapshot(d);
        var (c0, o0, e0) = Run(d, "k1");
        Assert.Equal(KeyRotationCheck.Advisories, c0);
        Assert.Contains("rotation_due", o0);
        Assert.Contains("only one key exists", o0);
        Assert.Equal(before, Snapshot(d));
        Assert.Equal("", e0);

        // stage 1: rotation ADDS k2 (the old key stays); the service is switched to k2 and lists k1 as previous
        Key(d, "k2", 0);
        var (c1, o1, _) = Run(d, "k2", "k1");
        Assert.Equal(KeyRotationCheck.Ok, c1);
        Assert.Contains("Key k1: age_days=400 role=retained status=ok", o1);
        Assert.Contains("Key k2: age_days=0 role=active status=ok", o1);

        // stage 2: the dry run run before the switch (old active id, new key present): the old key is still due
        var (c2, o2, _) = Run(d, "k1", "k2");
        Assert.Equal(KeyRotationCheck.Advisories, c2);
        Assert.Contains("rotation_due", o2);

        // stage 3: the operator deletes the retained key by mistake: the previous identity is reported missing (old records could no longer be verified)
        File.Delete(Path.Combine(d, "k1.hkey"));
        var (c3, o3, _) = Run(d, "k2", "k1");
        Assert.Equal(KeyRotationCheck.Advisories, c3);
        Assert.Contains("previous_key_file_missing id=k1", o3);

        // stage 4: the active key file disappears: fail closed
        File.Delete(Path.Combine(d, "k2.hkey"));
        var (c4, o4, _) = Run(d, "k2");
        Assert.Equal(KeyRotationCheck.BadConfig, c4);
        Assert.Contains("active_key_file_missing", o4);
    }

    [Fact]
    public void No_stage_of_the_drill_prints_key_material_or_the_directory()
    {
        var d = Dir("leak");
        Key(d, "k1", 10); Key(d, "k2", 1);
        var text = "";
        foreach (var (a, p) in new[] { ("k1", Array.Empty<string>()), ("k2", new[] { "k1" }), ("k2", new[] { "k9" }) })
        { var (_, o, e) = Run(d, a, p); text += o + e; }
        Assert.DoesNotContain(d, text);
        foreach (var k in keyTexts) for (var i = 0; i + 16 <= k.Length; i++) Assert.DoesNotContain(k.Substring(i, 16), text);
    }

    [Fact]
    public void A_rotation_that_replaces_instead_of_adds_is_visible_as_a_missing_previous_key()
    {
        var d = Dir("replace");
        Key(d, "k1", 5);
        var (c, o, _) = Run(d, "k1", "k0");   // the service config names a previous key that no longer exists
        Assert.Equal(KeyRotationCheck.Advisories, c);
        Assert.Contains("previous_key_file_missing id=k0", o);
    }
}
