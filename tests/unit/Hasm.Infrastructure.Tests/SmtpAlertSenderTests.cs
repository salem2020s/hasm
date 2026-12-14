using Hasm.Infrastructure.Alerts;

namespace Hasm.Infrastructure.Tests;

/// <summary>Phase 4.6 S6: SMTP alert sender with fakes only (no network, no real credential). Every secret below is a fake canary.</summary>
public class SmtpAlertSenderTests
{
    private const string UserCanary = "cnry-smtp-user-4471";
    private const string PassCanary = "Cnry-Smtp-Pass-90ab12ef";
    private const string BodyCanary = "Cnry-Smtp-Body-5d6e7f80";

    private sealed class FakeTransport : ISmtpTransport
    {
        public readonly List<(SmtpMail Mail, SmtpConnection Conn, SmtpCredentials? Creds)> Calls = [];
        public Queue<Exception?> Script = new();
        public Func<CancellationToken, Task>? Hook;
        public async Task SendAsync(SmtpMail mail, SmtpConnection connection, SmtpCredentials? credentials, CancellationToken ct)
        {
            Calls.Add((mail, connection, credentials));
            if (Hook is not null) await Hook(ct);
            if (Script.Count > 0 && Script.Dequeue() is { } ex) throw ex;
        }
    }

    private sealed class MapSecrets(Dictionary<string, string> map) : ISecretSource
    {
        public int Reads;
        public string? Read(string name) { Reads++; return map.TryGetValue(name, out var v) ? v : null; }
    }

    private static SmtpAlertOptions Good() => new() { Enabled = true, Host = "smtp.example.org", From = "alerts@example.org", To = ["admin@example.org"] };
    private static MapSecrets Creds() => new(new() { ["smtp.username"] = UserCanary, ["smtp.password"] = PassCanary });
    private static AlertEvent Evt(string msg = "disk full", string code = "disk.full", AlertSeverity s = AlertSeverity.Critical) => new(s, code, msg, new DateTimeOffset(2026, 12, 13, 8, 0, 0, TimeSpan.Zero), "api", 0);

    private static SmtpAlertSender Make(SmtpAlertOptions o, FakeTransport t, ISecretSource? s = null, AlertChannel? ch = null, List<TimeSpan>? delays = null, AlertFakeClock? clock = null) =>
        new(o, t, s ?? Creds(), clock ?? new AlertFakeClock(), ch, (d, _) => { delays?.Add(d); return Task.CompletedTask; });

    [Fact]
    public async Task Disabled_by_default_sends_nothing_and_needs_no_valid_settings()
    {
        var t = new FakeTransport(); var o = new SmtpAlertOptions();
        Assert.False(o.Enabled); Assert.True(o.UseTls); Assert.False(o.AllowPlaintext);
        var r = await Make(o, t).SendAsync(Evt());
        Assert.Equal(SmtpSendStatus.Disabled, r.Status); Assert.Empty(t.Calls);
    }

    [Fact]
    public async Task A_valid_alert_is_sent_once_with_tls_credentials_and_a_redacted_body()
    {
        var t = new FakeTransport(); var s = Creds();
        var r = await Make(Good(), t, s).SendAsync(Evt("Host=db;Password=" + BodyCanary + "\r\nBcc: evil@example.org"));
        Assert.Equal(SmtpSendStatus.Sent, r.Status); Assert.Equal(1, r.Attempts);
        var c = Assert.Single(t.Calls);
        Assert.True(c.Conn.RequireTls); Assert.Equal(587, c.Conn.Port); Assert.Equal(TimeSpan.FromSeconds(15), c.Conn.Timeout);
        Assert.Equal(UserCanary, c.Creds!.UserName);
        Assert.DoesNotContain(BodyCanary, c.Mail.Body); Assert.DoesNotContain(PassCanary, c.Mail.Body); Assert.DoesNotContain(PassCanary, c.Mail.Subject);
        Assert.Equal("[HASM] CRITICAL disk.full", c.Mail.Subject);
        Assert.DoesNotContain("\r\nBcc:", c.Mail.Body.Replace("\r\n", "\n").Replace("\n", "\r\n").Split("\r\n\r\n", 2)[1]);
        Assert.Equal(["admin@example.org"], c.Mail.To);
    }

