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
using Mat = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BankMatch;
using JL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalLine;
using JE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;

namespace Hasm.Infrastructure.BankReconciliation;

public sealed record StatementLineInput(DateOnly ValueDate, decimal Amount, string Currency, string? Reference, string? ExternalId);
/// <summary>SkippedLineNos: the 1-based positions of the supplied lines that PostgreSQL did NOT create because an identical line (same date, amount, currency, reference, external id and occurrence) already exists for the account. Never silent: the caller must show them for review (owner question B-Q1 of the package).</summary>
public sealed record StatementImportResult(Guid ImportId, int Supplied, int Created, int DuplicatesSkipped, IReadOnlyList<int> SkippedLineNos);
public sealed record ReconciliationSessionView(Guid Id, Guid BankAccountId, bool IsOpen, Guid OpenedBy, DateTimeOffset OpenedAtUtc, Guid? ClosedBy, DateTimeOffset? ClosedAtUtc, long Revision);
public sealed record BankMatchView(Guid Id, Guid SessionId, Guid StatementLineId, Guid JournalLineId, decimal MatchedAmount, Guid MatchedBy, DateTimeOffset MatchedAtUtc, Guid? VoidedBy, DateTimeOffset? VoidedAtUtc);

public static class BankReconciliationAuditEvents
{
    public const short StatementImported = 2510;
    public const short SessionOpened = 2511;
    public const short SessionClosed = 2512;
    public const short MatchCreated = 2513;
    public const short MatchVoided = 2514;
}

/// <summary>
/// Phase 3.20 slice (a): statement import with duplicate protection, reconciliation sessions and matches (company migration of tools/schema/company-0074-bank-reconciliation.cjs; NOT AUTHORIZED, branch only). INERT: nothing calls
/// it in production; it posts NOTHING and writes off NOTHING (differences, fees and adjustments are separate approved documents, an open owner question), has no tolerance and no bank file parser (formats are an open owner question: the
/// caller supplies already-parsed lines). <b>No authorization here by design</b>: the later management slice wraps it. PostgreSQL judges every invariant (see the migration); this service never trusts itself for them.
/// </summary>
public sealed class BankReconciliationService(CompanyDatabaseResolver resolver, CompanyAuditedTransactions transactions, TimeProvider clock)
{
    public const int MaxLinesPerImport = 10000;

