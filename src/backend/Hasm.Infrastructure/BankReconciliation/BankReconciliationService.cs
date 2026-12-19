using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Npgsql;
using CA = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CashAccount;
using Imp = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BankStatementImport;
using Lin = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BankStatementLine;
using Ses = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BankReconciliationSession;
using Rev = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BankLineReview;
using Flg = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BankMatchFlag;
using Mat = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BankMatch;
using JL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalLine;
using JE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;

namespace Hasm.Infrastructure.BankReconciliation;

/// <summary>One already-parsed statement line. ExternalId is the stable BANK TRANSACTION IDENTIFIER (preferred evidence); Sequence is the position of the line within the statement (with the statement number of the import); RunningBalance is the balance after the line. All three are optional, never invented by a parser. RawRecord is the original source record text (kept as evidence, at most 4000 characters).</summary>
public sealed record StatementLineInput(DateOnly ValueDate, decimal Amount, string Currency, string? Reference, string? ExternalId, int? Sequence = null, decimal? RunningBalance = null, string? RawRecord = null);
/// <summary>Disposition (derived by PostgreSQL): 1 accepted, 2 recognised duplicate, 3 held for manual review. Basis: see the migration (1 new, 2 distinct by bank id, 3 distinct by balance, 4 duplicate by bank id, 5 by position, 6 by balance, 7 review id conflict, 8 review no evidence, 9 review contradicting evidence).</summary>
public sealed record ImportedLineOutcome(int LineNo, Guid LineId, short Disposition, short Basis, Guid? RelatedLineId);
/// <summary>EVERY supplied line is stored (Created == Supplied): nothing is discarded. Duplicates are lines PostgreSQL recognised with decisive evidence (kept, never matched); InReview lines wait for a durable human decision (<see cref="BankReconciliationService.DecideLineAsync"/>).</summary>
public sealed record StatementImportResult(Guid ImportId, int Supplied, int Created, int Accepted, int Duplicates, int InReview, IReadOnlyList<ImportedLineOutcome> Outcomes);
public sealed record LineReviewItem(Guid LineId, Guid ImportId, int LineNo, DateOnly ValueDate, decimal Amount, string Currency, string? Reference, string? ExternalId, short Basis, Guid RelatedLineId);
public sealed record BankMatchFlagView(Guid Id, Guid MatchId, Guid SessionId, Guid JournalLineId, bool IsOpen, Guid RecordedBy, DateTimeOffset RecordedAtUtc, Guid? ReviewedBy, DateTimeOffset? ReviewedAtUtc, string? ReviewNote);
public sealed record ReconciliationSessionView(Guid Id, Guid BankAccountId, bool IsOpen, Guid OpenedBy, DateTimeOffset OpenedAtUtc, Guid? ClosedBy, DateTimeOffset? ClosedAtUtc, long Revision, Guid? ReviewedBy = null);
public sealed record BankMatchView(Guid Id, Guid SessionId, Guid StatementLineId, Guid JournalLineId, decimal MatchedAmount, Guid MatchedBy, DateTimeOffset MatchedAtUtc, Guid? VoidedBy, DateTimeOffset? VoidedAtUtc);

/// <summary>C2 R-4: the ORIGINAL import of a file that was imported again (identity of the file, time of the import). Never any line or file content.</summary>
public sealed record StatementImportRef(Guid ImportId, DateTimeOffset ImportedAtUtc);
/// <summary>C2 R-2: date and reference of the two lines of an ACTIVE match (statement line: value date and reference; journal line: entry date and entry number), read from the persisted rows.</summary>
public sealed record MatchLineInfo(Guid MatchId, DateOnly StatementLineDate, string? StatementLineReference, DateOnly JournalLineDate, string? JournalLineReference);

/// <summary>Source formats of an import (recorded with the parser version). 1 canonical CSV and 2 canonical XLSX come first; 3 MT940 and 4 CAMT.053 are later, independently reviewed, versioned adapters.</summary>
public static class SourceFormats
{
    public const short Csv = 1, Xlsx = 2, Mt940 = 3, Camt053 = 4;
}

public static class BankReconciliationAuditEvents
{
    public const short StatementImported = 2710;
    public const short SessionOpened = 2711;
    public const short SessionClosed = 2712;
    public const short MatchCreated = 2713;
    public const short MatchVoided = 2714;
    public const short LineHeldForReview = 2715;
    public const short LineRecognisedDuplicate = 2716;
    public const short LineReviewDecided = 2717;
    public const short ReversalFlagged = 2718;
    public const short ReversalAcknowledged = 2719;
    public const short SessionReviewed = 2730;   // the independent review step (2710 to 2719 are taken)
}

/// <summary>
/// Phase 3.20 slice (a): statement import with evidence-based classification and manual review (no line is discarded), one open reconciliation session per bank account, matches and reversal flags (company migration of tools/schema/company-0074-bank-reconciliation.cjs; authorized at the exact hash by owner A-2 of 2026-12-13; inert, no production activation). INERT: nothing calls
/// it in production; it posts NOTHING and writes off NOTHING (differences, fees and adjustments are separate approved documents, an open owner question), has no tolerance and no bank file parser (formats are an open owner question: the
/// caller supplies already-parsed lines). <b>No authorization here by design</b>: the later management slice wraps it. PostgreSQL judges every invariant (see the migration); this service never trusts itself for them.
/// </summary>
public sealed class BankReconciliationService(CompanyDatabaseResolver resolver, CompanyAuditedTransactions transactions, TimeProvider clock)
{
    public const int MaxLinesPerImport = 10000;

    /// <summary>The SHA-256 (lower-case hex) of the statement file bytes, the identity of an import.</summary>
    public static string FileHash(ReadOnlySpan<byte> file) => Convert.ToHexString(SHA256.HashData(file)).ToLowerInvariant();

    private sealed class Abort(ConfigStatus status, string code) : Exception(code) { public ConfigStatus Status { get; } = status; }
    private static ConfigResult<T> Failed<T>(Abort a) => ConfigResult<T>.Fail(a.Status, a.Message);

