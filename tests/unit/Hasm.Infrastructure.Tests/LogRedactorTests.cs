using System.Diagnostics;
using System.Text.RegularExpressions;
using Hasm.Infrastructure.Diagnostics;

namespace Hasm.Infrastructure.Tests;

/// <summary>Phase 4.6 S1: central redaction component with a planted-canary corpus. Every canary below is a fake value that must NEVER appear in any output.</summary>
public class LogRedactorTests
{
    // Distinct fake secrets, each long and unique so a substring scan is meaningful.
    private static readonly string Dash = new('-', 5);
    private const string PwdCanary = "Cnry-Pwd-7f3a91c2d8";
    private const string TokenCanary = "Cnry-Tok-b81e44a9f0";
    private const string KeyCanary = "Cnry-Key-0d52c7e6aa";
    private const string TotpCanary = "JBSWY3DPEHPK3PXPCNRY";
    private const string CookieCanary = "Cnry-Cookie-91ab33ef";
    private const string LicCanary = "Cnry-Lic-5588aa71";
    private const string SqlCanary = "Cnry-Sql-ab12cd34";
    private const string UserCanary = "Cnry-User-44de90";
    private static readonly string Jwt = string.Join(".", "ey" + "JhbGciOiJIUzI1NiJ9", "ey" + "JzdWIiOiJDbnJ5LUp3dC0xMjM0NTY3OCJ9", "Cnry-Jwt-sig-9988776655");
    private static readonly string[] All = [PwdCanary, TokenCanary, KeyCanary, TotpCanary, CookieCanary, LicCanary, SqlCanary, UserCanary, "Cnry-Jwt", "Cnry-Pem-body"];

    private static void NoCanary(string output, string context)
    {
        foreach (var c in All) Assert.False(output.Contains(c, StringComparison.OrdinalIgnoreCase), context + ": canary " + c + " leaked in: " + output);
        Assert.DoesNotContain('\r', output); Assert.DoesNotContain('\n', output);
    }

    public static IEnumerable<object[]> TextCases() => new[]
    {
        "Host=db;Port=5432;Database=hasm;Username=" + UserCanary + ";Password=" + PwdCanary + ";",
        "Server=x;User Id=" + UserCanary + ";Pwd=" + PwdCanary + ";Encrypt=true",
        "password=" + PwdCanary,
        "Server=x;Password=\"a\"\"b;" + PwdCanary + "'x\";Encrypt=true",
        "Server=x;Password=ab'" + PwdCanary + ";Encrypt=true",
        "Server=x;Pwd='o''neil;" + PwdCanary + "';Timeout=5",
        "Password=" + new string((char)0x200B, 1) + PwdCanary,
        "pass" + new string((char)0x200B, 1) + "word=" + PwdCanary,
        "double %2570assword%253D" + PwdCanary,
        "a%253Ftoken%253D" + TokenCanary,
        "{\"password\":\"" + PwdCanary + "\",\"x\":1}",
        "\"apiKey\": \"" + KeyCanary + "\"",
        "api_key=" + KeyCanary + "&other=1",
        "AccountKey=" + KeyCanary + ";EndpointSuffix=core",
        "Authorization: Bearer " + TokenCanary,
        "authorization: Basic " + TokenCanary,
        "Bearer " + TokenCanary,
        "header Cookie: sid=" + CookieCanary + "; theme=dark",
        "Set-Cookie: hasm.session=" + CookieCanary + "; HttpOnly",
        "X-Api-Key: " + KeyCanary,
        "failed GET /x?access_token=" + TokenCanary + "&page=2",
        "GET /reset?token=" + TokenCanary,
        "https://" + UserCanary + ":" + PwdCanary + "@host.example/path",
        "postgres://" + UserCanary + ":" + PwdCanary + "@localhost:5432/hasm",
        "token " + Jwt,
        "otpauth://totp/HASM:admin?secret=" + TotpCanary + "&issuer=HASM",
        "secret=" + TotpCanary,
        "licence HLIC1.Cnry-Lic-5588aa71.k:AAAA",
        "dr HDR1.Cnry-Lic-5588aa71.k1:BBBB.k2:CCCC",
        Dash + "BEGIN PRIV" + "ATE KEY" + Dash + "\nMIIEvQIBADANBgkqhkiGCnry-Pem-body\n" + Dash + "END PRIV" + "ATE KEY" + Dash,
        Dash + "BEGIN EC PRIV" + "ATE KEY" + Dash + "\nCnry-Pem-body unterminated",
        "blob " + TokenCanary + TokenCanary + "9",
        "encoded password%3D" + PwdCanary,
        "encoded ?token%3d" + TokenCanary,
        "line one\r\nforged: INFO admin logged in\r\npassword=" + PwdCanary,
        "PASSWORD = '" + PwdCanary + "'",
        "client_secret: " + PwdCanary,
        "db.connectionString=" + PwdCanary,
    }.Select(s => new object[] { s });

