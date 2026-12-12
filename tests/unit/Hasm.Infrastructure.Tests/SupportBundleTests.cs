using System.Text;
using System.Text.Json;
using Hasm.Infrastructure.Diagnostics;

namespace Hasm.Infrastructure.Tests;

/// <summary>Phase 4.6 S5: redaction canary over the support bundle (plain document AND decrypted content), bounds, encryption and destination safety. Every canary is a fake value.</summary>
public class SupportBundleTests
{
    private static readonly string Dash = new('-', 5);
    private const string Pwd = "Cnry-Pwd-7f3a91c2d8";
    private const string Tok = "Cnry-Tok-b81e44a9f0";
    private const string Key = "Cnry-Key-0d52c7e6aa";
    private const string Cookie = "Cnry-Cookie-91ab33ef";
    private const string Pass = "correct horse battery staple";
    private static readonly string[] Canaries = [Pwd, Tok, Key, Cookie, "Cnry-Cfg-ee01", "Cnry-Pem-body", "Cnry-Lic-5588aa71"];
    private static readonly DateTimeOffset Now = new(2026, 12, 12, 10, 0, 0, TimeSpan.Zero);

    private static List<SupportBundleEntry> Poisoned() =>
    [
        new("log-20261212.txt", $"2026-12-12 Error: Host=db;Username=u;Password={Pwd};\nAuthorization: Bearer {Tok}\nCookie: sid={Cookie}\n{{\"apiKey\":\"{Key}\"}}\n" + Dash + "BEGIN PRIVATE KEY" + Dash + "\nCnry-Pem-body\n" + Dash + "END PRIVATE KEY" + Dash + "\nforged\r\n2026-12-12 FAKE Information ok"),
        new("configuration.txt", SupportBundle.RenderConfiguration([new("Hasm__Database__Password", "Cnry-Cfg-ee01"), new("Hasm__Audit__Key", "Cnry-Cfg-ee01"), new("Hasm__Url", "https://u:" + Pwd + "@h/x?token=" + Tok), new("Hasm__Mode", "Production")])),
    ];

    private static void NoCanary(string s) { foreach (var c in Canaries) Assert.DoesNotContain(c, s, StringComparison.OrdinalIgnoreCase); }

    [Fact]
    public void Plain_document_contains_no_planted_secret_and_keeps_harmless_facts()
    {
        var text = Encoding.UTF8.GetString(SupportBundle.BuildPlain(Poisoned(), Now));
        NoCanary(text);
        Assert.Contains("Hasm__Mode=Production", text);
        Assert.Contains("\"containsCompanyData\":false", text);
    }

    [Fact]
    public void Encrypted_bundle_has_no_plaintext_and_round_trips_without_canaries()
    {
        var plain = SupportBundle.BuildPlain(Poisoned(), Now);
        var enc = SupportBundle.Encrypt(plain, Pass);
        NoCanary(Encoding.UTF8.GetString(enc));
        Assert.DoesNotContain("hasm-support-bundle-1", Encoding.UTF8.GetString(enc));
        var back = SupportBundle.Decrypt(enc, Pass);
        Assert.Equal(plain, back);
        NoCanary(Encoding.UTF8.GetString(back));
    }

    [Fact]
    public void Wrong_passphrase_tampering_and_short_passphrase_fail_with_stable_codes()
    {
        var enc = SupportBundle.Encrypt(SupportBundle.BuildPlain(Poisoned(), Now), Pass);
        Assert.Equal("bundle_decrypt_failed", Assert.Throws<SupportBundleException>(() => SupportBundle.Decrypt(enc, "wrong passphrase value")).Code);
        var bad = (byte[])enc.Clone(); bad[^1] ^= 1;
        Assert.Equal("bundle_decrypt_failed", Assert.Throws<SupportBundleException>(() => SupportBundle.Decrypt(bad, Pass)).Code);
        Assert.Equal("bundle_malformed", Assert.Throws<SupportBundleException>(() => SupportBundle.Decrypt([1, 2, 3], Pass)).Code);
        Assert.Equal("bundle_passphrase_too_short", Assert.Throws<SupportBundleException>(() => SupportBundle.Encrypt([1], "short")).Code);
    }

