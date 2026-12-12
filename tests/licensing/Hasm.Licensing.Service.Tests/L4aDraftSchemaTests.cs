using System.Security.Cryptography;
using Hasm.Infrastructure.Licensing.State;
using Hasm.Licensing.Contracts;
using Npgsql;

namespace Hasm.Licensing.Service.Tests;

/// <summary>
/// Phase 4.2 L4a: the DRAFT system and company migrations (docs/drafts/*.sql.draft, NOT authorized) applied to a throwaway database of the disposable 5433 cluster only, to prove the SQL is valid and
/// that its guards and its chain match the pure model (Hasm.Infrastructure.Licensing.State). Nothing here touches a HASM migration loader, registry or real database.
/// This project references both code bases, so it also pins the app-side edition catalogue against the central one (they share no code by design).
/// </summary>
public class L4aDraftSchemaTests
{
    [Fact]
    public void App_side_edition_catalogue_equals_the_central_catalogue()
    {
        Assert.Equal(EditionCatalogue.Release1.Codes.OrderBy(x => x, StringComparer.Ordinal), AppEditionCatalogue.Release1.Codes.OrderBy(x => x, StringComparer.Ordinal));
        Assert.Equal(EditionCatalogue.Release1.ExpectedEdition(new TrustedBuildConfig("HASM", "standard")), AppEditionCatalogue.Release1.ExpectedEdition(new TrustedBuild("HASM", "standard", "standalone", 1, DateTimeOffset.UnixEpoch)));
        Assert.Null(AppEditionCatalogue.Release1.ExpectedEdition(new TrustedBuild("HASM", "enterprise", "standalone", 1, DateTimeOffset.UnixEpoch)));
    }

    private static string Draft(string name)
    {
        var root = AppContext.BaseDirectory;
        while (root is not null && !Directory.Exists(Path.Combine(root, "docs", "drafts"))) root = Path.GetDirectoryName(root);
        Assert.NotNull(root);
        return File.ReadAllText(Path.Combine(root!, "docs", "drafts", name));
    }

    private sealed class Db : IAsyncDisposable
    {
        public NpgsqlDataSource Source = null!;
        private string name = "", admin = "";
        public string Name => name;
        public string Admin => admin;

        public static async Task<Db> CreateAsync()
        {
            var reason = Gate.Evaluate();
            if (reason is not null) throw new InvalidOperationException("PostgreSQL gate closed: " + reason);
            var d = new Db { admin = Environment.GetEnvironmentVariable("HASM_TEST_PG_ADMIN_CONNECTION")! };
            d.name = "hasm_test_" + Convert.ToHexString(RandomNumberGenerator.GetBytes(10)).ToLowerInvariant();
            await using (var a = new NpgsqlConnection(d.admin)) { await a.OpenAsync(); await using var c = new NpgsqlCommand($"CREATE DATABASE {d.name}", a); await c.ExecuteNonQueryAsync(); }
            d.Source = NpgsqlDataSource.Create(new NpgsqlConnectionStringBuilder(d.admin) { Database = d.name, MaxPoolSize = 40 }.ConnectionString);
            await d.ExecAsync(Draft("0049_system_licence_state.sql.draft"));
            await d.ExecAsync(Draft("0076_company_trial_counter.sql.draft"));
            return d;
        }

        public async Task ExecAsync(string sql, params object[] args)
        {
            await using var c = Source.CreateCommand(sql);
            foreach (var a in args) c.Parameters.Add(new NpgsqlParameter { Value = a });
            await c.ExecuteNonQueryAsync();
        }

        public async Task<T> ScalarAsync<T>(string sql, params object[] args)
        {
            await using var c = Source.CreateCommand(sql);
            foreach (var a in args) c.Parameters.Add(new NpgsqlParameter { Value = a });
            return (T)(await c.ExecuteScalarAsync())!;
        }

        public async ValueTask DisposeAsync()
        {
            Source?.Dispose();
            NpgsqlConnection.ClearAllPools();
            if (name.StartsWith("hasm_test_", StringComparison.Ordinal))
            {
                await using var a = new NpgsqlConnection(admin); await a.OpenAsync();
                await using var c = new NpgsqlCommand($"DROP DATABASE IF EXISTS {name} WITH (FORCE)", a); await c.ExecuteNonQueryAsync();
            }
        }
    }

