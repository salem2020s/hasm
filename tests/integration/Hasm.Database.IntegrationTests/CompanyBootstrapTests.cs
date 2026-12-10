using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Approvals;
using Hasm.Infrastructure.Identity;
using Npgsql;
using AE = Hasm.Infrastructure.SystemDatabase.SystemSchema.AuditEvent;
using B = Hasm.Infrastructure.SystemDatabase.SystemSchema.CompanyBootstrap;
using Ra = Hasm.Infrastructure.SystemDatabase.SystemSchema.RoleAssignment;
using U = Hasm.Infrastructure.SystemDatabase.SystemSchema.User;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Owner decision D-536 (OQ-8): the first Company Administrator of a company without an approval, ONLY for genuine initial provisioning (no permanent marker and no Company Administrator assignment ever recorded), transactionally enforced
/// and audited, never repeatable after the administrator is revoked, deactivated or even deleted, exactly one winner under concurrency, and not re-opened by a restore epoch.
/// </summary>
public class CompanyBootstrapTests : AccessTestBase
{
    private const string Exec1 = "admin-tool:tester@host";

    private async Task<(Guid Company, UserRecord First, UserRecord Second)> Prepare()
    {
        await StartAccess();
        var company = await NewCompany();
        var first = await NewPerson("boot");
        var second = await NewPerson("boot");
        return (company, first, second);
    }

    private Task<long> Admins(Guid company, Guid? user = null, bool activeOnly = false) =>
        Scalar<long>($"SELECT count(*) FROM {Ra.Table} WHERE {Ra.CompanyId} = @c AND {Ra.RoleId} = @r AND (@u::uuid IS NULL OR {Ra.UserId} = @u) AND (NOT @a OR {Ra.RevokedAtUtc} IS NULL)",
            ("c", company), ("r", PresetRoles.CompanyAdministratorId), ("u", (object?)user ?? DBNull.Value), ("a", activeOnly));
    private Task<long> Markers(Guid company) => Scalar<long>($"SELECT count(*) FROM {B.Table} WHERE {B.CompanyId} = @c", ("c", company));
    private Task<long> Events(short code) => Scalar<long>($"SELECT count(*) FROM {AE.Table} WHERE {AE.EventType} = @e", ("e", code));

    [PostgresFact]
    public async Task The_first_grant_writes_the_assignment_the_permanent_authenticated_marker_and_the_audit_events_together()
    {
        var (company, first, _) = await Prepare();
        Assert.Equal(AccessService.BootstrapStatus.Granted, await Access.BootstrapInitialCompanyAdministratorAsync(first.Login, company, Exec1));
        Assert.Equal((1L, 1L), (await Admins(company, first.Id, activeOnly: true), await Markers(company)));
        Assert.True(await Allowed(first, company, PermissionCatalog.Codes.AssignmentsCreate));                    // a real Company Administrator
        Assert.Equal((1L, 0L), (await Events(ApprovalAuditEvents.InitialBootstrapConsumed), await Events(ApprovalAuditEvents.InitialBootstrapRefused)));
        // the marker authenticates under the audit key (the same domain as the approval rows) and any alteration is detectable
        await using var conn = new NpgsqlConnection(Options.BuildSystemConnectionString(admin: true));
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand($"SELECT {B.UserId}, {B.ConsumedAtUtc}, {B.ConsumedBy}, {B.MacKeyId}, {B.Mac} FROM {B.Table} WHERE {B.CompanyId} = @c", conn);
        cmd.Parameters.AddWithValue("c", company);
        await using var r = await cmd.ExecuteReaderAsync();
        Assert.True(await r.ReadAsync());
        var key = AuditKeys.Find(r.GetString(3))!;
        var userId = r.GetGuid(0); var at = r.GetFieldValue<DateTimeOffset>(1); var by = r.GetString(2); var mac = (byte[])r.GetValue(4);
        Assert.Equal((first.Id, Exec1), (userId, by));
        Assert.Equal(mac, CompanyBootstrapMarker.Compute(key, company, userId, at, by));
        Assert.NotEqual(mac, CompanyBootstrapMarker.Compute(key, company, Guid.NewGuid(), at, by));               // another user
        Assert.NotEqual(mac, CompanyBootstrapMarker.Compute(key, Guid.NewGuid(), userId, at, by));                // another company
        Assert.NotEqual(mac, CompanyBootstrapMarker.Compute(key, company, userId, at.AddSeconds(1), by));
        Assert.NotEqual(mac, CompanyBootstrapMarker.Compute(key, company, userId, at, "someone-else"));
    }

