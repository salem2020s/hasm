using Hasm.Infrastructure.Alerts;

namespace Hasm.Infrastructure.Tests;

/// <summary>CLOUD-OPS-1 C18: gated composition of channel, SMTP sender and worker. Fakes only; every secret below is a planted canary.</summary>
public class AlertDispatchCompositionTests
{
    private const string PassCanary = "Cnry-Comp-Pass-77aa01bc";
    private const string HostCanary = "internal-smtp-canary.example.org";

    private sealed class Transport : ISmtpTransport
    {
        public readonly List<(SmtpMail Mail, SmtpCredentials? Creds)> Calls = [];
        public int FailFirst;
        public Task SendAsync(SmtpMail mail, SmtpConnection c, SmtpCredentials? creds, CancellationToken ct)
        {
            Calls.Add((mail, creds));
            if (Calls.Count <= FailFirst) throw new SmtpTransportException(true);
            return Task.CompletedTask;
        }
    }

    private sealed class Secrets : ISecretSource
    {
        public string? Read(string name) => name == "smtp.username" ? "u-canary" : name == "smtp.password" ? PassCanary : null;
    }

    private static Func<string, string?> Cfg(Dictionary<string, string> d) => k => d.TryGetValue(k, out var v) ? v : null;
    private static Dictionary<string, string> Good() => new()
    {
        ["Hasm:Alerts:Smtp:Enabled"] = "true", ["Hasm:Alerts:Smtp:Host"] = "smtp.example.org", ["Hasm:Alerts:Smtp:From"] = "alerts@example.org",
        ["Hasm:Alerts:Smtp:To"] = "admin@example.org", ["Hasm:Alerts:SecretFile"] = "/etc/hasm/alerts.secret",
    };
    private static AlertChannel Ch() => new(new AlertFakeClock());

    [Theory]
    [InlineData(null)]
    [InlineData("TRUE")]
    [InlineData("1")]
    [InlineData("false")]
    public void Not_exactly_true_is_inert(string? v)
    {
        var d = Good(); if (v is null) d.Remove("Hasm:Alerts:Smtp:Enabled"); else d["Hasm:Alerts:Smtp:Enabled"] = v;
        Assert.Null(AlertDispatchComposition.TryCompose(Cfg(d), Ch(), new Transport(), new AlertFakeClock(), null, new Secrets()));
    }

    [Fact]
    public void Enabled_without_secret_file_refuses_with_fixed_code()
    {
        var d = Good(); d.Remove("Hasm:Alerts:SecretFile");
        var ex = Assert.Throws<ArgumentException>(() => AlertDispatchComposition.TryCompose(Cfg(d), Ch(), new Transport(), new AlertFakeClock()));
        Assert.Contains("alert_secret_file_not_configured", ex.Message);
    }

    [Fact]
    public void Invalid_settings_refuse_with_codes_never_values()
    {
        var d = Good(); d["Hasm:Alerts:Smtp:Host"] = HostCanary + "/bad"; d["Hasm:Alerts:Smtp:Port"] = "x"; d["Hasm:Alerts:Smtp:UseTls"] = "false";
        var ex = Assert.Throws<ArgumentException>(() => AlertDispatchComposition.TryCompose(Cfg(d), Ch(), new Transport(), new AlertFakeClock(), null, new Secrets()));
        Assert.Contains("smtp_host_invalid", ex.Message);
        Assert.Contains("smtp_config_port_invalid", ex.Message);
        Assert.Contains("smtp_tls_required", ex.Message);
        Assert.DoesNotContain(HostCanary, ex.Message);
    }

    [Fact]
    public async Task Composed_worker_retries_transient_failure_and_never_leaks_the_secret()
    {
        var t = new Transport { FailFirst = 1 };
        var ch = Ch();
        var composed = AlertDispatchComposition.TryCompose(Cfg(Good()), ch, t, new AlertFakeClock(), (_, _) => Task.CompletedTask, new Secrets())!;
        await composed.Worker.StartAsync();
        ch.Raise(AlertSeverity.Critical, "disk.full", "disk full password=" + PassCanary);
        for (var i = 0; i < 200 && composed.Worker.Stats.Sent < 1; i++) await Task.Delay(25);
        await composed.Worker.StopAsync();
        Assert.Equal(1, composed.Worker.Stats.Sent);
        Assert.Equal(2, t.Calls.Count);
        Assert.All(t.Calls, c => { Assert.DoesNotContain(PassCanary, c.Mail.Body); Assert.DoesNotContain(PassCanary, c.Mail.Subject); });
    }

    [Fact]
    public async Task Below_minimum_severity_is_not_sent()
    {
        var t = new Transport(); var ch = Ch();
        var composed = AlertDispatchComposition.TryCompose(Cfg(Good()), ch, t, new AlertFakeClock(), (_, _) => Task.CompletedTask, new Secrets())!;
        await composed.Worker.StartAsync();
        ch.Raise(AlertSeverity.Info, "info.only", "hello");
        await Task.Delay(300);
        await composed.Worker.StopAsync();
        Assert.Empty(t.Calls);
    }

    [Fact]
    public async Task Permanent_failure_is_not_retried()
    {
        var t = new Transport(); var ch = Ch();
        var composed = AlertDispatchComposition.TryCompose(Cfg(Good()), ch, new PermTransport(t), new AlertFakeClock(), (_, _) => Task.CompletedTask, new Secrets())!;
        await composed.Worker.StartAsync();
        ch.Raise(AlertSeverity.Critical, "disk.full", "disk full");
        for (var i = 0; i < 200 && composed.Worker.Stats.Failed < 1; i++) await Task.Delay(25);
        await composed.Worker.StopAsync();
        Assert.Equal(1, composed.Worker.Stats.Failed);
        Assert.Single(t.Calls);
    }

    private sealed class PermTransport(Transport inner) : ISmtpTransport
    {
        public Task SendAsync(SmtpMail mail, SmtpConnection c, SmtpCredentials? creds, CancellationToken ct) { inner.Calls.Add((mail, creds)); throw new SmtpTransportException(false); }
    }
}