    [Theory, MemberData(nameof(TextCases))]
    public void Planted_secrets_in_free_text_never_survive(string input) => NoCanary(LogRedactor.RedactText(input), input[..Math.Min(30, input.Length)]);

    [Fact]
    public void Connection_string_values_follow_the_real_quoting_rules_and_keep_other_settings()
    {
        // the exact DbConnectionStringBuilder output shapes of the review
        var o1 = LogRedactor.RedactText("Host=db;Password=\"a\"\"b;" + PwdCanary + "'x\";Port=5432");
        Assert.DoesNotContain(PwdCanary, o1); Assert.DoesNotContain("\"x", o1); Assert.EndsWith("Port=5432", o1); Assert.Contains("Host=db", o1);
        var o2 = LogRedactor.RedactText("Host=db;Password=ab'" + PwdCanary + ";Port=5432");
        Assert.DoesNotContain(PwdCanary, o2); Assert.EndsWith("Port=5432", o2);
        var b = new System.Data.Common.DbConnectionStringBuilder { ["Host"] = "db", ["Password"] = "p\"q;" + PwdCanary + "'z", ["Port"] = "5432" };
        var o3 = LogRedactor.RedactText(b.ConnectionString);
        Assert.DoesNotContain(PwdCanary, o3); Assert.DoesNotContain("'z", o3); Assert.EndsWith("Port=5432", o3);
    }

    [Fact]
    public void Query_parameter_names_and_zero_width_and_multiple_encoding_gaps_are_closed()
    {
        var q = LogRedactor.RedactQuery("?" + Jwt + "&ok=1&" + Uri.EscapeDataString(PwdCanary + PwdCanary) + "=x");
        Assert.DoesNotContain("Cnry-Jwt", q); Assert.DoesNotContain(PwdCanary, q); Assert.Contains("ok=1", q);
        Assert.True(LogRedactor.IsSensitiveName("pass" + (char)0x200B + "word"));
        NoCanary(LogRedactor.RedactText("pa" + (char)0xAD + "ssword=" + PwdCanary), "soft hyphen");
        NoCanary(LogRedactor.RedactText("%25252570assword%25253D" + PwdCanary), "triple encoding");
    }

    [Fact]
    public void Worst_case_crafted_inputs_stay_within_a_single_total_time_budget()
    {
        var crafted = new[]
        {
            string.Concat(Enumerable.Repeat("password", 2048)), string.Concat(Enumerable.Repeat("key", 5461)), string.Concat(Enumerable.Repeat("x.password.", 1500)),
            string.Concat(Enumerable.Repeat("a=", 8192)), "password=" + new string('x', 16000), string.Concat(Enumerable.Repeat("token:\"", 3000)), string.Concat(Enumerable.Repeat("%25", 5000))
        };
        LogRedactor.RedactText("warm up password=x");
        foreach (var s in crafted)
        {
            var sw = Stopwatch.StartNew();
            var o = LogRedactor.RedactText(s);
            sw.Stop();
            Assert.True(sw.Elapsed < TimeSpan.FromSeconds(1), "slow input: " + sw.Elapsed + " for " + s[..12]);
            Assert.True(o.Length <= LogRedactor.MaxTextLength * 2);
        }
        Assert.True(LogRedactor.TotalBudget <= TimeSpan.FromMilliseconds(500));
        Assert.Equal(4096, LogRedactor.MaxTextLength);
    }