    [PostgresFact]
    public async Task A_repeat_is_refused_audited_and_changes_nothing_even_for_another_user()
    {
        var (company, first, second) = await Prepare();
        Assert.Equal(AccessService.BootstrapStatus.Granted, await Access.BootstrapInitialCompanyAdministratorAsync(first.Login, company, Exec1));
        Assert.Equal(AccessService.BootstrapStatus.NotInitialProvisioning, await Access.BootstrapInitialCompanyAdministratorAsync(second.Login, company, Exec1));
        Assert.Equal(AccessService.BootstrapStatus.NotInitialProvisioning, await Access.BootstrapInitialCompanyAdministratorAsync(first.Login, company, Exec1));   // even the same user
        Assert.Equal((0L, 1L, 1L), (await Admins(company, second.Id), await Markers(company), await Admins(company)));
        Assert.Equal((1L, 2L), (await Events(ApprovalAuditEvents.InitialBootstrapConsumed), await Events(ApprovalAuditEvents.InitialBootstrapRefused)));
        Assert.Equal(0L, await Scalar<long>($"SELECT count(*) FROM {Hasm.Infrastructure.SystemDatabase.SystemSchema.UserCompanyAccess.Table} WHERE {Hasm.Infrastructure.SystemDatabase.SystemSchema.UserCompanyAccess.UserId} = @u", ("u", second.Id)));   // no membership either
    }

    [PostgresFact]
    public async Task Revoking_deactivating_or_deleting_the_administrator_never_re_opens_the_bootstrap()
    {
        var (company, first, second) = await Prepare();
        Assert.Equal(AccessService.BootstrapStatus.Granted, await Access.BootstrapInitialCompanyAdministratorAsync(first.Login, company, Exec1));
        await Exec($"UPDATE {Ra.Table} SET {Ra.RevokedAtUtc} = now() WHERE {Ra.CompanyId} = @c", ("c", company));        // revoked
        Assert.Equal(AccessService.BootstrapStatus.NotInitialProvisioning, await Access.BootstrapInitialCompanyAdministratorAsync(second.Login, company, Exec1));
        await Exec($"UPDATE {U.Table} SET {U.State} = 1 WHERE {U.Id} = @u", ("u", first.Id));                              // deactivated
        Assert.Equal(AccessService.BootstrapStatus.NotInitialProvisioning, await Access.BootstrapInitialCompanyAdministratorAsync(second.Login, company, Exec1));
        // the assignment row itself deleted by raw access (an owner with the guard off): the permanent marker still refuses
        await ExecWithoutTriggers(Ra.Table, $"DELETE FROM {Ra.Table} WHERE {Ra.CompanyId} = @c", company);
        Assert.Equal(0L, await Admins(company));
        Assert.Equal(AccessService.BootstrapStatus.NotInitialProvisioning, await Access.BootstrapInitialCompanyAdministratorAsync(second.Login, company, Exec1));
        // and the marker cannot be changed or removed by any ordinary write
        Assert.Contains("company_bootstrap_marker_permanent", (await Assert.ThrowsAsync<PostgresException>(() => Exec($"DELETE FROM {B.Table} WHERE {B.CompanyId} = @c", ("c", company)))).MessageText);
        Assert.Contains("company_bootstrap_marker_permanent", (await Assert.ThrowsAsync<PostgresException>(() => Exec($"UPDATE {B.Table} SET {B.ConsumedBy} = 'x' WHERE {B.CompanyId} = @c", ("c", company)))).MessageText);
    }

    private async Task ExecWithoutTriggers(string table, string sql, Guid company)
    {
        await using var conn = new NpgsqlConnection(Options.BuildSystemConnectionString(admin: true));
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        await using (var off = new NpgsqlCommand($"ALTER TABLE {table} DISABLE TRIGGER USER", conn, tx)) await off.ExecuteNonQueryAsync();
        await using (var w = new NpgsqlCommand(sql, conn, tx)) { w.Parameters.AddWithValue("c", company); await w.ExecuteNonQueryAsync(); }
        await using (var on = new NpgsqlCommand($"ALTER TABLE {table} ENABLE TRIGGER USER", conn, tx)) await on.ExecuteNonQueryAsync();
        await tx.CommitAsync();
    }

