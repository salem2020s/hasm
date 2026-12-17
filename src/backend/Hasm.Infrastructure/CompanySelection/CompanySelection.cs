using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Hasm.Infrastructure.CompanySelection;

// Q-L42 (L-5, D-595 / ODR-2026-12-13-D-1 option A, D-677): the company-selection contract. When a LICENSED installation holds more companies than the licence allows (maxCompanies), the CUSTOMER explicitly selects which
// companies stay writable. No automatic selection, no default: until the customer confirms a selection nothing is writable (the fail-closed rule of the D-595 over-limit rules in the licensing folder). Every company stays readable, reportable, exportable and
// backupable; nothing is deleted or hidden. INERT: nothing here is registered by a host (D-569 activation stays closed); the persistence port is implemented only by a test double until the system table
// `licence_writable_selection` (docs/evidence/lw-m2/phase-4.2/MIGRATION-REQUEST-1.md item 2, extended by docs/evidence/queue/Q-L42-MIGRATION-REQUEST.md) is authorized.
// This namespace deliberately does NOT reference the licensing namespace: the licence facts arrive through ICompanySelectionFacts as plain values, so the licensing wiring pins stay untouched.

/// <summary>What the licence and the company registry say right now. <see cref="Licensed"/> is true only for a verified licence with full capability (not Trial, not read-only): option A applies to licensed installations only.</summary>
public sealed record CompanySelectionFacts(bool Licensed, int? MaxCompanies, IReadOnlyList<Guid> ExistingCompanies);

public interface ICompanySelectionFacts
{
    /// <summary>Null = the licence state or the registry cannot be read: every operation then refuses (fail closed).</summary>
    Task<CompanySelectionFacts?> ReadAsync(CancellationToken ct);
}

public sealed record StoredCompanySelection(long Revision, IReadOnlyList<Guid> Companies, Guid? SelectedBy, DateTimeOffset? SelectedAtUtc)
{
    public static StoredCompanySelection None { get; } = new(0, [], null, null);
}

/// <summary>The audit fact of a selection change (ids and counts only; no secret, no company data). The store persists it in the SAME transaction as the selection (audit-or-nothing).</summary>
public sealed record CompanySelectionAudit(string Action, Guid ActorUserId, DateTimeOffset AtUtc, long FromRevision, long ToRevision, IReadOnlyList<Guid> Before, IReadOnlyList<Guid> After, int Limit, int Existing);

public sealed record CompanySelectionWrite(long ExpectedRevision, IReadOnlyList<Guid> Companies, Guid ActorUserId, string IdempotencyKey, string RequestHash, DateTimeOffset AtUtc);

public enum StoreWriteStatus { Written, Replayed, RevisionConflict, KeyReused }

public sealed record StoreWriteResult(StoreWriteStatus Status, StoredCompanySelection Current);

public interface ICompanySelectionStore
{
    Task<StoredCompanySelection> ReadAsync(CancellationToken ct);

    /// <summary>
    /// ONE atomic step: when <c>ExpectedRevision</c> equals the stored revision, replace the selection, advance the revision by one, record the idempotency key with its request hash and append <paramref name="audit"/>.
    /// The same key with the same hash replays the first result (<see cref="StoreWriteStatus.Replayed"/>, nothing changes, nothing is audited again); the same key with another hash is <see cref="StoreWriteStatus.KeyReused"/>;
    /// a stale expected revision is <see cref="StoreWriteStatus.RevisionConflict"/>. The audit record carries the revision numbers the store assigned.
    /// </summary>
    Task<StoreWriteResult> WriteAsync(CompanySelectionWrite write, Func<long, long, CompanySelectionAudit> audit, CancellationToken ct);
}

public enum WritableSelectionOutcome { Ok, Unavailable, Forbidden, ConfirmationRequired, KeyInvalid, PreconditionRequired, NotRequired, SelectionInvalid, RevisionConflict, KeyReused }