    /// <summary>Maps a PostgreSQL refusal to a stable code. Unknown refusals stay a generic conflict (never the raw message).</summary>
    private static Abort Map(PostgresException ex)
    {
        if (ex.SqlState == PostgresErrorCodes.UniqueViolation)
            return new Abort(ConfigStatus.Conflict, ex.ConstraintName switch
            {
                Ses.UqOpen => "session_already_open",                // Release 1: ONE open reconciliation session per bank account
                Rev.UqLine => "line_already_decided",
                Flg.UqMatch => "reversal_already_flagged",
                Imp.UqFile => "statement_file_already_imported",   // the ONLY unique constraint that means "this file was already imported"
                _ => "bank_reconciliation_refused",                // any other unique violation: the generic conflict, never a wrong specific reason
            });
        if (ex.SqlState == PostgresErrorCodes.ForeignKeyViolation) return new Abort(ConfigStatus.NotFound, "reference_not_found");
        var m = ex.MessageText;
        string code = m switch
        {
            _ when m.Contains("recognised as a duplicate") => "statement_line_duplicate",
            _ when m.Contains("held for review cannot be matched") => "statement_line_in_review",
            _ when m.Contains("only a statement line held for review") => "line_not_in_review",
            _ when m.Contains("importer of a statement line cannot decide") => "reviewer_must_differ",
            _ when m.Contains("reviewed once while it is open") => "session_already_reviewed",
            _ when m.Contains("independent reviewer of a session cannot be") => "reviewer_not_independent",
            _ when m.Contains("closed only after its independent review") => "session_not_reviewed",
            _ when m.Contains("other than its independent reviewer") => "closer_must_differ",
            _ when m.Contains("closer of a session cannot have acknowledged") => "closer_acknowledged_flag",
            _ when m.Contains("reviewed session accepts no") => "session_reviewed",
            _ when m.Contains("closer of a reconciliation session cannot acknowledge") => "acknowledger_must_differ",
            _ when m.Contains("no reversal flag yet cannot be closed") => "session_has_reversed_match",
            _ when m.Contains("unacknowledged reversal flag cannot close") => "reversal_flag_open",
            _ when m.Contains("reversal flag records") => "match_not_reversed",
            _ when m.Contains("open reconciliation session") => "session_not_open",
            _ when m.Contains("belongs to the bank account of the session") => "statement_line_not_of_account",
            _ when m.Contains("ledger line does not exist") => "ledger_line_not_found",
            _ when m.Contains("only a POSTED ledger line") => "ledger_line_not_posted",
            _ when m.Contains("general-ledger account of the bank account") => "ledger_line_not_on_bank_account",
            _ when m.Contains("different currencies") => "currency_mismatch",
            _ when m.Contains("opposite directions") => "direction_mismatch",
            _ when m.Contains("statement line would exceed") => "statement_line_over_matched",
            _ when m.Contains("ledger line would exceed") => "ledger_line_over_matched",
            _ when m.Contains("READ COMMITTED") => "isolation_not_supported",
            _ when m.Contains("currency of its bank account") => "statement_currency_mismatch",
            _ when m.Contains("bank account (not a cash box)") => "not_a_bank_account",
            _ when m.Contains("closed reconciliation session") => "session_closed",
            _ when m.Contains("voided once") => "match_already_voided",
            _ => "bank_reconciliation_refused",
        };
        return new Abort(ConfigStatus.Conflict, code);
    }