    [Fact]
    public void Plaintext_without_the_explicit_setting_is_refused_and_with_it_raises_a_warning()
    {
        var ex = Assert.Throws<ArgumentException>(() => Make(Good() with { UseTls = false }, new FakeTransport()));
        Assert.Equal("smtp_tls_required", ex.Message);
        var ch = new AlertChannel(new AlertFakeClock());
        Make(Good() with { UseTls = false, AllowPlaintext = true }, new FakeTransport(), ch: ch);
        var warn = Assert.Single(ch.Recent());
        Assert.Equal("smtp_plaintext_in_use", warn.Code); Assert.Equal(AlertSeverity.Warning, warn.Severity);
        Assert.Throws<ArgumentException>(() => Make(Good() with { UseTls = true, AllowPlaintext = true }, new FakeTransport()));
    }

    [Fact]
    public async Task Plaintext_mode_tells_the_transport_that_tls_is_off()
    {
        var t = new FakeTransport();
        await Make(Good() with { UseTls = false, AllowPlaintext = true }, t, ch: new AlertChannel(new AlertFakeClock())).SendAsync(Evt());   // plaintext needs a channel (L-2)
        Assert.False(t.Calls[0].Conn.RequireTls);
    }

    [Fact]
    public void Plaintext_without_an_alert_channel_is_refused_so_the_warning_cannot_be_lost()
    {
        var ex = Assert.Throws<ArgumentException>(() => Make(Good() with { UseTls = false, AllowPlaintext = true }, new FakeTransport()));
        Assert.Equal("smtp_plaintext_requires_alert_channel", ex.Message);
        Make(Good(), new FakeTransport());   // TLS needs no channel
    }

    private sealed class ImplicitTlsTransport : ISmtpTransport
    {
        public bool SupportsImplicitTls => true;
        public Task SendAsync(SmtpMail mail, SmtpConnection connection, SmtpCredentials? credentials, CancellationToken ct) => Task.CompletedTask;
    }

    [Fact]
    public void Tls_on_port_465_is_refused_unless_the_transport_supports_implicit_tls()
    {
        var ex = Assert.Throws<ArgumentException>(() => Make(Good() with { Port = 465 }, new FakeTransport()));
        Assert.Equal("smtp_implicit_tls_unsupported", ex.Message);
        Assert.Contains("smtp_implicit_tls_unsupported", SmtpAlertValidation.Validate(Good() with { Port = 465 }));
        Assert.False(((ISmtpTransport)new SystemNetSmtpTransport()).SupportsImplicitTls);
        Assert.Empty(SmtpAlertValidation.Validate(Good() with { Port = 465 }, transportSupportsImplicitTls: true));
        _ = new SmtpAlertSender(Good() with { Port = 465 }, new ImplicitTlsTransport(), Creds(), new AlertFakeClock());
        Assert.Empty(SmtpAlertValidation.Validate(Good() with { Port = 587 }));
        Assert.Empty(SmtpAlertValidation.Validate(Good() with { Port = 465, UseTls = false, AllowPlaintext = true }));   // plaintext on 465 is the plaintext rule's business
    }

    public static IEnumerable<object[]> BadAddresses() => new[]
    {
        "a@example.org\r\nBcc: evil@example.org", "a@example.org\nBcc:x@y.org", "a@exa\0mple.org", "Name <a@example.org>", "\"Cnry\" <a@example.org>", "a b@example.org", "a@@example.org",
        "a@example", "@example.org", "a@-example.org", "a@example..org", ".a@example.org", "a..b@example.org", "a@exämple.org", "a;b@example.org", "a,b@example.org", "(c)a@example.org",
        "a@example.org>", new string('a', 65) + "@example.org", "a@" + new string('b', 64) + ".org", "",
    }.Select(a => new object[] { a });