public sealed record CompanySelectionCompany(Guid Id, bool Writable);

/// <param name="State"><c>not_applicable</c> (no licensed limit: Trial or read-only licences are decided by the licence policy), <c>within_limit</c>, <c>selection_required</c> (over the limit, nothing valid selected: nothing is writable),
/// <c>selection_active</c> (a valid selection holds), <c>selection_invalid</c> (the stored selection names more than the limit: nothing is writable until the customer corrects it).</param>
public sealed record CompanySelectionView(string State, bool SelectionRequired, int? Limit, int Existing, long Revision, Guid? SelectedBy, DateTimeOffset? SelectedAtUtc, IReadOnlyList<CompanySelectionCompany> Companies);

public sealed record CompanySelectionResult(WritableSelectionOutcome Outcome, string? Code, CompanySelectionView? View)
{
    public bool Ok => Outcome == WritableSelectionOutcome.Ok;
}

public sealed record SetCompanySelectionRequest(IReadOnlyList<Guid>? CompanyIds, bool Confirmed, string? IdempotencyKey, long? ExpectedRevision);

public interface ICompanySelectionApi
{
    Task<CompanySelectionResult> GetAsync(CancellationToken ct);
    Task<CompanySelectionResult> SetAsync(Guid actorUserId, SetCompanySelectionRequest request, CancellationToken ct);
}

/// <summary>The last read selection as seen by the (synchronous) licence write gate. Null until a snapshot is published: the gate adapter then fails closed.</summary>
public sealed record CompanySelectionSnapshot(IReadOnlyList<Guid> Existing, IReadOnlyList<Guid> Writable, long Revision);

public sealed class CompanySelectionSnapshotCache
{
    private CompanySelectionSnapshot? current;
    public CompanySelectionSnapshot? Current => Volatile.Read(ref current);
    public void Publish(CompanySelectionSnapshot snapshot) => Volatile.Write(ref current, snapshot);
}

public sealed partial class CompanySelectionService(ICompanySelectionFacts facts, ICompanySelectionStore store, TimeProvider clock, CompanySelectionSnapshotCache? cache = null) : ICompanySelectionApi
{
    public const string Unavailable = "company_selection_unavailable";
    public const string NotRequired = "company_selection_not_required";
    public const string ConfirmationRequired = "selection_confirmation_required";
    public const string SelectionInvalid = "over_limit_selection_invalid";   // the existing D-595 code (the licensing over-limit rules use the same literal)
    public const string AuditAction = "company_selection_set";

    [GeneratedRegex("^[A-Za-z0-9._:-]{8,64}$")] private static partial Regex KeyPattern();

    public async Task<CompanySelectionResult> GetAsync(CancellationToken ct)
    {
        var f = await facts.ReadAsync(ct);
        if (f is null) return Fail(WritableSelectionOutcome.Unavailable, Unavailable);
        var stored = await store.ReadAsync(ct);
        return new(WritableSelectionOutcome.Ok, null, Build(f, stored));
    }