    private sealed class SlowClock : TimeProvider
    {
        public long Ticks; public int Calls;
        public override long TimestampFrequency => 1000;
        public override long GetTimestamp() { Calls++; return Ticks += 300; } // 300 ms per reading
    }

    [Fact]
    public void The_total_budget_is_enforced_deterministically_with_an_injectable_clock()
    {
        var slow = new SlowClock();
        Assert.Equal(LogRedactor.Unsafe, LogRedactor.RedactText("Host=db;Password=" + PwdCanary, slow)); // budget exceeded at the second reading: never raw text
        Assert.True(slow.Calls >= 2);
        var fast = new SlowClock(); // frequency makes each reading 0.3 s apart; with a generous frequency the same call succeeds
        var ok = LogRedactor.RedactText("Host=db;Password=" + PwdCanary, new FastClock());
        Assert.DoesNotContain(PwdCanary, ok); Assert.NotEqual(LogRedactor.Unsafe, ok);
    }

    private sealed class FastClock : TimeProvider { public long T; public override long TimestampFrequency => 1_000_000_000; public override long GetTimestamp() => T += 1000; }

    [Fact]
    public void Log_forging_cr_lf_and_control_characters_are_neutralised()
    {
        var o = LogRedactor.RedactText("a\r\nb\nc\u0085d\u2028e\u0007f\u001bg\u007fh");
        Assert.DoesNotContain('\n', o); Assert.DoesNotContain('\r', o); Assert.DoesNotContain('\u2028', o); Assert.DoesNotContain('\u0007', o); Assert.DoesNotContain('\u001b', o);
        Assert.Contains("\\n", o);
        Assert.Equal("", LogRedactor.RedactText(null));
        Assert.Equal("hello world", LogRedactor.RedactText("hello world"));
    }

    [Fact]
    public void Exceptions_sql_text_and_validation_echoes_are_scrubbed()
    {
        var e = new InvalidOperationException("Login failed for user '" + UserCanary + "' password=" + PwdCanary);
        NoCanary(LogRedactor.RedactException(e), "exception");
        Assert.StartsWith("InvalidOperationException: ", LogRedactor.RedactException(e));
        NoCanary(LogRedactor.RedactException(new Exception("INSERT INTO Users(Name, Note) VALUES ('" + SqlCanary + "', 'x')")), "sql");
        NoCanary(LogRedactor.RedactSqlOrValidationText("SELECT * FROM T WHERE Secret = '" + SqlCanary + "' AND n = 'O''Brien'"), "sql2");
        NoCanary(LogRedactor.RedactSqlOrValidationText("The value \"" + SqlCanary + "\" is not valid for Amount."), "validation");
        NoCanary(LogRedactor.RedactException(new ArgumentException("The value '" + SqlCanary + "' is not valid")), "validation exception");
        Assert.Equal("", LogRedactor.RedactException(null));
    }

    [Fact]
    public void Inner_exception_messages_do_not_reach_the_rendering()
    {
        var e = new Exception("outer", new Exception("inner password=" + PwdCanary));
        NoCanary(LogRedactor.RedactException(e), "inner");
    }

    [Fact]
    public void Headers_hide_sensitive_names_whole_and_scan_the_rest()
    {
        var h = LogRedactor.RedactHeaders([
            new("Authorization", ["Bearer " + TokenCanary]), new("Cookie", [CookieCanary]), new("X-Api-Key", [KeyCanary]),
            new("X-Custom-Token", [TokenCanary]), new("Accept", ["application/json"]), new("Referer", ["https://h/x?password=" + PwdCanary]), new("User-Agent", ["ua\r\nInjected: password=" + TokenCanary])]);
        Assert.Equal(LogRedactor.Redacted, h["Authorization"]); Assert.Equal(LogRedactor.Redacted, h["Cookie"]); Assert.Equal(LogRedactor.Redacted, h["X-Api-Key"]); Assert.Equal(LogRedactor.Redacted, h["X-Custom-Token"]);
        Assert.Equal("application/json", h["Accept"]);
        foreach (var v in h.Values) NoCanary(v, "header");
    }

