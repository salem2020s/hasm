using System.Text;
using Hasm.Infrastructure.Diagnostics;

namespace Hasm.Infrastructure.Tests;

/// <summary>Tracker row TR-4.6-BUNDLE-CONTENTS (component only): health and schema/migration sections for the support bundle. Fake canaries only.</summary>
public class SupportBundleSectionsTests
{
    private const string Conn = "Host=db.internal;Port=5432;Database=hasm;Username=cnry_user_81;Password=Cnry-Sec-Pwd-52fa90";
    private const string Tok = "Cnry-Sec-Tok-77d2b1e4";
    private const string Key = "Cnry-Sec-Key-0a1b2c3d";
    private static readonly string[] Canaries = ["Cnry-Sec-Pwd-52fa90", "cnry_user_81", Tok, Key, "Cnry-Sec-Url-9e", "Cnry-Sec-Pem-body"];
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 8, 0, 0, TimeSpan.Zero);
    private static string Dash => new('-', 5);

    private static void Clean(string text) { foreach (var c in Canaries) Assert.False(text.Contains(c, StringComparison.OrdinalIgnoreCase), "leaked " + c + " in " + text); }

    [Fact]
    public void Old_path_output_is_byte_identical_and_matches_the_golden_document()
    {
        var entries = new[] { new SupportBundleEntry("log-1.txt", "hello\nworld") };
        var plain = SupportBundle.BuildPlain(entries, Now);
        const string golden = "{\"format\":\"hasm-support-bundle-1\",\"createdUtc\":\"2026-12-13T08:00:00.0000000Z\",\"containsCompanyData\":false,\"truncated\":false,\"entries\":[{\"name\":\"log-1.txt\",\"content\":\"hello\\nworld\"}]}";
        Assert.Equal(golden, Encoding.UTF8.GetString(plain));
        Assert.Equal(plain, SupportBundle.BuildPlainWithSections(entries, null, Now));
        Assert.Equal(plain, SupportBundle.BuildPlainWithSections(entries, [], Now));
    }

    [Fact]
    public void Extra_sections_use_the_same_format_after_the_normal_entries_and_round_trip_encrypted()
    {
        var entries = new[] { new SupportBundleEntry("log-1.txt", "x") };
        var extra = SupportBundleSections.BuildEntries([new("api", "ok", "fine", Now)], [new("system", ["0001_a", "0002_b"], 2)]);
        var text = Encoding.UTF8.GetString(SupportBundle.BuildPlainWithSections(entries, extra, Now));
        Assert.StartsWith("{\"format\":\"hasm-support-bundle-1\"", text);
        Assert.True(text.IndexOf("log-1.txt", StringComparison.Ordinal) < text.IndexOf("health.txt", StringComparison.Ordinal));
        Assert.Contains("schema-levels.txt", text); Assert.Contains("\"containsCompanyData\":false", text);
        var back = SupportBundle.Decrypt(SupportBundle.Encrypt(SupportBundle.BuildPlainWithSections(entries, extra, Now), "correct horse battery staple"), "correct horse battery staple");
        Assert.Contains("api status=ok", Encoding.UTF8.GetString(back));
    }

    [Fact]
    public void A_name_clash_between_normal_and_extra_entries_is_refused_like_any_duplicate()
    {
        var ex = Assert.Throws<SupportBundleException>(() => SupportBundle.BuildPlainWithSections([new("health.txt", "x")], SupportBundleSections.BuildEntries([], []), Now));
        Assert.Equal("bundle_entry_name_invalid", ex.Code);
    }

    [Fact]
    public void Health_renders_deterministically_whatever_the_input_order()
    {
        ComponentHealthInput[] a = [new("worker", "degraded", "slow", Now), new("api", "ok", null, Now.AddMinutes(-1)), new("db", "down", "timeout", null)];
        var one = SupportBundleSections.RenderHealth(a); var two = SupportBundleSections.RenderHealth(a.Reverse());
        Assert.Equal(one, two);
        Assert.Equal("# component health (redacted, bounded)\napi status=ok checked=2026-12-13T07:59:00Z\ndb status=down checked=never detail=timeout\nworker status=degraded checked=2026-12-13T08:00:00Z detail=slow\ncomponents=3 invalid_skipped=0 over_limit_skipped=0\n", one);
    }

    [Fact]
    public void Health_detail_is_redacted_neutralised_bounded_and_status_is_an_allow_list()
    {
        var detail = "connect failed: " + Conn + "\r\nAuthorization: Bearer " + Tok + "\n{\"apiKey\":\"" + Key + "\"} https://u:Cnry-Sec-Url-9e@h/x " + Dash + "BEGIN PRIVATE KEY" + Dash + "\nCnry-Sec-Pem-body\n" + Dash + "END PRIVATE KEY" + Dash;
        var text = SupportBundleSections.RenderHealth([new("db", "ok\r\nforged", detail, Now), new("api", "ok", new string('z', 5000), Now)]);
        Clean(text);
        Assert.Contains("db status=unknown", text);
        Assert.Equal(1, text.Split('\n').Count(l => l.StartsWith("db ", StringComparison.Ordinal)));   // no forged line
        Assert.All(text.Split('\n').Where(l => l.StartsWith("api ", StringComparison.Ordinal)), l => Assert.True(l.Length < 300));
    }

    [Fact]
    public void Invalid_component_names_are_counted_never_echoed_and_the_count_is_bounded()
    {
        var text = SupportBundleSections.RenderHealth([new("bad name\r\nCnry-Sec-Key-0a1b2c3d", "ok", null, null), new("", "ok", null, null), new(new string('a', 65), "ok", null, null), new("good", "ok", null, null)]);
        Clean(text); Assert.Contains("components=1 invalid_skipped=3", text);
        var many = Enumerable.Range(0, 200).Select(i => new ComponentHealthInput("c" + i.ToString("D3"), "ok", null, null));
        var big = SupportBundleSections.RenderHealth(many);
        Assert.Contains("components=64 invalid_skipped=0 over_limit_skipped=136", big);
        Assert.Contains("components=0", SupportBundleSections.RenderHealth(null));
    }

    [Fact]
    public void Schema_levels_show_versions_and_counts_only_in_a_deterministic_order()
    {
        var text = SupportBundleSections.RenderSchemaLevels([
            new("company:acme", ["0002_company_business_audit", "0001_company_identity", "0058_company_reversal_before_original_guard"], 3),
            new("system", ["0001_company_registry", "0048_emergency_flag", "0001_company_registry"], 2)]);
        Assert.Equal("# schema and migration levels (versions and counts only)\ncompany:acme applied=3 latest=0058 journal_rows=3 versions=0001,0002,0058\nsystem applied=2 latest=0048 journal_rows=2 versions=0001,0048\nscopes=2 invalid_skipped=0 over_limit_skipped=0\n", text);
        Assert.Equal(text, SupportBundleSections.RenderSchemaLevels([new("system", ["0048_emergency_flag", "0001_company_registry"], 2), new("company:acme", ["0058_x", "0001_y", "0002_z"], 3)]));
    }

    [Fact]
    public void Schema_input_with_secrets_in_scope_or_version_text_is_skipped_never_rendered()
    {
        var text = SupportBundleSections.RenderSchemaLevels([
            new("company:" + Conn, ["0001"], 1), new("system\nforged: ok", ["0001"], 1), new("company:x y", ["0001"], 1),
            new("system", ["0001", "password=" + Key, Tok + Tok + Tok, "0002\r\n0003", "../../etc", Conn, "0003_ok"], -5)]);
        Clean(text);
        Assert.Contains("scopes=1 invalid_skipped=3", text);
        Assert.Contains("applied=2", text); Assert.Contains("versions=0001,0003", text); Assert.Contains("journal_rows=0", text); Assert.Contains("invalid_versions_skipped=5", text);
        Assert.DoesNotContain("\r", text);
    }

    [Fact]
    public void Versions_and_scopes_and_counts_are_bounded()
    {
        var versions = Enumerable.Range(1, 500).Select(i => i.ToString("D4") + "_m").ToList();
        var text = SupportBundleSections.RenderSchemaLevels([new("system", versions, int.MaxValue)]);
        Assert.Contains("applied=500 latest=0500 journal_rows=100000000", text); Assert.Contains("older_versions_omitted=300", text);
        Assert.DoesNotContain(",0001,", text); Assert.Contains(",0500", text);
        var scopes = Enumerable.Range(0, 400).Select(i => new SchemaLevelInput("company:c" + i.ToString("D3"), ["0001"], 1));
        Assert.Contains("scopes=256 invalid_skipped=0 over_limit_skipped=144", SupportBundleSections.RenderSchemaLevels(scopes));
        Assert.Contains("scopes=0", SupportBundleSections.RenderSchemaLevels(null));
    }

    [Fact]
    public void Whole_bundle_with_sections_and_poisoned_inputs_contains_no_canary()
    {
        var extra = SupportBundleSections.BuildEntries([new("db", "down", Conn + " token=" + Tok, Now)], [new("system", ["0001", "api_key=" + Key], 1)]);
        var plain = Encoding.UTF8.GetString(SupportBundle.BuildPlainWithSections([new("log-1.txt", "ok")], extra, Now));
        Clean(plain);
        Clean(Encoding.UTF8.GetString(SupportBundle.Decrypt(SupportBundle.Encrypt(Encoding.UTF8.GetBytes(plain), "correct horse battery staple"), "correct horse battery staple")));
    }

    [Fact]
    public void Source_scan_the_component_has_no_database_file_network_or_process_access_and_is_not_wired()
    {
        var root = AppContext.BaseDirectory; while (root is not null && !Directory.Exists(Path.Combine(root, "src", "backend"))) root = Path.GetDirectoryName(root);
        var src = File.ReadAllText(Path.Combine(root!, "src", "backend", "Hasm.Infrastructure", "Diagnostics", "SupportBundleSections.cs"));
        foreach (var banned in new[] { "Npgsql", "System.IO", "File.", "Directory.", "HttpClient", "Socket", "Process.", "Environment.", "IServiceCollection", "ILogger", "Console." }) Assert.DoesNotContain(banned, src);
        var admin = Directory.EnumerateFiles(Path.Combine(root!, "src", "backend", "Hasm.Admin"), "*.cs", SearchOption.AllDirectories).Where(p => !p.Contains("/obj/") && !p.Contains("/bin/"));
        Assert.DoesNotContain(admin, p => File.ReadAllText(p).Contains("SupportBundleSections", StringComparison.Ordinal));
    }
}
