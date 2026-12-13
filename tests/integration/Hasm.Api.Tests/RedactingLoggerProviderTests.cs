using System.Collections.Concurrent;
using Hasm.Api.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Console;
using Microsoft.Extensions.Logging.Debug;

namespace Hasm.Api.Tests;

/// <summary>
/// Phase 4.6 S2 P1: outside Windows service mode every logging provider is wrapped by <see cref="RedactingLoggerProvider"/>.
/// Canaries planted in the message, the structured values, the scope state and the exception (message, data, inner exception,
/// stack trace) must never reach the sink; only the redacted text and the exception TYPE do. No database needed.
/// </summary>
public class RedactingLoggerProviderTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    private const string MsgCanary = "Cnry-Msg-7d1e0a55";
    private const string ArgCanary = "Cnry-Arg-91bc33f0";
    private const string ScopeCanary = "Cnry-Scope-0f4e2a19";
    private const string ExCanary = "Cnry-Exc-5a6b7c8d";
    private const string DataCanary = "Cnry-Data-1122aa33";
    private const string InnerCanary = "Cnry-Inner-44ee55ff";
    private static readonly string[] Canaries = [MsgCanary, ArgCanary, ScopeCanary, ExCanary, DataCanary, InnerCanary];

    /// <summary>Capturing inner sink: records everything a provider receives, including any external scope it is given.</summary>
    private sealed class CapturingProvider : ILoggerProvider, ISupportExternalScope
    {
        public readonly ConcurrentQueue<string> Lines = new();
        public readonly ConcurrentQueue<object?> States = new();
        public readonly ConcurrentQueue<Exception?> Exceptions = new();
        private IExternalScopeProvider? _scopes;
        public void SetScopeProvider(IExternalScopeProvider scopeProvider) => _scopes = scopeProvider;
        public ILogger CreateLogger(string categoryName) => new Logger(this, categoryName);
        public void Dispose() { }
        public string All => string.Join("\n", Lines);

        private sealed class Logger(CapturingProvider owner, string category) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull
            {
                owner.Lines.Enqueue("scope " + state);
                return owner._scopes?.Push(state);
            }
            public bool IsEnabled(LogLevel logLevel) => true;
            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                owner.States.Enqueue(state);
                owner.Exceptions.Enqueue(exception);
                owner._scopes?.ForEachScope((s, q) => q.Enqueue("ext-scope " + s), owner.Lines);
                if (state is IEnumerable<KeyValuePair<string, object?>> kv)
                    foreach (var p in kv) owner.Lines.Enqueue($"value {p.Key}={p.Value}");
                owner.Lines.Enqueue($"{logLevel} {category}: {formatter(state, exception)} {exception}");
            }
        }
    }

    private static Exception PlantedException()
    {
        try { throw new InvalidOperationException("boom password=" + ExCanary, new ArgumentException("inner " + InnerCanary)); }
        catch (Exception e) { e.Data["token"] = DataCanary; return e; }
    }

    private static (ILoggerFactory Factory, CapturingProvider Sink) Build()
    {
        var sink = new CapturingProvider();
        var services = new ServiceCollection();
        services.AddLogging(b => { b.ClearProviders(); b.SetMinimumLevel(LogLevel.Trace); b.AddProvider(sink); RedactingLoggerProvider.WrapRegisteredProviders(b.Services); });
        return (services.BuildServiceProvider().GetRequiredService<ILoggerFactory>(), sink);
    }

    [Fact]
    public void Canaries_in_message_values_scope_and_exception_never_reach_the_sink()
    {
        var (lf, sink) = Build();
        var log = lf.CreateLogger("Hasm.Test");
        using (log.BeginScope("request {Secret} password={Pwd}", ScopeCanary, ScopeCanary))
        using (log.BeginScope(new Dictionary<string, object> { ["token"] = ScopeCanary }))
        {
            log.LogError(PlantedException(), "failed password=" + MsgCanary + " token={Token} and {Value}", ArgCanary, "api_key=" + ArgCanary);
            log.LogWarning("connection Host=db;Password={Pwd}", ArgCanary);
            log.LogInformation(PlantedException(), "plain {Thing}", "Bearer " + ArgCanary + "abcdefghijkl");
        }
        Assert.Equal(3, sink.States.Count);
        foreach (var c in Canaries) Assert.DoesNotContain(c, sink.All);
        Assert.All(sink.States, s => Assert.IsType<string>(s));   // the structured state (with its arguments) is never forwarded
        Assert.All(sink.Exceptions, Assert.Null);                  // the exception object is never forwarded
        Assert.Contains("| System.InvalidOperationException", sink.All);
        Assert.DoesNotContain("at Hasm.Api.Tests", sink.All);      // no stack trace
        Assert.DoesNotContain("scope", sink.All);                   // scopes are dropped
    }

    [Fact]
    public void Ordinary_messages_pass_unchanged_and_levels_are_honoured()
    {
        var (lf, sink) = Build();
        var log = lf.CreateLogger("Hasm.Test");
        log.LogInformation("company {Id} migrated in {Ms} ms", 42, 17);
        Assert.Contains("Information Hasm.Test: company 42 migrated in 17 ms ", sink.All);
    }

    [Fact]
    public void A_throwing_formatter_yields_the_fixed_marker()
    {
        var (lf, sink) = Build();
        lf.CreateLogger("x").Log<string>(LogLevel.Error, default, "s", null, (_, _) => throw new FormatException(MsgCanary));
        Assert.Contains(Hasm.Infrastructure.Diagnostics.LogRedactor.Unsafe, sink.All);
        Assert.DoesNotContain(MsgCanary, sink.All);
    }

    [Fact]
    public void Non_service_configuration_has_only_wrapped_console_and_debug_providers()
    {
        var services = new ServiceCollection();
        services.AddLogging(RedactingLoggerProvider.ConfigureNonServiceLogging);
        using var sp = services.BuildServiceProvider();
        var providers = sp.GetServices<ILoggerProvider>().ToList();
        Assert.Equal(2, providers.Count);
        Assert.All(providers, p => Assert.IsType<RedactingLoggerProvider>(p));
    }

    [Fact]
    public void The_api_host_outside_service_mode_registers_only_redacting_providers()
    {
        var providers = factory.Services.GetServices<ILoggerProvider>().ToList();
        Assert.NotEmpty(providers);
        Assert.All(providers, p => Assert.IsType<RedactingLoggerProvider>(p));
        Assert.DoesNotContain(providers, p => p.GetType().Name.Contains("EventLog", StringComparison.Ordinal));
    }

    [Fact]
    public void Console_and_debug_inner_providers_are_present_behind_the_wrapper()
    {
        // The inner types are the stock console and debug providers (no Event Log, no EventSource).
        var services = new ServiceCollection();
        services.AddLogging(b => { b.ClearProviders(); b.AddConsole(); b.AddDebug(); });
        var types = services.Where(d => d.ServiceType == typeof(ILoggerProvider)).Select(d => d.ImplementationType).ToList();
        Assert.Contains(typeof(ConsoleLoggerProvider), types);
        Assert.Contains(typeof(DebugLoggerProvider), types);
        RedactingLoggerProvider.WrapRegisteredProviders(services);
        Assert.All(services.Where(d => d.ServiceType == typeof(ILoggerProvider)), d => Assert.NotNull(d.ImplementationFactory));
    }
}