    private static async Task Refused(Func<Task> act) => Assert.Equal("23514", (await Assert.ThrowsAsync<PostgresException>(act)).SqlState);

    [PgFact]
    public async Task System_licence_state_and_trial_high_water_only_move_forward()
    {
        await using var db = await Db.CreateAsync();
        var t0 = new DateTime(2026, 12, 11, 12, 0, 0, DateTimeKind.Utc);
        await db.ExecAsync("INSERT INTO licence_state (singleton, high_water) VALUES (true, $1)", t0);
        await Refused(() => db.ExecAsync("UPDATE licence_state SET high_water = $1", t0.AddSeconds(-1)));
        await Refused(() => db.ExecAsync("UPDATE licence_state SET high_water = NULL"));
        await db.ExecAsync("INSERT INTO licence_state (singleton, high_water) VALUES (true, $1) ON CONFLICT (singleton) DO UPDATE SET high_water = GREATEST(licence_state.high_water, EXCLUDED.high_water)", t0.AddDays(-5));
        Assert.Equal(t0, await db.ScalarAsync<DateTime>("SELECT high_water FROM licence_state"));
        await Assert.ThrowsAsync<PostgresException>(() => db.ExecAsync("UPDATE licence_state SET entitlement_file = 'HLIC2.abc.k1:sig'"));                  // file without activation id: shape CHECK
        await Assert.ThrowsAsync<PostgresException>(() => db.ExecAsync("UPDATE licence_state SET entitlement_file = 'HLIC2.abc.k1:sig', activation_id = 'act-1111', highest_serial = 0"));
        await db.ExecAsync("UPDATE licence_state SET entitlement_file = 'HLIC2.abc.k1:sig', activation_id = 'act-11111111', highest_serial = 5");
        await Refused(() => db.ExecAsync("UPDATE licence_state SET highest_serial = 4, entitlement_file = 'HLIC2.old.k1:sig'"));
        await Refused(() => db.ExecAsync("UPDATE licence_state SET entitlement_file = 'HLIC2.other.k1:sig'"));                                               // same serial, other bytes
        await Refused(() => db.ExecAsync("UPDATE licence_state SET activation_id = 'act-22222222', highest_serial = 6, entitlement_file = 'HLIC2.x.k1:sig'"));
        await db.ExecAsync("UPDATE licence_state SET highest_serial = 6, entitlement_file = 'HLIC2.new.k1:sig'");
        // review L3: status token anti-rollback
        await Assert.ThrowsAsync<PostgresException>(() => db.ExecAsync("UPDATE licence_state SET status_token = 'HSTS2.a.k1:s'"));                                  // token without its issue time
        await db.ExecAsync("UPDATE licence_state SET status_token = 'HSTS2.b.k1:s', status_token_issued_at = $1", t0);
        await Refused(() => db.ExecAsync("UPDATE licence_state SET status_token = 'HSTS2.a.k1:s', status_token_issued_at = $1", t0.AddDays(-1)));  // older token (pre-suspension replay)
        await Refused(() => db.ExecAsync("UPDATE licence_state SET status_token = 'HSTS2.c.k1:s'"));                                             // same issue time, other bytes
        await Refused(() => db.ExecAsync("UPDATE licence_state SET status_token = NULL, status_token_issued_at = NULL"));                          // removal
        await db.ExecAsync("UPDATE licence_state SET status_token = 'HSTS2.d.k1:s', status_token_issued_at = $1", t0.AddDays(1));
        await Refused(() => db.ExecAsync("DELETE FROM licence_state"));
        await Refused(() => db.ExecAsync("TRUNCATE licence_state"));
        await Assert.ThrowsAsync<PostgresException>(() => db.ExecAsync("INSERT INTO licence_state (singleton) VALUES (false)"));

        var lin = Guid.NewGuid();
        const string up = "INSERT INTO trial_high_water (lineage_id, n) VALUES ($1, $2) ON CONFLICT (lineage_id) DO UPDATE SET n = GREATEST(trial_high_water.n, EXCLUDED.n)";
        await db.ExecAsync(up, lin, 40L); await db.ExecAsync(up, lin, 90L); await db.ExecAsync(up, lin, 10L);
        Assert.Equal(90L, await db.ScalarAsync<long>("SELECT n FROM trial_high_water WHERE lineage_id = $1", lin));
        await Refused(() => db.ExecAsync("UPDATE trial_high_water SET n = 1"));
        await Refused(() => db.ExecAsync("UPDATE trial_high_water SET lineage_id = $1", Guid.NewGuid()));
        await Refused(() => db.ExecAsync("DELETE FROM trial_high_water"));
        await Refused(() => db.ExecAsync("TRUNCATE trial_high_water"));
    }

