using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Hasm.Infrastructure.DataMigration.Apply;

/// <summary>One NON-POSTING reference-history entry (DATA-13 / T-MIG-005, design sections 1 and 8: display-only, no posting, tax, stock or balance effect). <c>SourceSystem</c> and <c>SourceRef</c> are the source identity (never renumbered or guessed).
/// <c>Kind</c> and <c>TaxDetail</c> are informational text of the source; no taxonomy is invented. No file template for history is defined by the owner decisions, so this type is the typed input of a later reviewed adapter.</summary>
public sealed record ReferenceHistoryEntry(string SourceSystem, string SourceRef, string Kind, DateOnly Date, string? PartyCode, string? DocumentRef, string Currency, decimal Amount, string? Description, string? TaxDetail);

/// <summary>A stored entry with its unique identity and the content hash used to recognize an exact repeat.</summary>
public sealed record ReferenceHistoryRecord(string Identity, string ContentHash, Guid StageId, ReferenceHistoryEntry Entry);

public sealed record ReferenceHistoryQuery(string? PartyCode = null, DateOnly? From = null, DateOnly? To = null, int Offset = 0, int Limit = 50);
public sealed record ReferenceHistoryPage(IReadOnlyList<ReferenceHistoryRecord> Items, long Total);

/// <summary>Port: reference-history persistence (needs company SQL, slice M7: NOT authorized, NOT installed; fakes only). Everything is scoped by company inside the store; <see cref="AppendAsync"/> is atomic (all records or none) and never updates or deletes.</summary>
public interface IReferenceHistoryStore
{
    Task<IReadOnlyDictionary<string, string>> ExistingHashesAsync(Guid companyId, IReadOnlyCollection<string> identities, CancellationToken ct = default);
    Task AppendAsync(Guid companyId, IReadOnlyList<ReferenceHistoryRecord> records, CancellationToken ct = default);
    Task<ReferenceHistoryPage> ReadAsync(Guid companyId, ReferenceHistoryQuery query, CancellationToken ct = default);
}

public sealed record ReferenceHistoryImportResult(bool IsOk, int Imported, int AlreadyImported, IReadOnlyList<MigrationIssue> Issues);

/// <summary>
/// DATA-13: validates and imports non-posting reference history with source identity and repeat detection. The WHOLE batch is refused on any issue (no partial import). An entry with the same identity AND the same content is an idempotent repeat (counted,
/// not written); the same identity with different content is <c>source_identity_conflict</c> and refuses the batch: posted or previously imported data is never mutated retrospectively. History must lie before the cutover (<c>history_on_or_after_cutover</c>),
/// the currency must be enabled with the amount within its minor units, text is bounded and free of control characters. It counts toward no Trial limit (<see cref="MigrationTrialCounting"/>) and writes no ledger, stock or balance.
/// </summary>
public sealed class ReferenceHistoryImporter(IReferenceHistoryStore store)
{
    public const int MaxEntries = 5000, MaxCode = 100, MaxText = 500, MaxPageSize = 200;

    public static MigrationContentKind ContentKind => MigrationContentKind.ReferenceHistory;
    public static string IdentityOf(ReferenceHistoryEntry e) => e.SourceSystem.Length.ToString(CultureInfo.InvariantCulture) + ":" + e.SourceSystem + "/" + e.SourceRef;