    public async Task<CompanySelectionResult> SetAsync(Guid actorUserId, SetCompanySelectionRequest request, CancellationToken ct)
    {
        if (actorUserId == Guid.Empty) return Fail(WritableSelectionOutcome.Forbidden, "forbidden");
        if (request is null || request.CompanyIds is null) return Fail(WritableSelectionOutcome.SelectionInvalid, SelectionInvalid);
        if (!request.Confirmed) return Fail(WritableSelectionOutcome.ConfirmationRequired, ConfirmationRequired);
        var key = request.IdempotencyKey?.Trim() ?? "";
        if (!KeyPattern().IsMatch(key)) return Fail(WritableSelectionOutcome.KeyInvalid, "idempotency_key_invalid");
        if (request.ExpectedRevision is not { } expected || expected < 0) return Fail(WritableSelectionOutcome.PreconditionRequired, "precondition_required");

        var f = await facts.ReadAsync(ct);
        if (f is null) return Fail(WritableSelectionOutcome.Unavailable, Unavailable);
        var before = await store.ReadAsync(ct);
        if (!IsRequired(f)) return new(WritableSelectionOutcome.NotRequired, NotRequired, Build(f, before));
        var limit = f.MaxCompanies!.Value;
        // at least one company must stay writable (an empty choice is not a selection), at most the limit, no duplicates, only existing companies
        if (request.CompanyIds.Count == 0 || !OverLimitRules.IsAcceptable(limit, f.ExistingCompanies, request.CompanyIds)) return new(WritableSelectionOutcome.SelectionInvalid, SelectionInvalid, Build(f, before));

        var ordered = request.CompanyIds.OrderBy(g => g).ToList();
        var write = new CompanySelectionWrite(expected, ordered, actorUserId, key, Hash(expected, ordered), clock.GetUtcNow());
        var result = await store.WriteAsync(write, (from, to) => new CompanySelectionAudit(AuditAction, actorUserId, write.AtUtc, from, to, before.Companies, ordered, limit, f.ExistingCompanies.Count), ct);
        var view = Build(f, result.Current);
        return result.Status switch
        {
            StoreWriteStatus.Written or StoreWriteStatus.Replayed => new(WritableSelectionOutcome.Ok, null, view),
            StoreWriteStatus.RevisionConflict => new(WritableSelectionOutcome.RevisionConflict, "revision_conflict", view),
            _ => new(WritableSelectionOutcome.KeyReused, "idempotency_key_reused", view),
        };
    }

    private static bool IsRequired(CompanySelectionFacts f) => f.Licensed && f.MaxCompanies is { } m && m >= 0 && f.ExistingCompanies.Distinct().Count() > m;

    private CompanySelectionView Build(CompanySelectionFacts f, StoredCompanySelection stored)
    {
        var existing = f.ExistingCompanies.Distinct().ToList();
        string state; var writable = new HashSet<Guid>();
        if (!f.Licensed || f.MaxCompanies is null) state = "not_applicable";
        else if (!IsRequired(f)) { state = "within_limit"; writable = existing.ToHashSet(); }   // nothing is over: every company writes
        else
        {
            var chosen = stored.Companies.Where(existing.Contains).Distinct().ToList();
            if (chosen.Count > f.MaxCompanies) state = "selection_invalid";
            else if (chosen.Count == 0) state = "selection_required";
            else { state = "selection_active"; writable = chosen.ToHashSet(); }
        }
        cache?.Publish(new CompanySelectionSnapshot(existing, existing.Where(writable.Contains).ToList(), stored.Revision));
        return new(state, state is "selection_required" or "selection_invalid", f.MaxCompanies, existing.Count, stored.Revision, stored.SelectedBy, stored.SelectedAtUtc,
            existing.Select(c => new CompanySelectionCompany(c, state == "not_applicable" || writable.Contains(c))).ToList());
    }

    private static string Hash(long expected, IReadOnlyList<Guid> ordered) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(expected.ToString(System.Globalization.CultureInfo.InvariantCulture) + "|" + string.Join(",", ordered.Select(g => g.ToString("D")))))).ToLowerInvariant();

    private static CompanySelectionResult Fail(WritableSelectionOutcome o, string code) => new(o, code, null);
}

/// <summary>The acceptance rule of a proposed selection (mirrors the licensing over-limit acceptance rule, which lives in the licensing folder that this namespace must not reference; a test pins the two together).</summary>
public static class OverLimitRules
{
    public static bool IsAcceptable(int limit, IReadOnlyCollection<Guid>? existing, IReadOnlyCollection<Guid>? proposed)
    {
        if (limit < 0 || existing is null || proposed is null) return false;
        var all = existing.ToHashSet();
        var p = proposed.ToList();
        return p.Distinct().Count() == p.Count && p.Count <= limit && p.All(all.Contains);
    }
}