    /// <summary>The posting-transaction statement sequence of the draft (comment at its end); returns the outcome like TrialCounterModel.Apply.</summary>
    /// <summary>Server-derived source id (the 0076 CHECK requires "lower-case GUID:occurrence"): a deterministic persisted id per test name, occurrence 1.</summary>
    private static string Src(string name) => TrialEventKeys.ForPostedDocument(TrialEventKind.JournalManual, new Guid(MD5.HashData(System.Text.Encoding.UTF8.GetBytes(name))), 1).SourceId;

    private static async Task<TrialCountOutcome> CountAsync(Db db, string kind, string name, long limit, long floor = 0, (string Kind, string Name)? corrects = null)
    {
        var source = Src(name);
        await using var conn = await db.Source.OpenConnectionAsync();
        await using var tx = await conn.BeginTransactionAsync();
        async Task<object?> S(string sql, params object[] a) { await using var c = new NpgsqlCommand(sql, conn, tx); foreach (var x in a) c.Parameters.Add(new NpgsqlParameter { Value = x }); return await c.ExecuteScalarAsync(); }
        await S("UPDATE trial_counter SET n = GREATEST(n, $1) WHERE singleton", floor);
        // (2a) D-577 Q-7: a linked correction is excluded only when its target is an already counted event; otherwise it counts like a new posting
        if (corrects is { } t && await S("SELECT 1 FROM trial_counted_event WHERE kind = $1 AND source_id = $2", t.Kind, Src(t.Name)) is not null) { await tx.CommitAsync(); return TrialCountOutcome.NotCounted; }
        if (await S("SELECT 1 FROM trial_counted_event WHERE kind = $1 AND source_id = $2", kind, source) is not null) { await tx.CommitAsync(); return TrialCountOutcome.AlreadyCounted; }
        await S("INSERT INTO trial_counted_event (seq, kind, source_id, counted_at, prev_hash, hash) VALUES (0, $1, $2, now(), ''::bytea, ''::bytea)", kind, source);
        if (await S("UPDATE trial_counter SET n = n + 1 WHERE singleton AND n < $1 RETURNING n", limit) is null) { await tx.RollbackAsync(); return TrialCountOutcome.LimitReached; }
        await tx.CommitAsync();
        return TrialCountOutcome.Counted;
    }

    private static async Task<(TrialCounterRow Row, List<TrialCountedEvent> Events)> ReadAsync(Db db)
    {
        await using var conn = await db.Source.OpenConnectionAsync();
        TrialCounterRow row;
        await using (var c = new NpgsqlCommand("SELECT lineage_id, n, events, head_hash FROM trial_counter", conn))
        await using (var r = await c.ExecuteReaderAsync()) { Assert.True(await r.ReadAsync()); row = new(r.GetGuid(0), r.GetInt64(1), r.GetInt64(2), (byte[])r[3]); }
        var ev = new List<TrialCountedEvent>();
        await using (var c = new NpgsqlCommand("SELECT seq, kind, source_id, counted_at, prev_hash, hash FROM trial_counted_event ORDER BY seq", conn))
        await using (var r = await c.ExecuteReaderAsync())
            while (await r.ReadAsync()) ev.Add(new(r.GetInt64(0), new(r.GetString(1), r.GetString(2)), new DateTimeOffset(r.GetDateTime(3), TimeSpan.Zero), (byte[])r[4], (byte[])r[5]));
        return (row, ev);
    }

