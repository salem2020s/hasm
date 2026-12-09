using Hasm.Infrastructure.Companies;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Inventory;
using Npgsql;
using Audit_ = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BusinessAudit;
using TG = Hasm.Infrastructure.CompanyDatabase.CompanySchema.TrackingGate;
using ACK = Hasm.Infrastructure.CompanyDatabase.CompanySchema.TrackingQuantityOnlyAck;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// The explicit, audited company acknowledgement that serial tracking is QUANTITY-ONLY and gives NO specific-identification costing (owner decision OQ-3 option (b), D-485 (2), D-488; company migration 0062), against real PostgreSQL
/// (disposable cluster only). The acknowledgement is recorded once, append-only, by the offline owner-connection service; it changes no cost, quantity or gate; activation requires it. Nothing here activates a real company.
/// </summary>
public class TrackingAcknowledgementTests : TrackingReconciliationTestBase
{
    /// <summary>Provisioning, migration or runtime-isolation suite: keeps the full product path (no template clone); see docs/CI-DESIGN-PG-TEMPLATE-DATABASE.md section 8.</summary>
    protected override bool UseTemplateDatabases => false;
    private TrackingActivationService Svc() => new(Options, new CompanyRegistry(Options.BuildSystemConnectionString(admin: true)), Audit, Clock);
    private Task<long> Events(short type) => Sql<long>($"SELECT count(*) FROM {Audit_.Table} WHERE {Audit_.EventType} = {type}");

