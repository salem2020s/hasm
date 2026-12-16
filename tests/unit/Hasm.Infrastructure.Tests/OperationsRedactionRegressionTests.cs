using System.Text;
using Hasm.Infrastructure.Alerts;
using Hasm.Infrastructure.Diagnostics;
using Hasm.Infrastructure.Updates;
using Xunit;

namespace Hasm.Infrastructure.Tests;

/// <summary>CLOUD-OPS-1 C20: end-to-end redaction regression for the support bundle (every input source at once, plain and encrypted forms) and denied paths. Every secret is a planted canary.</summary>
public sealed class OperationsRedactionRegressionTests : IDisposable
{
    private const string Pass = "Cnry-Pass-9f3a77c1d2";
    private const string Token = "Cnry-Token-5be10c88a4";
    private const string Conn = "Cnry-Conn-Pw-31aa90ef";
    private readonly string dir = Path.Combine(Path.GetTempPath(), "hasm-c20-" + Guid.NewGuid().ToString("N"));
    public OperationsRedactionRegressionTests() => Directory.CreateDirectory(dir);
    public void Dispose() { try { Directory.Delete(dir, true); } catch (IOException) { } }

    private static readonly string[] Canaries = [Pass, Token, Conn];

    private static void AssertClean(string text) { foreach (var c in Canaries) Assert.DoesNotContain(c, text); }

    [Fact]
    public void Bundle_from_every_source_holds_no_planted_secret_in_plain_or_encrypted_form()
    {
        var logs = Path.Combine(dir, "logs"); Directory.CreateDirectory(logs);
        File.WriteAllText(Path.Combine(logs, "hasm-20261216.log"), $"start ok\npassword={Pass}\nAuthorization: Bearer {Token}\nHost=db;Username=u;Password={Conn};Database=d\n");
        var entries = new List<SupportBundleEntry>
        {
            new("environment.txt", "os=linux\n"),
            new("configuration.txt", SupportBundle.RenderConfiguration([new("Hasm__Database__Password", Pass), new("Hasm__Other", $"Password={Conn}"), new("Hasm__Plain", "fine")])),
        };
        entries.AddRange(SupportBundle.ReadLogTails(logs));
        var facts = new List<LiveDatabaseFacts> { new("c1", true, $"password={Pass}", [new("0001_x.sql", "a")]), new("system", false, null, [new("0001_x.sql", "a")]) };
        var t = new DateTimeOffset(2026, 12, 16, 1, 0, 0, TimeSpan.Zero);
        var plain = SupportBundle.BuildPlainWithSections(entries, SupportBundleLiveInputs.Entries(facts, t), t);
        AssertClean(Encoding.UTF8.GetString(plain));
        Assert.Contains("fine", Encoding.UTF8.GetString(plain));   // not blanked wholesale
        var enc = SupportBundle.Encrypt(plain, "a-long-passphrase-0042");
        AssertClean(Encoding.Latin1.GetString(enc));
        AssertClean(Encoding.UTF8.GetString(SupportBundle.Decrypt(enc, "a-long-passphrase-0042")));
    }

    [Theory]
    [InlineData("../x")]
    [InlineData("a/b")]
    [InlineData("")]
    public void Entry_names_that_could_escape_are_refused(string name)
    {
        Assert.Throws<SupportBundleException>(() => SupportBundle.BuildPlain([new(name, "x")], DateTimeOffset.UnixEpoch));
    }

    [Fact]
    public void Denied_destinations_are_refused_without_writing()
    {
        Assert.Throws<SupportBundleException>(() => SupportBundle.WriteToDirectory(dir + "/../etc", [1], DateTimeOffset.UnixEpoch));
        Assert.Throws<SupportBundleException>(() => SupportBundle.WriteToDirectory("relative", [1], DateTimeOffset.UnixEpoch));
        Assert.Throws<SupportBundleException>(() => SupportBundle.WriteToDirectory(Path.Combine(dir, "missing"), [1], DateTimeOffset.UnixEpoch));
        Assert.Empty(Directory.GetFiles(dir));
    }

    [Fact]
    public void Alert_refusal_messages_never_carry_configured_values()
    {
        var cfg = new Dictionary<string, string> { ["Hasm:Alerts:Smtp:Enabled"] = "true", ["Hasm:Alerts:Smtp:Host"] = $"{Token}/bad", ["Hasm:Alerts:SecretFile"] = "/x" };
        var ex = Assert.Throws<ArgumentException>(() => AlertDispatchComposition.TryCompose(k => cfg.GetValueOrDefault(k), new AlertChannel(new AlertFakeClock()), new NullTransport(), new AlertFakeClock()));
        AssertClean(ex.Message);
    }

    private sealed class NullTransport : ISmtpTransport
    {
        public Task SendAsync(SmtpMail mail, SmtpConnection c, SmtpCredentials? creds, CancellationToken ct) => Task.CompletedTask;
    }
}
