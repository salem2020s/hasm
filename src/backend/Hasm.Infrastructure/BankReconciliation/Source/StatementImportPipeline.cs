using Hasm.Infrastructure.Imports;

namespace Hasm.Infrastructure.BankReconciliation.Source;

/// <summary>A refusal of the pipeline. <see cref="Code"/> is stable; <see cref="ParserCode"/> is the DETAIL code of the underlying refusal: the parser's own stable code, or the store's stable code (for example <c>source_key_unavailable</c>) for a retention failure. Never content, a path or a key.</summary>
public sealed class StatementPipelineException(string code, string? parserCode = null) : Exception("The statement could not be imported.")
{
    public string Code { get; } = code;
    public string? ParserCode { get; } = parserCode;
}

/// <summary>
/// The evidence-bound result: <see cref="Sha256"/> is the hash of the RETAINED original (recomputed by the store from disk), <see cref="KeyId"/> the master key that protects it, and the lines come from parsing the bytes RETRIEVED from the store
/// (never the caller's copy). CSV carries <see cref="CsvLines"/> and the statement number (with raw records as evidence); MT940 and CAMT.053 carry <see cref="Statements"/>.
/// </summary>
public sealed record StatementPipelineResult(Guid CompanyId, string Sha256, short SourceFormat, string ParserVersion, string KeyId, IReadOnlyList<StatementLineInput> CsvLines, string? CsvStatementNo, IReadOnlyList<ImportedStatement> Statements)
{
    public int LineCount => SourceFormat == SourceFormats.Csv ? CsvLines.Count : Statements.Sum(s => s.Lines.Count);
}

/// <summary>
/// LB-2 end-to-end composition: original bytes -> parse (fail closed, nothing retained for an unparsable file) -> retained encrypted original (hash recomputed by the store) -> retrieval -> parse of the RETRIEVED bytes -> proof that both parses agree.
/// Formats: canonical CSV (1), MT940 (3), CAMT.053 (4); anything else is refused (<c>statement_format_unsupported</c>; XLSX is not part of this pipeline). No database access, no posting. Activation of the import and the binding of the retained-source
/// reference to the import row are in forbidden files and are Cloud REQUESTs (V-57 conditions 1, 3, 4, 5).
/// </summary>
public sealed class StatementImportPipeline(IStatementSourceStore store, IStatementSourceReader reader, StatementImportLimits? limits = null)
{
    public const string Mt940Version = "mt940-1", Camt053Version = "camt053-1";
    private readonly StatementImportLimits lim = limits ?? new StatementImportLimits();

    public static string ParserVersionOf(short format) => format switch
    {
        SourceFormats.Csv => CanonicalCsvParser.Version, SourceFormats.Mt940 => Mt940Version, SourceFormats.Camt053 => Camt053Version,
        _ => throw new StatementPipelineException("statement_format_unsupported"),
    };

    private sealed record Parsed(IReadOnlyList<StatementLineInput> Csv, string? StatementNo, IReadOnlyList<ImportedStatement> Statements)
    {
        public string Signature() => string.Join('|', Csv.Select(l => $"{l.ValueDate:O};{l.Amount};{l.Currency};{l.Reference};{l.ExternalId};{l.Sequence};{l.RunningBalance};{l.RawRecord}"))
            + "#" + StatementNo + "#" + string.Join('|', Statements.Select(s => $"{s.AccountIdentifier};{s.StatementNumber};{s.Currency};{s.OpeningBalance};{s.ClosingBalance};{s.SkippedNonBookedEntries};" + string.Join(',', s.Lines.Select(l => $"{l.SeqNo}:{l.Date:O}:{l.ValueDate:O}:{l.Amount}:{l.Currency}:{l.Reference}:{l.Description}:{l.DedupeKey}"))));
    }

    private Parsed Parse(byte[] bytes, short format)
    {
        try
        {
            switch (format)
            {
                case SourceFormats.Csv:
                    var csv = CanonicalCsvParser.ParseBytes(bytes);
                    if (!csv.IsOk || csv.Lines.Count == 0) throw new StatementPipelineException("statement_unparsable", csv.Errors.FirstOrDefault()?.Code);
                    var statementNo = string.IsNullOrWhiteSpace(csv.StatementNo) ? null : csv.StatementNo.Trim();
                    // V-36 condition 3 (as ReconciliationSessionManager.ImportStatementAsync): a statement number must occur verbatim (ordinal) in every line's raw record, else nothing is retained
                    if (statementNo is not null && !csv.Lines.All(l => l.RawRecord is { } raw && raw.Contains(statementNo, StringComparison.Ordinal)))
                        throw new StatementPipelineException("statement_number_not_evidenced");
                    return new Parsed(csv.Lines, statementNo, []);
                case SourceFormats.Mt940:
                    return Checked(Mt940Parser.Parse(bytes, lim));
                case SourceFormats.Camt053:
                    return Checked(Camt053Parser.Parse(bytes, lim));
                default: throw new StatementPipelineException("statement_format_unsupported");
            }
        }
        catch (ImportRejectedException ex) { throw new StatementPipelineException("statement_unparsable", ex.Code); }
    }

    private static Parsed Checked(IReadOnlyList<ImportedStatement> statements)
    {
        if (statements.Count == 0 || statements.Sum(s => s.Lines.Count) == 0) throw new StatementPipelineException("statement_unparsable", "no_lines");
        return new Parsed([], null, statements);
    }

    public async Task<StatementPipelineResult> RunAsync(Guid companyId, byte[] original, short sourceFormat, CancellationToken ct)
    {
        if (companyId == Guid.Empty) throw new StatementPipelineException("statement_company_invalid");
        if (original is null || original.Length == 0 || original.Length > EncryptedStatementSourceStore.MaxSourceBytes) throw new StatementPipelineException("statement_invalid");
        var version = ParserVersionOf(sourceFormat);
        var hash = BankReconciliationService.FileHash(original);          // computed here from the bytes, never taken from the caller
        var first = Parse(original, sourceFormat);                         // fail closed before anything is retained
        try
        {
            var kept = await store.RetainAsync(companyId, hash, original, sourceFormat, version, ct);
            if (!string.Equals(kept, hash, StringComparison.Ordinal)) throw new StatementPipelineException("source_retention_mismatch");
            var record = await reader.RetrieveAsync(companyId, hash, ct);
            if (!string.Equals(BankReconciliationService.FileHash(record.Bytes), hash, StringComparison.Ordinal) || record.CompanyId != companyId || record.SourceFormat != sourceFormat || record.ParserVersion != version)
                throw new StatementPipelineException("source_retention_mismatch");
            var second = Parse(record.Bytes, sourceFormat);               // the lines are derived from the RETAINED original
            if (!string.Equals(first.Signature(), second.Signature(), StringComparison.Ordinal)) throw new StatementPipelineException("source_parse_unstable");
            return new StatementPipelineResult(companyId, hash, sourceFormat, version, record.KeyId, second.Csv, second.StatementNo, second.Statements);
        }
        catch (OperationCanceledException) { throw; }
        catch (StatementPipelineException) { throw; }
        catch (StatementSourceException ex) { throw new StatementPipelineException("source_retention_failed", ex.Code); }
        catch (Exception) { throw new StatementPipelineException("source_retention_failed"); }
    }
}