    /// <summary>
    /// Imports already-parsed statement lines of ONE bank account. The same file (hash) is refused loudly. NO line is ever discarded: every supplied line is stored, and PostgreSQL classifies it from the bank transaction identifier, then the statement
    /// number plus sequence, then the running balance: ACCEPTED, recognised DUPLICATE (kept for audit, never matched) or HELD FOR REVIEW when the visible values match a line of an earlier import without decisive evidence. Held lines wait for a
    /// durable human decision (<see cref="DecideLineAsync"/>); every duplicate and every held line writes an audit event. Identical lines inside ONE file are both accepted.
    /// </summary>
    public async Task<ConfigResult<StatementImportResult>> ImportAsync(Guid actor, Guid companyId, Guid bankAccountId, string fileSha256, IReadOnlyList<StatementLineInput> lines, string? statementNo = null, short sourceFormat = SourceFormats.Csv, string parserVersion = "canonical-csv-1", CancellationToken ct = default)
    {
        if (actor == Guid.Empty || bankAccountId == Guid.Empty || lines is null || lines.Count is 0 or > MaxLinesPerImport || fileSha256 is null || fileSha256.Length != 64 || !fileSha256.All(ch => ch is (>= '0' and <= '9') or (>= 'a' and <= 'f')))
            return ConfigResult<StatementImportResult>.Fail(ConfigStatus.Invalid, "statement_invalid");
        var stmt = string.IsNullOrWhiteSpace(statementNo) ? null : statementNo.Trim();
        var pv = parserVersion?.Trim();
        if ((stmt?.Length ?? 0) > 50 || sourceFormat is < 1 or > 4 || string.IsNullOrEmpty(pv) || pv.Length > 30) return ConfigResult<StatementImportResult>.Fail(ConfigStatus.Invalid, "statement_invalid");
        var prepared = new List<(StatementLineInput L, string? Ref, string? Ext)>();
        foreach (var l in lines)
        {
            string? r = string.IsNullOrWhiteSpace(l.Reference) ? null : l.Reference.Trim(), e = string.IsNullOrWhiteSpace(l.ExternalId) ? null : l.ExternalId.Trim();
            if (l.Amount == 0 || decimal.Round(l.Amount, 4) != l.Amount || Math.Abs(l.Amount) >= 1e16m /* 16 integer digits = numeric(20,4) */ || l.Currency is not { Length: 3 } || !l.Currency.All(ch => ch is >= 'A' and <= 'Z') || (r?.Length ?? 0) > 200 || (e?.Length ?? 0) > 200
                || string.IsNullOrEmpty(l.RawRecord) || l.RawRecord.Length > 4000 || l.Sequence is < 1 || (l.RunningBalance is { } rb && (decimal.Round(rb, 4) != rb || Math.Abs(rb) >= 1e16m)))
                return ConfigResult<StatementImportResult>.Fail(ConfigStatus.Invalid, "statement_line_invalid");
            prepared.Add((l, r, e));
        }
        try
        {
            return ConfigResult<StatementImportResult>.Ok(await transactions.ExecuteAsync(companyId, async work =>
            {
                var importId = Guid.NewGuid();
                try
                {
                    await using (var ins = new NpgsqlCommand($"INSERT INTO {Imp.Table} ({Imp.Id}, {Imp.BankAccountId}, {Imp.FileSha256}, {Imp.StatementNo}, {Imp.SourceFormat}, {Imp.ParserVersion}, {Imp.LineCount}, {Imp.ImportedBy}, {Imp.ImportedAtUtc}) VALUES (@id, @a, @h, @sn, @sf, @pv, @n, @by, @now)", work.Connection, work.Transaction))
                    {
                        ins.Parameters.AddWithValue("id", importId); ins.Parameters.AddWithValue("a", bankAccountId); ins.Parameters.AddWithValue("h", fileSha256); ins.Parameters.AddWithValue("sn", (object?)stmt ?? DBNull.Value); ins.Parameters.AddWithValue("sf", sourceFormat); ins.Parameters.AddWithValue("pv", pv); ins.Parameters.AddWithValue("n", prepared.Count);
                        ins.Parameters.AddWithValue("by", actor); ins.Parameters.AddWithValue("now", clock.GetUtcNow());
                        await ins.ExecuteNonQueryAsync(ct);
                    }
                    var outcomes = new List<ImportedLineOutcome>();
                    for (var i = 0; i < prepared.Count; i++)
                    {
                        var p = prepared[i];
                        var lineId = Guid.NewGuid();
                        // Disposition and Basis are placeholders: PostgreSQL derives and overwrites them (and the related line); the service reads the verdict back
                        await using var li = new NpgsqlCommand($"INSERT INTO {Lin.Table} ({Lin.Id}, {Lin.ImportId}, {Lin.BankAccountId}, {Lin.LineNo}, {Lin.ValueDate}, {Lin.Amount}, {Lin.Currency}, {Lin.Reference}, {Lin.ExternalId}, {Lin.Sequence}, {Lin.RunningBalance}, {Lin.RawRecord}, {Lin.Disposition}, {Lin.Basis}) " +
                            $"VALUES (@id, @imp, @a, @no, @d, @amt, @cur, @ref, @ext, @seq, @bal, @raw, 1, 1) RETURNING {Lin.Disposition}, {Lin.Basis}, {Lin.RelatedLineId}", work.Connection, work.Transaction);
                        li.Parameters.AddWithValue("id", lineId); li.Parameters.AddWithValue("imp", importId); li.Parameters.AddWithValue("a", bankAccountId); li.Parameters.AddWithValue("no", i + 1);
                        li.Parameters.AddWithValue("d", p.L.ValueDate); li.Parameters.AddWithValue("amt", p.L.Amount); li.Parameters.AddWithValue("cur", p.L.Currency);
                        li.Parameters.AddWithValue("ref", (object?)p.Ref ?? DBNull.Value); li.Parameters.AddWithValue("ext", (object?)p.Ext ?? DBNull.Value);
                        li.Parameters.AddWithValue("seq", (object?)p.L.Sequence ?? DBNull.Value); li.Parameters.AddWithValue("bal", (object?)p.L.RunningBalance ?? DBNull.Value); li.Parameters.AddWithValue("raw", (object?)p.L.RawRecord ?? DBNull.Value);
                        await using var rd = await li.ExecuteReaderAsync(ct);
                        await rd.ReadAsync(ct);
                        var o = new ImportedLineOutcome(i + 1, lineId, rd.GetInt16(0), rd.GetInt16(1), rd.IsDBNull(2) ? null : rd.GetGuid(2));
                        await rd.CloseAsync();
                        outcomes.Add(o);
                        if (o.Disposition != 1)
                            await work.AppendAuditAsync(new AuditEventData(o.Disposition == 2 ? BankReconciliationAuditEvents.LineRecognisedDuplicate : BankReconciliationAuditEvents.LineHeldForReview, ActorUserId: actor, SubjectId: lineId,
                                Detail: $"bank statement line {(o.Disposition == 2 ? "recognised as duplicate" : "held for review")} line={lineId:N} import={importId:N} lineNo={o.LineNo} basis={o.Basis} related={o.RelatedLineId:N}"), ct);
                    }
                    int dup = outcomes.Count(x => x.Disposition == 2), rev = outcomes.Count(x => x.Disposition == 3);
                    await work.AppendAuditAsync(new AuditEventData(BankReconciliationAuditEvents.StatementImported, ActorUserId: actor, SubjectId: importId,
                        Detail: $"bank statement imported id={importId:N} account={bankAccountId:N} file={fileSha256[..16]} lines={prepared.Count} accepted={prepared.Count - dup - rev} duplicates={dup} review={rev}"), ct);
                    return new StatementImportResult(importId, prepared.Count, prepared.Count, prepared.Count - dup - rev, dup, rev, outcomes);
                }
                catch (PostgresException ex) { throw Map(ex); }
            }, ct));
        }
        catch (Abort a) { return Failed<StatementImportResult>(a); }
    }

    /// <summary>The durable decision of a human on a line HELD FOR REVIEW: accept it as a distinct transaction (it may then be matched) or reject it as a duplicate (it never can). One decision per line, final, with a note (1 to 500 characters); audited. PostgreSQL refuses the user who imported the statement of the line (an independent reviewer is required).</summary>
    public async Task<ConfigResult<bool>> DecideLineAsync(Guid actor, Guid companyId, Guid statementLineId, bool acceptAsDistinct, string note, CancellationToken ct = default)
    {
        var n = note?.Trim();
        if (actor == Guid.Empty || statementLineId == Guid.Empty || string.IsNullOrEmpty(n) || n.Length > 500) return ConfigResult<bool>.Fail(ConfigStatus.Invalid, "review_invalid");
        try
        {
            await transactions.ExecuteAsync(companyId, async work =>
            {
                try
                {
                    await using var c = new NpgsqlCommand($"INSERT INTO {Rev.Table} ({Rev.Id}, {Rev.BankAccountId}, {Rev.StatementLineId}, {Rev.Decision}, {Rev.Note}, {Rev.DecidedBy}, {Rev.DecidedAtUtc}) " +
                        $"SELECT @id, l.{Lin.BankAccountId}, l.{Lin.Id}, @d, @n, @by, @now FROM {Lin.Table} l WHERE l.{Lin.Id} = @l", work.Connection, work.Transaction);
                    c.Parameters.AddWithValue("id", Guid.NewGuid()); c.Parameters.AddWithValue("l", statementLineId); c.Parameters.AddWithValue("d", (short)(acceptAsDistinct ? 1 : 2)); c.Parameters.AddWithValue("n", n);
                    c.Parameters.AddWithValue("by", actor); c.Parameters.AddWithValue("now", clock.GetUtcNow());
                    if (await c.ExecuteNonQueryAsync(ct) == 0) throw new Abort(ConfigStatus.NotFound, "statement_line_not_found");
                }
                catch (PostgresException ex) { throw Map(ex); }
                await work.AppendAuditAsync(new AuditEventData(BankReconciliationAuditEvents.LineReviewDecided, ActorUserId: actor, SubjectId: statementLineId,
                    Detail: $"bank statement line review decided line={statementLineId:N} decision={(acceptAsDistinct ? "distinct" : "duplicate")}"), ct);
                return true;
            }, ct);
            return ConfigResult<bool>.Ok(true);
        }
        catch (Abort a) { return Failed<bool>(a); }
    }

