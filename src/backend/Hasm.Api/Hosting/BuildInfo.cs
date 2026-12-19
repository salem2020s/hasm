using System.Reflection;
using System.Text.RegularExpressions;

namespace Hasm.Api.Hosting;

/// <summary>
/// QA-011: the build identity reported by the anonymous health endpoint. Version comes from the assembly informational version (set by the build, <c>-p:Version</c> or
/// <c>-p:InformationalVersion</c>; the SourceLink "+commit" suffix is cut), buildId from configuration <c>Hasm:Build:Id</c> or, when absent, the commit suffix of the informational
/// version, channel from <c>Hasm:Build:Channel</c>. Every value is validated against a strict character set and length; anything missing or malformed becomes "unknown" (never an
/// exception, never a machine path or free text). Nothing secret is exposed: these are the same facts printed on the preview package.
/// </summary>
public static partial class BuildInfo
{
    public const string Unknown = "unknown";
    public static readonly IReadOnlySet<string> Channels = new HashSet<string>(StringComparer.Ordinal) { "preview", "release" };

    [GeneratedRegex(@"^[0-9A-Za-z][0-9A-Za-z.\-_]{0,63}$")] private static partial Regex Token();

    public sealed record Info(string Version, string BuildId, string Channel);

    public static Info Read(IConfiguration configuration, Assembly assembly)
    {
        var informational = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        return Resolve(informational, assembly.GetName().Version?.ToString(3), configuration["Hasm:Build:Id"], configuration["Hasm:Build:Channel"]);
    }

    /// <summary>Pure resolution (unit-testable): informational version, assembly version, configured build id and channel.</summary>
    public static Info Resolve(string? informationalVersion, string? assemblyVersion, string? configuredBuildId, string? configuredChannel)
    {
        string? version = null, commit = null;
        if (!string.IsNullOrWhiteSpace(informationalVersion))
        {
            var plus = informationalVersion.IndexOf('+');
            version = plus >= 0 ? informationalVersion[..plus] : informationalVersion;
            if (plus >= 0) commit = informationalVersion[(plus + 1)..];
        }
        version = Safe(version) ?? Safe(assemblyVersion) ?? Unknown;
        var buildId = Safe(configuredBuildId) ?? Safe(commit is { Length: > 12 } ? commit[..12] : commit) ?? Unknown;
        var channel = configuredChannel is not null && Channels.Contains(configuredChannel.Trim()) ? configuredChannel.Trim() : Unknown;
        return new Info(version, buildId, channel);
    }

    private static string? Safe(string? value) => value is not null && Token().IsMatch(value.Trim()) ? value.Trim() : null;
}
