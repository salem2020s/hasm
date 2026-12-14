using System.Security.Cryptography;
using System.Text;
using Hasm.Infrastructure.Alerts;
using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.Diagnostics;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// Phase 4.6 S8 evidence: ONE consolidated canary-corpus suite across the merged components. A unique fake secret is planted in every field type named in docs/PHASE-4.6.md (exceptions, headers, query strings, SQL text,
/// model-validation errors, nested JSON, multi-line text, look-alike characters, split and escaped key names) and must have ZERO occurrences in the outputs of: LogRedactor, the support bundle writer (plain and encrypted),
/// the alert channel and mail builder, the bundle sections and the key-rotation-check output. All values are fake.
/// </summary>
public sealed class OperationsEvidenceTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "hasm-evidence-" + Guid.NewGuid().ToString("N"));
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 8, 0, 0, TimeSpan.Zero);
    private const string Pass = "correct horse battery staple";
    private static string Dash => new('-', 5);

    public OperationsEvidenceTests() { Directory.CreateDirectory(root); }
    public void Dispose() { try { Directory.Delete(root, true); } catch (IOException) { } }

    private static string Secret(int i) => "Cnry-Ev-" + i.ToString("D2") + "-a7f3c91e";

    /// <summary>Corpus: (kind, template with {S}). Kinds mirror the field types of the plan's security considerations.</summary>
    private static readonly (string Kind, string Template)[] Corpus =
    [
        ("exception", "Npgsql.PostgresException: connection failed: Host=db;Username=app;Password={S};Timeout=5"),
        ("exception", "System.InvalidOperationException: login failed for user '{S}'"),
        ("header", "Authorization: Bearer {S}"),
        ("header", "Cookie: sid={S}; theme=dark"),
        ("header", "X-Api-Key: {S}"),
        ("query", "GET /api/v1/x?access_token={S}&page=2"),
        ("query", "GET /reset?token={S}"),
        ("sql", "INSERT INTO users(name,password) VALUES ('bob','{S}')"),
        ("sql", "ERROR: duplicate key value violates unique constraint DETAIL: Key (email)=({S}) already exists."),
        ("validation", "The value '{S}' is not valid for Amount."),
        ("validation", "Field 'Pin' must be 4 digits but was \"{S}\"."),
        ("nested-json", "{\"user\":{\"profile\":{\"password\":\"{S}\"},\"items\":[{\"apiKey\":\"{S}\"}]}}"),
        ("nested-json", "{\"a\":[{\"b\":{\"token\":\"{S}\"}}]}"),
        ("multi-line", "line1\r\nline2 password={S}\r\nline3 ok"),
        ("multi-line", "first\nforged: INFO admin logged in\nclient_secret: {S}"),
        ("multi-line", Dash + "BEGIN PRIVATE KEY" + Dash + "\n{S}\n" + Dash + "END PRIVATE KEY" + Dash),
        ("look-alike", "p\u0430ssword={S}"),
        ("look-alike", "t\u043Eken={S}"),
        ("look-alike", "\uFF50\uFF41\uFF53\uFF53\uFF57\uFF4F\uFF52\uFF44=\uFF1D{S}"),
        ("look-alike", "secret\uFF1A {S}"),
        ("split-key", "pass\nword={S}"),
        ("split-key", "api_\r\nkey = {S}"),
        ("escaped-key", "{\"\\u0070assword\":\"{S}\"}"),
        ("url", "postgres://app:{S}@localhost:5432/hasm"),
        ("encoded", "double %2570assword%253D{S}"),
        ("encoded", "password=" + "{B64}"),
    ];

    private static string Fill(string template, string secret) => template.Replace("{S}", secret).Replace("{B64}", Convert.ToBase64String(Encoding.UTF8.GetBytes(secret)));

    /// <summary>Echo items: an attempted VALUE quoted in SQL or validation text, with no key name. Free prose cannot be recognised by the generic scanner (documented limit); the protection is the dedicated entry points (RedactSqlOrValidationText, RedactException) and the rule that dynamic data reaches alerts only as an exception.</summary>
    private static readonly HashSet<int> EchoIndexes = [7, 9, 10];

    public static IEnumerable<object[]> Cases() => Corpus.Select((c, i) => new object[] { i, c.Kind }).Where(c => !EchoIndexes.Contains((int)c[0]));
    public static IEnumerable<object[]> EchoCases() => Corpus.Select((c, i) => new object[] { i, c.Kind }).Where(c => EchoIndexes.Contains((int)c[0]));

    [Fact]
    public void The_echo_set_is_exactly_the_quoted_value_items() =>
        Assert.All(EchoIndexes, i => Assert.True(Corpus[i].Kind is "sql" or "validation" && (Corpus[i].Template.Contains("'{S}'") || Corpus[i].Template.Contains("\"{S}\""))));

    [Theory, MemberData(nameof(EchoCases))]
    public async Task Quoted_attempted_values_are_removed_by_the_dedicated_entry_points_and_by_the_alert_exception_path(int i, string kind)
    {
        var t = Input(i, out var s); var where = kind + "#" + i;
        Clean(LogRedactor.RedactSqlOrValidationText(t), s, where + " sql/validation");
        Clean(LogRedactor.RedactException(new InvalidOperationException(t)), s, where + " exception");
        var ch = new AlertChannel(new AlertFakeClock()); var transport = new CaptureTransport();
        var ev = ch.Raise(AlertSeverity.Critical, "evidence.echo", "operation failed", new InvalidOperationException(t)).Event!;
        Clean(ev.Message, s, where + " alert");
        var sender = new SmtpAlertSender(new SmtpAlertOptions { Enabled = true, Host = "smtp.example.org", From = "alerts@example.org", To = ["admin@example.org"], UseCredentials = false }, transport, new FixedSecrets(), new AlertFakeClock());
        await sender.SendAsync(ev);
        Clean(transport.Mails[0].Body.Replace("\r\n", " "), s, where + " mail");
    }

    private static void Clean(string output, string secret, string where)
    {
        Assert.False(output.Contains(secret, StringComparison.OrdinalIgnoreCase), where + ": plain secret leaked: " + output);
        Assert.False(output.Contains(Convert.ToBase64String(Encoding.UTF8.GetBytes(secret)), StringComparison.Ordinal), where + ": base64 secret leaked: " + output);
        Assert.DoesNotContain('\r', output); Assert.DoesNotContain('\n', output);
    }

    private static string Input(int i, out string secret) { secret = Secret(i); return Fill(Corpus[i].Template, secret); }

    [Fact]
    public void The_scan_itself_detects_a_leak()
    {
        Assert.ThrowsAny<Xunit.Sdk.XunitException>(() => Clean("x " + Secret(1).ToLowerInvariant() + " y", Secret(1), "meta"));
        Assert.ThrowsAny<Xunit.Sdk.XunitException>(() => Clean("x " + Convert.ToBase64String(Encoding.UTF8.GetBytes(Secret(1))), Secret(1), "meta"));
        Assert.ThrowsAny<Xunit.Sdk.XunitException>(() => Clean("a\nb", Secret(1), "meta"));
        Assert.True(Corpus.Select(c => c.Kind).Distinct().Count() >= 9);
    }

    [Theory, MemberData(nameof(Cases))]
    public void LogRedactor_entry_points_never_output_the_secret(int i, string kind)
    {
        var t = Input(i, out var s); var where = kind + "#" + i;
        Clean(LogRedactor.RedactText(t), s, where + " text");
        Clean(LogRedactor.RedactSqlOrValidationText(t), s, where + " sql/validation");
        Clean(LogRedactor.RedactException(new InvalidOperationException(t)), s, where + " exception");
        Clean(LogRedactor.RedactJson(t), s, where + " json");
        foreach (var v in LogRedactor.RedactHeaders([new("X-Note", [t])]).Values) Clean(v, s, where + " header value");
        foreach (var v in new FieldAllowList(["note"]).Apply([new("note", t)]).Values) Clean(v, s, where + " allow-list");
        if (kind == "query") Clean(LogRedactor.RedactQuery(t[(t.IndexOf('?') + 1)..]), s, where + " query");
    }

    [Fact]
    public void LogRedactor_structured_entry_points_hide_sensitive_names_and_unknown_fields()
    {
        var s = Secret(90);
        var headers = LogRedactor.RedactHeaders([new("Authorization", ["Bearer " + s]), new("Set-Cookie", ["sid=" + s]), new("X-Trace", ["abc"])]);
        Assert.All(headers.Values, v => Assert.DoesNotContain(s, v)); Assert.Equal("abc", headers["X-Trace"]);
        Assert.DoesNotContain(s, LogRedactor.RedactQuery("?ok=1&password=" + s + "&Token=" + s));
        Assert.DoesNotContain(s, LogRedactor.RedactJson("{\"a\":{\"private_key\":\"" + s + "\",\"n\":[{\"secret\":{\"x\":\"" + s + "\"}}]}}"));
        Assert.Empty(new FieldAllowList(["ok"]).Apply([new("password", s), new("other", s)]));
        Assert.Throws<ArgumentException>(() => new FieldAllowList(["password"]));
    }

    [Theory, MemberData(nameof(Cases))]
    public void Support_bundle_plain_and_encrypted_forms_never_contain_the_secret(int i, string kind)
    {
        var t = Input(i, out var s); var where = kind + "#" + i;
        var entries = new[] { new SupportBundleEntry("log-20261213.txt", t), new SupportBundleEntry("configuration.txt", SupportBundle.RenderConfiguration([new("Hasm__Note", t), new("Hasm__Database__Password", s)])) };
        var plain = SupportBundle.BuildPlain(entries, Now);
        var plainText = Encoding.UTF8.GetString(plain);
        Assert.DoesNotContain(s, plainText, StringComparison.OrdinalIgnoreCase); Assert.DoesNotContain(Convert.ToBase64String(Encoding.UTF8.GetBytes(s)), plainText);
        var enc = SupportBundle.Encrypt(plain, Pass);
        Assert.False(enc.AsSpan().IndexOf(Encoding.UTF8.GetBytes(s)) >= 0, where + ": plaintext secret inside the encrypted file");
        var back = Encoding.UTF8.GetString(SupportBundle.Decrypt(enc, Pass));
        Assert.DoesNotContain(s, back, StringComparison.OrdinalIgnoreCase); Assert.DoesNotContain(Convert.ToBase64String(Encoding.UTF8.GetBytes(s)), back);
        // written to a real directory: the file on disk has no plaintext either
        var name = SupportBundle.WriteToDirectory(root, enc, Now.AddSeconds(i));
        Assert.False(File.ReadAllBytes(Path.Combine(root, name)).AsSpan().IndexOf(Encoding.UTF8.GetBytes(s)) >= 0);
    }

    private sealed class CaptureTransport : ISmtpTransport
    {
        public readonly List<SmtpMail> Mails = [];
        public Task SendAsync(SmtpMail mail, SmtpConnection connection, SmtpCredentials? credentials, CancellationToken ct) { Mails.Add(mail); return Task.CompletedTask; }
    }

    private sealed class FixedSecrets : ISecretSource { public string? Read(string name) => "Cnry-Ev-Smtp-Cred-0042"; }

    [Theory, MemberData(nameof(Cases))]
    public async Task Alert_channel_events_and_mails_never_contain_the_secret(int i, string kind)
    {
        var t = Input(i, out var s); var where = kind + "#" + i;
        var clock = new AlertFakeClock(); var ch = new AlertChannel(clock);
        var t1 = new CaptureTransport();
        var sender = new SmtpAlertSender(new SmtpAlertOptions { Enabled = true, Host = "smtp.example.org", From = "alerts@example.org", To = ["admin@example.org"] }, t1, new FixedSecrets(), clock);
        var events = new[]
        {
            ch.Raise(AlertSeverity.Critical, "evidence.message", t).Event!,
            ch.Raise(AlertSeverity.Critical, "evidence.exception", "failed", new InvalidOperationException(t)).Event!,
        };
        foreach (var e in events)
        {
            foreach (var f in new[] { e.Message, e.Code, e.Source }) Clean(f, s, where + " event");
            var r = await sender.SendAsync(e);
            Assert.Equal(SmtpSendStatus.Sent, r.Status);
        }
        foreach (var m in t1.Mails) foreach (var f in new[] { m.Body.Replace("\r\n", " "), m.Subject, m.From, string.Join(",", m.To) }) { Clean(f, s, where + " mail"); Assert.DoesNotContain("Cnry-Ev-Smtp-Cred-0042", f); }
        // forged event handed straight to the mail builder (bypassing the channel): the builder redacts again
        var forged = AlertMailBuilder.Build(new SmtpAlertOptions { Enabled = true, Host = "h.example.org", From = "a@example.org", To = ["b@example.org"] }, new AlertEvent(AlertSeverity.Critical, "forged", t, Now, "api", 0));
        Clean(forged.Body.Replace("\r\n", " "), s, where + " forged-event mail");
    }

    [Theory, MemberData(nameof(Cases))]
    public void Bundle_sections_never_contain_the_secret(int i, string kind)
    {
        var t = Input(i, out var s); var where = kind + "#" + i;
        var entries = SupportBundleSections.BuildEntries([new("db", "down", t, Now)], [new("system", ["0001", t], 1)]);
        foreach (var e in entries) Clean(e.Content.TrimEnd('\n').Replace("\n", " "), s, where + " " + e.Name);
        var doc = Encoding.UTF8.GetString(SupportBundle.BuildPlainWithSections([new("log-1.txt", "ok")], entries, Now));
        Assert.DoesNotContain(s, doc, StringComparison.OrdinalIgnoreCase);
    }

    private static string KeyCanaryBase64(out string material)
    {
        var raw = new byte[48];
        var seed = Encoding.ASCII.GetBytes("Cnry-Ev-Key-Material-0123456789-abcdef-XYZ");
        Array.Copy(seed, raw, Math.Min(seed.Length, raw.Length));
        material = Convert.ToBase64String(raw);
        return material;
    }

    [Fact]
    public void Key_rotation_check_output_never_contains_key_material_or_paths()
    {
        var dir = Path.Combine(root, "keys");
        if (OperatingSystem.IsWindows()) Directory.CreateDirectory(dir); else Directory.CreateDirectory(dir, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        var b64 = KeyCanaryBase64(out var material);
        var hex = Convert.ToHexString(Convert.FromBase64String(material));
        foreach (var id in new[] { "k1", "k2" })
        {
            var path = Path.Combine(dir, id + ".hkey");
            AuditFilePermissions.CreateOwnerOnlyFile(path, Encoding.ASCII.GetBytes(b64 + "\n"));
            File.SetLastWriteTimeUtc(path, Now.UtcDateTime.AddDays(-400));
        }
        var o = new StringWriter(); var e = new StringWriter();
        var code = KeyRotationCheck.Run([new("audit-mac-keys", dir, "k2", ".hkey", AuditKeyRing.IsValidKeyId, false, [])], Now, 365, o, e);
        Assert.Equal(KeyRotationCheck.Advisories, code);
        var all = o.ToString() + e.ToString();
        Assert.Contains("rotation_due", all);
        foreach (var frag in new[] { b64, hex, hex.ToLowerInvariant(), "Cnry-Ev-Key", Convert.ToBase64String(Encoding.ASCII.GetBytes("Cnry-Ev-Key")), dir, root }) Assert.DoesNotContain(frag, all, StringComparison.OrdinalIgnoreCase);
        for (var i = 0; i + 20 <= b64.Length; i += 4) Assert.DoesNotContain(b64.Substring(i, 20), all);
        // a bad configuration refuses without echoing the directory
        var o2 = new StringWriter(); var e2 = new StringWriter();
        Assert.Equal(KeyRotationCheck.BadConfig, KeyRotationCheck.Run([new("audit-mac-keys", Path.Combine(root, "Cnry-Ev-missing-dir"), "k2", ".hkey", AuditKeyRing.IsValidKeyId, false, [])], Now, 365, o2, e2));
        Assert.DoesNotContain("Cnry-Ev-missing-dir", o2.ToString() + e2.ToString());
    }

    [Fact]
    public void Look_alike_and_split_forms_are_also_closed_in_the_mail_and_bundle_paths_with_the_same_secret()
    {
        var s = Secret(91);
        var forms = new[] { "p\u0430ssword=" + s, "pass\nword=" + s, "{\"\\u0070assword\":\"" + s + "\"}", "password=" + Convert.ToBase64String(Encoding.UTF8.GetBytes("password=" + s)) };
        foreach (var f in forms)
        {
            var bundle = Encoding.UTF8.GetString(SupportBundle.BuildPlain([new("log-1.txt", "a\n" + f + "\nb")], Now));
            Assert.DoesNotContain(s, bundle);
            var ev = new AlertChannel(new AlertFakeClock()).Raise(AlertSeverity.Warning, "x", f).Event!;
            Assert.DoesNotContain(s, ev.Message);
        }
    }
}
