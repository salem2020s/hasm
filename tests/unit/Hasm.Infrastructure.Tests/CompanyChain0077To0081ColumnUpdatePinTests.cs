using Hasm.Infrastructure.CompanyDatabase;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// Pins the exact column-level UPDATE lists of company migrations 0077 (report designer), 0079 (recurring templates) and 0081 (FX rate sources) (company patch chain review L-1), like the 0078 pin: a column added to or removed from a list, or a table granted a table-level UPDATE, fails here and needs a deliberate review. No database.
/// </summary>
public class CompanyChain0077To0081ColumnUpdatePinTests
{
    private static string[] Columns(string table) => Assert.Single(CompanyRuntimePrivileges.ColumnUpdates, t => t.Table == table).Columns.OrderBy(x => x, StringComparer.Ordinal).ToArray();

    private static string[] Sorted(params string[] c) => c.OrderBy(x => x, StringComparer.Ordinal).ToArray();

    [Fact]
    public void ReportDesign_updates_exactly_the_seven_mutable_header_columns()
    {
        Assert.Equal(Sorted(CompanySchema.ReportDesign.NameAr, CompanySchema.ReportDesign.NameEn, CompanySchema.ReportDesign.Visibility, CompanySchema.ReportDesign.IsDisabled, CompanySchema.ReportDesign.CurrentVersion, CompanySchema.ReportDesign.Revision, CompanySchema.ReportDesign.UpdatedAtUtc), Columns(CompanySchema.ReportDesign.Table));
        Assert.Equal(7, Columns(CompanySchema.ReportDesign.Table).Length);
        Assert.DoesNotContain(CompanySchema.ReportDesign.Id, Columns(CompanySchema.ReportDesign.Table));
        Assert.DoesNotContain(CompanySchema.ReportDesign.OwnerUserId, Columns(CompanySchema.ReportDesign.Table));
        Assert.DoesNotContain(CompanySchema.ReportDesign.BaseDefinitionId, Columns(CompanySchema.ReportDesign.Table));
        Assert.DoesNotContain(CompanySchema.ReportDesign.CreatedAtUtc, Columns(CompanySchema.ReportDesign.Table));
    }

    [Fact]
    public void RecurringTemplate_updates_exactly_the_eight_mutable_columns()
    {
        Assert.Equal(Sorted(CompanySchema.RecurringTemplate.EndDate, CompanySchema.RecurringTemplate.PayloadReference, CompanySchema.RecurringTemplate.IsPaused, CompanySchema.RecurringTemplate.PausedAtUtc, CompanySchema.RecurringTemplate.PausedBy, CompanySchema.RecurringTemplate.Revision, CompanySchema.RecurringTemplate.UpdatedBy, CompanySchema.RecurringTemplate.UpdatedAtUtc), Columns(CompanySchema.RecurringTemplate.Table));
        Assert.Equal(8, Columns(CompanySchema.RecurringTemplate.Table).Length);
    }

    [Fact]
    public void FxRateSource_updates_exactly_the_six_mutable_columns()
    {
        Assert.Equal(Sorted(CompanySchema.FxRateSource.NameAr, CompanySchema.FxRateSource.NameEn, CompanySchema.FxRateSource.Description, CompanySchema.FxRateSource.IsActive, CompanySchema.FxRateSource.Revision, CompanySchema.FxRateSource.UpdatedAtUtc), Columns(CompanySchema.FxRateSource.Table));
        Assert.Equal(6, Columns(CompanySchema.FxRateSource.Table).Length);
    }

    [Fact]
    public void FxSourcedRate_updates_exactly_the_seven_decision_columns()
    {
        Assert.Equal(Sorted(CompanySchema.FxSourcedRate.Status, CompanySchema.FxSourcedRate.DecidedBy, CompanySchema.FxSourcedRate.DecidedAtUtc, CompanySchema.FxSourcedRate.DecisionNote, CompanySchema.FxSourcedRate.SupersededBy, CompanySchema.FxSourcedRate.ExchangeRateId, CompanySchema.FxSourcedRate.Revision), Columns(CompanySchema.FxSourcedRate.Table));
        Assert.Equal(7, Columns(CompanySchema.FxSourcedRate.Table).Length);
    }

    [Fact]
    public void The_insert_only_tables_of_the_chain_have_no_update_row_at_all()
    {
        string[] insertOnly = [CompanySchema.ReportDesignVersion.Table];
        foreach (var t in insertOnly)
        {
            Assert.DoesNotContain(CompanyRuntimePrivileges.ColumnUpdates, c => c.Table == t);
            var row = Assert.Single(CompanyRuntimePrivileges.Tables, r => r.Table == t);
            Assert.DoesNotContain("UPDATE", row.Privileges);
            Assert.DoesNotContain("DELETE", row.Privileges);
        }
    }
}
