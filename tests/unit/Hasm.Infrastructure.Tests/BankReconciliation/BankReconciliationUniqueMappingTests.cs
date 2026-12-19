using System.Reflection;
using Hasm.Infrastructure.BankReconciliation;
using Hasm.Infrastructure.CompanyConfiguration;
using Npgsql;
using Imp = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BankStatementImport;
using Ses = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BankReconciliationSession;

namespace Hasm.Infrastructure.Tests.BankReconciliation;

/// <summary>Q-L31 (review Low L2 of Q-L23): only the KNOWN unique constraint of the import means "file already imported"; any other unique violation is the generic conflict, never a wrong specific reason.</summary>
public class BankReconciliationUniqueMappingTests
{
    private static (ConfigStatus Status, string Code) MapUnique(string? constraint)
    {
        var map = typeof(BankReconciliationService).GetMethod("Map", BindingFlags.NonPublic | BindingFlags.Static)!;
        var ex = new PostgresException("duplicate key", "ERROR", "ERROR", "23505", constraintName: constraint);
        var abort = (Exception)map.Invoke(null, [ex])!;
        var status = (ConfigStatus)abort.GetType().GetProperty("Status")!.GetValue(abort)!;
        return (status, abort.Message);
    }

    [Fact] public void The_import_file_constraint_means_file_already_imported() => Assert.Equal((ConfigStatus.Conflict, "statement_file_already_imported"), MapUnique(Imp.UqFile));
    [Fact] public void The_open_session_constraint_means_session_already_open() => Assert.Equal((ConfigStatus.Conflict, "session_already_open"), MapUnique(Ses.UqOpen));
    [Theory]
    [InlineData("some_other_unique")]
    [InlineData("")]
    [InlineData(null)]
    public void Any_other_unique_violation_is_the_generic_conflict(string? constraint) => Assert.Equal((ConfigStatus.Conflict, "bank_reconciliation_refused"), MapUnique(constraint));
}