    [Fact]
    public void Query_strings_hide_sensitive_parameters_and_encoded_values()
    {
        var q = LogRedactor.RedactQuery("?page=2&access_token=" + TokenCanary + "&password=" + PwdCanary + "&note=password%3D" + PwdCanary + "&q=ok");
        NoCanary(q, "query"); Assert.StartsWith("?page=2&", q); Assert.Contains("q=ok", q);
        NoCanary(LogRedactor.RedactQuery("api%5Fkey=" + KeyCanary + "&sig=" + TokenCanary + "&bad=%zz"), "query2");
        Assert.Equal("", LogRedactor.RedactQuery(null));
    }

    [Fact]
    public void Nested_json_hides_sensitive_names_at_any_depth_and_any_value_type()
    {
        var json = "{\"a\":{\"b\":[{\"password\":{\"x\":\"" + PwdCanary + "\"}},{\"note\":\"Authorization: Bearer " + TokenCanary + "\"}],\"apiKey\":[\"" + KeyCanary + "\"],\"totpSecret\":\"" + TotpCanary + "\"},\"count\":3,\"ok\":true}";
        var o = LogRedactor.RedactJson(json);
        NoCanary(o, "json"); Assert.Contains("\"count\":3", o); Assert.Contains("\"ok\":true", o);
        NoCanary(LogRedactor.RedactJson("{\"broken\": \"password=" + PwdCanary + "\""), "invalid json falls back to text scan");
        var deep = string.Concat(Enumerable.Repeat("[", 40)) + "\"" + "password=" + PwdCanary + "\"" + string.Concat(Enumerable.Repeat("]", 40));
        NoCanary(LogRedactor.RedactJson(deep), "too deep");
        NoCanary(LogRedactor.RedactJson("{\"" + "password=" + PwdCanary + "\":1}"), "secret in a property NAME");
        Assert.Equal("", LogRedactor.RedactJson(null));
    }

    [Fact]
    public void Structured_fields_pass_only_through_the_allow_list_and_unknown_fields_are_dropped()
    {
        var list = new FieldAllowList(["correlationId", "route", "status", "elapsedMs", "at", "ok"]);
        var r = list.Apply(new Dictionary<string, object?>
        {
            ["correlationId"] = Guid.Parse("11111111-2222-3333-4444-555555555555"), ["route"] = "/x?token=" + TokenCanary, ["status"] = 500, ["elapsedMs"] = 12.5m,
            ["at"] = new DateTimeOffset(2026, 12, 11, 1, 2, 3, TimeSpan.FromHours(2)), ["ok"] = false,
            ["password"] = PwdCanary, ["Extra"] = KeyCanary, ["unknownBlob"] = new { Secret = TotpCanary }, ["route2"] = CookieCanary
        });
        Assert.Equal(["at", "correlationId", "elapsedMs", "ok", "route", "status"], r.Keys.OrderBy(k => k, StringComparer.Ordinal).ToArray());
        Assert.Equal("2026-12-10T23:02:03Z", r["at"]); Assert.Equal("false", r["ok"]); Assert.Equal("500", r["status"]);
        foreach (var v in r.Values) NoCanary(v, "field");
        // an allow-listed name with a non-primitive value is dropped, not stringified
        Assert.Empty(list.Apply(new Dictionary<string, object?> { ["route"] = new { A = PwdCanary } }));
        Assert.Empty(list.Apply(null));
        Assert.Equal(LogRedactor.MaxFieldValueLength + "...[TRUNCATED]".Length, list.Apply(new Dictionary<string, object?> { ["route"] = new string('z', 5000) })["route"].Length);
    }

    [Theory]
    [InlineData("password")] [InlineData("apiKey")] [InlineData("token")] [InlineData("Authorization")] [InlineData("totpSecret")] [InlineData("connectionString")] [InlineData("licenseFile")] [InlineData("cookie")] [InlineData("")] [InlineData("bad name")] [InlineData("x\ny")]
    public void A_sensitive_or_invalid_field_name_cannot_be_allow_listed(string name) => Assert.Throws<ArgumentException>(() => new FieldAllowList([name]));