    [Theory, MemberData(nameof(BadAddresses))]
    public void Header_injection_and_malformed_addresses_are_refused_in_from_and_to(string bad)
    {
        Assert.False(SmtpAlertValidation.IsValidAddress(bad));
        var e1 = Assert.Throws<ArgumentException>(() => Make(Good() with { From = bad }, new FakeTransport()));
        Assert.Contains("smtp_from_invalid", e1.Message); Assert.DoesNotContain("example", e1.Message);
        var e2 = Assert.Throws<ArgumentException>(() => Make(Good() with { To = ["ok@example.org", bad] }, new FakeTransport()));
        Assert.Contains("smtp_recipients_invalid", e2.Message);
    }

    [Fact]
    public void A_display_name_carrying_a_secret_is_refused_without_echo()
    {
        var e = Assert.Throws<ArgumentException>(() => Make(Good() with { From = PassCanary + " <alerts@example.org>" }, new FakeTransport()));
        Assert.DoesNotContain(PassCanary, e.Message);
    }

    [Theory]
    [InlineData("[HASM]\r\nBcc: evil@example.org")]
    [InlineData("[HASM]\nX: y")]
    [InlineData("[HASM]\0")]
    [InlineData("[HÄSM]")]
    [InlineData("=?UTF-8?B?QmNjOiBldmls?=\u0001")]
    public void A_subject_prefix_with_control_or_non_ascii_characters_is_refused(string prefix) =>
        Assert.Contains("smtp_subject_prefix_invalid", Assert.Throws<ArgumentException>(() => Make(Good() with { SubjectPrefix = prefix }, new FakeTransport())).Message);

    [Fact]
    public async Task The_subject_never_contains_message_text_and_an_invalid_code_is_refused_at_build()
    {
        var t = new FakeTransport();
        var r = await Make(Good(), t).SendAsync(Evt("m", code: "bad\r\nBcc: evil@example.org"));
        Assert.Equal(SmtpSendStatus.Refused, r.Status); Assert.Equal("smtp_alert_code_invalid", r.Code); Assert.Empty(t.Calls);
        var long64 = new string('a', 64);
        var ok = await Make(Good() with { SubjectPrefix = new string('P', 40) }, t).SendAsync(Evt("m", long64));
        Assert.Equal(SmtpSendStatus.Sent, ok.Status);
        Assert.True(t.Calls[^1].Mail.Subject.Length <= 200);
    }

    [Fact]
    public void Mail_body_is_bounded_and_redacted_again_even_for_a_forged_event()
    {
        var forged = Evt("password=" + BodyCanary + " " + new string('x', 10_000));
        var mail = AlertMailBuilder.Build(Good(), forged);
        Assert.DoesNotContain(BodyCanary, mail.Body);
        Assert.True(mail.Body.Length < AlertMailBuilder.MaxBodyChars + 400);
        var withLineBreakInSource = AlertMailBuilder.Build(Good(), forged with { Source = "x\r\nBcc: a@b.org" });
        Assert.DoesNotContain("Bcc:", withLineBreakInSource.Body);
    }

    [Theory]
    [InlineData(0)] [InlineData(70000)]
    public void Invalid_settings_are_refused_fail_closed(int port) => Assert.Contains("smtp_port_invalid", Assert.Throws<ArgumentException>(() => Make(Good() with { Port = port }, new FakeTransport())).Message);

