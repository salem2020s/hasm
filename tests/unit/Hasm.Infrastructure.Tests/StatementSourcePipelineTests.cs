using System.Security.Cryptography;
using System.Text;
using Hasm.Infrastructure.BankReconciliation;
using Hasm.Infrastructure.BankReconciliation.Source;
using Hasm.Infrastructure.Security;
using Xunit;

namespace Hasm.Infrastructure.Tests;

public sealed class StatementSourcePipelineTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "hasm-sp-" + Guid.NewGuid().ToString("N"));
    private readonly InMemoryKekRing ring = new("k1", RandomNumberGenerator.GetBytes(32));
    private readonly Guid company = Guid.NewGuid();

    public StatementSourcePipelineTests() => Directory.CreateDirectory(root);
    public void Dispose() { try { Directory.Delete(root, true); } catch (IOException) { } }

    private EncryptedStatementSourceStore Store() => new(root, new EnvelopeEncryptor(ring), new EncryptionOptions { AllowInsecureFilePermissions = true });
    private StatementImportPipeline Pipe(EncryptedStatementSourceStore? s = null) { s ??= Store(); return new(s, s); }
    private static byte[] B(string t) => Encoding.UTF8.GetBytes(t);

    private const string Csv = "date,amount,currency,bank_txn_id,reference,statement_no\n2026-03-02,250.50,USD,T1,INV-7,STMT-1\n2026-03-03,-100.25,USD,T2,FEE,STMT-1\n";
    private const string Mt = ":20:STMT1\r\n:25:SY123456\r\n:28C:1/1\r\n:60F:C260301USD1000,00\r\n:61:2603020302C250,50NTRFINV-7//BANK1\r\n:86:Payment from customer\r\n:61:260303D100,25NCHKNONREF\r\n:86:Fee\r\n:62F:C260303USD1150,25\r\n-\r\n";
    private static string Camt =>
        "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Document xmlns=\"urn:iso:std:iso:20022:tech:xsd:camt.053.001.08\"><BkToCstmrStmt><Stmt><Id>S1</Id><Acct><Id><IBAN>SY00TEST</IBAN></Id><Ccy>USD</Ccy></Acct>"
        + "<Bal><Tp><CdOrPrtry><Cd>OPBD</Cd></CdOrPrtry></Tp><Amt Ccy=\"USD\">100.00</Amt><CdtDbtInd>CRDT</CdtDbtInd><Dt><Dt>2026-03-01</Dt></Dt></Bal>"
        + "<Bal><Tp><CdOrPrtry><Cd>CLBD</Cd></CdOrPrtry></Tp><Amt Ccy=\"USD\">110.10</Amt><CdtDbtInd>CRDT</CdtDbtInd><Dt><Dt>2026-03-02</Dt></Dt></Bal>"
        + "<Ntry><NtryRef>N1</NtryRef><Amt Ccy=\"USD\">10.10</Amt><CdtDbtInd>CRDT</CdtDbtInd><Sts>BOOK</Sts><BookgDt><Dt>2026-03-02</Dt></BookgDt><ValDt><Dt>2026-03-03</Dt></ValDt><NtryDtls><TxDtls><Refs><EndToEndId>INV-9</EndToEndId></Refs><RmtInf><Ustrd>Pay</Ustrd></RmtInf></TxDtls></NtryDtls></Ntry>"
        + "</Stmt></BkToCstmrStmt></Document>";

    [Fact]
    public async Task Canonical_csv_goes_from_original_bytes_to_a_retained_original_to_lines()
    {
        var r = await Pipe().RunAsync(company, B(Csv), SourceFormats.Csv, default);
        Assert.Equal(BankReconciliationService.FileHash(B(Csv)), r.Sha256);
        Assert.Equal("canonical-csv-1", r.ParserVersion); Assert.Equal("k1", r.KeyId); Assert.Equal("STMT-1", r.CsvStatementNo);
        Assert.Equal([250.50m, -100.25m], r.CsvLines.Select(l => l.Amount));
        Assert.All(r.CsvLines, l => Assert.False(string.IsNullOrEmpty(l.RawRecord)));
        var kept = await Store().RetrieveAsync(company, r.Sha256, default);
        Assert.Equal(B(Csv), kept.Bytes);
        Assert.Equal(2, r.LineCount);
    }

    [Fact]
    public async Task Mt940_goes_from_original_bytes_to_a_retained_original_to_lines()
    {
        var r = await Pipe().RunAsync(company, B(Mt), SourceFormats.Mt940, default);
        Assert.Equal("mt940-1", r.ParserVersion);
        var s = Assert.Single(r.Statements);
        Assert.Equal([250.50m, -100.25m], s.Lines.Select(l => l.Amount));
        Assert.Equal(B(Mt), (await Store().RetrieveAsync(company, r.Sha256, default)).Bytes);
        Assert.Equal(SourceFormats.Mt940, (await Store().RetrieveAsync(company, r.Sha256, default)).SourceFormat);
    }

    [Fact]
    public async Task Camt053_goes_from_original_bytes_to_a_retained_original_to_lines()
    {
        var r = await Pipe().RunAsync(company, B(Camt), SourceFormats.Camt053, default);
        Assert.Equal("camt053-1", r.ParserVersion);
        Assert.Equal([10.10m], Assert.Single(r.Statements).Lines.Select(l => l.Amount));
        Assert.Equal(B(Camt), (await Store().RetrieveAsync(company, r.Sha256, default)).Bytes);
    }

    [Theory]
    [InlineData(1, "date,amount\nnot-a-date,1\n")]
    [InlineData(3, ":20:A\n:60F:C260301USD1,00\n:61:260302C5,00NTRFR1\n:62F:C260302USD9,00\n")]
    [InlineData(4, "<Document><x></Document>")]
    public async Task An_unparsable_original_is_refused_and_nothing_is_retained(short format, string text)
    {
        var ex = await Assert.ThrowsAsync<StatementPipelineException>(() => Pipe().RunAsync(company, B(text), format, default));
        Assert.Equal("statement_unparsable", ex.Code);
        Assert.NotNull(ex.ParserCode);
        Assert.Empty(Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task A_statement_number_not_evidenced_verbatim_in_every_raw_record_is_refused_and_nothing_is_retained()
    {
        // the quoted field A"B parses to A"B while the raw record carries A""B (the quoted-value case of ReconciliationSessionManagerTests C3)
        var ex = await Assert.ThrowsAsync<StatementPipelineException>(() => Pipe().RunAsync(company, B("date,amount,currency,statement_no\n2026-03-01,10,USD,\"A\"\"B\"\n"), SourceFormats.Csv, default));
        Assert.Equal("statement_number_not_evidenced", ex.Code);
        Assert.Empty(Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories));
        // an evidenced number still passes (the plain case)
        Assert.Equal("STMT-1", (await Pipe().RunAsync(company, B(Csv), SourceFormats.Csv, default)).CsvStatementNo);
    }

    [Fact]
    public async Task Unsupported_formats_empty_input_and_an_empty_company_are_refused()
    {
        var p = Pipe();
        Assert.Equal("statement_format_unsupported", (await Assert.ThrowsAsync<StatementPipelineException>(() => p.RunAsync(company, B(Csv), SourceFormats.Xlsx, default))).Code);
        Assert.Equal("statement_format_unsupported", (await Assert.ThrowsAsync<StatementPipelineException>(() => p.RunAsync(company, B(Csv), 9, default))).Code);
        Assert.Equal("statement_invalid", (await Assert.ThrowsAsync<StatementPipelineException>(() => p.RunAsync(company, [], SourceFormats.Csv, default))).Code);
        Assert.Equal("statement_company_invalid", (await Assert.ThrowsAsync<StatementPipelineException>(() => p.RunAsync(Guid.Empty, B(Csv), SourceFormats.Csv, default))).Code);
        Assert.Empty(Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task Re_importing_the_same_original_is_idempotent_and_a_second_company_gets_its_own_retained_copy()
    {
        var p = Pipe(); var other = Guid.NewGuid();
        var a = await p.RunAsync(company, B(Csv), SourceFormats.Csv, default);
        var again = await p.RunAsync(company, B(Csv), SourceFormats.Csv, default);
        Assert.Equal(a.Sha256, again.Sha256);
        var b = await p.RunAsync(other, B(Csv), SourceFormats.Csv, default);
        Assert.Equal(a.Sha256, b.Sha256);
        Assert.Equal(2, Directory.EnumerateFiles(root, "*.enc", SearchOption.AllDirectories).Count());
        Assert.Equal(StatementSourceStatus.Missing, (await Store().VerifyAsync(Guid.NewGuid(), a.Sha256, default)).Status);
    }

    [Fact]
    public async Task A_retention_failure_is_reported_as_such_and_never_returns_lines()
    {
        var s = Store();
        var p = new StatementImportPipeline(new FailingStore(), s);
        var ex = await Assert.ThrowsAsync<StatementPipelineException>(() => p.RunAsync(company, B(Csv), SourceFormats.Csv, default));
        Assert.Equal("source_retention_failed", ex.Code);
        var p2 = new StatementImportPipeline(new LyingStore(), s);
        Assert.Equal("source_retention_mismatch", (await Assert.ThrowsAsync<StatementPipelineException>(() => p2.RunAsync(company, B(Csv), SourceFormats.Csv, default))).Code);
    }

    [Fact]
    public async Task A_key_that_is_gone_after_retention_fails_closed_with_the_store_code()
    {
        var s = Store();
        var r = await Pipe(s).RunAsync(company, B(Csv), SourceFormats.Csv, default);
        ring.Remove("k1");
        var ex = await Assert.ThrowsAsync<StatementPipelineException>(() => Pipe(s).RunAsync(company, B(Csv), SourceFormats.Csv, default));
        Assert.Equal("source_retention_failed", ex.Code);
        Assert.Equal("source_key_unavailable", ex.ParserCode);
        Assert.NotNull(r);
    }

    [Fact]
    public async Task The_parser_versions_are_pinned_per_format()
    {
        Assert.Equal("canonical-csv-1", StatementImportPipeline.ParserVersionOf(SourceFormats.Csv));
        Assert.Equal("mt940-1", StatementImportPipeline.ParserVersionOf(SourceFormats.Mt940));
        Assert.Equal("camt053-1", StatementImportPipeline.ParserVersionOf(SourceFormats.Camt053));
        await Task.CompletedTask;
    }

    [Fact]
    public async Task A_reader_that_returns_other_bytes_company_format_or_parser_version_is_a_retention_mismatch()
    {
        // LB-2 L-2 (mutant M7/reader side): the reader-side comparison is exercised with a fake reader
        var real = Store();
        await real.RetainAsync(company, BankReconciliationService.FileHash(B(Csv)), B(Csv), SourceFormats.Csv, "canonical-csv-1", default);
        var good = await real.RetrieveAsync(company, BankReconciliationService.FileHash(B(Csv)), default);
        foreach (var bad in new[] { good with { Bytes = B(Csv + "\n") }, good with { CompanyId = Guid.NewGuid() }, good with { SourceFormat = SourceFormats.Mt940 }, good with { ParserVersion = "canonical-csv-2" } })
        {
            var p = new StatementImportPipeline(real, new FakeReader(bad));
            Assert.Equal("source_retention_mismatch", (await Assert.ThrowsAsync<StatementPipelineException>(() => p.RunAsync(company, B(Csv), SourceFormats.Csv, default))).Code);
        }
        Assert.Equal("STMT-1", (await new StatementImportPipeline(real, new FakeReader(good)).RunAsync(company, B(Csv), SourceFormats.Csv, default)).CsvStatementNo);   // control: the unmodified record passes
    }

    [Fact]
    public async Task Non_store_failures_of_the_store_are_a_stable_code_without_detail_text()
    {
        var p = new StatementImportPipeline(new FailingStore(), Store());
        var ex = await Assert.ThrowsAsync<StatementPipelineException>(() => p.RunAsync(company, B(Csv), SourceFormats.Csv, default));
        Assert.Equal("source_retention_failed", ex.Code);
        Assert.Null(ex.ParserCode);
        Assert.DoesNotContain("disk full", ex.Message);
    }

    private sealed class FakeReader(StatementSourceRecord record) : IStatementSourceReader
    {
        public Task<StatementSourceRecord> RetrieveAsync(Guid companyId, string sha256, CancellationToken ct) => Task.FromResult(record);
        public Task<StatementSourceVerification> VerifyAsync(Guid companyId, string sha256, CancellationToken ct) => Task.FromResult(new StatementSourceVerification(StatementSourceStatus.Ok, record.KeyId));
    }

    private sealed class FailingStore : IStatementSourceStore
    {
        public Task<string> RetainAsync(Guid companyId, string sha256, byte[] source, short sourceFormat, string parserVersion, CancellationToken ct) => throw new InvalidOperationException("disk full");
    }

    private sealed class LyingStore : IStatementSourceStore
    {
        public Task<string> RetainAsync(Guid companyId, string sha256, byte[] source, short sourceFormat, string parserVersion, CancellationToken ct) => Task.FromResult(new string('0', 64));
    }
}