    private async Task<(string? State, string? Message)> OwnerOn(CompanyRecord company, params string[] statements)
    {
        await using var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(company.PhysicalDatabaseName));
        await conn.OpenAsync();
        return await Run(conn, statements);
    }

    private static async Task<(string? State, string? Message)> Run(NpgsqlConnection conn, params string[] statements)
    {
        await using var tx = await conn.BeginTransactionAsync();
        try { foreach (var s in statements) { await using var cmd = new NpgsqlCommand(s, conn, tx); await cmd.ExecuteNonQueryAsync(); } await tx.CommitAsync(); return (null, null); }
        catch (PostgresException ex) { return (ex.SqlState, ex.MessageText); }
    }

    [PostgresFact]
    public async Task A_fresh_company_has_no_acknowledgement_and_nothing_seeds_one()
    {
        await PrepareAdjustments();
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {ACK.Table}"));
        Assert.Null(await Svc().GetAcknowledgementAsync(Company.Id));
        Assert.Equal(0L, await Events(TrackingAuditEvents.QuantityOnlyAcknowledged));
    }

    [PostgresFact]
    public async Task Acknowledging_records_who_why_and_when_audits_once_changes_no_cost_or_gate_and_is_idempotent()
    {
        await PrepareAdjustments();
        var svc = Svc();
        var costBefore = await Sql<string>($"SELECT COALESCE(md5(string_agg(r::text, ',' ORDER BY r::text)), '-') FROM {CompanySchema.CostPosition.Table} r");
        var before = DateTimeOffset.UtcNow.AddSeconds(-5);
        Assert.Equal(TrackingAcknowledgementOutcome.Recorded, await svc.AcknowledgeQuantityOnlyAsync(Company.Id, "  Ahmed Owner  ", "  serial goods are costed by the item group method  "));
        var ack = (await svc.GetAcknowledgementAsync(Company.Id))!;
        Assert.Equal(("Ahmed Owner", "serial goods are costed by the item group method"), (ack.AcknowledgedBy, ack.Reason));       // trimmed
        Assert.InRange(ack.AcknowledgedAtUtc, before, DateTimeOffset.UtcNow.AddSeconds(5));
        Assert.Equal(1L, await Events(TrackingAuditEvents.QuantityOnlyAcknowledged));
        var detail = await Sql<string>($"SELECT {Audit_.Detail} FROM {Audit_.Table} WHERE {Audit_.EventType} = {TrackingAuditEvents.QuantityOnlyAcknowledged}");
        Assert.Contains("by=Ahmed Owner", detail); Assert.Contains("reason=serial goods", detail);
        Assert.False(await Sql<bool>($"SELECT {TG.Active} FROM {TG.Table} WHERE {TG.Id} = 1"));                                    // acknowledging never activates
        Assert.Equal(costBefore, await Sql<string>($"SELECT COALESCE(md5(string_agg(r::text, ',' ORDER BY r::text)), '-') FROM {CompanySchema.CostPosition.Table} r"));

        Assert.Equal(TrackingAcknowledgementOutcome.AlreadyAcknowledged, await svc.AcknowledgeQuantityOnlyAsync(Company.Id, "Someone Else", "again"));   // idempotent
        Assert.Equal(ack, await svc.GetAcknowledgementAsync(Company.Id));                                                          // the first record stands
        Assert.Equal(1L, await Events(TrackingAuditEvents.QuantityOnlyAcknowledged));                                              // nothing new audited
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {ACK.Table}"));
        Assert.Equal(TrackingAcknowledgementOutcome.CompanyUnavailable, await svc.AcknowledgeQuantityOnlyAsync(Guid.NewGuid(), "x", "y"));
        await Assert.ThrowsAsync<ArgumentException>(() => svc.AcknowledgeQuantityOnlyAsync(Company.Id, " ", "reason"));
        await Assert.ThrowsAsync<ArgumentException>(() => svc.AcknowledgeQuantityOnlyAsync(Company.Id, "who", ""));
        await Assert.ThrowsAsync<ArgumentException>(() => svc.AcknowledgeQuantityOnlyAsync(Company.Id, new string('a', 201), "r"));
        await Assert.ThrowsAsync<ArgumentException>(() => svc.AcknowledgeQuantityOnlyAsync(Company.Id, "who", new string('r', 501)));
    }

    [PostgresFact]
    public async Task The_guard_refuses_every_writer_including_the_owner_any_change_forged_time_second_row_and_malformed_values()
    {
        await PrepareAdjustments();
        Assert.Null((await OwnerOn(Company, $"INSERT INTO {ACK.Table} ({ACK.Kind}, {ACK.AcknowledgedBy}, {ACK.Reason}, {ACK.AcknowledgedAtUtc}) VALUES (1, 'A', 'r', TIMESTAMPTZ '1999-01-01 00:00:00+00')")).State);
        var at = await Sql<DateTime>($"SELECT {ACK.AcknowledgedAtUtc} FROM {ACK.Table}");
        Assert.True(at > new DateTime(2020, 1, 1), "the guard assigns the time and overwrites a forged one");
        Assert.Equal("23505", (await OwnerOn(Company, $"INSERT INTO {ACK.Table} ({ACK.Kind}, {ACK.AcknowledgedBy}, {ACK.Reason}, {ACK.AcknowledgedAtUtc}) VALUES (1, 'B', 'r', now())")).State);   // one row only
        Assert.Equal("23514", (await OwnerOn(Company, $"INSERT INTO {ACK.Table} ({ACK.Kind}, {ACK.AcknowledgedBy}, {ACK.Reason}, {ACK.AcknowledgedAtUtc}) VALUES (2, 'B', 'r', now())")).State);   // no other kind
        Assert.Equal("P0001", (await OwnerOn(Company, $"UPDATE {ACK.Table} SET {ACK.Reason} = 'changed'")).State);
        Assert.Equal("P0001", (await OwnerOn(Company, $"UPDATE {ACK.Table} SET {ACK.AcknowledgedAtUtc} = now()")).State);
        Assert.Equal("P0001", (await OwnerOn(Company, $"DELETE FROM {ACK.Table}")).State);
        Assert.Equal("P0001", (await OwnerOn(Company, $"TRUNCATE {ACK.Table}")).State);
        Assert.Equal(("A", "r"), (await Sql<string>($"SELECT {ACK.AcknowledgedBy} FROM {ACK.Table}"), await Sql<string>($"SELECT {ACK.Reason} FROM {ACK.Table}")));
        Assert.Equal(at, await Sql<DateTime>($"SELECT {ACK.AcknowledgedAtUtc} FROM {ACK.Table}"));
    }

    [PostgresFact]
    public async Task The_table_refuses_blank_untrimmed_and_overlong_values_for_an_empty_register()
    {
        await PrepareAdjustments();
        string Ins(string by, string reason) => $"INSERT INTO {ACK.Table} ({ACK.Kind}, {ACK.AcknowledgedBy}, {ACK.Reason}, {ACK.AcknowledgedAtUtc}) VALUES (1, '{by}', '{reason}', now())";
        Assert.Equal("23514", (await OwnerOn(Company, Ins("", "r"))).State);
        Assert.Equal("23514", (await OwnerOn(Company, Ins("A", ""))).State);
        Assert.Equal("23514", (await OwnerOn(Company, Ins(" A", "r"))).State);
        Assert.Equal("23514", (await OwnerOn(Company, Ins("A", "r "))).State);
        Assert.Equal("22001", (await OwnerOn(Company, Ins(new string('a', 201), "r"))).State);
        Assert.Equal("22001", (await OwnerOn(Company, Ins("A", new string('r', 501)))).State);
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {ACK.Table}"));
    }

    [PostgresFact]
    public async Task Two_concurrent_acknowledgements_record_exactly_one_row_and_one_audit_event()
    {
        await PrepareAdjustments();
        var results = await Task.WhenAll(Enumerable.Range(0, 6).Select(i => Svc().AcknowledgeQuantityOnlyAsync(Company.Id, "P" + i, "race")));
        Assert.Equal(1, results.Count(r => r == TrackingAcknowledgementOutcome.Recorded));
        Assert.Equal(5, results.Count(r => r == TrackingAcknowledgementOutcome.AlreadyAcknowledged));
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {ACK.Table}"));
        Assert.Equal(1L, await Events(TrackingAuditEvents.QuantityOnlyAcknowledged));
    }

    [PostgresFact]
    public async Task The_acknowledgement_is_per_company_another_company_stays_refused()
    {
        await PrepareAdjustments();
        var other = await Registry.RegisterPendingAsync();
        await new CompanyProvisioner(Options, Registry).ProvisionAsync(other.Id);
        var svc = Svc();
        Assert.Equal(TrackingAcknowledgementOutcome.Recorded, await svc.AcknowledgeQuantityOnlyAsync(Company.Id, "Owner", "reason"));
        Assert.NotNull(await svc.GetAcknowledgementAsync(Company.Id));
        Assert.Null(await svc.GetAcknowledgementAsync(other.Id));
        var refused = await svc.ActivateAsync(other.Id, "go live");
        Assert.Equal(TrackingActivationOutcome.RefusedNotAcknowledged, refused.Outcome);
        await using var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(other.PhysicalDatabaseName));
        await conn.OpenAsync();
        await using var count = new NpgsqlCommand($"SELECT count(*) FROM {ACK.Table}", conn);
        Assert.Equal(0L, (long)(await count.ExecuteScalarAsync())!);
    }

    [Fact]
    public void The_audit_code_is_unique_across_every_audit_event_registry_and_the_refusal_code_is_the_stable_successor()
    {
        var codes = typeof(TrackingActivationService).Assembly.GetTypes().Where(t => t.IsAbstract && t.IsSealed && t.IsPublic && t.Name.EndsWith("AuditEvents", StringComparison.Ordinal))
            .SelectMany(t => t.GetFields().Where(f => f.IsLiteral && f.FieldType == typeof(short)).Select(f => (Name: t.Name + "." + f.Name, Value: (short)f.GetRawConstantValue()!))).ToList();
        Assert.Contains(codes, c => c.Name == "TrackingAuditEvents.QuantityOnlyAcknowledged");
        Assert.Single(codes.Where(c => c.Value == TrackingAuditEvents.QuantityOnlyAcknowledged));
        Assert.Equal(1200, TrackingAuditEvents.QuantityOnlyAcknowledged);
        Assert.Equal("tracking_activation_awaits_quantity_only_acknowledgement", TrackingActivationCodes.QuantityOnlyNotAcknowledged);
    }
}

