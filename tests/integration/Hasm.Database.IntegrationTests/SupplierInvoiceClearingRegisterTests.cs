using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Purchasing;
using Hasm.Infrastructure.SystemDatabase;
using Npgsql;
using SIC = Hasm.Infrastructure.CompanyDatabase.CompanySchema.SupplierInvoiceClearing;
using CD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument;
using JE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;
using DL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.DocumentLink;

namespace Hasm.Database.IntegrationTests;

public class SupplierInvoiceClearingRegisterTests : PurchaseSkeletonBase
{
    protected override bool RolesRequired => true;

    private static readonly string[] Functions = [SIC.FnHash, SIC.FnShare, SIC.FnGuard, SIC.FnAppendOnly, SIC.FnCheckRowData, SIC.FnCheckJournal, SIC.FnCheck, SIC.FnCheckRow, SIC.FnCheckDocument, SIC.FnCheckLink, SIC.FnJournalGuard, SIC.FnReturnLinkGuard];
    private static readonly string[] Triggers = [SIC.TrGuard, SIC.TrNoChange, SIC.TrNoTruncate, SIC.TrDeferredRow, SIC.TrDeferredDocument, SIC.TrDeferredLink, SIC.TrJournal, SIC.TrReturnLink];
    private static readonly string[] DeferredTriggers = [SIC.TrDeferredRow, SIC.TrDeferredDocument, SIC.TrDeferredLink];
    private static string F(decimal v) => v.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static string CandidateSql()
    {
        var embedded = MigrationScript.LoadEmbeddedCompany().SingleOrDefault(m => m.Version == 76);   // after authorization the real migration, never the docs file
        if (embedded is not null) return embedded.Sql;
        var env = Environment.GetEnvironmentVariable("HASM_S6_CANDIDATE_SQL");
        if (!string.IsNullOrWhiteSpace(env)) return File.ReadAllText(env);
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var p = Path.Combine(dir.FullName, "docs", "strategy", "mig", "final", "s6", "0076_company_supplier_invoice_clearing_register.sql.candidate");
            if (File.Exists(p)) return File.ReadAllText(p);
        }
        throw new FileNotFoundException("the candidate SQL was not found (set HASM_S6_CANDIDATE_SQL)");
    }

    /// <summary>The DO block of R6-3 alone (used when the migration was already applied by the loader and the table exists).</summary>
    private static string DoBlock(string sql) { var from = sql.IndexOf("DO $$", StringComparison.Ordinal); return sql[from..(sql.IndexOf("END $$;", from, StringComparison.Ordinal) + "END $$;".Length)]; }

    private async Task<bool> TableExists() => await Sql<long>($"SELECT count(*) FROM pg_class WHERE relname = '{SIC.Table}' AND relkind = 'r'") == 1;

    /// <summary>The message of the PostgreSQL refusal of the statements run in ONE transaction at the given isolation level as the owner (null = committed).</summary>
    private async Task<string?> TxMessage(string[] statements, System.Data.IsolationLevel level = System.Data.IsolationLevel.ReadCommitted)
    {
        await using var conn = new NpgsqlConnection(Options.BuildCompanyAdminConnectionString(Company.PhysicalDatabaseName));
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync(level);
        try
        {
            foreach (var s in statements) { await using var cmd = new NpgsqlCommand(s, conn, tx); await cmd.ExecuteNonQueryAsync(); }
            await tx.CommitAsync();
            return null;
        }
        catch (PostgresException ex) { return ex.MessageText; }
    }

    /// <summary>Applies the candidate exactly like the migration runner (one transaction) unless the loader already created the table (after authorization).</summary>
    private async Task Apply()
    {
        if (await TableExists()) return;
        var failure = await TxMessage([CandidateSql()]);
        Assert.Null(failure);
    }

    private async Task StartRegister() { await PrepareSkeleton(); await Apply(); }

    private static readonly string Columns = string.Join(", ", SIC.ClearingDocumentId, SIC.Kind, SIC.ClearingLineNo, SIC.ReceiptDocumentId, SIC.ReceiptLineNo, SIC.Quantity, SIC.GrniDebit, SIC.TaxDebit, SIC.TaxId, SIC.IsFinalResidual, SIC.MinorUnits, SIC.JournalEntryId, SIC.GrniAccountId, SIC.TxId, SIC.ContentHash);

    /// <summary>An INSERT of a row whose referenced documents do not exist: every refusal tested with it is raised by the BEFORE INSERT guard, which runs before the foreign keys and the CHECK constraint.</summary>
    private static string BareInsert(int kind, string txExpr = "txid_current()") =>
        $"INSERT INTO {SIC.Table} ({Columns}) VALUES ('{Guid.NewGuid()}', {kind}, 1, '{Guid.NewGuid()}', 1, 1, 1, 0, NULL, true, 3, '{Guid.NewGuid()}', '{Guid.NewGuid()}', {txExpr}, '{new string('0', 64)}')";

    // ---------------------------------------------------------------- structure (C34 pass half, catalog facts)

    [PostgresFact]
    public async Task S6_01_candidate_applies_on_an_empty_company_and_creates_exactly_the_planned_objects()
    {
        await StartRegister();
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM pg_class WHERE relname = '{SIC.Table}' AND relkind = 'r'"));
        Assert.Equal(Functions.Length, (int)await Sql<long>($"SELECT count(*) FROM pg_proc WHERE proname IN ({string.Join(", ", Functions.Select(f => $"'{f}'"))})"));
        Assert.Equal(Triggers.Length, (int)await Sql<long>($"SELECT count(*) FROM pg_trigger WHERE NOT tgisinternal AND tgname IN ({string.Join(", ", Triggers.Select(t => $"'{t}'"))})"));
        Assert.Equal(DeferredTriggers.Length, (int)await Sql<long>($"SELECT count(*) FROM pg_trigger WHERE NOT tgisinternal AND tgdeferrable AND tginitdeferred AND tgname IN ({string.Join(", ", DeferredTriggers.Select(t => $"'{t}'"))})"));
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {SIC.Table}"));   // nothing is seeded
    }

    [PostgresFact]
    public async Task S6_02_no_function_is_security_definer_and_none_sets_a_search_path()
    {
        await StartRegister();
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM pg_proc WHERE proname IN ({string.Join(", ", Functions.Select(f => $"'{f}'"))}) AND (prosecdef OR proconfig IS NOT NULL)"));
    }

    [PostgresFact]
    public async Task S6_03_the_three_existing_tables_gain_only_the_planned_triggers()
    {
        await StartRegister();
        // commercial document: 1 (deferred), document link: 2 (deferred kind 2 check, immediate kind 3 gate), journal entry: 1 (immediate); the register itself: 4 (guard, no change, no truncate, deferred row)
        long On(string table) => Sql<long>($"SELECT count(*) FROM pg_trigger t JOIN pg_class c ON c.oid = t.tgrelid WHERE NOT t.tgisinternal AND c.relname = '{table}' AND t.tgname IN ({string.Join(", ", Triggers.Select(x => $"'{x}'"))})").GetAwaiter().GetResult();
        Assert.Equal(1L, On(CD.Table));
        Assert.Equal(2L, On(DL.Table));
        Assert.Equal(1L, On(JE.Table));
        Assert.Equal(4L, On(SIC.Table));
    }

    // ---------------------------------------------------------------- C31, isolation, tx id, missing invoice, append-only (refused before any lookup)

    [PostgresFact]
    public async Task S6_C31_kind_two_is_refused_return_kind_not_enabled()
    {
        await StartRegister();
        Assert.Equal("return_kind_not_enabled", await TxMessage([BareInsert(2)]));
    }

    [PostgresFact]
    public async Task S6_04_serializable_is_refused_and_read_committed_proceeds_to_the_next_check()
    {
        await StartRegister();
        Assert.Equal("supplier invoice clearing requires READ COMMITTED", await TxMessage([BareInsert(1)], System.Data.IsolationLevel.Serializable));
        Assert.Equal("a clearing row needs an approved separate-mode supplier invoice", await TxMessage([BareInsert(1)]));
    }

    [PostgresFact]
    public async Task S6_05_a_tx_id_of_another_transaction_is_refused()
    {
        await StartRegister();
        Assert.Equal("a clearing row is written in the transaction that records it", await TxMessage([BareInsert(1, "txid_current() + 1000000")]));
    }

    [PostgresFact]
    public async Task S6_06_truncate_is_refused_by_the_statement_trigger()
    {
        await StartRegister();
        Assert.Equal("supplier_invoice_clearing is append-only", await TxMessage([$"TRUNCATE {SIC.Table}"]));
    }

    // ---------------------------------------------------------------- C35 hash parity, share parity

    private static string Hash(Guid doc, int line, Guid rd, int rl, string qty, string grni, string tax, bool final, int minor, Guid je, long tx, int kind, Guid acct) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("|", doc, line, rd, rl, qty, grni, tax, "", final ? "true" : "false", minor, je, tx, kind, acct)))).ToLowerInvariant();

    private Task<string> SqlHash(Guid doc, int line, Guid rd, int rl, Guid je, long tx, int kind, Guid acct) =>
        Sql<string>($"SELECT {SIC.FnHash}(ROW('{doc}'::uuid, {kind}::smallint, {line}, '{rd}'::uuid, {rl}, 1::numeric(28,10), 100::numeric(28,6), 0::numeric(28,6), NULL::uuid, false, 3::smallint, '{je}'::uuid, '{acct}'::uuid, {tx}::bigint, '{new string('0', 64)}'::char(64))::{SIC.Table})");

    [PostgresFact]
    public async Task S6_C35_hash_equals_the_independent_computation_and_differs_when_kind_or_account_differs()
    {
        await StartRegister();
        Guid doc = Guid.NewGuid(), rd = Guid.NewGuid(), je = Guid.NewGuid(), a1 = Guid.NewGuid(), a2 = Guid.NewGuid();
        var h1 = await SqlHash(doc, 1, rd, 1, je, 77, 1, a1);
        Assert.Equal(Hash(doc, 1, rd, 1, "1.0000000000", "100.000000", "0.000000", false, 3, je, 77, 1, a1), h1);
        Assert.NotEqual(h1, await SqlHash(doc, 1, rd, 1, je, 77, 2, a1));   // kind is part of the hashed row
        Assert.NotEqual(h1, await SqlHash(doc, 1, rd, 1, je, 77, 1, a2));   // so is the declared GRNI account
        Assert.NotEqual(h1, await SqlHash(doc, 2, rd, 1, je, 77, 1, a1));
    }

    /// <summary>The exact rational share round(amount * qty / received, minor), half away from zero (the C# side of the parity: no decimal division).</summary>
    private static decimal ExactShare(decimal amount, decimal qty, decimal received, int minor)
    {
        static (BigInteger N, int Scale) Parts(decimal d) { var b = decimal.GetBits(d); var n = new BigInteger((uint)b[0]) | (new BigInteger((uint)b[1]) << 32) | (new BigInteger((uint)b[2]) << 64); return (n, (b[3] >> 16) & 0xFF); }
        var (a, sa) = Parts(amount); var (q, sq) = Parts(qty); var (r, sr) = Parts(received);
        // amount * qty * 10^minor / received = (a*q*10^minor * 10^sr) / (r * 10^(sa+sq))
        var num = a * q * BigInteger.Pow(10, minor + sr);
        var den = r * BigInteger.Pow(10, sa + sq);
        var quo = BigInteger.DivRem(num, den, out var rem);
        if (rem * 2 >= den) quo += 1;
        return (decimal)quo / (decimal)Math.Pow(10, minor);
    }

    [PostgresFact]
    public async Task S6_07_share_function_equals_the_exact_half_away_from_zero_rational_share()
    {
        await StartRegister();
        var vectors = new (decimal Amount, decimal Qty, decimal Rec, int Minor)[]
        {
            (100m, 1m, 3m, 2), (100m, 2m, 3m, 2), (1000000m, 3m, 7m, 2), (1000000m, 2m, 7m, 2), (100.005m, 1m, 1m, 2), (2.5m, 1m, 1m, 0), (0.125m, 1m, 1m, 2), (63.0063m, 3m, 7m, 3),
            (9.999999m, 1m, 3m, 3), (123456789.123456m, 7m, 13m, 4), (0.000001m, 1m, 2m, 0), (50.005m, 1m, 2m, 2), (1m, 1m, 3m, 4),
        };
        foreach (var (a, q, r, m) in vectors)
            Assert.Equal(ExactShare(a, q, r, m), await Sql<decimal>($"SELECT {SIC.FnShare}({F(a)}::numeric, {F(q)}::numeric, {F(r)}::numeric, {m})"));
    }

    // C34 (the DO block against an approved separate-mode supplier invoice) needs a company migrated only to 0075: see class SupplierInvoiceClearingGateDrillTests in SupplierInvoiceClearingRegisterCasesTests.cs.draft

    // ---------------------------------------------------------------- runtime role (SELECT, INSERT only; needs the privilege line of the owner patch)

    private async Task<NpgsqlConnection> AsRuntime()
    {
        await new CompanyRuntimeProvisioner(Configured(useRoleAdmin: true), Registry).GrantAsync(Company.Id);
        var credential = (await new FileCompanyCredentialStore(CredentialDirectory).GetAsync(Company.Id))!;
        var cs = new NpgsqlConnectionStringBuilder(Configured().BuildCompanyRuntimeConnectionString(Company.PhysicalDatabaseName, credential.Username, credential.Password)) { Pooling = false };
        var conn = new NpgsqlConnection(cs.ConnectionString);
        await conn.OpenAsync();
        return conn;
    }

    [PostgresRoleFact]
    public async Task S6_08_runtime_role_holds_select_and_insert_only_on_the_register()
    {
        await StartRegister();
        await using var conn = await AsRuntime();
        async Task<bool> Has(string privilege) { await using var q = new NpgsqlCommand($"SELECT has_table_privilege(current_user, '{SIC.Table}', '{privilege}')", conn); return (bool)(await q.ExecuteScalarAsync())!; }
        Assert.True(await Has("SELECT"));
        Assert.True(await Has("INSERT"));
        foreach (var p in new[] { "UPDATE", "DELETE", "TRUNCATE", "REFERENCES", "TRIGGER" }) Assert.False(await Has(p), p);
        await using var c = new NpgsqlCommand("SELECT has_database_privilege(current_user, current_database(), 'CREATE') OR has_database_privilege(current_user, current_database(), 'TEMP')", conn);
        Assert.False((bool)(await c.ExecuteScalarAsync())!);   // the premise of the unqualified names in the functions
    }
}