    [Fact]
    public void More_invalid_settings_are_refused_with_fixed_codes()
    {
        string Code(SmtpAlertOptions o) => Assert.Throws<ArgumentException>(() => Make(o, new FakeTransport())).Message;
        Assert.Contains("smtp_host_invalid", Code(Good() with { Host = "user:" + PassCanary + "@host" }));
        Assert.Contains("smtp_host_invalid", Code(Good() with { Host = "" }));
        Assert.Contains("smtp_host_invalid", Code(Good() with { Host = "h\r\nx" }));
        Assert.Contains("smtp_recipients_invalid", Code(Good() with { To = [] }));
        Assert.Contains("smtp_recipients_invalid", Code(Good() with { To = Enumerable.Range(0, 11).Select(i => $"u{i}@example.org").ToArray() }));
        Assert.Contains("smtp_recipients_invalid", Code(Good() with { To = ["a@example.org", "A@example.org"] }));
        Assert.Contains("smtp_timeout_invalid", Code(Good() with { Timeout = TimeSpan.Zero }));
        Assert.Contains("smtp_timeout_invalid", Code(Good() with { Timeout = TimeSpan.FromMinutes(10) }));
        Assert.Contains("smtp_attempts_invalid", Code(Good() with { MaxAttempts = 0 }));
        Assert.Contains("smtp_attempts_invalid", Code(Good() with { MaxAttempts = 6 }));
        Assert.Contains("smtp_backoff_invalid", Code(Good() with { BaseDelay = TimeSpan.FromSeconds(5), MaxDelay = TimeSpan.FromSeconds(1) }));
        Assert.Contains("smtp_rate_invalid", Code(Good() with { MaxMailsPerHour = 0 }));
        Assert.Contains("smtp_secret_names_invalid", Code(Good() with { UserSecretName = "bad name" }));
        Assert.Contains("smtp_secret_names_invalid", Code(Good() with { UserSecretName = "x", PasswordSecretName = "x" }));
        Assert.Empty(SmtpAlertValidation.Validate(Good()));
    }

    [Fact]
    public async Task Transient_failures_are_retried_with_bounded_exponential_backoff()
    {
        var t = new FakeTransport(); var delays = new List<TimeSpan>();
        t.Script = new Queue<Exception?>([new SmtpTransportException(true), new SmtpTransportException(true), null]);
        var r = await Make(Good() with { MaxAttempts = 5, BaseDelay = TimeSpan.FromMilliseconds(500), MaxDelay = TimeSpan.FromSeconds(1) }, t, delays: delays).SendAsync(Evt());
        Assert.Equal(SmtpSendStatus.Sent, r.Status); Assert.Equal(3, r.Attempts); Assert.Equal(3, t.Calls.Count);
        Assert.Equal([TimeSpan.FromMilliseconds(500), TimeSpan.FromSeconds(1)], delays);
    }

    [Fact]
    public async Task Retries_stop_after_the_attempt_limit_and_the_result_carries_a_fixed_code_only()
    {
        var t = new FakeTransport(); var delays = new List<TimeSpan>();
        t.Script = new Queue<Exception?>(Enumerable.Range(0, 10).Select(_ => (Exception?)new SmtpTransportException(true)));
        var r = await Make(Good() with { MaxAttempts = 3 }, t, delays: delays).SendAsync(Evt());
        Assert.Equal(SmtpSendStatus.Failed, r.Status); Assert.Equal("smtp_failed_after_retries", r.Code); Assert.Equal(3, t.Calls.Count); Assert.Equal(2, delays.Count);
    }

    [Fact]
    public async Task Permanent_and_unknown_failures_are_not_retried_and_their_text_is_dropped()
    {
        var t = new FakeTransport(); t.Script = new Queue<Exception?>([new SmtpTransportException(false)]);
        var r = await Make(Good(), t).SendAsync(Evt());
        Assert.Equal("smtp_failed_permanent", r.Code); Assert.Single(t.Calls);
        var t2 = new FakeTransport(); t2.Script = new Queue<Exception?>([new InvalidOperationException("535 auth failed user=" + UserCanary + " password=" + PassCanary)]);
        var r2 = await Make(Good(), t2).SendAsync(Evt());
        Assert.Equal(SmtpSendStatus.Failed, r2.Status); Assert.Single(t2.Calls);
        Assert.DoesNotContain(PassCanary, r2.Code); Assert.DoesNotContain(UserCanary, r2.Code);
        Assert.DoesNotContain(PassCanary, r2.ToString() ?? "");
    }