    /// <summary>The duplicate key of a statement line, exactly as PostgreSQL recomputes it (sha256 of the length-prefixed fields date, amount (4 decimals), currency, reference, external id, occurrence).</summary>
    public static string DedupKey(DateOnly date, decimal amount, string currency, string? reference, string? externalId, int occurrence)
    {
        // every field is written as <UTF-8 byte length>:<value> (unambiguous, permanent; the same encoding as the PostgreSQL guard)
        var sb = new StringBuilder();
        foreach (var f in new[] { date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), amount.ToString("0.0000", CultureInfo.InvariantCulture), currency, reference ?? "", externalId ?? "", occurrence.ToString(CultureInfo.InvariantCulture) })
            sb.Append(Encoding.UTF8.GetByteCount(f).ToString(CultureInfo.InvariantCulture)).Append(':').Append(f);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString()))).ToLowerInvariant();
    }

    /// <summary>The SHA-256 (lower-case hex) of the statement file bytes, the identity of an import.</summary>
    public static string FileHash(ReadOnlySpan<byte> file) => Convert.ToHexString(SHA256.HashData(file)).ToLowerInvariant();

    private sealed class Abort(ConfigStatus status, string code) : Exception(code) { public ConfigStatus Status { get; } = status; }
    private static ConfigResult<T> Failed<T>(Abort a) => ConfigResult<T>.Fail(a.Status, a.Message);

    /// <summary>Maps a PostgreSQL refusal to a stable code. Unknown refusals stay a generic conflict (never the raw message).</summary>
    private static Abort Map(PostgresException ex)
    {
        if (ex.SqlState == PostgresErrorCodes.UniqueViolation) return new Abort(ConfigStatus.Conflict, "statement_file_already_imported");
        if (ex.SqlState == PostgresErrorCodes.ForeignKeyViolation) return new Abort(ConfigStatus.NotFound, "reference_not_found");
        var m = ex.MessageText;
        string code = m switch
        {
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
    /// Imports already-parsed statement lines of ONE bank account. The same file (hash) is refused; lines that already exist (same date, amount, currency, reference, external id and occurrence) are skipped silently and counted, so an overlapping
    /// statement creates no duplicate. Identical lines inside one file are legitimate and get ascending occurrence indexes.
    /// </summary>
    public async Task<ConfigResult<StatementImportResult>> ImportAsync(Guid actor, Guid companyId, Guid bankAccountId, string fileSha256, IReadOnlyList<StatementLineInput> lines, CancellationToken ct = default)
    {
        if (actor == Guid.Empty || bankAccountId == Guid.Empty || lines is null || lines.Count is 0 or > MaxLinesPerImport || fileSha256 is null || fileSha256.Length != 64 || !fileSha256.All(ch => ch is (>= '0' and <= '9') or (>= 'a' and <= 'f')))
            return ConfigResult<StatementImportResult>.Fail(ConfigStatus.Invalid, "statement_invalid");
        var prepared = new List<(StatementLineInput L, string? Ref, string? Ext, int Occurrence, string Key)>();
        var seen = new Dictionary<string, int>();
        foreach (var l in lines)
        {
            string? r = string.IsNullOrWhiteSpace(l.Reference) ? null : l.Reference.Trim(), e = string.IsNullOrWhiteSpace(l.ExternalId) ? null : l.ExternalId.Trim();
            if (l.Amount == 0 || decimal.Round(l.Amount, 4) != l.Amount || Math.Abs(l.Amount) >= 1e16m /* 16 integer digits = numeric(20,4) = the PostgreSQL key format */ || l.Currency is not { Length: 3 } || !l.Currency.All(ch => ch is >= 'A' and <= 'Z') || (r?.Length ?? 0) > 200 || (e?.Length ?? 0) > 200)
                return ConfigResult<StatementImportResult>.Fail(ConfigStatus.Invalid, "statement_line_invalid");
            var basis = DedupKey(l.ValueDate, l.Amount, l.Currency, r, e, 0);   // the same unambiguous encoding groups identical lines
            var occ = seen.TryGetValue(basis, out var n) ? n + 1 : 1;
            seen[basis] = occ;
            prepared.Add((l, r, e, occ, DedupKey(l.ValueDate, l.Amount, l.Currency, r, e, occ)));
        }
        try
        {
            return ConfigResult<StatementImportResult>.Ok(await transactions.ExecuteAsync(companyId, async work =>
            {
                var importId = Guid.NewGuid();
                try
                {
                    await using (var ins = new NpgsqlCommand($"INSERT INTO {Imp.Table} ({Imp.Id}, {Imp.BankAccountId}, {Imp.FileSha256}, {Imp.LineCount}, {Imp.ImportedBy}, {Imp.ImportedAtUtc}) VALUES (@id, @a, @h, @n, @by, @now)", work.Connection, work.Transaction))
                    {
                        ins.Parameters.AddWithValue("id", importId); ins.Parameters.AddWithValue("a", bankAccountId); ins.Parameters.AddWithValue("h", fileSha256); ins.Parameters.AddWithValue("n", prepared.Count);
                        ins.Parameters.AddWithValue("by", actor); ins.Parameters.AddWithValue("now", clock.GetUtcNow());
                        await ins.ExecuteNonQueryAsync(ct);
                    }
                    var created = 0; var skipped = new List<int>();
                    for (var i = 0; i < prepared.Count; i++)
                    {
                        var p = prepared[i];
                        await using var li = new NpgsqlCommand($"INSERT INTO {Lin.Table} ({Lin.Id}, {Lin.ImportId}, {Lin.BankAccountId}, {Lin.LineNo}, {Lin.ValueDate}, {Lin.Amount}, {Lin.Currency}, {Lin.Reference}, {Lin.ExternalId}, {Lin.Occurrence}, {Lin.DedupKey}) " +
                            $"VALUES (@id, @imp, @a, @no, @d, @amt, @cur, @ref, @ext, @occ, @key) ON CONFLICT ({Lin.BankAccountId}, {Lin.DedupKey}) DO NOTHING", work.Connection, work.Transaction);
                        li.Parameters.AddWithValue("id", Guid.NewGuid()); li.Parameters.AddWithValue("imp", importId); li.Parameters.AddWithValue("a", bankAccountId); li.Parameters.AddWithValue("no", i + 1);
                        li.Parameters.AddWithValue("d", p.L.ValueDate); li.Parameters.AddWithValue("amt", p.L.Amount); li.Parameters.AddWithValue("cur", p.L.Currency);
                        li.Parameters.AddWithValue("ref", (object?)p.Ref ?? DBNull.Value); li.Parameters.AddWithValue("ext", (object?)p.Ext ?? DBNull.Value);
                        li.Parameters.AddWithValue("occ", p.Occurrence); li.Parameters.AddWithValue("key", p.Key);
                        var n = await li.ExecuteNonQueryAsync(ct); created += n; if (n == 0) skipped.Add(i + 1);
                    }
                    await work.AppendAuditAsync(new AuditEventData(BankReconciliationAuditEvents.StatementImported, ActorUserId: actor, SubjectId: importId,
                        Detail: $"bank statement imported id={importId:N} account={bankAccountId:N} file={fileSha256[..16]} lines={prepared.Count} created={created} duplicates={prepared.Count - created}"), ct);
                    return new StatementImportResult(importId, prepared.Count, created, prepared.Count - created, skipped);
                }
                catch (PostgresException ex) { throw Map(ex); }
            }, ct));
        }
        catch (Abort a) { return Failed<StatementImportResult>(a); }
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

    public async Task<ConfigResult<ReconciliationSessionView>> CloseSessionAsync(Guid actor, Guid companyId, Guid sessionId, long expectedRevision, CancellationToken ct = default)
    {
        if (actor == Guid.Empty || sessionId == Guid.Empty) return ConfigResult<ReconciliationSessionView>.Fail(ConfigStatus.Invalid, "session_invalid");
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
        await using var c = new NpgsqlCommand($"SELECT {Ses.Id}, {Ses.BankAccountId}, {Ses.Status}, {Ses.OpenedBy}, {Ses.OpenedAtUtc}, {Ses.ClosedBy}, {Ses.ClosedAtUtc}, {Ses.Revision} FROM {Ses.Table} WHERE {Ses.Id} = @id", conn);
        c.Parameters.AddWithValue("id", id);
        await using var r = await c.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? new ReconciliationSessionView(r.GetGuid(0), r.GetGuid(1), r.GetInt16(2) == 1, r.GetGuid(3), r.GetFieldValue<DateTimeOffset>(4), r.IsDBNull(5) ? null : r.GetGuid(5), r.IsDBNull(6) ? null : r.GetFieldValue<DateTimeOffset>(6), r.GetInt64(7)) : null;
    }

    public async Task<BankMatchView?> GetMatchAsync(Guid companyId, Guid id, CancellationToken ct = default)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        await using var c = new NpgsqlCommand($"SELECT {Mat.Id}, {Mat.SessionId}, {Mat.StatementLineId}, {Mat.JournalLineId}, {Mat.MatchedAmount}, {Mat.MatchedBy}, {Mat.MatchedAtUtc}, {Mat.VoidedBy}, {Mat.VoidedAtUtc} FROM {Mat.Table} WHERE {Mat.Id} = @id", conn);
        c.Parameters.AddWithValue("id", id);
        await using var r = await c.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? new BankMatchView(r.GetGuid(0), r.GetGuid(1), r.GetGuid(2), r.GetGuid(3), r.GetDecimal(4), r.GetGuid(5), r.GetFieldValue<DateTimeOffset>(6), r.IsDBNull(7) ? null : r.GetGuid(7), r.IsDBNull(8) ? null : r.GetFieldValue<DateTimeOffset>(8)) : null;
    }

    /// <summary>Statement lines of the account with their UNMATCHED remainder (signed like the statement), for <see cref="StatementMatcher"/>. Fully matched lines are absent.</summary>
    public async Task<IReadOnlyList<StatementLine>> UnmatchedStatementLinesAsync(Guid companyId, Guid bankAccountId, CancellationToken ct = default)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        await using var c = new NpgsqlCommand($"SELECT l.{Lin.Id}, l.{Lin.ValueDate}, l.{Lin.Amount} - sign(l.{Lin.Amount}) * coalesce((SELECT sum(m.{Mat.MatchedAmount}) FROM {Mat.Table} m WHERE m.{Mat.StatementLineId} = l.{Lin.Id} AND m.{Mat.VoidedAtUtc} IS NULL), 0), btrim(l.{Lin.Currency}), l.{Lin.Reference} " +
            $"FROM {Lin.Table} l WHERE l.{Lin.BankAccountId} = @a ORDER BY l.{Lin.ValueDate}, l.{Lin.Id}", conn);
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