    [PostgresFact]
    public async Task Any_administrator_history_without_a_marker_also_closes_the_bootstrap()
    {
        var (company, first, second) = await Prepare();
        var older = await NewPerson("older");
        Assert.Equal(AccessService.BootstrapStatus.Granted, await Access.BootstrapCompanyAdministratorUnapprovedAsync(older.Login, company));   // an administrator that predates the marker (an installation upgraded in place)
        await Exec($"UPDATE {Ra.Table} SET {Ra.RevokedAtUtc} = now() WHERE {Ra.CompanyId} = @c", ("c", company));
        Assert.Equal(AccessService.BootstrapStatus.NotInitialProvisioning, await Access.BootstrapInitialCompanyAdministratorAsync(first.Login, company, Exec1));
        Assert.Equal(0L, await Markers(company));
        // another company is independent and still genuinely new
        var fresh = await NewCompany();
        Assert.Equal(AccessService.BootstrapStatus.Granted, await Access.BootstrapInitialCompanyAdministratorAsync(second.Login, fresh, Exec1));
        Assert.Equal((1L, 0L), (await Markers(fresh), await Markers(company)));
    }

    [PostgresFact]
    public async Task Simultaneous_attempts_have_exactly_one_winner()
    {
        await StartAccess();
        var company = await NewCompany();
        var people = new List<UserRecord>();
        for (var i = 0; i < 8; i++) people.Add(await NewPerson("race"));
        var results = await Task.WhenAll(people.Select(p => Task.Run(() => Access.BootstrapInitialCompanyAdministratorAsync(p.Login, company, Exec1))));
        Assert.Equal(1, results.Count(r => r == AccessService.BootstrapStatus.Granted));
        Assert.Equal(7, results.Count(r => r == AccessService.BootstrapStatus.NotInitialProvisioning));
        Assert.Equal((1L, 1L), (await Admins(company), await Markers(company)));
        Assert.Equal((1L, 7L), (await Events(ApprovalAuditEvents.InitialBootstrapConsumed), await Events(ApprovalAuditEvents.InitialBootstrapRefused)));
    }

    [PostgresFact]
    public async Task A_restore_epoch_neither_re_opens_a_consumed_bootstrap_nor_locks_out_a_genuinely_empty_company()
    {
        await StartAccess();
        var company = await NewCompany();
        var empty = await NewCompany();
        var p1 = await NewPerson("rest"); var p2 = await NewPerson("rest");
        Assert.Equal(AccessService.BootstrapStatus.Granted, await Access.BootstrapInitialCompanyAdministratorAsync(p1.Login, company, Exec1));
        await using var approvals = new ApprovalService(Options.BuildSystemConnectionString(admin: true), Clock, Audit, AuditKeys, SessionKeys);
        await approvals.RecordRestoreEpochAsync(null, "restore-procedure");                                        // a restore is recorded: the marker is system data, restored with the database
        Assert.Equal(AccessService.BootstrapStatus.NotInitialProvisioning, await Access.BootstrapInitialCompanyAdministratorAsync(p2.Login, company, Exec1));
        Assert.Equal(AccessService.BootstrapStatus.Granted, await Access.BootstrapInitialCompanyAdministratorAsync(p2.Login, empty, Exec1));   // a company that was genuinely empty in the restored state can still be provisioned
    }

    [PostgresFact]
    public async Task The_bootstrap_needs_a_ready_company_and_an_active_user_and_writes_nothing_otherwise()
    {
        var (company, first, _) = await Prepare();
        Assert.Equal(AccessService.BootstrapStatus.CompanyUnavailable, await Access.BootstrapInitialCompanyAdministratorAsync(first.Login, Guid.NewGuid(), Exec1));
        var pending = await NewCompany(Hasm.Infrastructure.Companies.ProvisioningState.Pending);
        Assert.Equal(AccessService.BootstrapStatus.CompanyUnavailable, await Access.BootstrapInitialCompanyAdministratorAsync(first.Login, pending, Exec1));
        Assert.Equal(AccessService.BootstrapStatus.UserNotFound, await Access.BootstrapInitialCompanyAdministratorAsync("nobody-here", company, Exec1));
        await Exec($"UPDATE {U.Table} SET {U.State} = 1 WHERE {U.Id} = @u", ("u", first.Id));
        Assert.Equal(AccessService.BootstrapStatus.UserNotFound, await Access.BootstrapInitialCompanyAdministratorAsync(first.Login, company, Exec1));
        Assert.Equal((0L, 0L), (await Markers(company) + await Markers(pending), await Admins(company)));                   // a failed attempt consumed nothing
        Assert.Equal(0L, await Events(ApprovalAuditEvents.InitialBootstrapConsumed));
    }
}
