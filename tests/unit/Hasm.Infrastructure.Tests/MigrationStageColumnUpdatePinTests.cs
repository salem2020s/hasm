using Hasm.Infrastructure.CompanyDatabase;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// Pins the exact column-level UPDATE lists of company migration 0083 (migration stage persistence): the transition columns of a stage and the decision columns of a duty profile request. The apply and accept
/// columns of the stage are NOT granted (a later activation migration grants them; the database guard refuses them anyway). A column added to or removed from a list fails here, not only in the PostgreSQL role fact.
/// </summary>
public class MigrationStageColumnUpdatePinTests
{
    private static string[] Columns(string table) => Assert.Single(CompanyRuntimePrivileges.ColumnUpdates, t => t.Table == table).Columns.OrderBy(x => x, StringComparer.Ordinal).ToArray();

    private static string[] Sorted(params string[] c) => c.OrderBy(x => x, StringComparer.Ordinal).ToArray();

    [Fact]
    public void The_stage_grant_is_exactly_the_transition_columns_and_no_apply_or_accept_column()
    {
        var m = CompanySchema.MigrationStage.Table;
        Assert.Equal(Sorted(CompanySchema.MigrationStage.State, CompanySchema.MigrationStage.Revision, CompanySchema.MigrationStage.CutoverDate, CompanySchema.MigrationStage.TimezoneId,
            CompanySchema.MigrationStage.PlanHash, CompanySchema.MigrationStage.EvidenceDigest, CompanySchema.MigrationStage.ApprovedBy, CompanySchema.MigrationStage.UpdatedAtUtc), Columns(m));
        Assert.Equal(8, Columns(m).Length);
        foreach (var key in new[] { "AppliedBy", "AcceptedBy", "ApplyEvidenceDigest", "BackupVerified", "RecoveryRehearsed", "CutoverPeriodOpenAtApply", "PostApplyReconciliationPassed", "Id", "Kind", "Profile", "PreparedBy", "CreatedAtUtc" })
            if (CompanySchema.Map.TryGetValue("MigrationStage." + key, out var physical)) Assert.DoesNotContain(physical, Columns(m));
    }

    [Fact]
    public void The_profile_request_grant_is_exactly_the_decision_columns()
    {
        Assert.Equal(Sorted(CompanySchema.MigrationDutyProfileRequest.Status, CompanySchema.MigrationDutyProfileRequest.DecidedBy, CompanySchema.MigrationDutyProfileRequest.DecidedAtUtc,
            CompanySchema.MigrationDutyProfileRequest.DecisionNote, CompanySchema.MigrationDutyProfileRequest.EligibleUsersAtDecision), Columns(CompanySchema.MigrationDutyProfileRequest.Table));
    }
}
