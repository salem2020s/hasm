using Hasm.Licensing.Contracts;
using Hasm.Licensing.Service.Core;
using Npgsql;

namespace Hasm.Licensing.Service.Tests;

public class SchemaAndAuditTests
{
    [PgFact]
    public async Task Database_constraints_back_every_invariant_even_against_direct_writes()
    {
        await using var h = await Harness.CreateAsync(); using var i1 = new TestInstallation();
        var (lic, codeId, code) = await h.NewLicenceWithCodeAsync(Harness.Perpetual(max: 1), useLimit: 3);
        await h.Activation.ActivateAsync(await h.SignedActivationAsync(i1, code), RequestSource.Local);
        // slot counter above the limit
        var e1 = await Assert.ThrowsAsync<PostgresException>(() => h.ExecAsync("UPDATE licence SET active_count = 2 WHERE id = $1", lic));
        Assert.Equal("23514", e1.SqlState);
        // code used beyond its limit
        var e2 = await Assert.ThrowsAsync<PostgresException>(() => h.ExecAsync("UPDATE activation_code SET use_count = 4 WHERE id = $1", codeId));
        Assert.Equal("23514", e2.SqlState);
        // a second ACTIVE activation of the same key in the same licence
        var e3 = await Assert.ThrowsAsync<PostgresException>(() => h.ExecAsync(
            "INSERT INTO activation (id, licence_id, code_id, installation_id, key_thumbprint, public_key_spki, key_protection, deployment, build_version, first_seen, last_seen, state_changed_at) SELECT gen_random_uuid(), licence_id, code_id, installation_id, key_thumbprint, public_key_spki, key_protection, deployment, build_version, first_seen, last_seen, state_changed_at FROM activation"));
        Assert.Equal("23505", e3.SqlState);
        // duplicate code hash
        var e4 = await Assert.ThrowsAsync<PostgresException>(() => h.ExecAsync("INSERT INTO activation_code (id, licence_id, code_hash, created_at) SELECT gen_random_uuid(), licence_id, code_hash, created_at FROM activation_code"));
        Assert.Equal("23505", e4.SqlState);
        // inconsistent licence model fields
        var e5 = await Assert.ThrowsAsync<PostgresException>(() => h.ExecAsync("UPDATE licence SET paid_through = now() WHERE id = $1", lic));
        Assert.Equal("23514", e5.SqlState);
        // a transfer case cannot be approved by its opener
        var tc = await h.Admin.OpenTransferCaseAsync(lic, "p1");
        var e6 = await Assert.ThrowsAsync<PostgresException>(() => h.ExecAsync("UPDATE transfer_case SET state = 'approved', approved_by = 'p1' WHERE id = $1", tc));
        Assert.Equal("23514", e6.SqlState);
        await ActivationTests.AssertInvariants(h);
    }

    [PgFact]
    public async Task Audit_is_append_only_hash_chained_and_tamper_evident()
    {
        await using var h = await Harness.CreateAsync(); using var i1 = new TestInstallation();
        var (_, _, code) = await h.NewLicenceWithCodeAsync();
        await h.Activation.ActivateAsync(await h.SignedActivationAsync(i1, code), RequestSource.Local);
        var n = await h.ScalarAsync<long>("SELECT count(*) FROM audit_log");
        Assert.True(n >= 4);   // key rotate, licence create, code issue, activation create
        Assert.Null(await Audit.FirstBrokenLinkAsync(h.Db));
        Assert.Equal(1L, await h.ScalarAsync<long>("SELECT min(chain_no) FROM audit_log"));
        Assert.Equal(n, await h.ScalarAsync<long>("SELECT max(chain_no) FROM audit_log"));
        // append-only
        Assert.Contains("append-only", (await Assert.ThrowsAsync<PostgresException>(() => h.ExecAsync("UPDATE audit_log SET actor = 'x'"))).MessageText);
        Assert.Contains("append-only", (await Assert.ThrowsAsync<PostgresException>(() => h.ExecAsync("DELETE FROM audit_log"))).MessageText);
        Assert.Contains("append-only", (await Assert.ThrowsAsync<PostgresException>(() => h.ExecAsync("TRUNCATE audit_log"))).MessageText);
        Assert.Contains("append-only", (await Assert.ThrowsAsync<PostgresException>(() => h.ExecAsync("UPDATE entitlement_issue SET key_id = 'x'"))).MessageText);
        // an owner who disables the guard and edits a row is DETECTED at that row; deleting a middle row breaks the next link
        await h.ExecAsync("ALTER TABLE audit_log DISABLE TRIGGER audit_log_no_update_delete");
        await h.ExecAsync("UPDATE audit_log SET actor = 'mallory' WHERE chain_no = 2");
        Assert.Equal(2L, await Audit.FirstBrokenLinkAsync(h.Db));
        await h.ExecAsync("UPDATE audit_log SET actor = (SELECT actor FROM audit_log WHERE chain_no = 1) WHERE chain_no = 2");   // restore not possible: original actor was different
        await h.ExecAsync("DELETE FROM audit_log WHERE chain_no = 3");
        Assert.NotNull(await Audit.FirstBrokenLinkAsync(h.Db));
    }

    [PgFact]
    public async Task Audit_chain_stays_contiguous_under_concurrent_writers()
    {
        await using var h = await Harness.CreateAsync();
        var terms = Harness.Perpetual();
        await Task.WhenAll(Enumerable.Range(0, 25).Select(_ => Task.Run(() => h.Admin.CreateLicenceAsync(terms with { CustomerId = Guid.NewGuid() }, "tester"))));
        Assert.Equal(26L, await h.ScalarAsync<long>("SELECT count(*) FROM audit_log"));   // 25 + key rotation
        Assert.Null(await Audit.FirstBrokenLinkAsync(h.Db));
    }

