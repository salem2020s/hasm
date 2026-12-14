using Hasm.Infrastructure.Attachments;
using Microsoft.Extensions.Logging;

namespace Hasm.Infrastructure.Tests;

public class AttachmentRefusalAuditBoundTests
{
    private sealed class TestClock : TimeProvider
    {
        public DateTimeOffset Now = new(2026, 12, 14, 8, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class CaptureLogger : ILogger
    {
        public readonly List<(LogLevel Level, string Message)> Entries = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) => Entries.Add((logLevel, formatter(state, exception)));
    }

    private static readonly Guid Co = Guid.NewGuid(), User = Guid.NewGuid(), File = Guid.NewGuid();

    [Fact]
    public async Task A_repeated_refusal_for_the_same_company_actor_and_file_is_audited_once_per_window()
    {
        var clock = new TestClock(); var bound = new RefusalAuditBound(clock, null); var writes = 0;
        for (var i = 0; i < 50; i++) await bound.RecordAsync(Co, User, File, () => { writes++; return Task.CompletedTask; }, default);
        Assert.Equal(1, writes);
        clock.Now += RefusalAuditBound.Window;
        await bound.RecordAsync(Co, User, File, () => { writes++; return Task.CompletedTask; }, default);
        Assert.Equal(2, writes);
    }

    [Fact]
    public async Task A_different_actor_or_file_is_audited_separately()
    {
        var bound = new RefusalAuditBound(new TestClock(), null); var writes = 0;
        Task W() { writes++; return Task.CompletedTask; }
        await bound.RecordAsync(Co, User, File, W, default);
        await bound.RecordAsync(Co, Guid.NewGuid(), File, W, default);
        await bound.RecordAsync(Co, User, Guid.NewGuid(), W, default);
        Assert.Equal(3, writes);
    }

    [Fact]
    public async Task A_failing_audit_write_does_not_throw_and_logs_a_content_free_warning()
    {
        var log = new CaptureLogger(); var bound = new RefusalAuditBound(new TestClock(), log);
        await bound.RecordAsync(Co, User, File, () => throw new InvalidOperationException("secret detail"), default);
        var e = Assert.Single(log.Entries);
        Assert.Equal(LogLevel.Warning, e.Level);
        Assert.DoesNotContain("secret detail", e.Message);
    }

    [Fact]
    public async Task Cancellation_is_not_swallowed()
    {
        var bound = new RefusalAuditBound(new TestClock(), null);
        await Assert.ThrowsAsync<OperationCanceledException>(() => bound.RecordAsync(Co, User, File, () => throw new OperationCanceledException(), default));
    }
}
