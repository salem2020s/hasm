namespace Hasm.Infrastructure.Updates;

/// <summary>One applied migration read from a live journal (name and checksum, in applied order).</summary>
public sealed record AppliedMigration(string Name, string Checksum);

/// <summary>Facts about one live database, supplied as plain data by a later read-only reader. <c>Journal</c> null means missing or unreadable.</summary>
public sealed record LiveDatabaseFacts(string Tag, bool IsCompany, string? CompanyState, IReadOnlyList<AppliedMigration>? Journal);

/// <summary>One refusal: a stable code plus the database TAG (never a connection string or credential).</summary>
public sealed record UpdatePreflightFinding(string Code, string Tag);

public sealed record UpdatePreflightReport(bool Ok, IReadOnlyList<UpdatePreflightFinding> Findings);

/// <summary>
/// Phase 4.4 preflight check 3 (D-173), pure and read-only: for the system database and EVERY registered company the applied migrations must be an exact
/// prefix (same names and checksums, same order) of the verified package's list for that kind. No database access, no write, no secret. An empty applied
/// journal on a Ready company is a valid prefix; a company that is not exactly <c>Ready</c> is refused; a missing journal is refused.
/// Fails closed: every unknown, duplicate or inconsistent input is a finding, never an exception that could be mistaken for success.
/// </summary>
public static class UpdateJournalPreflight
{
    public const string ReadyState = "Ready";

    public static UpdatePreflightReport Evaluate(UpdateManifest verified, IReadOnlyList<LiveDatabaseFacts> live)
    {
        ArgumentNullException.ThrowIfNull(verified);
        ArgumentNullException.ThrowIfNull(live);
        var findings = new List<UpdatePreflightFinding>();
        var systemList = verified.Database.Migrations.Where(m => m.Database == "system").ToList();
        var companyList = verified.Database.Migrations.Where(m => m.Database == "company").ToList();

        if (live.Count(d => !d.IsCompany) != 1) findings.Add(new("system_database_facts_invalid", "system"));
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var db in live)
        {
            var tag = string.IsNullOrWhiteSpace(db.Tag) ? "unknown" : db.Tag;
            if (string.IsNullOrWhiteSpace(db.Tag) || !seen.Add(db.Tag)) { findings.Add(new("database_tag_invalid", tag)); continue; }
            if (db.IsCompany && !string.Equals(db.CompanyState, ReadyState, StringComparison.Ordinal)) { findings.Add(new("company_not_ready", tag)); continue; }
            if (db.Journal is null) { findings.Add(new("migration_journal_missing", tag)); continue; }
            var expected = db.IsCompany ? companyList : systemList;
            if (db.Journal.Count > expected.Count) { findings.Add(new("migration_journal_incompatible", tag)); continue; }
            for (var i = 0; i < db.Journal.Count; i++)
            {
                if (!string.Equals(db.Journal[i].Name, expected[i].Name, StringComparison.Ordinal) || !string.Equals(db.Journal[i].Checksum, expected[i].Checksum, StringComparison.Ordinal))
                {
                    findings.Add(new("migration_journal_incompatible", tag));
                    break;
                }
            }
        }
        return new UpdatePreflightReport(findings.Count == 0, findings);
    }
}