    [Fact]
    public async Task A_hung_transport_is_cut_by_the_timeout_and_counts_as_transient()
    {
        var t = new FakeTransport(); var calls = 0;
        t.Hook = async ct => { if (++calls == 1) await Task.Delay(Timeout.Infinite, ct); };
        var r = await Make(Good() with { Timeout = TimeSpan.FromSeconds(1) }, t).SendAsync(Evt());
        Assert.Equal(SmtpSendStatus.Sent, r.Status); Assert.Equal(2, r.Attempts);
    }

    [Fact]
    public async Task Caller_cancellation_propagates_and_is_not_retried()
    {
        var t = new FakeTransport(); using var cts = new CancellationTokenSource();
        t.Hook = ct => { cts.Cancel(); ct.ThrowIfCancellationRequested(); return Task.CompletedTask; };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Make(Good(), t).SendAsync(Evt(), cts.Token));
        Assert.Single(t.Calls);
    }

    [Fact]
    public async Task Credentials_are_read_only_through_the_secret_source_and_never_appear_in_results_or_tostring()
    {
        var t = new FakeTransport(); var s = Creds();
        var r = await Make(Good(), t, s).SendAsync(Evt());
        Assert.Equal(2, s.Reads);
        foreach (var text in new[] { r.ToString(), r.Code, t.Calls[0].Creds!.ToString()!, t.Calls[0].Mail.ToString(), t.Calls[0].Conn.ToString(), t.Calls[0].Mail.Body, t.Calls[0].Mail.Subject, string.Join(",", t.Calls[0].Mail.To), t.Calls[0].Mail.From })
        {
            Assert.DoesNotContain(PassCanary, text); Assert.DoesNotContain(UserCanary, text);
        }
        Assert.Equal("SmtpCredentials([REDACTED])", t.Calls[0].Creds!.ToString());
        Assert.DoesNotContain(PassCanary, Good().ToString());
    }

    [Fact]
    public async Task Missing_invalid_or_refused_secrets_refuse_the_send_without_contacting_the_transport()
    {
        var t = new FakeTransport();
        var r1 = await Make(Good(), t, new MapSecrets(new() { ["smtp.username"] = "u" })).SendAsync(Evt());
        Assert.Equal("smtp_credentials_missing", r1.Code);
        var r2 = await Make(Good(), t, new MapSecrets(new() { ["smtp.username"] = "u\r\nRCPT TO:<x@y.org>", ["smtp.password"] = PassCanary })).SendAsync(Evt());
        Assert.Equal("smtp_credentials_invalid", r2.Code);
        var r3 = await Make(Good(), t, new MapSecrets(new() { ["smtp.username"] = "u", ["smtp.password"] = "p\0" + PassCanary })).SendAsync(Evt());
        Assert.Equal("smtp_credentials_invalid", r3.Code);
        var r4 = await Make(Good(), t, new ThrowingSecrets()).SendAsync(Evt());
        Assert.Equal("secret_file_permissions", r4.Code);
        var r5 = await Make(Good(), t, new ThrowingSecrets(new InvalidOperationException("password=" + PassCanary))).SendAsync(Evt());
        Assert.Equal("smtp_credentials_unavailable", r5.Code); Assert.DoesNotContain(PassCanary, r5.Code);
        Assert.Empty(t.Calls);
    }

    private sealed class ThrowingSecrets(Exception? ex = null) : ISecretSource { public string? Read(string name) => throw (ex ?? new SecretSourceException("secret_file_permissions")); }

    [Fact]
    public async Task Without_credentials_configured_the_transport_gets_none()
    {
        var t = new FakeTransport(); var s = Creds();
        await Make(Good() with { UseCredentials = false }, t, s).SendAsync(Evt());
        Assert.Null(t.Calls[0].Creds); Assert.Equal(0, s.Reads);
    }

    [Fact]
    public async Task Severity_below_the_minimum_is_skipped()
    {
        var t = new FakeTransport();
        var r = await Make(Good(), t).SendAsync(Evt(s: AlertSeverity.Info));
        Assert.Equal(SmtpSendStatus.Skipped, r.Status); Assert.Empty(t.Calls);
    }

    [Fact]
    public async Task The_hourly_mail_cap_is_enforced_and_recovers_with_the_clock()
    {
        var clock = new AlertFakeClock(); var t = new FakeTransport();
        var sender = Make(Good() with { MaxMailsPerHour = 2 }, t, clock: clock);
        Assert.Equal(SmtpSendStatus.Sent, (await sender.SendAsync(Evt())).Status);
        Assert.Equal(SmtpSendStatus.Sent, (await sender.SendAsync(Evt())).Status);
        var third = await sender.SendAsync(Evt());
        Assert.Equal("smtp_rate_limited", third.Code); Assert.Equal(2, t.Calls.Count);
        clock.Advance(TimeSpan.FromMinutes(61));
        Assert.Equal(SmtpSendStatus.Sent, (await sender.SendAsync(Evt())).Status);
    }

    // ---- secret source (real file implementation) ----
    private static string TempDir()
    {
        var d = Path.Combine(AppContext.BaseDirectory, "smtp-secret-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(d);
        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(d, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        return d;
    }

    private static string Code(Action a) => Assert.Throws<SecretSourceException>(a).Code;

    [Fact]
    public void File_secret_source_reads_an_owner_only_file()
    {
        if (OperatingSystem.IsWindows()) return;
        var d = TempDir(); var f = Path.Combine(d, "smtp.secret");
        try
        {
            File.WriteAllText(f, "# comment\nsmtp.username=" + UserCanary + "\r\nsmtp.password=" + PassCanary + "=with=equals\n");
            File.SetUnixFileMode(f, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            var s = new FileSecretSource(f);
            Assert.Equal(UserCanary, s.Read("smtp.username")); Assert.Equal(PassCanary + "=with=equals", s.Read("smtp.password")); Assert.Null(s.Read("absent"));
        }
        finally { Directory.Delete(d, true); }
    }

    [Theory]
    [InlineData(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.OtherRead)]
    [InlineData(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead)]
    [InlineData(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.OtherWrite)]
    public void A_group_or_world_accessible_secret_file_is_refused_without_echo(UnixFileMode mode)
    {
        if (OperatingSystem.IsWindows()) return;
        var d = TempDir(); var f = Path.Combine(d, "smtp.secret");
        try
        {
            File.WriteAllText(f, "smtp.password=" + PassCanary + "\n"); File.SetUnixFileMode(f, mode);
            var ex = Assert.Throws<SecretSourceException>(() => new FileSecretSource(f).Read("smtp.password"));
            Assert.Equal("secret_file_permissions", ex.Code); Assert.DoesNotContain(PassCanary, ex.Message); Assert.DoesNotContain(d, ex.Message);
        }
        finally { Directory.Delete(d, true); }
    }

    [Fact]
    public void A_secret_directory_open_to_others_is_refused()
    {
        if (OperatingSystem.IsWindows()) return;
        var d = TempDir(); var f = Path.Combine(d, "smtp.secret");
        try
        {
            File.WriteAllText(f, "smtp.password=x\n"); File.SetUnixFileMode(f, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            File.SetUnixFileMode(d, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
            Assert.Equal("secret_file_permissions", Code(() => new FileSecretSource(f).Read("smtp.password")));
        }
        finally { File.SetUnixFileMode(d, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute); Directory.Delete(d, true); }
    }

    [Fact]
    public void Bad_paths_links_sizes_and_content_are_refused_with_fixed_codes()
    {
        Assert.Equal("secret_path_invalid", Code(() => new FileSecretSource("relative/file").Read("x")));
        Assert.Equal("secret_path_invalid", Code(() => new FileSecretSource("").Read("x")));
        Assert.Equal("secret_path_invalid", Code(() => new FileSecretSource("/tmp/../etc/x").Read("x")));
        if (OperatingSystem.IsWindows()) return;
        var d = TempDir();
        try
        {
            Assert.Equal("secret_file_missing", Code(() => new FileSecretSource(Path.Combine(d, "none")).Read("x")));
            var real = Path.Combine(d, "real"); File.WriteAllText(real, "a=b\n"); File.SetUnixFileMode(real, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            var link = Path.Combine(d, "link"); File.CreateSymbolicLink(link, real);
            Assert.Equal("secret_file_link_refused", Code(() => new FileSecretSource(link).Read("a")));
            var big = Path.Combine(d, "big"); File.WriteAllText(big, new string('a', 5000)); File.SetUnixFileMode(big, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            Assert.Equal("secret_file_too_large", Code(() => new FileSecretSource(big).Read("a")));
            var bad = Path.Combine(d, "bad"); File.WriteAllText(bad, "no-separator-" + PassCanary + "\n"); File.SetUnixFileMode(bad, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            var ex = Assert.Throws<SecretSourceException>(() => new FileSecretSource(bad).Read("a"));
            Assert.Equal("secret_file_malformed", ex.Code); Assert.DoesNotContain(PassCanary, ex.Message);
            var dup = Path.Combine(d, "dup"); File.WriteAllText(dup, "a=1\na=2\n"); File.SetUnixFileMode(dup, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            Assert.Equal("secret_file_malformed", Code(() => new FileSecretSource(dup).Read("a")));
            var bin = Path.Combine(d, "bin"); File.WriteAllBytes(bin, [0xFF, 0xFE, 0x00, 0x80]); File.SetUnixFileMode(bin, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            Assert.Equal("secret_file_unreadable", Code(() => new FileSecretSource(bin).Read("a")));
        }
        finally { Directory.Delete(d, true); }
    }

    [Fact]
    public async Task End_to_end_channel_event_to_mail_carries_no_canary()
    {
        var ch = new AlertChannel(new AlertFakeClock()); var t = new FakeTransport();
        var sender = Make(Good(), t);
        var ev = ch.Raise(AlertSeverity.Critical, "db.error", "Host=db;Password=" + BodyCanary, new InvalidOperationException("token=" + BodyCanary + " {\"password\":\"" + BodyCanary + "\"}"), "api").Event!;
        await sender.SendAsync(ev);
        var m = Assert.Single(t.Calls).Mail;
        foreach (var s in new[] { m.Body, m.Subject, m.From, string.Join(",", m.To) }) { Assert.DoesNotContain(BodyCanary, s); Assert.DoesNotContain(PassCanary, s); Assert.DoesNotContain(UserCanary, s); }
    }

    [Fact]
    public void Source_scan_the_sender_has_no_listener_wiring_and_no_logging_of_credentials()
    {
        var root = AppContext.BaseDirectory; while (root is not null && !Directory.Exists(Path.Combine(root, "src", "backend"))) root = Path.GetDirectoryName(root);
        var src = File.ReadAllText(Path.Combine(root!, "src", "backend", "Hasm.Infrastructure", "Alerts", "SmtpAlertSender.cs"));
        foreach (var banned in new[] { "ILogger", "Console.", "AddSingleton", "IServiceCollection", "BackgroundService", "Environment.GetEnvironmentVariable" }) Assert.DoesNotContain(banned, src);
    }
}
