using Hasm.Infrastructure.Licensing.State;

namespace Hasm.Infrastructure.Licensing.Gate;

// Phase 4.2 L4b: the PURE projection behind the status contract (docs/api-contracts/licence-status.md, design 7.7 GET /api/v1/license/status). No endpoint exists (Hasm.Api is not touched); the projection only fixes the response shape and
// its fail-closed content. It carries NO identifier of the licence, the activation or the installation (those need the entitlement and the admin-only masking rules of the endpoint slice), no key and no token.

public sealed record StatusLimits(int Companies, int? Users, int? Branches, int? Warehouses, long? TrialTransactions, string? SeatMode, int? Seats);
public sealed record StatusUsage(int Companies, int EnabledUsers, int BranchesEverCreated, int WarehousesEverCreated, long TrialTransactions, bool TrialEvidenceConsistent);
public sealed record StatusNotice(string Code, IReadOnlyDictionary<string, string> Params);

public sealed record LicenceStatusView(string Model, string State, string Capability, string StateReason, bool ReadOnly, bool PostingAllowed, StatusLimits Limits, StatusUsage Usage, IReadOnlyList<string> Features, IReadOnlyList<StatusNotice> Notices);

public static class LicenceStatusProjection
{
    /// <summary>
    /// N-1 (M3 wiring): the advisory-alert snapshot of a status view. Pure mapping of figures the status view already carries (state, model, read-only and posting flags, limits, usage, notice CODES): no identifier, key, token, parameter value or
    /// free text is copied, nothing is read, written or decided here. <see cref="StatusNotice.Params"/> are deliberately dropped.
    /// </summary>
    public static Hasm.Infrastructure.Alerts.LicenceAlertSnapshot ToAlertSnapshot(LicenceStatusView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        return new(view.State, view.Model, view.ReadOnly, view.PostingAllowed, view.Limits.TrialTransactions, view.Usage.TrialTransactions, view.Limits.Users, view.Usage.EnabledUsers,
            view.Limits.Companies, view.Usage.Companies, [.. view.Notices.Select(n => n.Code)]);
    }

    public static LicenceStatusView Build(LicenceSnapshot? state, UsageSnapshot? usage, TrialReconciliation? reconciliation = null, IOverLimitSelectionSource? selection = null)
    {
        // no state or no usage: the most restrictive honest answer (nothing is hidden: reads stay allowed, writes are not)
        if (state is null || usage is null)
            return new("unknown", "unknown", "ReadOnly", "license_state_unavailable", true, false, new(0, null, null, null, null, null, null), new(0, 0, 0, 0, 0, false), [], [new("license_state_unavailable", Empty)]);
        var notices = new List<StatusNotice>();
        var readOnly = state.Capability == Capability.ReadOnly;
        var postingAllowed = state.Capability switch
        {
            Capability.Full => true,
            Capability.TrialRules => state.Kind == LicenceStateKind.TrialActive && usage.TrialEvidenceConsistent && usage.TrialCounted < (state.Limits.TrialTransactions ?? 0),
            _ => false,
        };
        if (state.Capability == Capability.TrialRules && state.Kind != LicenceStateKind.TrialActive) notices.Add(new(state.Code, Empty));
        if (!usage.TrialEvidenceConsistent) notices.Add(new("trial_evidence_inconsistent", Empty));
        if (reconciliation is not null)
            foreach (var f in reconciliation.Findings.Where(f => f.Blocking || f.Code == TrialFindings.ClockRollback).Select(f => f.Code).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
                notices.Add(new(f.StartsWith("trial_", StringComparison.Ordinal) ? f : "trial_" + f, Empty));   // one stable prefix (LW-M2 F6): never trial_trial_*
        if (state.Capability == Capability.Full && state.Basis != EntitlementBasis.Trial && selection is not null)
        {
            var existing = selection.ExistingCompanies();
            if (existing.Count > state.Limits.Companies)
                notices.Add(new("companies_over_limit", new Dictionary<string, string> { ["limit"] = state.Limits.Companies.ToString(System.Globalization.CultureInfo.InvariantCulture), ["existing"] = existing.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) }));
            if (state.Limits.Users is { } seats && selection.EnabledUsers().Count > seats)
                notices.Add(new("seats_over_limit", new Dictionary<string, string> { ["limit"] = seats.ToString(System.Globalization.CultureInfo.InvariantCulture), ["enabled"] = selection.EnabledUsers().Count.ToString(System.Globalization.CultureInfo.InvariantCulture) }));
        }
        var l = state.Limits;
        return new(state.Basis.ToString().ToLowerInvariant(), state.Kind.ToString(), state.Capability.ToString(), state.Code, readOnly, postingAllowed,
            new(l.Companies, l.Users, l.Branches, l.Warehouses, l.TrialTransactions, l.SeatMode, l.Seats),
            new(usage.Companies, usage.EnabledUsers, usage.BranchesEverCreated, usage.WarehousesEverCreated, usage.TrialCounted, usage.TrialEvidenceConsistent),
            [.. l.Features.Order(StringComparer.Ordinal)], notices);
    }

    private static readonly IReadOnlyDictionary<string, string> Empty = new Dictionary<string, string>();
}
