using Hasm.Infrastructure.Alerts;
using Hasm.Infrastructure.Licensing.Gate;

namespace Hasm.Infrastructure.Tests;

/// <summary>N-1 (M3 wiring): the licence status view maps to the advisory snapshot (pure mapping, codes only).</summary>
public sealed class LicenceAlertAdapterTests
{
    [Fact]
    public void The_view_maps_field_for_field_and_notices_carry_codes_only()
    {
        var view = new LicenceStatusView("trial", "TrialActive", "TrialRules", "trial_active", false, true, new(3, 5, 4, 6, 100, null, null), new(2, 4, 1, 1, 80, true),
            ["f1"], [new("companies_over_limit", new Dictionary<string, string> { ["limit"] = "3", ["existing"] = "9" }), new("trial_evidence_inconsistent", new Dictionary<string, string>())]);
        var s = LicenceStatusProjection.ToAlertSnapshot(view);
        Assert.Equal(("TrialActive", "trial", false, true, 100L, 80L, 5, 4, 3, 2), (s.State, s.Mode, s.ReadOnly, s.PostingAllowed, s.TrialTransactionsLimit, s.TrialTransactionsUsed, s.UsersLimit, s.EnabledUsers, s.CompaniesLimit, s.Companies));
        Assert.Equal(["companies_over_limit", "trial_evidence_inconsistent"], s.NoticeCodes);
        Assert.DoesNotContain("9", string.Concat(s.NoticeCodes));   // parameters are never copied
    }

    [Fact]
    public void The_unavailable_state_maps_to_an_unknown_read_only_snapshot_and_feeds_the_evaluator_critical_alert()
    {
        var s = LicenceStatusProjection.ToAlertSnapshot(LicenceStatusProjection.Build(null, null));
        Assert.Equal(("unknown", true, false), (s.State, s.ReadOnly, s.PostingAllowed));
        Assert.Contains("license_state_unavailable", s.NoticeCodes);
        Assert.Throws<ArgumentNullException>(() => LicenceStatusProjection.ToAlertSnapshot(null!));
    }
}