    [Fact]
    public void Size_and_count_are_bounded()
    {
        var big = new SupportBundleEntry("big.txt", new string('x', SupportBundle.MaxEntryChars * 3));
        var doc = JsonDocument.Parse(SupportBundle.BuildPlain([big], Now)).RootElement;
        Assert.True(doc.GetProperty("truncated").GetBoolean());
        Assert.True(doc.GetProperty("entries")[0].GetProperty("content").GetString()!.Length <= SupportBundle.MaxEntryChars);
        var many = Enumerable.Range(0, SupportBundle.MaxEntries + 10).Select(i => new SupportBundleEntry($"e{i}.txt", "a")).ToList();
        var d2 = JsonDocument.Parse(SupportBundle.BuildPlain(many, Now)).RootElement;
        Assert.Equal(SupportBundle.MaxEntries, d2.GetProperty("entries").GetArrayLength());
        Assert.True(d2.GetProperty("truncated").GetBoolean());
        var wide = Enumerable.Range(0, 40).Select(i => new SupportBundleEntry($"w{i}.txt", new string('y', SupportBundle.MaxEntryChars))).ToList();
        var total = Encoding.UTF8.GetByteCount(Encoding.UTF8.GetString(SupportBundle.BuildPlain(wide, Now)));
        Assert.True(total < SupportBundle.MaxTotalChars + 4096);
    }

    [Theory]
    [InlineData("../x")]
    [InlineData("a/b")]
    [InlineData("a\\b")]
    [InlineData(".hidden")]
    [InlineData("")]
    [InlineData("a b")]
    [InlineData("..")]
    public void Entry_names_that_could_traverse_are_refused(string name)
    {
        Assert.False(SupportBundle.IsSafeName(name));
        Assert.Equal("bundle_entry_name_invalid", Assert.Throws<SupportBundleException>(() => SupportBundle.BuildPlain([new(name, "x")], Now)).Code);
    }

    [Fact]
    public void Duplicate_entry_names_are_refused()
        => Assert.Throws<SupportBundleException>(() => SupportBundle.BuildPlain([new("a.txt", "1"), new("a.txt", "2")], Now));