    [PgFact]
    public async Task Company_counter_counts_exactly_one_hundred_idempotently_and_its_chain_verifies_with_the_pure_model()
    {
        await using var db = await Db.CreateAsync();
        var lin = Guid.NewGuid();
        await db.ExecAsync("INSERT INTO trial_counter (lineage_id) VALUES ($1)", lin);
        for (var i = 1; i <= 99; i++) Assert.Equal(TrialCountOutcome.Counted, await CountAsync(db, "journal_manual", "s-" + i, 100));
        Assert.Equal(TrialCountOutcome.AlreadyCounted, await CountAsync(db, "journal_manual", "s-5", 100));
        Assert.Equal(TrialCountOutcome.Counted, await CountAsync(db, "commercial_document", "doc-1", 100));
        Assert.Equal(TrialCountOutcome.AlreadyCounted, await CountAsync(db, "commercial_document", "doc-1", 100));
        Assert.Equal(TrialCountOutcome.LimitReached, await CountAsync(db, "journal_manual", "s-101", 100));
        Assert.Equal(TrialCountOutcome.NotCounted, await CountAsync(db, "journal_reversal", "r-5", 100, corrects: ("journal_manual", "s-5")));        // AT-L4A-Q7-01 on PostgreSQL
        Assert.Equal(TrialCountOutcome.LimitReached, await CountAsync(db, "journal_reversal", "r-x", 100, corrects: ("journal_manual", "never")));   // AT-L4A-Q7-03 on PostgreSQL
        var (row, ev) = await ReadAsync(db);
        Assert.Equal((100L, 100L, 100), (row.N, row.Events, ev.Count));
        Assert.True(TrialChain.Verify(row, ev));                                                       // SQL chain == C# chain, byte for byte
        Assert.Equal(TrialCountOutcome.Counted, await CountAsync(db, "journal_manual", "s-101", long.MaxValue));   // licensed: no limit, still counted
        await Refused(() => db.ExecAsync("UPDATE trial_counter SET n = n - 1"));
        await Refused(() => db.ExecAsync("UPDATE trial_counter SET lineage_id = $1", Guid.NewGuid()));
        await Refused(() => db.ExecAsync("UPDATE trial_counter SET events = events - 1"));
        await Refused(() => db.ExecAsync("UPDATE trial_counter SET head_hash = $1", new byte[32]));
        await Refused(() => db.ExecAsync("DELETE FROM trial_counter"));
        await Refused(() => db.ExecAsync("TRUNCATE trial_counter"));
        await Refused(() => db.ExecAsync("DELETE FROM trial_counted_event WHERE seq = 3"));
        await Refused(() => db.ExecAsync("UPDATE trial_counted_event SET source_id = 'x' WHERE seq = 3"));
        await Refused(() => db.ExecAsync("TRUNCATE trial_counted_event"));
        await Refused(() => db.ExecAsync("UPDATE trial_counter SET events = events + 1"));                  // deferred: counter claims an event that does not exist
        await Assert.ThrowsAsync<PostgresException>(() => db.ExecAsync("INSERT INTO trial_counted_event (seq, kind, source_id, counted_at, prev_hash, hash) VALUES (0, 'Bad', 'x', now(), ''::bytea, ''::bytea)"));
        await Assert.ThrowsAsync<PostgresException>(() => db.ExecAsync("INSERT INTO trial_counted_event (seq, kind, source_id, counted_at, prev_hash, hash) VALUES (0, 'ok', 'a|b', now(), ''::bytea, ''::bytea)"));
        // "ON CONFLICT DO NOTHING" is NOT safe with the BEFORE INSERT chain trigger: it advances the counter for a skipped row and the commit fails (documented in the draft)
        await Refused(() => db.ExecAsync("INSERT INTO trial_counted_event (seq, kind, source_id, counted_at, prev_hash, hash) VALUES (0, 'journal_manual', $1, now(), ''::bytea, ''::bytea) ON CONFLICT (kind, source_id) DO NOTHING", Src("s-1")));
        (row, ev) = await ReadAsync(db);
        Assert.True(TrialChain.Verify(row, ev));
        Assert.Equal(101, row.N);
        // an event row slipped in beyond the counter (chain trigger bypassed by the table owner) is refused at commit by the PK-only consistency check (revision 2)
        await db.ExecAsync("ALTER TABLE trial_counted_event DISABLE TRIGGER trial_counted_event_chain");
        await Refused(() => db.ExecAsync("INSERT INTO trial_counted_event (seq, kind, source_id, counted_at, prev_hash, hash) VALUES ($1, 'journal_manual', $2, now(), $3, $3)", row.Events + 5, Src("slipped"), new byte[32]));
        await db.ExecAsync("ALTER TABLE trial_counted_event ENABLE TRIGGER trial_counted_event_chain");
    }