    [PgFact]
    public async Task Schema_contains_no_customer_business_data_columns()
    {
        await using var h = await Harness.CreateAsync();
        var allowed = new HashSet<string>
        {
            "id","customer_id","product","model","deployment","status","max_activations","active_count","edition","features","max_companies","seat_mode","seats","client_activation","permanent_major","updates_until","support_until","paid_through",
            "expiry_grace_days","verify_interval_days","offline_grace_days","renewal_notice_days","version","created_at","licence_id","code_hash","state","use_limit","use_count","invalidated_at","replaced_by","code_id","installation_id","key_thumbprint",
            "public_key_spki","key_protection","serial_counter","build_version","first_seen","last_seen","state_changed_at","nonce","expires_at","consumed_at","request_id","request_hash","response","activation_id","serial","key_id","issued_at","payload_sha256",
            "opened_by","approved_by","resolved_at","kind","at","chain_no","actor","action","target","details","prev_hash","hash","number","name","sha256","applied_at",
        };
        var cols = new List<string>();
        await using (var c = await h.Db.OpenConnectionAsync())
        await using (var cmd = new NpgsqlCommand("SELECT table_name || '.' || column_name FROM information_schema.columns WHERE table_schema = 'public'", c))
        await using (var r = await cmd.ExecuteReaderAsync())
            while (await r.ReadAsync()) cols.Add(r.GetString(0));
        var unknown = cols.Where(x => !allowed.Contains(x[(x.IndexOf('.') + 1)..])).ToList();
        Assert.Empty(unknown);
        var forbidden = new[] { "email", "mail", "phone", "company_name", "user_name", "username", "invoice", "journal", "account", "ledger", "hostname", "host_name", "ip_address", "address", "balance", "amount", "customer_name", "display_name", "password" };
        Assert.DoesNotContain(cols, x => forbidden.Any(f => x.Contains(f, StringComparison.OrdinalIgnoreCase)));
        // and no table beyond the licensing set
        var tables = new List<string>();
        await using (var c = await h.Db.OpenConnectionAsync())
        await using (var cmd = new NpgsqlCommand("SELECT table_name FROM information_schema.tables WHERE table_schema = 'public' AND table_type = 'BASE TABLE' ORDER BY 1", c))
        await using (var r = await cmd.ExecuteReaderAsync())
            while (await r.ReadAsync()) tables.Add(r.GetString(0));
        Assert.Equal(["abuse_signal", "activation", "activation_code", "audit_log", "challenge", "entitlement_issue", "licence", "request_log", "schema_migration", "signing_key", "transfer_case"], tables);
    }

    [PgFact]
    public async Task Schema_loader_is_idempotent_and_detects_a_changed_applied_migration()
    {
        await using var h = await Harness.CreateAsync();
        await ServiceSchema.ApplyAsync(h.Db);   // second apply is a no-op
        Assert.Equal(1L, await h.ScalarAsync<long>("SELECT count(*) FROM schema_migration"));
        await h.ExecAsync("UPDATE schema_migration SET sha256 = '\\x00'::bytea WHERE number = 1");
        await Assert.ThrowsAsync<InvalidOperationException>(() => ServiceSchema.ApplyAsync(h.Db));
    }

    [PgFact]
    public async Task Runtime_grants_exclude_delete_and_audit_update()
    {
        await using var h = await Harness.CreateAsync();
        var role = "svc_rt_" + Guid.NewGuid().ToString("N")[..8];
        var roleAdmin = Environment.GetEnvironmentVariable("HASM_TEST_PG_ROLE_ADMIN_CONNECTION") ?? throw new InvalidOperationException("HASM_TEST_PG_ROLE_ADMIN_CONNECTION is not set.");
        await using (var ra = new NpgsqlConnection(roleAdmin)) { await ra.OpenAsync(); await using var cr = new NpgsqlCommand($"CREATE ROLE {role} NOLOGIN", ra); await cr.ExecuteNonQueryAsync(); }
        try
        {
            await ServiceSchema.GrantRuntimeAsync(h.Db, role);
            Assert.True(await h.ScalarAsync<bool>($"SELECT has_table_privilege('{role}', 'audit_log', 'INSERT')"));
            Assert.False(await h.ScalarAsync<bool>($"SELECT has_table_privilege('{role}', 'audit_log', 'UPDATE')"));
            Assert.False(await h.ScalarAsync<bool>($"SELECT has_table_privilege('{role}', 'audit_log', 'DELETE')"));
            Assert.False(await h.ScalarAsync<bool>($"SELECT has_table_privilege('{role}', 'entitlement_issue', 'UPDATE')"));
            Assert.False(await h.ScalarAsync<bool>($"SELECT has_table_privilege('{role}', 'licence', 'DELETE')"));
            Assert.True(await h.ScalarAsync<bool>($"SELECT has_table_privilege('{role}', 'licence', 'UPDATE')"));
        }
        finally
        {
            await h.ExecAsync($"REVOKE ALL ON ALL TABLES IN SCHEMA public FROM {role}"); await h.ExecAsync($"REVOKE ALL ON ALL SEQUENCES IN SCHEMA public FROM {role}");
            await using var ra = new NpgsqlConnection(roleAdmin); await ra.OpenAsync(); await using var dr = new NpgsqlCommand($"DROP ROLE {role}", ra); await dr.ExecuteNonQueryAsync();
        }
    }
}
