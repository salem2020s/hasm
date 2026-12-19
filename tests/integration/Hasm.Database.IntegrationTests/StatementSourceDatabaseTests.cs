using System.Security.Cryptography;
using System.Text;
using Hasm.Infrastructure.BankReconciliation;
using Hasm.Infrastructure.BankReconciliation.Source;
using Hasm.Infrastructure.Security;
using Bi = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BankStatementImport;
using Br = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Branch;
using Ca = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CashAccount;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// LB-2 on PostgreSQL: the SHA-256 of the RETAINED original equals the stored <c>BankStatementImport.FileSha256</c> (V-36 condition 2 binding), format and parser version agree, a tampered retained file is detected against the database hash,
/// and the encrypted retention is per company (another company id cannot retrieve it). Uses the real <see cref="ReconciliationSessionManager"/> with the real store; no edit of the reconciliation sources.
/// </summary>
public class StatementSourceDatabaseTests : B6TestBase
{
    private const string Csv = "date,amount,currency,bank_txn_id,reference,statement_no\n2026-03-02,250.50,JOD,T1,INV-7,STMT-1\n2026-03-03,-100.25,JOD,T2,FEE,STMT-1\n";
    private readonly string storeRoot = Path.Combine(Path.GetTempPath(), "hasm-ssdb-" + Guid.NewGuid().ToString("N"));
    private readonly InMemoryKekRing ring = new("k1", RandomNumberGenerator.GetBytes(32));
    private Guid account;

    private sealed class Principals(ReconciliationPrincipal p) : IReconciliationPrincipalSource { public ReconciliationPrincipal? Current { get; set; } = p; }

    private sealed class FailingStore : IStatementSourceStore
    {
        public Task<string> RetainAsync(Guid companyId, string sha256, byte[] source, short sourceFormat, string parserVersion, CancellationToken ct) => throw new IOException("disk");
    }

    private EncryptedStatementSourceStore Store() => new(storeRoot, new EnvelopeEncryptor(ring), new EncryptionOptions { AllowInsecureFilePermissions = true });
    private static byte[] B(string t) => Encoding.UTF8.GetBytes(t);

    private async Task<ReconciliationSessionManager> Arrange(IStatementSourceStore store)
    {
        await PrepareB6();
        Directory.CreateDirectory(storeRoot);
        account = Guid.NewGuid();
        await Sql($"INSERT INTO {Ca.Table} ({Ca.Id}, {Ca.Kind}, {Ca.Code}, {Ca.NameEn}, {Ca.BranchId}, {Ca.AccountId}, {Ca.Currency}, {Ca.BankName}, {Ca.BankBranchName}, {Ca.NumberCipher}, {Ca.NumberKeyId}, {Ca.NumberTail}, {Ca.IsActive}, {Ca.Revision}, {Ca.CreatedBy}, {Ca.CreatedAtUtc}, {Ca.UpdatedAtUtc}) " +
            $"VALUES ('{account}', 2, 'SS1', 'Bank', (SELECT {Br.Id} FROM {Br.Table} WHERE {Br.IsMain}), '{Cash.Id}', 'JOD', 'B', 'BB', '\\x00ff'::bytea, 'k1', '7519', true, 1, '{Guid.NewGuid()}', now(), now())");
        var principal = new ReconciliationPrincipal(Actor, Company.Id, new HashSet<string> { ReconciliationPermissions.View, ReconciliationPermissions.Import, ReconciliationPermissions.Match });
        var service = new BankReconciliationService(Resolver, Atx, Clock);
        return new ReconciliationSessionManager(new BankReconciliationServicePort(service), new Principals(principal), store);
    }

    public override async Task DisposeAsync()
    {
        try { if (Directory.Exists(storeRoot)) Directory.Delete(storeRoot, true); } catch (IOException) { }
        await base.DisposeAsync();
    }