    private static IEnumerable<string> Grants(string draft, string role) =>
        Draft(draft).Split('\n').Where(l => l.StartsWith("--G ", StringComparison.Ordinal)).Select(l => l[4..].Replace(":runtime", role, StringComparison.Ordinal));

    [PgFact]
    public async Task Grants_give_the_runtime_role_the_counting_path_and_nothing_that_can_bypass_a_guard()
    {
        await using var db = await Db.CreateAsync();
        var raw = Environment.GetEnvironmentVariable("HASM_TEST_PG_ROLE_ADMIN_CONNECTION") ?? throw new InvalidOperationException("HASM_TEST_PG_ROLE_ADMIN_CONNECTION is not set.");
        var rt = "l4a_rt_" + Guid.NewGuid().ToString("N")[..8]; var pw = Convert.ToHexString(RandomNumberGenerator.GetBytes(12));
        await using (var ra = new NpgsqlConnection(raw)) { await ra.OpenAsync(); await using var cr = new NpgsqlCommand($"CREATE ROLE {rt} LOGIN PASSWORD '{pw}'", ra); await cr.ExecuteNonQueryAsync(); }
        NpgsqlDataSource? rtDs = null;
        try
        {
            var lin = Guid.NewGuid();
            foreach (var g in Grants("0049_system_licence_state.sql.draft", rt).Concat(Grants("0076_company_trial_counter.sql.draft", rt))) await db.ExecAsync(g);
            Assert.Equal(11, Grants("0049_system_licence_state.sql.draft", rt).Count() + Grants("0076_company_trial_counter.sql.draft", rt).Count());
            rtDs = NpgsqlDataSource.Create(new NpgsqlConnectionStringBuilder(db.Admin) { Database = db.Name, Username = rt, Password = pw, MaxPoolSize = 5 }.ConnectionString);
            async Task Rt(string sql, params object[] a) { await using var c = rtDs.CreateCommand(sql); foreach (var x in a) c.Parameters.Add(new NpgsqlParameter { Value = x }); await c.ExecuteNonQueryAsync(); }
            async Task Denied(string sql, params object[] a) => Assert.Equal("42501", (await Assert.ThrowsAsync<PostgresException>(() => Rt(sql, a))).SqlState);
            // the runtime path works: provisioning, counting (chain trigger), floor raise, licence state and Trial high-water upserts
            await Rt("INSERT INTO trial_counter (lineage_id) VALUES ($1)", lin);
            await using (var conn = await rtDs.OpenConnectionAsync())
            await using (var tx = await conn.BeginTransactionAsync())
            {
                foreach (var (sql, arg) in new (string, object)[] { ("UPDATE trial_counter SET n = GREATEST(n, $1) WHERE singleton", 3L),
                    ("INSERT INTO trial_counted_event (seq, kind, source_id, counted_at, prev_hash, hash) VALUES (0, 'journal_manual', $1, now(), ''::bytea, ''::bytea)", Src("g-1")),
                    ("UPDATE trial_counter SET n = n + 1 WHERE singleton AND n < $1", 100L) })
                { await using var c = new NpgsqlCommand(sql, conn, tx); c.Parameters.Add(new NpgsqlParameter { Value = arg }); await c.ExecuteNonQueryAsync(); }
                await tx.CommitAsync();
            }
            Assert.Equal(4L, await db.ScalarAsync<long>("SELECT n FROM trial_counter"));
            await Rt("INSERT INTO licence_state (singleton, high_water) VALUES (true, $1) ON CONFLICT (singleton) DO UPDATE SET high_water = GREATEST(licence_state.high_water, EXCLUDED.high_water)", DateTime.UtcNow);
            await Rt("UPDATE licence_state SET entitlement_file = 'HLIC2.abc.k1:sig', activation_id = 'act-11111111', highest_serial = 2");
            await Rt("INSERT INTO trial_high_water (lineage_id, n) VALUES ($1, 4) ON CONFLICT (lineage_id) DO UPDATE SET n = GREATEST(trial_high_water.n, EXCLUDED.n)", lin);
            // nothing that could bypass a guard: no DELETE, TRUNCATE, trigger control, lineage or updated_at writes, event updates
            foreach (var t in new[] { "trial_counter", "trial_counted_event", "licence_state", "trial_high_water" })
            {
                await Denied($"DELETE FROM {t}");
                await Denied($"TRUNCATE {t}");
                await Denied($"ALTER TABLE {t} DISABLE TRIGGER ALL");
            }
            await Denied("UPDATE trial_counter SET lineage_id = $1", Guid.NewGuid());
            await Denied("UPDATE trial_counted_event SET source_id = 'x'");
            await Denied("UPDATE licence_state SET updated_at = now()");
            await Denied("UPDATE trial_high_water SET lineage_id = $1", Guid.NewGuid());
            // the runtime role owns nothing (owner/role split)
            Assert.Equal(0L, await db.ScalarAsync<long>("SELECT count(*) FROM pg_class c JOIN pg_roles r ON r.oid = c.relowner WHERE r.rolname = $1", rt));
            Assert.Equal(0L, await db.ScalarAsync<long>("SELECT count(*) FROM pg_proc p JOIN pg_roles r ON r.oid = p.proowner WHERE r.rolname = $1", rt));
        }
        finally
        {
            rtDs?.Dispose(); NpgsqlConnection.ClearAllPools();
            await db.ExecAsync($"REVOKE ALL ON ALL TABLES IN SCHEMA public FROM {rt}");
            await using var ra = new NpgsqlConnection(raw); await ra.OpenAsync();
            await using var dr = new NpgsqlCommand($"DROP ROLE {rt}", ra); await dr.ExecuteNonQueryAsync();
        }
    }