    [Fact]
    public void Write_uses_generated_name_never_overwrites_and_refuses_relative_traversal_or_missing_dirs()
    {
        var dir = Path.Combine(Path.GetTempPath(), "hsb-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(dir);
        try
        {
            var name = SupportBundle.WriteToDirectory(dir, [1, 2, 3], Now);
            Assert.Equal("hasm-support-bundle-20261212T100000Z.hsb", name);
            Assert.Equal([name], Directory.GetFiles(dir).Select(Path.GetFileName).ToArray());
            Assert.Equal("bundle_write_failed", Assert.Throws<SupportBundleException>(() => SupportBundle.WriteToDirectory(dir, [9], Now)).Code);
            Assert.Equal([1, 2, 3], File.ReadAllBytes(Path.Combine(dir, name)));
            foreach (var bad in new[] { "relative/dir", dir + "/../" + Path.GetFileName(dir), Path.Combine(dir, "missing"), "" })
                Assert.Equal("bundle_destination_invalid", Assert.Throws<SupportBundleException>(() => SupportBundle.WriteToDirectory(bad, [1], Now)).Code);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void Write_refuses_a_directory_that_is_a_symlink()
    {
        var real = Path.Combine(Path.GetTempPath(), "hsb-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(real);
        var link = real + "-link";
        try
        {
            try { Directory.CreateSymbolicLink(link, real); } catch (Exception) { return; }   // platform without symlink rights: nothing to assert
            Assert.Equal("bundle_destination_invalid", Assert.Throws<SupportBundleException>(() => SupportBundle.WriteToDirectory(link, [1], Now)).Code);
            Assert.Empty(Directory.GetFiles(real));
        }
        finally { try { Directory.Delete(link); } catch (Exception) { } Directory.Delete(real, true); }
    }

    [Fact]
    public void Log_tails_read_only_the_exact_log_pattern_skip_links_and_are_bounded_and_redacted_in_the_bundle()
    {
        var dir = Path.Combine(Path.GetTempPath(), "hsb-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(dir);
        var outside = Path.Combine(Path.GetTempPath(), "hsb-secret-" + Guid.NewGuid().ToString("N") + ".txt");
        try
        {
            File.WriteAllText(Path.Combine(dir, "hasm-20261212.log"), "line password=" + Pwd + "\n");
            File.WriteAllText(Path.Combine(dir, "hasm-20261211.log"), new string('z', SupportBundle.MaxEntryChars * 2) + "\ntail Bearer " + Tok);
            File.WriteAllText(Path.Combine(dir, "other.log"), "should not be read " + Key);
            File.WriteAllText(Path.Combine(dir, "hasm-2026121x.log"), "bad name " + Key);
            File.WriteAllText(outside, "outside " + Key);
            try { File.CreateSymbolicLink(Path.Combine(dir, "hasm-20261210.log"), outside); } catch (Exception) { }
            var entries = SupportBundle.ReadLogTails(dir);
            Assert.All(entries, e => Assert.Matches(@"^log-\d{8}\.txt$", e.Name));
            Assert.Equal(2, entries.Count);
            Assert.All(entries, e => Assert.DoesNotContain("outside", e.Content));
            var text = Encoding.UTF8.GetString(SupportBundle.BuildPlain(entries, Now));
            NoCanary(text);
            Assert.True(text.Length < SupportBundle.MaxTotalChars + 4096);
            Assert.Equal("bundle_log_dir_invalid", Assert.Throws<SupportBundleException>(() => SupportBundle.ReadLogTails("relative")).Code);
            Assert.Equal("bundle_log_dir_invalid", Assert.Throws<SupportBundleException>(() => SupportBundle.ReadLogTails(Path.Combine(dir, "missing"))).Code);
        }
        finally { Directory.Delete(dir, true); File.Delete(outside); }
    }

    [Fact]
    public void Configuration_rendering_hides_sensitive_names_whatever_the_value_and_neutralises_forged_names()
    {
        var text = SupportBundle.RenderConfiguration([new("Hasm__Smtp__Password", "plain"), new("Hasm__X\nFORGED=1", "v"), new("Hasm__Recovery__PrivateKey", "k")]);
        Assert.DoesNotContain("plain", text);
        Assert.Equal(3, text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length);
    }

    [Fact]
    public void Tail_cut_never_exposes_a_value_whose_key_was_cut_off_BuildPlain()
    {
        const string Canary = "Cnry-Cut-9e8d7c6b5a";
        // the line "Password=<canary>" starts so that the cut falls right after "Password=" and the value begins exactly at the cut point
        var tail = "x" + new string('y', 20) + "\nline two ok\n";
        var head = "Password=" + Canary + "\n";
        var text = head + new string('z', SupportBundle.MaxEntryChars + 9 - head.Length - tail.Length) + tail;   // total = MaxEntryChars + 9 => cut removes exactly "Password="
        Assert.Equal(SupportBundle.MaxEntryChars + 9, text.Length);
        var cut = text[^SupportBundle.MaxEntryChars..];
        Assert.StartsWith(Canary, cut);   // proves the canary sits exactly at the cut point
        var plain = Encoding.UTF8.GetString(SupportBundle.BuildPlain([new("log-20261212.txt", text)], Now));
        Assert.DoesNotContain(Canary, plain);
        Assert.Contains("line two ok", plain);
    }

    [Fact]
    public void Tail_cut_never_exposes_a_value_in_an_old_unredacted_log_ReadLogTails()
    {
        const string Canary = "Cnry-Cut-1f2e3d4c5b";
        var dir = Path.Combine(Path.GetTempPath(), "hasm-cut-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var filler = new string('z', SupportBundle.MaxEntryChars + 9 - ("Password=" + Canary + "\n").Length - "\nend ok\n".Length);
            // bytes: "Password=" + canary + "\n" + filler + "\nend ok\n"; the read window starts exactly at the canary
            var body = "Password=" + Canary + "\n" + filler + "\nend ok\n";
            var bytes = Encoding.UTF8.GetBytes(body);
            var drop = bytes.Length - SupportBundle.MaxEntryChars;
            Assert.Equal(Canary, body.Substring(drop, Canary.Length));   // window start = canary start
            File.WriteAllBytes(Path.Combine(dir, "hasm-20261212.log"), bytes);
            var entries = SupportBundle.ReadLogTails(dir);
            Assert.Single(entries);
            Assert.DoesNotContain(Canary, entries[0].Content);
            Assert.DoesNotContain(Canary, Encoding.UTF8.GetString(SupportBundle.BuildPlain(entries, Now)));
            Assert.Contains("end ok", entries[0].Content);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void Header_carries_the_iteration_count()
    {
        var plain = new byte[] { 1, 2, 3, 4 };
        var enc = SupportBundle.Encrypt(plain, Pass);
        Assert.Equal("HSB2", Encoding.ASCII.GetString(enc, 0, 4));
        Assert.True(SupportBundle.Pbkdf2Iterations >= 600_000);
        Assert.Equal(SupportBundle.Pbkdf2Iterations, System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(enc.AsSpan(4, 4)));
        Assert.Equal(plain, SupportBundle.Decrypt(enc, Pass));
        var lowered = (byte[])enc.Clone(); lowered[7] ^= 1;   // altered iteration count is authenticated (or rejected), never accepted
        Assert.Throws<SupportBundleException>(() => SupportBundle.Decrypt(lowered, Pass));
        var v1 = (byte[])enc.Clone(); v1[3] = (byte)'1';   // HSB1 never shipped: not accepted
        Assert.Throws<SupportBundleException>(() => SupportBundle.Decrypt(v1, Pass));
    }

    [Fact]
    public void Write_without_unix_mode_works_as_on_windows_and_options_guard_holds()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var name = SupportBundle.WriteToDirectory(dir, [1, 2, 3], DateTimeOffset.UtcNow, unixMode: false);
            Assert.Equal(new byte[] { 1, 2, 3 }, File.ReadAllBytes(Path.Combine(dir, name)));
            Assert.Null(SupportBundle.CreateOptions(false).UnixCreateMode);
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, SupportBundle.CreateOptions(true).UnixCreateMode);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void Writer_sets_UnixCreateMode_only_inside_the_guarded_helper()
    {
        var root = AppContext.BaseDirectory; while (root is not null && !Directory.Exists(Path.Combine(root, "src", "backend"))) root = Path.GetDirectoryName(root);
        Assert.NotNull(root);
        var src = File.ReadAllText(Path.Combine(root!, "src", "backend", "Hasm.Infrastructure", "Diagnostics", "SupportBundle.cs"));
        Assert.Equal(1, System.Text.RegularExpressions.Regex.Matches(src, @"UnixCreateMode\s*=").Count);
        Assert.Contains("if (unixMode) o.UnixCreateMode", src);
    }

    [Theory]
    [InlineData("aaaaaaaaaaaa")]
    [InlineData("abababababab")]
    [InlineData("111111111111")]
    public void Trivial_passphrases_are_refused(string pass)
        => Assert.Equal("bundle_passphrase_weak", Assert.Throws<SupportBundleException>(() => SupportBundle.Encrypt([1], pass)).Code);

    [Fact]
    public void Destination_with_a_symlinked_parent_is_refused_and_the_file_mode_is_owner_only()
    {
        var real = Path.Combine(Path.GetTempPath(), "hasm-real-" + Guid.NewGuid().ToString("N"));
        var link = Path.Combine(Path.GetTempPath(), "hasm-lnk-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(real, "sub"));
        try
        {
            try { Directory.CreateSymbolicLink(link, real); } catch (Exception) { return; }   // no symlink support: nothing to test
            Assert.Equal("bundle_destination_invalid", Assert.Throws<SupportBundleException>(() => SupportBundle.WriteToDirectory(Path.Combine(link, "sub"), [1], Now)).Code);
            Assert.Equal("bundle_log_dir_invalid", Assert.Throws<SupportBundleException>(() => SupportBundle.ReadLogTails(Path.Combine(link, "sub"))).Code);
            if (!OperatingSystem.IsWindows())
            {
                var name = SupportBundle.WriteToDirectory(Path.Combine(real, "sub"), [1], Now);
                Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(Path.Combine(real, "sub", name)));
            }
        }
        finally { try { Directory.Delete(link); } catch (Exception) { } Directory.Delete(real, true); }
    }

    [Fact]
    public void Source_has_no_database_or_company_data_access()
    {
        var root = AppContext.BaseDirectory;
        while (root is not null && !File.Exists(Path.Combine(root, "src", "backend", "Hasm.slnx"))) root = Path.GetDirectoryName(root);
        var src = File.ReadAllText(Path.Combine(root!, "src", "backend", "Hasm.Infrastructure", "Diagnostics", "SupportBundle.cs"));
        foreach (var banned in new[] { "Npgsql", "SqlConnection", "HttpClient", "Process.Start" }) Assert.DoesNotContain(banned, src);
    }
}