    [PostgresFact]
    public async Task The_retained_original_hash_equals_the_stored_import_hash_and_the_format_and_parser_version_agree()
    {
        var store = Store();
        var m = await Arrange(store);
        var r = await m.ImportStatementAsync(account, B(Csv));
        Assert.True(r.IsOk, r.Code);
        var expected = BankReconciliationService.FileHash(B(Csv));
        Assert.Equal(expected, await Sql<string>($"SELECT {Bi.FileSha256} FROM {Bi.Table} WHERE {Bi.BankAccountId} = '{account}'"));
        var kept = await store.RetrieveAsync(Company.Id, expected, default);
        Assert.Equal(B(Csv), kept.Bytes);
        Assert.Equal(await Sql<short>($"SELECT {Bi.SourceFormat} FROM {Bi.Table} WHERE {Bi.BankAccountId} = '{account}'"), kept.SourceFormat);
        Assert.Equal(await Sql<string>($"SELECT {Bi.ParserVersion} FROM {Bi.Table} WHERE {Bi.BankAccountId} = '{account}'"), kept.ParserVersion);
        Assert.Equal(StatementSourceStatus.Ok, (await store.VerifyAsync(Company.Id, expected, default)).Status);
    }

    [PostgresFact]
    public async Task The_pipeline_lines_import_under_the_hash_of_the_retained_original()
    {
        var store = Store();
        await Arrange(store);
        var pipe = new StatementImportPipeline(store, store);
        var p = await pipe.RunAsync(Company.Id, B(Csv), SourceFormats.Csv, default);
        var service = new BankReconciliationService(Resolver, Atx, Clock);
        var imported = await service.ImportAsync(Actor, Company.Id, account, p.Sha256, p.CsvLines, p.CsvStatementNo, p.SourceFormat, p.ParserVersion, default);
        Assert.True(imported.IsOk, imported.Code);
        Assert.Equal(p.Sha256, await Sql<string>($"SELECT {Bi.FileSha256} FROM {Bi.Table} WHERE {Bi.BankAccountId} = '{account}'"));
        Assert.Equal(2, await Sql<int>($"SELECT {Bi.LineCount} FROM {Bi.Table} WHERE {Bi.BankAccountId} = '{account}'"));
    }

    [PostgresFact]
    public async Task A_tampered_retained_file_is_detected_while_the_database_hash_stays_the_anchor()
    {
        var store = Store();
        var m = await Arrange(store);
        Assert.True((await m.ImportStatementAsync(account, B(Csv))).IsOk);
        var hash = BankReconciliationService.FileHash(B(Csv));
        var file = Directory.EnumerateFiles(storeRoot, "*.enc", SearchOption.AllDirectories).Single();
        var bytes = File.ReadAllBytes(file); bytes[^10] ^= 0x01; File.WriteAllBytes(file, bytes);
        Assert.Equal(StatementSourceStatus.Tampered, (await store.VerifyAsync(Company.Id, hash, default)).Status);
        Assert.Equal(hash, await Sql<string>($"SELECT {Bi.FileSha256} FROM {Bi.Table} WHERE {Bi.BankAccountId} = '{account}'"));
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {Bi.Table}"));
    }

    [PostgresFact]
    public async Task Retention_is_per_company_another_company_cannot_retrieve_the_original()
    {
        var store = Store();
        var m = await Arrange(store);
        Assert.True((await m.ImportStatementAsync(account, B(Csv))).IsOk);
        var hash = await Sql<string>($"SELECT {Bi.FileSha256} FROM {Bi.Table} WHERE {Bi.BankAccountId} = '{account}'");
        var other = Guid.NewGuid();
        Assert.Equal(StatementSourceStatus.Missing, (await store.VerifyAsync(other, hash, default)).Status);
        Assert.Equal("source_not_found", (await Assert.ThrowsAsync<StatementSourceException>(() => store.RetrieveAsync(other, hash, default))).Code);
    }

    [PostgresFact]
    public async Task A_failing_store_refuses_the_import_and_no_import_row_is_written()
    {
        var m = await Arrange(new FailingStore());
        var r = await m.ImportStatementAsync(account, B(Csv));
        Assert.False(r.IsOk);
        Assert.Equal("source_retention_failed", r.Code);
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {Bi.Table}"));
    }
}