    [PgFact]
    public async Task Parallel_postings_and_a_restore_floor_never_exceed_or_lose_the_limit()
    {
        await using var db = await Db.CreateAsync();
        await db.ExecAsync("INSERT INTO trial_counter (lineage_id) VALUES ($1)", Guid.NewGuid());
        for (var i = 1; i <= 40; i++) await CountAsync(db, "journal_manual", "a-" + i, 100);
        Assert.Equal(TrialCountOutcome.Counted, await CountAsync(db, "journal_manual", "a-41", 100, floor: 90));   // a restored database continues from the floor
        Assert.Equal(91L, await db.ScalarAsync<long>("SELECT n FROM trial_counter"));
        var outcomes = await Task.WhenAll(Enumerable.Range(0, 60).Select(i => CountAsync(db, "journal_manual", "p-" + (i % 30), 100)));
        Assert.Equal(9, outcomes.Count(o => o == TrialCountOutcome.Counted));
        var (row, ev) = await ReadAsync(db);
        Assert.Equal((100L, 50L), (row.N, row.Events));
        Assert.True(TrialChain.Verify(row, ev));
        // review L1: with n above events (after a floor) only the "n never decreases" guard can refuse a lowering; the deferred n >= events check would accept it
        await Refused(() => db.ExecAsync("UPDATE trial_counter SET n = 60"));
        await Refused(() => db.ExecAsync("UPDATE trial_counter SET n = 50"));
        // a kind outside the closed catalogue (for example a commercial-chain root) is refused by the CHECK even with a well-formed source id
        await Refused(() => db.ExecAsync("INSERT INTO trial_counted_event (seq, kind, source_id, counted_at, prev_hash, hash) VALUES (0, 'commercial_chain', $1, now(), ''::bytea, ''::bytea)", Src("root-1")));
        // a client-chosen source id (not a server-derived "GUID:occurrence") is refused by the CHECK
        await Assert.ThrowsAsync<PostgresException>(() => db.ExecAsync("INSERT INTO trial_counted_event (seq, kind, source_id, counted_at, prev_hash, hash) VALUES (0, 'journal_manual', 'import-row-7', now(), ''::bytea, ''::bytea)"));
    }
}