    [Fact]
    public void Benign_text_is_not_mangled_beyond_control_characters()
    {
        const string benign = "Invoice 1042 posted for company 7 in 35 ms; status=ok; items=3";
        Assert.Equal(benign, LogRedactor.RedactText(benign));
        const string guid = "id 3f2b8c1e-5d4a-4b6c-9e7f-1a2b3c4d5e6f ok";
        Assert.Equal(guid, LogRedactor.RedactText(guid));
    }

    [Fact]
    public void Hostile_input_is_bounded_and_never_throws_or_hangs()
    {
        var sw = Stopwatch.StartNew();
        foreach (var s in new[] { new string('a', 100_000), new string('=', 100_000), "password=" + new string('x', 100_000), string.Concat(Enumerable.Repeat("a=", 50_000)), new string('\u0007', 50_000), "-----BEGIN " + new string('A', 50_000) })
        {
            var o = LogRedactor.RedactText(s);
            Assert.True(o.Length <= LogRedactor.MaxTextLength * 3, "bounded");
        }
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(20), "no catastrophic backtracking: " + sw.Elapsed);
    }

    [Fact]
    public void Output_scan_over_a_combined_log_line_finds_zero_canaries()
    {
        // CI-style scan: build one realistic log record from every context and assert no canary appears anywhere in the rendered line.
        var parts = new List<string>();
        foreach (var o in TextCases()) parts.Add(LogRedactor.RedactText((string)o[0]));
        parts.Add(LogRedactor.RedactException(new Exception("x " + string.Join(" ", All.Select(a => "secret=" + a)))));
        parts.Add(LogRedactor.RedactQuery("?" + string.Join("&", All.Select((a, i) => "pwd" + i + "=" + a)) + "&token=" + TokenCanary));
        parts.Add(LogRedactor.RedactJson("{\"v\":[\"" + string.Join("\",\"", All.Select(a => "password=" + a)) + "\"]}"));
        var line = string.Join(" | ", parts);
        foreach (var c in new[] { PwdCanary, TokenCanary, KeyCanary, TotpCanary, CookieCanary, SqlCanary, UserCanary, "Cnry-Jwt", "Cnry-Pem-body" }) Assert.DoesNotContain(c, line);
    }

    [Fact]
    public void Only_the_adopting_sinks_use_the_redactor_S2_S5()
    {
        var root = AppContext.BaseDirectory;
        while (root is not null && !File.Exists(Path.Combine(root, "src", "backend", "Hasm.slnx"))) root = Path.GetDirectoryName(root);
        Assert.NotNull(root);
        var re = new Regex(@"\b(LogRedactor|FieldAllowList)\b");
        var sep = Path.DirectorySeparatorChar;
        var hits = Directory.EnumerateFiles(Path.Combine(root!, "src", "backend"), "*.cs", SearchOption.AllDirectories)
            .Where(p => !p.Contains(sep + "obj" + sep) && !p.Contains(sep + "bin" + sep) && !p.EndsWith("LogRedactor.cs"))
            .Where(p => re.IsMatch(File.ReadAllText(p))).Select(p => Path.GetRelativePath(Path.Combine(root!, "src", "backend"), p).Replace('\\', '/')).ToList();
        // Intent of this pin: it tracks exactly which production files may depend on the redactor, so that every new user (and every
        // change in who relies on its guarantees) is added here deliberately after review, never silently.
        // Users: WindowsServiceHost.cs (S2 service-mode file sink), RedactingLoggerProvider.cs (S2 P1, every non-service run mode of
        // Hasm.Api), SupportBundle.cs (S5), Program.cs = Hasm.Admin/Program.cs (S2 P3: printed failure messages; Hasm.Api/Program.cs
        // references it only for the redacted startup-failure line, PR 783 review Low (1)); S6/S5 (LW-47, reviewed in docs/review-records/LW-47-review.md M-4):
        // AlertChannel.cs and SmtpAlertSender.cs (alert message and mail body), SupportBundleSections.cs (health and schema sections).
        // compared by path under src/backend (PR 783 review Low (5)), so Hasm.Api/Program.cs cannot stand in for Hasm.Admin/Program.cs
        Assert.Equal(new[] { "Hasm.Admin/Program.cs", "Hasm.Api/Hosting/RedactingLoggerProvider.cs", "Hasm.Api/Hosting/WindowsServiceHost.cs", "Hasm.Api/Program.cs", "Hasm.Infrastructure/Alerts/AlertChannel.cs", "Hasm.Infrastructure/Alerts/SmtpAlertSender.cs", "Hasm.Infrastructure/Diagnostics/SupportBundle.cs", "Hasm.Infrastructure/Diagnostics/SupportBundleSections.cs" },
            hits.OrderBy(h => h, StringComparer.Ordinal).ToArray());
    }

    [Fact]
    public void Pgpass_lines_and_fullwidth_separators_are_redacted()
    {
        var pg = LogRedactor.RedactText("db.internal:5432:hasm:hasm_app:Cnry-Pgp-71aa90bb");
        Assert.DoesNotContain("Cnry-Pgp", pg); Assert.Contains("db.internal:5432:hasm:hasm_app:", pg);
        Assert.DoesNotContain("Cnry-Pgp", LogRedactor.RedactText("*:*:*:postgres:Cnry-Pgp-71aa90bb"));
        Assert.DoesNotContain("Cnry-Fw", LogRedactor.RedactText("password\uFF1A Cnry-Fw-1a2b3c4d"));
        Assert.DoesNotContain("Cnry-Fw", LogRedactor.RedactText("password\uFF1D Cnry-Fw-1a2b3c4d"));
        Assert.DoesNotContain("Cnry-Fw", LogRedactor.RedactText("password%EF%BC%9A Cnry-Fw-1a2b3c4d"));
        Assert.DoesNotContain("Cnry-Fw", LogRedactor.RedactText("password%EF%BC%9D Cnry-Fw-1a2b3c4d"));
        Assert.DoesNotContain("Cnry-Fw", LogRedactor.RedactText("password\u2236 Cnry-Fw-1a2b3c4d"));
        Assert.DoesNotContain("Cnry-Fw", LogRedactor.RedactText("password\uA789 Cnry-Fw-1a2b3c4d"));
        // ordinary timestamps and prose are not pgpass lines
        Assert.Equal("2026-12-12 10:30:15 started", LogRedactor.RedactText("2026-12-12 10:30:15 started"));
    }

    [Fact]
    public void Startup_failure_line_is_redacted_and_has_no_stack_trace_PR783()
    {
        var line = LogRedactor.DescribeFailure(new InvalidOperationException("bind failed password=Cnry-Start-1a2b3c4d"));
        Assert.DoesNotContain("Cnry-Start", line);
        Assert.Contains("InvalidOperationException", line);
        Assert.DoesNotContain("\n", line);
        var src = File.ReadAllText(Path.Combine(FindRoot(), "src", "backend", "Hasm.Api", "Program.cs"));
        Assert.Contains("LogRedactor.DescribeFailure(ex)", src);
    }

    [Fact]
    public void A_split_name_fragment_that_is_a_long_sensitive_word_run_is_found_LW47_Q1()
    {
        Assert.DoesNotContain("ZZVAL1", LogRedactor.RedactText("oauth2clientpass\nword=ZZVAL1"));
        Assert.DoesNotContain("ZZVAL1", LogRedactor.RedactText("PrimaryDatabase1Pass\nword=ZZVAL1"));
        // the P-1 protection stays: a hex run is still not folded into a name
        var hex = new string('a', 8) + "1234567890abcdef" + "0123";
        Assert.DoesNotContain(hex + "token", LogRedactor.RedactText("id " + hex + "\ntoken: 1"));
    }

    private static string FindRoot()
    {
        var root = AppContext.BaseDirectory;
        while (root is not null && !File.Exists(Path.Combine(root, "src", "backend", "Hasm.slnx"))) root = Path.GetDirectoryName(root);
        return root!;
    }
}
