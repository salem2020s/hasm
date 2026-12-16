using Hasm.Infrastructure.Reporting.Designer;

namespace Hasm.Infrastructure.Tests.Reporting;

/// <summary>B2-RPT-4: audit result = ReportDesignService.RunAsync already enforces the same order and codes (see the guard's remarks and n2b/PROGRESS.md); these are tests of the restated pure guard.</summary>
public class ReportDesignRunGuardTests
{
    private static readonly Guid Co = Guid.NewGuid(), Me = Guid.NewGuid(), Other = Guid.NewGuid();
    private static DesignRunGuardInput In(bool run = true, Guid? designCo = null, Guid? owner = null, ReportDesignVisibility vis = ReportDesignVisibility.Private, bool disabled = false, bool basePerm = true, string[]? req = null, string[]? prov = null, bool notFound = false) =>
        new(Co, Me, run, notFound ? null : designCo ?? Co, owner ?? Me, vis, disabled, basePerm, req ?? [], prov ?? []);
    private static DesignRunGuardVerdict D(DesignRunGuardInput i) => ReportDesignRunGuard.Decide(i);

    [Fact] public void Owner_private_allowed() { Assert.True(D(In()).Allowed); }
    [Fact] public void Company_visible_design_of_other_owner_allowed() { Assert.True(D(In(owner: Other, vis: ReportDesignVisibility.Company)).Allowed); }
    [Fact] public void Private_design_of_other_user_hidden() { Assert.Equal("design_not_found", D(In(owner: Other)).Code); }
    [Fact] public void Cross_company_design_refused() { Assert.Equal("design_not_found", D(In(designCo: Guid.NewGuid())).Code); }
    [Fact] public void No_existence_oracle_unknown_hidden_and_foreign_are_identical() { var a = D(In(notFound: true)); var b = D(In(owner: Other)); var c = D(In(designCo: Guid.NewGuid(), vis: ReportDesignVisibility.Company)); Assert.Equal(a, b); Assert.Equal(b, c); }
    [Fact] public void Disabled_refused() { Assert.Equal("design_disabled", D(In(disabled: true)).Code); }
    [Fact] public void Missing_run_permission_refused_first() { Assert.Equal("forbidden", D(In(run: false, notFound: true)).Code); }
    [Fact] public void Missing_base_permission_refused() { Assert.Equal("forbidden", D(In(basePerm: false)).Code); }
    [Fact] public void Hidden_design_not_disclosed_even_without_base_permission() { Assert.Equal("design_not_found", D(In(owner: Other, basePerm: false)).Code); }
    [Fact] public void Disabled_hidden_design_reports_not_found_not_disabled() { Assert.Equal("design_not_found", D(In(owner: Other, disabled: true)).Code); }
    [Fact] public void Incomplete_filters_refused() { Assert.Equal("design_filter_required", D(In(req: ["from", "to"], prov: ["from"])).Code); }
    [Fact] public void Complete_filters_allowed() { Assert.True(D(In(req: ["from"], prov: ["from", "extra"])).Allowed); }
    [Fact] public void Disabled_checked_before_base_permission() { Assert.Equal("design_disabled", D(In(disabled: true, basePerm: false)).Code); }
    [Fact] public void Codes_match_the_service_constants() { Assert.Equal("design_not_found", ReportDesignRunGuard.NotFound); Assert.Equal("design_disabled", ReportDesignRunGuard.Disabled); Assert.Equal("design_filter_required", ReportDesignRunGuard.FilterRequired); Assert.Equal("forbidden", ReportDesignRunGuard.Forbidden); }
}