    public async Task<ReferenceHistoryImportResult> ImportAsync(Guid companyId, Guid stageId, MigrationContext ctx, IReadOnlyList<ReferenceHistoryEntry> entries, CancellationToken ct = default)
    {
        if (companyId == Guid.Empty || stageId == Guid.Empty) return Refuse("actor_invalid");
        if (entries is null || entries.Count == 0) return Refuse("empty_file");
        if (entries.Count > MaxEntries) return Refuse("too_many_rows");
        var issues = new List<MigrationIssue>();
        for (var i = 0; i < entries.Count; i++) Validate(entries[i], i + 1, ctx, issues);
        foreach (var g in entries.Select((e, i) => (Id: IdentityOf(e), Row: i + 1)).GroupBy(x => x.Id, StringComparer.Ordinal).Where(g => g.Count() > 1))
            issues.Add(new MigrationIssue("duplicate_source_ref", g.Skip(1).First().Row, "source_ref", g.Key));
        if (issues.Count > 0) return new(false, 0, 0, issues);

        var records = entries.Select(e => new ReferenceHistoryRecord(IdentityOf(e), HashOf(e), stageId, e)).ToList();
        var existing = await store.ExistingHashesAsync(companyId, [.. records.Select(r => r.Identity)], ct);
        var fresh = new List<ReferenceHistoryRecord>();
        var repeats = 0;
        foreach (var r in records)
        {
            if (!existing.TryGetValue(r.Identity, out var h)) fresh.Add(r);
            else if (string.Equals(h, r.ContentHash, StringComparison.Ordinal)) repeats++;
            else issues.Add(new MigrationIssue("source_identity_conflict", Column: "source_ref", Detail: r.Identity));
        }
        if (issues.Count > 0) return new(false, 0, 0, issues);
        if (fresh.Count > 0) await store.AppendAsync(companyId, fresh, ct);
        return new(true, fresh.Count, repeats, []);
    }

    /// <summary>Company-scoped read; the filter is applied by the store BEFORE paging and the total is the filtered total. The page size is bounded.</summary>
    public Task<ReferenceHistoryPage> ReadAsync(Guid companyId, ReferenceHistoryQuery q, CancellationToken ct = default) =>
        store.ReadAsync(companyId, q with { Offset = Math.Max(0, q.Offset), Limit = Math.Clamp(q.Limit, 1, MaxPageSize) }, ct);

    private static ReferenceHistoryImportResult Refuse(string code) => new(false, 0, 0, [new MigrationIssue(code)]);

    private static void Validate(ReferenceHistoryEntry e, int row, MigrationContext ctx, List<MigrationIssue> issues)
    {
        Text(e.SourceSystem, true, MaxCode, "source_system"); Text(e.SourceRef, true, MaxCode, "source_ref"); Text(e.Kind, true, MaxCode, "kind"); Text(e.PartyCode, false, MaxCode, "party_code");
        Text(e.DocumentRef, false, MaxCode, "document_ref"); Text(e.Description, false, MaxText, "description"); Text(e.TaxDetail, false, MaxText, "tax_detail");
        if (e.Date >= ctx.Cutover) issues.Add(new MigrationIssue("history_on_or_after_cutover", row, "date"));
        if (!ctx.CurrencyMinorUnits.TryGetValue(e.Currency ?? "", out var minor)) issues.Add(new MigrationIssue("currency_not_enabled", row, "currency", e.Currency));
        else if (MigrationValidator.Scale(e.Amount) > minor) issues.Add(new MigrationIssue("amount_precision_exceeds_currency", row, "amount"));

        void Text(string? v, bool required, int max, string column)
        {
            if (string.IsNullOrEmpty(v)) { if (required) issues.Add(new MigrationIssue("value_required", row, column)); return; }
            if (v.Length > max) issues.Add(new MigrationIssue("text_too_long", row, column));
            if (!string.Equals(v, v.Trim(), StringComparison.Ordinal)) issues.Add(new MigrationIssue("whitespace_ambiguous", row, column));
            if (v.Any(char.IsControl)) issues.Add(new MigrationIssue("text_invalid_character", row, column));
        }
    }

    private static string HashOf(ReferenceHistoryEntry e)
    {
        var sb = new StringBuilder();
        void F(string? v) { v ??= "\u0000"; sb.Append(v.Length.ToString(CultureInfo.InvariantCulture)).Append(':').Append(v).Append(';'); }
        F("hasm.migration.reference-history.v1"); F(e.SourceSystem); F(e.SourceRef); F(e.Kind); F(e.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)); F(e.PartyCode); F(e.DocumentRef); F(e.Currency);
        F((e.Amount / 1.000000000000000000000000000000000m).ToString(CultureInfo.InvariantCulture)); F(e.Description); F(e.TaxDetail);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString()))).ToLowerInvariant();
    }
}