    /// <summary>Lines held for review with NO decision yet, oldest first (the work list of the reviewer).</summary>
    public async Task<IReadOnlyList<LineReviewItem>> LinesInReviewAsync(Guid companyId, Guid bankAccountId, CancellationToken ct = default)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        await using var c = new NpgsqlCommand($"SELECT l.{Lin.Id}, l.{Lin.ImportId}, l.{Lin.LineNo}, l.{Lin.ValueDate}, l.{Lin.Amount}, btrim(l.{Lin.Currency}), l.{Lin.Reference}, l.{Lin.ExternalId}, l.{Lin.Basis}, l.{Lin.RelatedLineId} FROM {Lin.Table} l JOIN {Imp.Table} i ON i.{Imp.Id} = l.{Lin.ImportId} " +
            $"WHERE l.{Lin.BankAccountId} = @a AND l.{Lin.Disposition} = 3 AND NOT EXISTS (SELECT 1 FROM {Rev.Table} r WHERE r.{Rev.StatementLineId} = l.{Lin.Id}) ORDER BY i.{Imp.ImportedAtUtc}, l.{Lin.LineNo}, l.{Lin.Id}", conn);
        c.Parameters.AddWithValue("a", bankAccountId);
        var list = new List<LineReviewItem>();
        await using var r = await c.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) list.Add(new LineReviewItem(r.GetGuid(0), r.GetGuid(1), r.GetInt32(2), r.GetFieldValue<DateOnly>(3), r.GetDecimal(4), r.GetString(5), r.IsDBNull(6) ? null : r.GetString(6), r.IsDBNull(7) ? null : r.GetString(7), r.GetInt16(8), r.GetGuid(9)));
        return list;
    }

    /// <summary>
    /// REPORT ONLY (never auto-voids). Records a durable flag for every ACTIVE match (closed or open session) whose ledger line was later REVERSED (journal entry status 5) and that has no flag yet. Nothing is changed or voided: a closed reconciliation stays exactly as it was closed.
    /// Returns the number of new flags (idempotent). Call it after reversals (the later slice schedules it).
    /// </summary>
    public async Task<ConfigResult<int>> RecordReversalFlagsAsync(Guid actor, Guid companyId, Guid? bankAccountId = null, CancellationToken ct = default)
    {
        if (actor == Guid.Empty) return ConfigResult<int>.Fail(ConfigStatus.Invalid, "flag_invalid");
        const string Candidates = "FROM {M} m JOIN {JL} j ON j.{JLID} = m.{MJL} JOIN {JE} e ON e.{JEID} = j.{JLE} WHERE m.{MV} IS NULL AND e.{JES} = 5 AND (@acct::uuid IS NULL OR m.{MA} = @acct) AND NOT EXISTS (SELECT 1 FROM {F} f WHERE f.{FM} = m.{MID})";
        await using (var probe = await resolver.OpenAsync(companyId, ct))
        await using (var q = new NpgsqlCommand("SELECT EXISTS (SELECT 1 " + Candidates
            .Replace("{M}", Mat.Table).Replace("{JL}", JL.Table).Replace("{JLID}", JL.Id).Replace("{MJL}", Mat.JournalLineId).Replace("{JE}", JE.Table).Replace("{JEID}", JE.Id).Replace("{JLE}", JL.Entry).Replace("{MV}", Mat.VoidedAtUtc)
            .Replace("{JES}", JE.Status).Replace("{MA}", Mat.BankAccountId).Replace("{F}", Flg.Table).Replace("{FM}", Flg.MatchId).Replace("{MID}", Mat.Id) + ")", probe))
        {
            q.Parameters.AddWithValue("acct", NpgsqlTypes.NpgsqlDbType.Uuid, (object?)bankAccountId ?? DBNull.Value);
            if (!(bool)(await q.ExecuteScalarAsync(ct))!) return ConfigResult<int>.Ok(0);   // nothing to flag: an idempotent call is not a mutation and writes no audit event
        }
        try
        {
            return ConfigResult<int>.Ok(await transactions.ExecuteAsync(companyId, async work =>
            {
                var ids = new List<(Guid Flag, Guid Match)>();
                try
                {
                    await using var c = new NpgsqlCommand($"INSERT INTO {Flg.Table} ({Flg.Id}, {Flg.MatchId}, {Flg.BankAccountId}, {Flg.Status}, {Flg.RecordedBy}, {Flg.RecordedAtUtc}) " +
                        $"SELECT gen_random_uuid(), m.{Mat.Id}, m.{Mat.BankAccountId}, 1, @by, @now FROM {Mat.Table} m JOIN {JL.Table} j ON j.{JL.Id} = m.{Mat.JournalLineId} JOIN {JE.Table} e ON e.{JE.Id} = j.{JL.Entry} " +
                        $"WHERE m.{Mat.VoidedAtUtc} IS NULL AND e.{JE.Status} = 5 AND (@acct::uuid IS NULL OR m.{Mat.BankAccountId} = @acct) AND NOT EXISTS (SELECT 1 FROM {Flg.Table} f WHERE f.{Flg.MatchId} = m.{Mat.Id}) ORDER BY m.{Mat.Id} RETURNING {Flg.Id}, {Flg.MatchId}", work.Connection, work.Transaction);
                    c.Parameters.AddWithValue("by", actor); c.Parameters.AddWithValue("now", clock.GetUtcNow()); c.Parameters.AddWithValue("acct", NpgsqlTypes.NpgsqlDbType.Uuid, (object?)bankAccountId ?? DBNull.Value);
                    await using var r = await c.ExecuteReaderAsync(ct);
                    while (await r.ReadAsync(ct)) ids.Add((r.GetGuid(0), r.GetGuid(1)));
                }
                catch (PostgresException ex) { throw Map(ex); }
                foreach (var (flag, match) in ids)
                    await work.AppendAuditAsync(new AuditEventData(BankReconciliationAuditEvents.ReversalFlagged, ActorUserId: actor, SubjectId: flag, Detail: $"bank match flagged: ledger line reversed flag={flag:N} match={match:N}"), ct);
                if (ids.Count == 0)   // a concurrent call flagged them first: the transaction still records that this scan ran
                    await work.AppendAuditAsync(new AuditEventData(BankReconciliationAuditEvents.ReversalFlagged, ActorUserId: actor, SubjectId: bankAccountId, Detail: "bank reversal scan completed: no new flags"), ct);
                return ids.Count;
            }, ct));
        }
        catch (Abort a) { return Failed<int>(a); }
    }

    /// <summary>A human acknowledges a reversal flag once, with a note; PostgreSQL refuses the user who closed the session of the match (an independent acknowledger is required). The match and its (closed) session are NOT changed; an open session can then be closed (or the match voided instead).</summary>
    public async Task<ConfigResult<BankMatchFlagView>> AcknowledgeReversalAsync(Guid actor, Guid companyId, Guid flagId, string note, CancellationToken ct = default)
    {
        var n = note?.Trim();
        if (actor == Guid.Empty || flagId == Guid.Empty || string.IsNullOrEmpty(n) || n.Length > 500) return ConfigResult<BankMatchFlagView>.Fail(ConfigStatus.Invalid, "flag_invalid");
        try
        {
            await transactions.ExecuteAsync(companyId, async work =>
            {
                try
                {
                    await using var c = new NpgsqlCommand($"UPDATE {Flg.Table} SET {Flg.Status} = 2, {Flg.ReviewedBy} = @by, {Flg.ReviewedAtUtc} = @now, {Flg.ReviewNote} = @n WHERE {Flg.Id} = @id AND {Flg.Status} = 1", work.Connection, work.Transaction);
                    c.Parameters.AddWithValue("id", flagId); c.Parameters.AddWithValue("by", actor); c.Parameters.AddWithValue("now", clock.GetUtcNow()); c.Parameters.AddWithValue("n", n);
                    if (await c.ExecuteNonQueryAsync(ct) == 0) throw new Abort(ConfigStatus.PreconditionFailed, "flag_not_open");
                }
                catch (PostgresException ex) { throw Map(ex); }
                await work.AppendAuditAsync(new AuditEventData(BankReconciliationAuditEvents.ReversalAcknowledged, ActorUserId: actor, SubjectId: flagId, Detail: $"bank match reversal acknowledged flag={flagId:N}"), ct);
                return true;
            }, ct);
            return ConfigResult<BankMatchFlagView>.Ok((await ListFlagsAsync(companyId, flagId: flagId, ct: ct)).Single());
        }
        catch (Abort a) { return Failed<BankMatchFlagView>(a); }
    }

    /// <summary>Reversal flags (all, or one by id; open ones only when onlyOpen), oldest first.</summary>
    public async Task<IReadOnlyList<BankMatchFlagView>> ListFlagsAsync(Guid companyId, Guid? bankAccountId = null, bool onlyOpen = false, Guid? flagId = null, CancellationToken ct = default)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        await using var c = new NpgsqlCommand($"SELECT f.{Flg.Id}, f.{Flg.MatchId}, m.{Mat.SessionId}, m.{Mat.JournalLineId}, f.{Flg.Status}, f.{Flg.RecordedBy}, f.{Flg.RecordedAtUtc}, f.{Flg.ReviewedBy}, f.{Flg.ReviewedAtUtc}, f.{Flg.ReviewNote} FROM {Flg.Table} f JOIN {Mat.Table} m ON m.{Mat.Id} = f.{Flg.MatchId} " +
            $"WHERE (@a::uuid IS NULL OR f.{Flg.BankAccountId} = @a) AND (@id::uuid IS NULL OR f.{Flg.Id} = @id) AND (NOT @open OR f.{Flg.Status} = 1) ORDER BY f.{Flg.RecordedAtUtc}, f.{Flg.Id}", conn);
        c.Parameters.AddWithValue("a", NpgsqlTypes.NpgsqlDbType.Uuid, (object?)bankAccountId ?? DBNull.Value); c.Parameters.AddWithValue("id", NpgsqlTypes.NpgsqlDbType.Uuid, (object?)flagId ?? DBNull.Value); c.Parameters.AddWithValue("open", onlyOpen);
        var list = new List<BankMatchFlagView>();
        await using var r = await c.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) list.Add(new BankMatchFlagView(r.GetGuid(0), r.GetGuid(1), r.GetGuid(2), r.GetGuid(3), r.GetInt16(4) == 1, r.GetGuid(5), r.GetFieldValue<DateTimeOffset>(6), r.IsDBNull(7) ? null : r.GetGuid(7), r.IsDBNull(8) ? null : r.GetFieldValue<DateTimeOffset>(8), r.IsDBNull(9) ? null : r.GetString(9)));
        return list;
    }

    public async Task<ConfigResult<ReconciliationSessionView>> OpenSessionAsync(Guid actor, Guid companyId, Guid bankAccountId, CancellationToken ct = default)
    {
        if (actor == Guid.Empty || bankAccountId == Guid.Empty) return ConfigResult<ReconciliationSessionView>.Fail(ConfigStatus.Invalid, "session_invalid");
        try
        {
            var id = await transactions.ExecuteAsync(companyId, async work =>
            {
                var sid = Guid.NewGuid();
                try
                {
                    await using var c = new NpgsqlCommand($"INSERT INTO {Ses.Table} ({Ses.Id}, {Ses.BankAccountId}, {Ses.Status}, {Ses.OpenedBy}, {Ses.OpenedAtUtc}, {Ses.Revision}) VALUES (@id, @a, 1, @by, @now, 1)", work.Connection, work.Transaction);
                    c.Parameters.AddWithValue("id", sid); c.Parameters.AddWithValue("a", bankAccountId); c.Parameters.AddWithValue("by", actor); c.Parameters.AddWithValue("now", clock.GetUtcNow());
                    await c.ExecuteNonQueryAsync(ct);
                }
                catch (PostgresException ex) { throw Map(ex); }
                await work.AppendAuditAsync(new AuditEventData(BankReconciliationAuditEvents.SessionOpened, ActorUserId: actor, SubjectId: sid, Detail: $"bank reconciliation session opened id={sid:N} account={bankAccountId:N}"), ct);
                return sid;
            }, ct);
            return ConfigResult<ReconciliationSessionView>.Ok((await GetSessionAsync(companyId, id, ct))!);
        }
        catch (Abort a) { return Failed<ReconciliationSessionView>(a); }
    }

    /// <summary>The independent REVIEW step: <paramref name="actor"/> (never the opener, a matcher or the later closer of the session) records the review of a close-ready open session in their OWN action (the reversal scan runs first and only reports). After the review the session accepts no further match or void and can only be closed by another user. PostgreSQL proves different ids in separate ordered steps; binding the id to an authenticated, authorized principal is the activation slice's binding condition.</summary>
    public async Task<ConfigResult<ReconciliationSessionView>> ReviewSessionAsync(Guid actor, Guid companyId, Guid sessionId, long expectedRevision, CancellationToken ct = default)
    {
        if (actor == Guid.Empty || sessionId == Guid.Empty) return ConfigResult<ReconciliationSessionView>.Fail(ConfigStatus.Invalid, "session_invalid");
        // the reversal scan runs at close (REPORT ONLY: it flags, it never voids or edits a match); PostgreSQL then refuses the close while a flag of the bank account is unacknowledged
        var current = await GetSessionAsync(companyId, sessionId, ct);
        if (current is { IsOpen: true })
        {
            var scan = await RecordReversalFlagsAsync(actor, companyId, current.BankAccountId, ct);
            if (!scan.IsOk) return ConfigResult<ReconciliationSessionView>.Fail(scan.Status, scan.Code);
        }
        try
        {
            await transactions.ExecuteAsync(companyId, async work =>
            {
                try
                {
                    await using var c = new NpgsqlCommand($"UPDATE {Ses.Table} SET {Ses.ReviewedBy} = @by, {Ses.ReviewedAtUtc} = @now, {Ses.Revision} = {Ses.Revision} + 1 WHERE {Ses.Id} = @id AND {Ses.Revision} = @rev AND {Ses.Status} = 1", work.Connection, work.Transaction);
                    c.Parameters.AddWithValue("id", sessionId); c.Parameters.AddWithValue("rev", expectedRevision); c.Parameters.AddWithValue("by", actor); c.Parameters.AddWithValue("now", clock.GetUtcNow());
                    if (await c.ExecuteNonQueryAsync(ct) == 0) throw new Abort(ConfigStatus.PreconditionFailed, "session_not_open_or_revision_mismatch");
                }
                catch (PostgresException ex) { throw Map(ex); }
                await work.AppendAuditAsync(new AuditEventData(BankReconciliationAuditEvents.SessionReviewed, ActorUserId: actor, SubjectId: sessionId, Detail: $"bank reconciliation session reviewed id={sessionId:N}"), ct);
                return true;
            }, ct);
            return ConfigResult<ReconciliationSessionView>.Ok((await GetSessionAsync(companyId, sessionId, ct))!);
        }
        catch (Abort a) { return Failed<ReconciliationSessionView>(a); }
    }

    /// <summary>Closes a REVIEWED session finally; the closer is <paramref name="actor"/> and must be another user than the independent reviewer who recorded the review (<see cref="ReviewSessionAsync"/>); PostgreSQL refuses a close without a review, by the reviewer, or by a user who acknowledged a reversal flag of the session. A closed reconciliation is immutable.</summary>
    public async Task<ConfigResult<ReconciliationSessionView>> CloseSessionAsync(Guid actor, Guid companyId, Guid sessionId, long expectedRevision, CancellationToken ct = default)
    {
        if (actor == Guid.Empty || sessionId == Guid.Empty) return ConfigResult<ReconciliationSessionView>.Fail(ConfigStatus.Invalid, "session_invalid");
        // the reversal scan runs at close (REPORT ONLY: it flags, it never voids or edits a match); PostgreSQL then refuses the close while a flag of the bank account is unacknowledged
        var current = await GetSessionAsync(companyId, sessionId, ct);
        if (current is { IsOpen: true })
        {
            var scan = await RecordReversalFlagsAsync(actor, companyId, current.BankAccountId, ct);
            if (!scan.IsOk) return ConfigResult<ReconciliationSessionView>.Fail(scan.Status, scan.Code);
        }
        try
        {
            await transactions.ExecuteAsync(companyId, async work =>
            {
                try
                {
                    await using var c = new NpgsqlCommand($"UPDATE {Ses.Table} SET {Ses.Status} = 2, {Ses.ClosedBy} = @by, {Ses.ClosedAtUtc} = @now, {Ses.Revision} = {Ses.Revision} + 1 WHERE {Ses.Id} = @id AND {Ses.Revision} = @rev AND {Ses.Status} = 1", work.Connection, work.Transaction);
                    c.Parameters.AddWithValue("id", sessionId); c.Parameters.AddWithValue("rev", expectedRevision); c.Parameters.AddWithValue("by", actor); c.Parameters.AddWithValue("now", clock.GetUtcNow());
                    if (await c.ExecuteNonQueryAsync(ct) == 0) throw new Abort(ConfigStatus.PreconditionFailed, "session_not_open_or_revision_mismatch");
                }
                catch (PostgresException ex) { throw Map(ex); }
                await work.AppendAuditAsync(new AuditEventData(BankReconciliationAuditEvents.SessionClosed, ActorUserId: actor, SubjectId: sessionId, Detail: $"bank reconciliation session closed id={sessionId:N}"), ct);
                return true;
            }, ct);
            return ConfigResult<ReconciliationSessionView>.Ok((await GetSessionAsync(companyId, sessionId, ct))!);
        }
        catch (Abort a) { return Failed<ReconciliationSessionView>(a); }
    }

    /// <summary>Links an amount of a statement line to an amount of a posted ledger line. Partial and one-to-many matches are several calls; PostgreSQL refuses any over-match (concurrency safe).</summary>
    public async Task<ConfigResult<BankMatchView>> MatchAsync(Guid actor, Guid companyId, Guid sessionId, Guid statementLineId, Guid journalLineId, decimal amount, CancellationToken ct = default)
    {
        if (actor == Guid.Empty || sessionId == Guid.Empty || statementLineId == Guid.Empty || journalLineId == Guid.Empty || amount <= 0 || decimal.Round(amount, 4) != amount || amount >= 1e16m)
            return ConfigResult<BankMatchView>.Fail(ConfigStatus.Invalid, "match_invalid");
        try
        {
            var id = await transactions.ExecuteAsync(companyId, async work =>
            {
                var mid = Guid.NewGuid();
                try
                {
                    // the bank account is derived from the session, never taken from the caller
                    await using var c = new NpgsqlCommand($"INSERT INTO {Mat.Table} ({Mat.Id}, {Mat.SessionId}, {Mat.BankAccountId}, {Mat.StatementLineId}, {Mat.JournalLineId}, {Mat.MatchedAmount}, {Mat.MatchedBy}, {Mat.MatchedAtUtc}) " +
                        $"SELECT @id, s.{Ses.Id}, s.{Ses.BankAccountId}, @sl, @jl, @amt, @by, @now FROM {Ses.Table} s WHERE s.{Ses.Id} = @sid", work.Connection, work.Transaction);
                    c.Parameters.AddWithValue("id", mid); c.Parameters.AddWithValue("sid", sessionId); c.Parameters.AddWithValue("sl", statementLineId); c.Parameters.AddWithValue("jl", journalLineId);
                    c.Parameters.AddWithValue("amt", amount); c.Parameters.AddWithValue("by", actor); c.Parameters.AddWithValue("now", clock.GetUtcNow());
                    if (await c.ExecuteNonQueryAsync(ct) == 0) throw new Abort(ConfigStatus.NotFound, "session_not_found");
                }
                catch (PostgresException ex) { throw Map(ex); }
                await work.AppendAuditAsync(new AuditEventData(BankReconciliationAuditEvents.MatchCreated, ActorUserId: actor, SubjectId: mid,
                    Detail: $"bank match created id={mid:N} session={sessionId:N} statement={statementLineId:N} ledger={journalLineId:N} amount={amount.ToString("0.0000", CultureInfo.InvariantCulture)}"), ct);
                return mid;
            }, ct);
            return ConfigResult<BankMatchView>.Ok((await GetMatchAsync(companyId, id, ct))!);
        }
        catch (Abort a) { return Failed<BankMatchView>(a); }
    }

    /// <summary>Voids a match of an OPEN session (never deleted); its amount becomes available again.</summary>
    public async Task<ConfigResult<BankMatchView>> VoidMatchAsync(Guid actor, Guid companyId, Guid matchId, CancellationToken ct = default)
    {
        if (actor == Guid.Empty || matchId == Guid.Empty) return ConfigResult<BankMatchView>.Fail(ConfigStatus.Invalid, "match_invalid");
        try
        {
            await transactions.ExecuteAsync(companyId, async work =>
            {
                try
                {
                    await using var c = new NpgsqlCommand($"UPDATE {Mat.Table} SET {Mat.VoidedBy} = @by, {Mat.VoidedAtUtc} = @now WHERE {Mat.Id} = @id", work.Connection, work.Transaction);
                    c.Parameters.AddWithValue("id", matchId); c.Parameters.AddWithValue("by", actor); c.Parameters.AddWithValue("now", clock.GetUtcNow());
                    if (await c.ExecuteNonQueryAsync(ct) == 0) throw new Abort(ConfigStatus.NotFound, "match_not_found");
                }
                catch (PostgresException ex) { throw Map(ex); }
                await work.AppendAuditAsync(new AuditEventData(BankReconciliationAuditEvents.MatchVoided, ActorUserId: actor, SubjectId: matchId, Detail: $"bank match voided id={matchId:N}"), ct);
                return true;
            }, ct);
            return ConfigResult<BankMatchView>.Ok((await GetMatchAsync(companyId, matchId, ct))!);
        }
        catch (Abort a) { return Failed<BankMatchView>(a); }
    }

    public async Task<ReconciliationSessionView?> GetSessionAsync(Guid companyId, Guid id, CancellationToken ct = default)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        await using var c = new NpgsqlCommand($"SELECT {Ses.Id}, {Ses.BankAccountId}, {Ses.Status}, {Ses.OpenedBy}, {Ses.OpenedAtUtc}, {Ses.ClosedBy}, {Ses.ClosedAtUtc}, {Ses.Revision}, {Ses.ReviewedBy} FROM {Ses.Table} WHERE {Ses.Id} = @id", conn);
        c.Parameters.AddWithValue("id", id);
        await using var r = await c.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? new ReconciliationSessionView(r.GetGuid(0), r.GetGuid(1), r.GetInt16(2) == 1, r.GetGuid(3), r.GetFieldValue<DateTimeOffset>(4), r.IsDBNull(5) ? null : r.GetGuid(5), r.IsDBNull(6) ? null : r.GetFieldValue<DateTimeOffset>(6), r.GetInt64(7), r.IsDBNull(8) ? null : r.GetGuid(8)) : null;
    }

    public async Task<BankMatchView?> GetMatchAsync(Guid companyId, Guid id, CancellationToken ct = default)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        await using var c = new NpgsqlCommand($"SELECT {Mat.Id}, {Mat.SessionId}, {Mat.StatementLineId}, {Mat.JournalLineId}, {Mat.MatchedAmount}, {Mat.MatchedBy}, {Mat.MatchedAtUtc}, {Mat.VoidedBy}, {Mat.VoidedAtUtc} FROM {Mat.Table} WHERE {Mat.Id} = @id", conn);
        c.Parameters.AddWithValue("id", id);
        await using var r = await c.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? new BankMatchView(r.GetGuid(0), r.GetGuid(1), r.GetGuid(2), r.GetGuid(3), r.GetDecimal(4), r.GetGuid(5), r.GetFieldValue<DateTimeOffset>(6), r.IsDBNull(7) ? null : r.GetGuid(7), r.IsDBNull(8) ? null : r.GetFieldValue<DateTimeOffset>(8)) : null;
    }

    /// <summary>
    /// FIN-12 (LW-M14 N-E-1): the ACTIVE (not voided) matches of ONE session of ONE bank account, in the deterministic order matched-at then id. Scope is applied in the WHERE clause (session AND bank account of the match row), never after the read; a session id of another bank account yields nothing. Read only.
    /// </summary>
    public async Task<IReadOnlyList<BankMatchView>> ListMatchesAsync(Guid companyId, Guid bankAccountId, Guid sessionId, CancellationToken ct = default)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        await using var c = new NpgsqlCommand($"SELECT {Mat.Id}, {Mat.SessionId}, {Mat.StatementLineId}, {Mat.JournalLineId}, {Mat.MatchedAmount}, {Mat.MatchedBy}, {Mat.MatchedAtUtc}, {Mat.VoidedBy}, {Mat.VoidedAtUtc} FROM {Mat.Table} WHERE {Mat.SessionId} = @s AND {Mat.BankAccountId} = @a AND {Mat.VoidedAtUtc} IS NULL ORDER BY {Mat.MatchedAtUtc}, {Mat.Id}", conn);
        c.Parameters.AddWithValue("s", sessionId);
        c.Parameters.AddWithValue("a", bankAccountId);
        var list = new List<BankMatchView>();
        await using var r = await c.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) list.Add(new BankMatchView(r.GetGuid(0), r.GetGuid(1), r.GetGuid(2), r.GetGuid(3), r.GetDecimal(4), r.GetGuid(5), r.GetFieldValue<DateTimeOffset>(6), r.IsDBNull(7) ? null : r.GetGuid(7), r.IsDBNull(8) ? null : r.GetFieldValue<DateTimeOffset>(8)));
        return list;
    }

    /// <summary>
    /// C2 R-4: the original import of a file of ONE bank account, found by the file hash the server computed itself (the identity UNIQUE (bank account, file hash)). Company and bank account are applied in the WHERE clause. Null when there is none.
    /// </summary>
    public async Task<StatementImportRef?> FindImportByFileAsync(Guid companyId, Guid bankAccountId, string fileSha256, CancellationToken ct = default)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        await using var c = new NpgsqlCommand($"SELECT {Imp.Id}, {Imp.ImportedAtUtc} FROM {Imp.Table} WHERE {Imp.BankAccountId} = @a AND {Imp.FileSha256} = @h", conn);
        c.Parameters.AddWithValue("a", bankAccountId);
        c.Parameters.AddWithValue("h", fileSha256);
        await using var r = await c.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? new StatementImportRef(r.GetGuid(0), r.GetFieldValue<DateTimeOffset>(1)) : null;
    }

    /// <summary>C2 R-1: the id of the OPEN session of the bank account (at most one exists: unique partial index), or null.</summary>
    public async Task<Guid?> FindOpenSessionIdAsync(Guid companyId, Guid bankAccountId, CancellationToken ct = default)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        await using var c = new NpgsqlCommand($"SELECT {Ses.Id} FROM {Ses.Table} WHERE {Ses.BankAccountId} = @a AND {Ses.Status} = 1", conn);
        c.Parameters.AddWithValue("a", bankAccountId);
        return await c.ExecuteScalarAsync(ct) is Guid id ? id : null;
    }

    /// <summary>
    /// C2 R-2: date and reference of both lines of the ACTIVE matches of one session of one bank account (same scope as <see cref="ListMatchesAsync"/>: session AND bank account in the WHERE clause, voided matches excluded). The reference of a journal line is the number of its journal entry.
    /// </summary>
    public async Task<IReadOnlyList<MatchLineInfo>> ListMatchLinesAsync(Guid companyId, Guid bankAccountId, Guid sessionId, CancellationToken ct = default)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        await using var c = new NpgsqlCommand($"SELECT m.{Mat.Id}, l.{Lin.ValueDate}, l.{Lin.Reference}, e.{JE.Date}, e.{JE.Number} FROM {Mat.Table} m " +
            $"JOIN {Lin.Table} l ON l.{Lin.Id} = m.{Mat.StatementLineId} JOIN {JL.Table} j ON j.{JL.Id} = m.{Mat.JournalLineId} JOIN {JE.Table} e ON e.{JE.Id} = j.{JL.Entry} " +
            $"WHERE m.{Mat.SessionId} = @s AND m.{Mat.BankAccountId} = @a AND m.{Mat.VoidedAtUtc} IS NULL ORDER BY m.{Mat.MatchedAtUtc}, m.{Mat.Id}", conn);
        c.Parameters.AddWithValue("s", sessionId);
        c.Parameters.AddWithValue("a", bankAccountId);
        var list = new List<MatchLineInfo>();
        await using var r = await c.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) list.Add(new MatchLineInfo(r.GetGuid(0), r.GetFieldValue<DateOnly>(1), r.IsDBNull(2) ? null : r.GetString(2), r.GetFieldValue<DateOnly>(3), r.IsDBNull(4) ? null : r.GetString(4)));
        return list;
    }

    /// <summary>Matchable statement lines of the account (accepted, or held and accepted by a reviewer; never duplicates or undecided held lines) with their UNMATCHED remainder (signed like the statement), for <see cref="StatementMatcher"/>. Fully matched lines are absent.</summary>
    public async Task<IReadOnlyList<StatementLine>> UnmatchedStatementLinesAsync(Guid companyId, Guid bankAccountId, CancellationToken ct = default)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        await using var c = new NpgsqlCommand($"SELECT l.{Lin.Id}, l.{Lin.ValueDate}, l.{Lin.Amount} - sign(l.{Lin.Amount}) * coalesce((SELECT sum(m.{Mat.MatchedAmount}) FROM {Mat.Table} m WHERE m.{Mat.StatementLineId} = l.{Lin.Id} AND m.{Mat.VoidedAtUtc} IS NULL), 0), btrim(l.{Lin.Currency}), l.{Lin.Reference} " +
            $"FROM {Lin.Table} l WHERE l.{Lin.BankAccountId} = @a AND (l.{Lin.Disposition} = 1 OR (l.{Lin.Disposition} = 3 AND EXISTS (SELECT 1 FROM {Rev.Table} r WHERE r.{Rev.StatementLineId} = l.{Lin.Id} AND r.{Rev.Decision} = 1))) ORDER BY l.{Lin.ValueDate}, l.{Lin.Id}", conn);
        c.Parameters.AddWithValue("a", bankAccountId);
        var list = new List<StatementLine>();
        await using var r = await c.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) { var rem = r.GetDecimal(2); if (rem != 0) list.Add(new StatementLine(r.GetGuid(0), r.GetFieldValue<DateOnly>(1), rem, r.GetString(3), r.IsDBNull(4) ? null : r.GetString(4))); }
        return list;
    }

    /// <summary>POSTED ledger lines on the general-ledger account of the bank account with their unmatched remainder (signed), for <see cref="StatementMatcher"/>.</summary>
    public async Task<IReadOnlyList<LedgerCandidate>> UnmatchedLedgerLinesAsync(Guid companyId, Guid bankAccountId, CancellationToken ct = default)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        await using var c = new NpgsqlCommand($"SELECT j.{JL.Id}, e.{JE.Date}, (j.{JL.Debit} - j.{JL.Credit}) - sign(j.{JL.Debit} - j.{JL.Credit}) * coalesce((SELECT sum(m.{Mat.MatchedAmount}) FROM {Mat.Table} m WHERE m.{Mat.JournalLineId} = j.{JL.Id} AND m.{Mat.VoidedAtUtc} IS NULL), 0), btrim(j.{JL.Cur}), e.{JE.Number} " +
            $"FROM {JL.Table} j JOIN {JE.Table} e ON e.{JE.Id} = j.{JL.Entry} JOIN {CA.Table} a ON a.{CA.AccountId} = j.{JL.Account} " +
            $"WHERE a.{CA.Id} = @a AND e.{JE.Status} = 4 AND j.{JL.Debit} <> j.{JL.Credit} ORDER BY e.{JE.Date}, j.{JL.Id}", conn);
        c.Parameters.AddWithValue("a", bankAccountId);
        var list = new List<LedgerCandidate>();
        await using var r = await c.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) { var rem = r.GetDecimal(2); if (rem != 0) list.Add(new LedgerCandidate(r.GetGuid(0), r.GetFieldValue<DateOnly>(1), rem, r.GetString(3), r.IsDBNull(4) ? null : r.GetString(4))); }
        return list;
    }
}
