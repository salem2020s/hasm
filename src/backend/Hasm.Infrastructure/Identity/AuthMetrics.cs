using System.Diagnostics.Metrics;

namespace Hasm.Infrastructure.Identity;

/// <summary>
/// Audit 5.2 SA-07 (owner option A, D-574): monitoring signals of the sign-in abuse protection. The distributed per-login limits are KEPT unchanged (no bypass for a device token or any other client marker); these
/// instruments let an operator see and alert on them. Meter <c>Hasm.Auth</c> (read with dotnet-counters, OpenTelemetry or any MeterListener); the operator response is docs/operations/LOGIN-ABUSE-RESPONSE.md.
/// Tags carry the throttle SCOPE and a coarse reason only: never a login, a user id, an address or a key.
/// </summary>
public static class AuthMetrics
{
    public const string MeterName = "Hasm.Auth";

    /// <summary>Stable structured-log event ids of the same signals (the message templates start with the name).</summary>
    public const int LoginGlobalBlockEventId = 4701, LoginThrottledEventId = 4702;
    public const string LoginGlobalBlockEventName = "auth.login_distributed_attack_suspected", LoginThrottledEventName = "auth.login_throttled";

    public const string ScopePair = "pair", ScopeGlobal = "global", ScopeSource = "source";

    private static readonly Meter Meter = new(MeterName);

    /// <summary>Failed sign-in attempts (password step), tag <c>reason</c>: unknown_login, bad_password, state.</summary>
    public static readonly Counter<long> LoginFailures = Meter.CreateCounter<long>("hasm.auth.login.failures", unit: "{attempt}", description: "Failed sign-in attempts at the password step.");

    /// <summary>A throttle counter reached its limit and a block started, tag <c>scope</c>: pair (login+address), global (login, all addresses), source (address). A <c>global</c> block is the alert signal.</summary>
    public static readonly Counter<long> LoginBlocks = Meter.CreateCounter<long>("hasm.auth.login.blocks", unit: "{block}", description: "Sign-in throttle blocks started, by scope.");

    /// <summary>A sign-in attempt refused because a block is active, tag <c>scope</c>: global when the per-login (all addresses) block is among the active ones, otherwise local.</summary>
    public static readonly Counter<long> LoginThrottled = Meter.CreateCounter<long>("hasm.auth.login.throttled", unit: "{attempt}", description: "Sign-in attempts refused by an active throttle block.");

    internal static void Block(string scope) => LoginBlocks.Add(1, new KeyValuePair<string, object?>("scope", scope));
}
