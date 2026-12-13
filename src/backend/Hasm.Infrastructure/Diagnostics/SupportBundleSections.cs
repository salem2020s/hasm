using System.Globalization;
using System.Text;

namespace Hasm.Infrastructure.Diagnostics;

/// <summary>One component health observation supplied by the caller (never read from a database or probe here). Detail is free text and is redacted and bounded on rendering.</summary>
public sealed record ComponentHealthInput(string Component, string Status, string? Detail, DateTimeOffset? CheckedUtc);

/// <summary>One schema scope: <c>system</c> or a company scope (<c>company:&lt;code&gt;</c>), its applied migration versions and the number of rows in its migration journal.</summary>
public sealed record SchemaLevelInput(string Scope, IReadOnlyList<string> AppliedVersions, int JournalCount);

/// <summary>
/// Phase 4.6 tracker row TR-4.6-BUNDLE-CONTENTS, component only: renders (a) a component health summary and (b) the schema/migration level summary into BOUNDED, REDACTED, DETERMINISTIC text sections for the support bundle.
/// PURE and INERT: input records only, no database, file, network or process access (a test scans the source), not wired into <c>Hasm.Admin</c>. Names and versions must match [A-Za-z0-9._-]{1,64}; status is one of a fixed set (anything else renders as "unknown");
/// detail text passes <see cref="LogRedactor"/> and is cut at <see cref="MaxDetailChars"/>; counts are bounded; output order is ordinal and independent of the input order. An invalid element is counted in a trailer line, never echoed.
/// </summary>
public static class SupportBundleSections
{
    public const string HealthEntryName = "health.txt", SchemaEntryName = "schema-levels.txt";
    public const int MaxComponents = 64, MaxScopes = 256, MaxVersionsPerScope = 200, MaxDetailChars = 200, MaxJournalCount = 100_000_000;
    private static readonly string[] Statuses = ["ok", "degraded", "down", "unknown", "not_configured"];

    private static bool IsToken(string? s)
    {
        if (string.IsNullOrEmpty(s) || s.Length > 64) return false;
        foreach (var c in s) if (!(c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '.' or '-' or '_')) return false;
        return true;
    }

    private static string Stamp(DateTimeOffset t) => t.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    public static string RenderHealth(IEnumerable<ComponentHealthInput>? components)
    {
        var sb = new StringBuilder("# component health (redacted, bounded)\n");
        var rows = new List<(string Name, string Status, string Detail, string When)>(); var invalid = 0; var dropped = 0;
        foreach (var c in components ?? [])
        {
            if (c is null || !IsToken(c.Component)) { invalid++; continue; }
            if (rows.Count >= MaxComponents) { dropped++; continue; }
            var status = Array.Exists(Statuses, s => s == c.Status) ? c.Status : "unknown";
            var d = LogRedactor.RedactText(c.Detail);
            if (d.Length > MaxDetailChars) d = d[..MaxDetailChars] + "...[TRUNCATED]";
            rows.Add((c.Component, status, d, c.CheckedUtc is { } t ? Stamp(t) : "never"));
        }
        foreach (var r in rows.OrderBy(r => r.Name, StringComparer.Ordinal).ThenBy(r => r.Status, StringComparer.Ordinal).ThenBy(r => r.Detail, StringComparer.Ordinal))
            sb.Append(r.Name).Append(" status=").Append(r.Status).Append(" checked=").Append(r.When).Append(r.Detail.Length > 0 ? " detail=" + r.Detail : "").Append('\n');
        sb.Append("components=").Append(rows.Count).Append(" invalid_skipped=").Append(invalid).Append(" over_limit_skipped=").Append(dropped).Append('\n');
        return sb.ToString();
    }

    public static string RenderSchemaLevels(IEnumerable<SchemaLevelInput>? levels)
    {
        var sb = new StringBuilder("# schema and migration levels (versions and counts only)\n");
        var rows = new List<(string Scope, List<string> Versions, int Journal, int BadVersions, int Cut)>(); var invalid = 0; var dropped = 0;
        foreach (var l in levels ?? [])
        {
            if (l is null || !ValidScope(l.Scope)) { invalid++; continue; }
            if (rows.Count >= MaxScopes) { dropped++; continue; }
            var good = new List<string>(); var bad = 0;
            foreach (var v in l.AppliedVersions ?? []) { if (DisplayVersion(v) is { } dv) good.Add(dv); else bad++; }
            good = good.Distinct(StringComparer.Ordinal).OrderBy(v => v, StringComparer.Ordinal).ToList();
            var cut = Math.Max(0, good.Count - MaxVersionsPerScope);
            rows.Add((l.Scope, good, Math.Clamp(l.JournalCount, 0, MaxJournalCount), bad, cut));
        }
        foreach (var r in rows.OrderBy(r => r.Scope, StringComparer.Ordinal))
        {
            var shown = r.Versions.Skip(r.Cut).ToList();   // keep the newest (highest ordinal) versions when over the limit
            sb.Append(r.Scope).Append(" applied=").Append(r.Versions.Count).Append(" latest=").Append(r.Versions.Count > 0 ? r.Versions[^1] : "none")
              .Append(" journal_rows=").Append(r.Journal).Append(" versions=").Append(string.Join(",", shown))
              .Append(r.Cut > 0 ? " older_versions_omitted=" + r.Cut : "").Append(r.BadVersions > 0 ? " invalid_versions_skipped=" + r.BadVersions : "").Append('\n');
        }
        sb.Append("scopes=").Append(rows.Count).Append(" invalid_skipped=").Append(invalid).Append(" over_limit_skipped=").Append(dropped).Append('\n');
        return sb.ToString();
    }

    /// <summary>Migration ids look like "0058_company_reversal_before_original_guard": only the leading number is shown (long names would be mistaken for token blobs by the redactor and add nothing). Other ids must be at most 31 token characters.</summary>
    private static string? DisplayVersion(string? v)
    {
        if (!IsToken(v)) return null;
        if (char.IsAsciiDigit(v![0]))
        {
            var n = 0; while (n < v.Length && char.IsAsciiDigit(v[n])) n++;
            return n <= 12 ? v[..n] : null;
        }
        return v.Length <= 31 ? v : null;
    }

    private static bool ValidScope(string? s) => s == "system" || (s is not null && s.StartsWith("company:", StringComparison.Ordinal) && IsToken(s[8..]));

    /// <summary>The two sections as bundle entries, in a fixed order, ready for <see cref="SupportBundle.BuildPlainWithSections"/>.</summary>
    public static IReadOnlyList<SupportBundleEntry> BuildEntries(IEnumerable<ComponentHealthInput>? health, IEnumerable<SchemaLevelInput>? schema) =>
        [new SupportBundleEntry(HealthEntryName, RenderHealth(health)), new SupportBundleEntry(SchemaEntryName, RenderSchemaLevels(schema))];
}