/// <summary>The acknowledgement as the REAL per-company runtime role (role-capable disposable cluster only): the role holds NO privilege on the register, so it can neither read nor forge, change or remove it, and cannot switch the gate.</summary>
public class TrackingAcknowledgementRuntimeRoleTests : TrackingReconciliationTestBase
{
    protected override bool RolesRequired => true;

    private async Task<(NpgsqlConnectionStringBuilder Cs, string Role)> GrantAndConnect()
    {
        await new CompanyRuntimeProvisioner(Configured(useRoleAdmin: true), Registry).GrantAsync(Company.Id);
        var db = Company.PhysicalDatabaseName;
        var credential = (await new FileCompanyCredentialStore(CredentialDirectory).GetAsync(Company.Id))!;
        var cs = new NpgsqlConnectionStringBuilder(Configured().BuildCompanyRuntimeConnectionString(db, credential.Username, credential.Password)) { Pooling = false };
        return (cs, CompanyRuntimeRole.NameFor(db));
    }

    private static async Task<string?> State(NpgsqlConnection conn, string sql)
    {
        try { await using var cmd = new NpgsqlCommand(sql, conn); await cmd.ExecuteNonQueryAsync(); return null; }
        catch (PostgresException ex) { return ex.SqlState; }
    }

    [PostgresRoleFact]
    public async Task The_runtime_role_holds_no_privilege_on_the_register_cannot_forge_it_and_cannot_switch_the_gate_so_activation_stays_refused()
    {
        await PrepareAdjustments();
        var (cs, role) = await GrantAndConnect();
        await using var rt = new NpgsqlConnection(cs.ConnectionString);
        await rt.OpenAsync();
        Assert.Empty(await CompanyRuntimePrivileges.FindViolationsAsync(rt, role));
        Assert.True(await CompanyRuntimePrivileges.HasRequiredAccessAsync(rt, role));
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM aclexplode((SELECT COALESCE(relacl, '{{}}'::aclitem[]) FROM pg_class WHERE oid = '{ACK.Table}'::regclass)) a WHERE a.grantee = (SELECT oid FROM pg_roles WHERE rolname = '{role}') OR a.grantee = 0"));
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM pg_attribute WHERE attrelid = '{ACK.Table}'::regclass AND attnum > 0 AND NOT attisdropped AND (has_column_privilege('{role}', attrelid, attnum, 'SELECT') OR has_column_privilege('{role}', attrelid, attnum, 'INSERT') OR has_column_privilege('{role}', attrelid, attnum, 'UPDATE'))"));
        var insert = $"INSERT INTO {ACK.Table} ({ACK.Kind}, {ACK.AcknowledgedBy}, {ACK.Reason}, {ACK.AcknowledgedAtUtc}) VALUES (1, 'forged', 'forged', now())";
        Assert.Equal("42501", await State(rt, insert));
        Assert.Equal("42501", await State(rt, $"INSERT INTO {ACK.Table} ({ACK.Kind}, {ACK.AcknowledgedBy}, {ACK.Reason}, {ACK.AcknowledgedAtUtc}) OVERRIDING SYSTEM VALUE VALUES (1, 'forged', 'forged', now())"));
        Assert.Equal("42501", await State(rt, $"SELECT * FROM {ACK.Table}"));
        Assert.Equal("42501", await State(rt, $"UPDATE {ACK.Table} SET {ACK.Reason} = 'x'"));
        Assert.Equal("42501", await State(rt, $"DELETE FROM {ACK.Table}"));
        Assert.Equal("42501", await State(rt, $"TRUNCATE {ACK.Table}"));
        Assert.Equal("42501", await State(rt, $"ALTER TABLE {ACK.Table} DISABLE TRIGGER {ACK.TrRow}"));
        Assert.Equal("42501", await State(rt, $"ALTER TABLE {ACK.Table} DISABLE TRIGGER USER"));
        Assert.Equal("42501", await State(rt, $"DROP TRIGGER {ACK.TrRow} ON {ACK.Table}"));
        Assert.Equal("42501", await State(rt, $"DROP TABLE {ACK.Table}"));
        Assert.Equal("42501", await State(rt, $"CREATE OR REPLACE FUNCTION {ACK.FnGuard}() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RETURN NEW; END; $$"));
        Assert.Equal("42501", await State(rt, "SET session_replication_role = replica"));
        Assert.Equal("42501", await State(rt, $"SELECT {TG.FnSet}(true)"));                                // the gate writer is granted to no runtime role
        Assert.Equal("42501", await State(rt, $"UPDATE {TG.Table} SET {TG.Active} = true"));
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {ACK.Table}"));
        Assert.False(await Sql<bool>($"SELECT {TG.Active} FROM {TG.Table} WHERE {TG.Id} = 1"));
        var refused = await new TrackingActivationService(Options, new CompanyRegistry(Options.BuildSystemConnectionString(admin: true)), Audit, Clock).ActivateAsync(Company.Id, "go live");
        Assert.Equal(TrackingActivationOutcome.RefusedNotAcknowledged, refused.Outcome);                  // still refused: nothing forged an acknowledgement
    }
}
