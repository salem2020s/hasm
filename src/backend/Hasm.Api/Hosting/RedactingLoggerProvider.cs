using Hasm.Infrastructure.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace Hasm.Api.Hosting;

/// <summary>
/// Phase 4.6 S2 (P1): the logging providers of every run mode except the Windows service (console, development, tests, preview
/// scripts) are wrapped so that what reaches them is redacted the same way as the protected service log file:
/// the formatted message goes through <see cref="LogRedactor.RedactText(string?)"/> and is passed on as a plain string (the structured
/// state with its arguments is never handed to the inner provider), the exception object is never passed (only its type name is
/// appended, so neither its message, its data nor its stack trace can leak), and scopes are dropped (scope state can carry values).
/// A redactor failure yields <see cref="LogRedactor"/>'s fixed marker, never the raw text.
/// </summary>
public sealed class RedactingLoggerProvider(ILoggerProvider inner) : ILoggerProvider
{
    public ILogger CreateLogger(string categoryName) => new RedactingLogger(inner.CreateLogger(categoryName));

    public void Dispose() => inner.Dispose();

    /// <summary>
    /// Non-service logging: only the console and debug providers (no Windows Event Log, no EventSource), each wrapped in a
    /// <see cref="RedactingLoggerProvider"/>. Every <see cref="ILoggerProvider"/> registered at this point is wrapped; none stays raw.
    /// </summary>
    public static void ConfigureNonServiceLogging(ILoggingBuilder logging)
    {
        logging.ClearProviders();
        logging.AddConsole();
        logging.AddDebug();
        WrapRegisteredProviders(logging.Services);
    }

    /// <summary>Replaces every registered <see cref="ILoggerProvider"/> by a redacting wrapper around the same provider.</summary>
    public static void WrapRegisteredProviders(IServiceCollection services)
    {
        var registered = services.Where(d => d.ServiceType == typeof(ILoggerProvider)).ToList();
        foreach (var d in registered)
        {
            services.Remove(d);
            services.Add(ServiceDescriptor.Singleton<ILoggerProvider>(sp => new RedactingLoggerProvider(Resolve(sp, d))));
        }
    }

    private static ILoggerProvider Resolve(IServiceProvider sp, ServiceDescriptor d) =>
        (ILoggerProvider)(d.ImplementationInstance
            ?? d.ImplementationFactory?.Invoke(sp)
            ?? ActivatorUtilities.CreateInstance(sp, d.ImplementationType!));

    private sealed class RedactingLogger(ILogger inner) : ILogger
    {
        // Scope state can carry values (identifiers, paths, query text): scopes are not forwarded at all.
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => NoScope.Instance;

        public bool IsEnabled(LogLevel logLevel) => inner.IsEnabled(logLevel);

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (!inner.IsEnabled(logLevel)) return;
            string text;
            try { text = LogRedactor.RedactText(formatter(state, null)); }
            catch (Exception) { text = LogRedactor.Unsafe; }   // a throwing formatter or value never reaches the sink raw
            if (exception is not null) text += " | " + exception.GetType().FullName;   // type only; messages, data and stack traces may carry values
            inner.Log(logLevel, eventId, text, null, static (s, _) => s);
        }
    }

    private sealed class NoScope : IDisposable
    {
        public static readonly NoScope Instance = new();
        public void Dispose() { }
    }
}
