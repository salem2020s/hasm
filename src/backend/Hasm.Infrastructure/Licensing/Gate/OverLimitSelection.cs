using Hasm.Infrastructure.Licensing.State;

namespace Hasm.Infrastructure.Licensing.Gate;

// Phase 4.2 L4b (docs/PHASE-4.2-LICENSING-ARCHITECTURE.md 7.1, 7.2; owner directive D-595 / ODR-2026-12-13-D-1, option A). INERT: nothing here is registered, constructed or called by a host, endpoint or existing service (pinned by a wiring scan);
// activation stays blocked under D-569. Pure, no I/O.
//
// Option A: when a licence limit is BELOW the existing data, the CUSTOMER selects which companies stay writable within maxCompanies, and (named seats) which enabled users hold the seats; everything else stays readable, reportable, exportable
// and backupable within the existing permissions; nothing is deleted or hidden, and a perpetual right is never disabled by time. Reads are never decided here (they are always allowed by LicenceEnforcementPolicy).

public enum OverLimitVerdict { Writable, ReadOnlyOverLimit, SelectionInvalid }

public sealed record OverLimitDecision(OverLimitVerdict Verdict, string Code)
{
    public bool Writable => Verdict == OverLimitVerdict.Writable;
}

public static class OverLimitSelection
{
    public const string CompanyNotWritable = "company_not_writable_over_limit";
    public const string SeatNotAssigned = "seat_not_assigned_over_limit";
    public const string SelectionInvalid = "over_limit_selection_invalid";
    public const string SubjectUnknown = "over_limit_subject_unknown";
    public const string Ok = "within_limit";

    /// <summary>
    /// Whether <paramref name="subject"/> (a company or a user) may WRITE. <paramref name="limit"/> null = not limited. At or below the limit everything is writable (nothing is over). Over the limit: only a subject in the customer's selection;
    /// the selection is cleaned (ids that do not exist are ignored, duplicates collapse) and, when it still names MORE than the limit, it is invalid and fail-closed NO subject is writable until the customer corrects it (licence management
    /// stays allowed). An EMPTY selection (nothing chosen yet) makes nothing writable: the customer must choose (open question recorded in the 4.2 NEEDS file). An unknown subject is not writable.
    /// </summary>
    public static OverLimitDecision Evaluate(int? limit, IReadOnlyCollection<Guid>? existing, IReadOnlyCollection<Guid>? selected, Guid subject, string notWritableCode)
    {
        if (limit is null) return new(OverLimitVerdict.Writable, Ok);
        if (limit < 0 || existing is null) return new(OverLimitVerdict.SelectionInvalid, SelectionInvalid);
        var all = existing.ToHashSet();
        if (all.Count <= limit) return new(OverLimitVerdict.Writable, Ok);
        if (!all.Contains(subject)) return new(OverLimitVerdict.ReadOnlyOverLimit, SubjectUnknown);
        var chosen = (selected ?? []).Where(all.Contains).ToHashSet();
        if (chosen.Count > limit) return new(OverLimitVerdict.SelectionInvalid, SelectionInvalid);
        return chosen.Contains(subject) ? new(OverLimitVerdict.Writable, Ok) : new(OverLimitVerdict.ReadOnlyOverLimit, notWritableCode);
    }

    public static OverLimitDecision EvaluateCompany(int? maxCompanies, IReadOnlyCollection<Guid>? existingCompanies, IReadOnlyCollection<Guid>? writableCompanies, Guid company) =>
        Evaluate(maxCompanies, existingCompanies, writableCompanies, company, CompanyNotWritable);

    /// <summary>Named seats only (concurrent seats limit sessions, not users: 7.2).</summary>
    public static OverLimitDecision EvaluateUser(int? namedSeats, IReadOnlyCollection<Guid>? enabledUsers, IReadOnlyCollection<Guid>? seatedUsers, Guid user) =>
        Evaluate(namedSeats, enabledUsers, seatedUsers, user, SeatNotAssigned);

    /// <summary>Whether a NEW selection the customer proposes is acceptable: a subset of the existing subjects of at most <paramref name="limit"/> entries, without duplicates.</summary>
    public static bool IsAcceptableSelection(int limit, IReadOnlyCollection<Guid>? existing, IReadOnlyCollection<Guid>? proposed)
    {
        if (limit < 0 || existing is null || proposed is null) return false;
        var all = existing.ToHashSet();
        var p = proposed.ToList();
        return p.Distinct().Count() == p.Count && p.Count <= limit && p.All(all.Contains);
    }
}

