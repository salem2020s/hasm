using Microsoft.Extensions.Logging;

namespace Hasm.Infrastructure.Audit;

/// <summary>
/// QA-01: a checkpoint anchor that fails AFTER the audited change committed cannot be undone, and <see cref="AuditTrail"/> only logs it. A command line tool passes this watcher as
/// the trail's logger: the failure is printed (error code only, never paths, keys or event content) and <see cref="ExitCodeFor"/> turns a would-be success into
/// <see cref="FailureExitCode"/>, so a setup script can never read "exit 0" while a head is unanchored.
/// </summary>
public sealed class AnchorFailureWatch(TextWriter output) : ILogger
{
    public const int FailureExitCode = 6;
    private int failed;

    public bool Failed => Volatile.Read(ref failed) != 0;

    /// <summary>The exit code to use: <see cref="FailureExitCode"/> when an anchor failed and the command would otherwise succeed; any other code is kept.</summary>
    public int ExitCodeFor(int current) => Failed && current == 0 ? FailureExitCode : current;

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Error;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        if (logLevel < LogLevel.Error) return;
        Volatile.Write(ref failed, 1);
        output.WriteLine($"WARNING: {formatter(state, exception)} - the change was committed but its audit head is NOT anchored in the checkpoint store; later audited changes will be refused until it is. Run audit-readiness.");
    }
}
