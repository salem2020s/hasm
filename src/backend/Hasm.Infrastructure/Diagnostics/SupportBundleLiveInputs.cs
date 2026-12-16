using Hasm.Infrastructure.Updates;

namespace Hasm.Infrastructure.Diagnostics;

/// <summary>
/// CLOUD-OPS-1 C16 (TR-4.6-BUNDLE-CONTENTS): maps the EXISTING read-only live facts (<see cref="UpdateLiveFactsReader"/>: READ ONLY transactions, tags only, no name, host or credential) to the inputs of <see cref="SupportBundleSections"/>.
/// PURE: no database, file or network access here. A database whose journal could not be read is reported <c>down</c> with the fixed detail <c>journal_unreadable</c> (never an exception text), a company that is not Ready is <c>degraded</c> with its provisioning state word; the
/// schema section lists only the leading migration numbers (the renderer's rule) and the journal row count. Everything still passes the renderer's token, bounds and redaction rules.
/// </summary>
public static class SupportBundleLiveInputs
{
    public static IReadOnlyList<ComponentHealthInput> Health(IReadOnlyList<LiveDatabaseFacts> facts, DateTimeOffset checkedUtc) =>
        [.. facts.Select(f => new ComponentHealthInput(
            f.IsCompany ? "company-db-" + f.Tag : "system-db",
            f.Journal is null ? "down" : f.IsCompany && f.CompanyState is not (null or "Ready") ? "degraded" : "ok",
            f.Journal is null ? "journal_unreadable" : f.IsCompany && f.CompanyState is not (null or "Ready") ? "state=" + f.CompanyState : null,
            checkedUtc))];

    public static IReadOnlyList<SchemaLevelInput> Schema(IReadOnlyList<LiveDatabaseFacts> facts) =>
        [.. facts.Select(f => new SchemaLevelInput(f.IsCompany ? "company:" + f.Tag : "system", f.Journal?.Select(j => j.Name).ToList() ?? [], f.Journal?.Count ?? 0))];

    public static IReadOnlyList<SupportBundleEntry> Entries(IReadOnlyList<LiveDatabaseFacts> facts, DateTimeOffset checkedUtc) =>
        SupportBundleSections.BuildEntries(Health(facts, checkedUtc), Schema(facts));
}