/// <summary>The data the over-limit rules need. The implementation (system tables = a migration request) is not built; the only implementation in this slice is a test double.</summary>
public interface IOverLimitSelectionSource
{
    IReadOnlyCollection<Guid> ExistingCompanies();
    IReadOnlyCollection<Guid> WritableCompanies();
    IReadOnlyCollection<Guid> EnabledUsers();
    IReadOnlyCollection<Guid> SeatedUsers();
}

/// <summary>
/// The company and actor dimension of D-595 option A for EVERY write class (review N2), not only counted postings. A licensed Full state over a limit: the company must be in the customer's writable selection and the actor must hold a seat.
/// Trial and read-only states never reach here (the pure policy decides them first). Fail closed: an empty selection makes nothing writable (open owner question B8: no default selection is invented).
/// </summary>
public static class WriteScope
{
    public const string ScopeInvalid = "license_scope_invalid";

    /// <summary>Operations that carry no company or user scope: reads and the always-allowed set, module use (not a write) and company creation (no company exists yet; the seat still applies).</summary>
    public static bool NeedsCompany(LicensedOperation op) => !LicenceEnforcementPolicy.IsAlwaysAllowed(op) && op is not (LicensedOperation.UseFeature or LicensedOperation.CreateCompany);
    public static bool NeedsSeat(LicensedOperation op) => !LicenceEnforcementPolicy.IsAlwaysAllowed(op) && op is not LicensedOperation.UseFeature;

    public static OverLimitDecision Check(LicenceSnapshot state, IOverLimitSelectionSource selection, LicensedOperation op, Guid companyId, Guid actorUserId)
    {
        if (state is null || selection is null || !Enum.IsDefined(op)) return new(OverLimitVerdict.SelectionInvalid, ScopeInvalid);
        if (state.Capability != Capability.Full || state.Basis == EntitlementBasis.Trial) return new(OverLimitVerdict.Writable, OverLimitSelection.Ok);   // Trial and read-only are decided by the policy, never by the selection
        if (NeedsCompany(op))
        {
            if (companyId == Guid.Empty) return new(OverLimitVerdict.SelectionInvalid, ScopeInvalid);
            var c = OverLimitSelection.EvaluateCompany(state.Limits.Companies, selection.ExistingCompanies(), selection.WritableCompanies(), companyId);
            if (!c.Writable) return c;
        }
        if (NeedsSeat(op))
        {
            if (actorUserId == Guid.Empty) return new(OverLimitVerdict.SelectionInvalid, ScopeInvalid);
            var u = OverLimitSelection.EvaluateUser(state.Limits.Users, selection.EnabledUsers(), selection.SeatedUsers(), actorUserId);
            if (!u.Writable) return u;
        }
        return new(OverLimitVerdict.Writable, OverLimitSelection.Ok);
    }
}

/// <param name="CompanyId">The company the write targets (Guid.Empty only for operations without a company).</param>
public sealed record WriteRequest(LicensedOperation Operation, Guid CompanyId, Guid ActorUserId, string? FeatureCode = null);

/// <summary>The seam EVERY business write would call (7.5), complementing <see cref="ICountedActionGate"/>: licence enforcement, then the option A company and seat scope. INERT and unwired.</summary>
public interface IWriteScopeGate
{
    EnforcementDecision Admit(WriteRequest request);
}

public sealed class LicenceWriteScopeGate(Func<(LicenceSnapshot State, UsageSnapshot Usage)?> read, IOverLimitSelectionSource selection) : IWriteScopeGate
{
    /// <summary>
    /// ONE read of the licence state and usage decides the policy, the Trial limit and the scope (review D4): there is no second read that could disagree with the first inside the cache window. Read-only, Trial limit and
    /// the other policy refusals come from <see cref="LicenceEnforcementPolicy.Decide"/> on that same snapshot; only then the option A scope applies.
    /// </summary>
    public EnforcementDecision Admit(WriteRequest request)
    {
        try
        {
            if (request is null || !Enum.IsDefined(request.Operation)) return EnforcementDecision.Refuse("license_operation_unknown");
            var op = request.Operation;
            if (LicenceEnforcementPolicy.IsAlwaysAllowed(op)) return LicenceEnforcementPolicy.Decide(null, null, new EnforcementRequest(op));
            if (read() is not { } r) return EnforcementDecision.Refuse("license_read_only");
            var decision = LicenceEnforcementPolicy.Decide(r.State, r.Usage, new EnforcementRequest(op, request.FeatureCode));
            if (!decision.Allowed || op == LicensedOperation.UseFeature) return decision;
            var scope = WriteScope.Check(r.State, selection, op, request.CompanyId, request.ActorUserId);
            return scope.Writable ? EnforcementDecision.Allow : EnforcementDecision.Refuse(scope.Code);
        }
        catch (Exception) { return EnforcementDecision.Refuse("license_read_only"); }
    }
}
