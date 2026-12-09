using System.Globalization;
using System.Text;
using Hasm.Infrastructure.Access;
using Npgsql;
using NpgsqlTypes;
using N = Hasm.Infrastructure.SystemDatabase.SystemSchema.PersonalNote;

namespace Hasm.Infrastructure.Notes;

/// <summary>A note as listed: no body (the list never carries the text). <see cref="CompanyId"/> is null for a note that is not tied to a company.</summary>
public sealed record PersonalNoteSummary(Guid Id, string Title, Guid? CompanyId, int BodyLength, long Revision, DateTimeOffset CreatedAtUtc, DateTimeOffset UpdatedAtUtc);

/// <summary>One note with its text.</summary>
public sealed record PersonalNoteView(Guid Id, string Title, string Body, Guid? CompanyId, long Revision, DateTimeOffset CreatedAtUtc, DateTimeOffset UpdatedAtUtc);

/// <summary>Which of the caller's notes a list addresses. All members null/false = every visible note of the caller.</summary>
/// <summary><paramref name="HiddenCompanies"/>: companies whose rows are never served to this caller (C-1: the company's MFA policy requires MFA of a session that carries no proof); null or empty = none.</summary>
public sealed record PersonalNoteFilter(Guid? CompanyId, bool GlobalOnly, IReadOnlyCollection<Guid>? HiddenCompanies = null);

/// <summary>
/// Limits of personal notes (D-306). Conservative defaults; the maxima are the table's own bounds (title 200 characters, body at most 15000 characters = 60000 bytes) and cannot be raised by configuration.
/// </summary>
public sealed record PersonalNoteLimits(int MaxNotesPerUser = PersonalNoteLimits.DefaultMaxNotes, int MaxBodyChars = PersonalNoteLimits.HardMaxBodyChars)
{
    public const int MaxTitleChars = 200;
    public const int HardMaxBodyChars = 15000;
    public const int DefaultMaxNotes = 500;
    public const int HardMaxNotes = 5000;

    /// <summary>The configured limits clamped into their hard bounds (a value out of range or absent falls back to the default or the bound).</summary>
    public PersonalNoteLimits Clamped() => new(Math.Clamp(MaxNotesPerUser, 1, HardMaxNotes), Math.Clamp(MaxBodyChars, 1, HardMaxBodyChars));
}

/// <summary>
/// Private personal notes in the SYSTEM database (owner decision of 2026-11-30 P2, D-296; design D-306). A note belongs to ONE user and optionally to a company. EVERY method takes the user id of the authenticated principal and the id of the
/// user is part of every WHERE clause and INSERT, so no other user (and no administrator, who has no endpoint and no query for it) can read or change a note; a note of another user and an unknown note are the same NotFound.
/// A company-scoped note requires the user to be an ACTIVE member of that company when it is created, read, changed or deleted (the same definition as the preferences: <c>AccessService.ActiveMemberExistsSql</c>); notes of a company the user has left are
/// kept but never served. Each note has its own revision (optimistic concurrency, If-Match). Notes are not accounting or inventory records and nothing here touches either. The text is never logged and never written to the audit trail
/// (no audit event exists for notes: the audit policy covers security, access and accounting events; the content would defeat the privacy requirement). Writes of one user are serialised by a per-user transaction lock, which makes the cap exact.
/// </summary>
public sealed class PersonalNoteService(Func<string> connectionStringFactory, TimeProvider clock, PersonalNoteLimits? limits = null) : IAsyncDisposable
{
    public PersonalNoteService(string connectionString, TimeProvider clock, PersonalNoteLimits? limits = null) : this(() => connectionString, clock, limits) { }

    private readonly Lazy<NpgsqlDataSource> dataSource = new(() => NpgsqlDataSource.Create(connectionStringFactory()));
    private readonly PersonalNoteLimits limit = (limits ?? new PersonalNoteLimits()).Clamped();
    public ValueTask DisposeAsync() => dataSource.IsValueCreated ? dataSource.Value.DisposeAsync() : ValueTask.CompletedTask;

    private static readonly string FullColumns = $"{N.Id}, {N.Title}, {N.Body}, {N.CompanyId}, {N.Revision}, {N.CreatedAtUtc}, {N.UpdatedAtUtc}";

    private static PersonalNoteView ReadFull(NpgsqlDataReader r) =>
        new(r.GetGuid(0), r.GetString(1), r.GetString(2), r.IsDBNull(3) ? null : r.GetGuid(3), r.GetInt64(4), r.GetFieldValue<DateTimeOffset>(5), r.GetFieldValue<DateTimeOffset>(6));

    /// <summary>A row is VISIBLE when it is not tied to a company or its company is one the user is an active member of.</summary>
    private static string VisibleSql(string alias) =>
        $"({alias}.{N.CompanyId} IS NULL OR {AccessService.ActiveMemberExistsSql($"{alias}.{N.UserId}", $"{alias}.{N.CompanyId}")})";

    /// <summary>C-1: the rows of the companies in parameter <c>@hidden</c> (uuid[]) are not visible either (a company whose MFA policy the session does not satisfy).</summary>
    private static string VisibleSql(string alias, bool withHidden) => withHidden ? $"{VisibleSql(alias)} AND ({alias}.{N.CompanyId} IS NULL OR {alias}.{N.CompanyId} <> ALL(@hidden))" : VisibleSql(alias);
    private static bool Any(IReadOnlyCollection<Guid>? hidden) => hidden is { Count: > 0 };

    private static AccessResult<T> Bad<T>(string code) => AccessResult<T>.Fail(AccessStatus.Invalid, code);
    private static AccessResult<T> NotFound<T>() => AccessResult<T>.Fail(AccessStatus.NotFound, "note_not_found");

    /// <summary>
    /// Clean text: valid UTF-16 (no unpaired surrogate) and, judged per code point, none of control characters (a line feed, carriage return and tab are kept in the body only), format characters other than the Arabic and
    /// directional marks (U+200E, U+200F, U+061C) and the joiners U+200C (zero width non-joiner: Persian, Urdu) and U+200D (zero width joiner: emoji sequences), line or paragraph separators, private use, unassigned and noncharacter code points. Letters of every script (Arabic included), digits, marks, symbols and emoji are kept.
    /// </summary>
    internal static bool CleanText(string s, bool allowLayout)
    {
        for (var i = 0; i < s.Length;)
        {
            if (!Rune.TryGetRuneAt(s, i, out var r)) return false;
            i += r.Utf16SequenceLength;
            if (allowLayout && r.Value is 0x0A or 0x0D or 0x09) continue;
            if (r.Value is >= 0xFDD0 and <= 0xFDEF || (r.Value & 0xFFFE) == 0xFFFE) return false;
            if (r.Value is 0x200E or 0x200F or 0x061C or 0x200C or 0x200D) continue;
            if (Rune.GetUnicodeCategory(r) is UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator
                or UnicodeCategory.PrivateUse or UnicodeCategory.OtherNotAssigned or UnicodeCategory.Surrogate) return false;
        }
        return true;
    }

    /// <summary>Title: trimmed, 1 to 200 characters, one line. Body: at most the configured characters. Returns the failure code or null (the title is returned trimmed).</summary>
    private string? CheckText(string? title, string? body, out string cleanTitle)
    {
        cleanTitle = (title ?? "").Trim();
        if (cleanTitle.Length == 0) return "title_required";
        if (cleanTitle.Length > PersonalNoteLimits.MaxTitleChars) return "title_too_long";
        if (body is null) return "invalid_body";
        if (body.Length > limit.MaxBodyChars) return "body_too_long";
        return CleanText(cleanTitle, false) && CleanText(body, true) ? null : "invalid_text";
    }

    private static async Task<bool> MemberAsync(NpgsqlConnection conn, NpgsqlTransaction? tx, Guid userId, Guid? companyId, CancellationToken ct)
        => companyId is not { } c || await AccessService.IsActiveMemberAsync(conn, tx, userId, c, ct);

    // ---------------------------------------------------------------- list

    /// <summary>The caller's visible notes (without text), most recently changed first. Naming a company the user cannot access is Forbidden.</summary>
    public async Task<AccessResult<IReadOnlyList<PersonalNoteSummary>>> ListAsync(Guid userId, PersonalNoteFilter filter, CancellationToken ct = default)
    {
        if ((filter.GlobalOnly && filter.CompanyId is not null) || filter.CompanyId == Guid.Empty) return Bad<IReadOnlyList<PersonalNoteSummary>>("invalid_scope");
        await using var conn = await dataSource.Value.OpenConnectionAsync(ct);
        if (!await MemberAsync(conn, null, userId, filter.CompanyId, ct)) return AccessResult<IReadOnlyList<PersonalNoteSummary>>.Fail(AccessStatus.Forbidden, "forbidden");
        var sql = new StringBuilder($"SELECT n.{N.Id}, n.{N.Title}, n.{N.CompanyId}, char_length(n.{N.Body}), n.{N.Revision}, n.{N.CreatedAtUtc}, n.{N.UpdatedAtUtc} FROM {N.Table} n WHERE n.{N.UserId} = @u AND {VisibleSql("n", Any(filter.HiddenCompanies))}");
        await using var cmd = new NpgsqlCommand { Connection = conn };
        cmd.Parameters.AddWithValue("u", userId);
        if (Any(filter.HiddenCompanies)) cmd.Parameters.AddWithValue("hidden", filter.HiddenCompanies!.ToArray());
        if (filter.GlobalOnly) sql.Append($" AND n.{N.CompanyId} IS NULL");
        if (filter.CompanyId is { } c) { sql.Append($" AND n.{N.CompanyId} = @c"); cmd.Parameters.AddWithValue("c", c); }
        sql.Append($" ORDER BY n.{N.UpdatedAtUtc} DESC, n.{N.Id}");
        cmd.CommandText = sql.ToString();
        var list = new List<PersonalNoteSummary>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            list.Add(new PersonalNoteSummary(r.GetGuid(0), r.GetString(1), r.IsDBNull(2) ? null : r.GetGuid(2), r.GetInt32(3), r.GetInt64(4), r.GetFieldValue<DateTimeOffset>(5), r.GetFieldValue<DateTimeOffset>(6)));
        return AccessResult<IReadOnlyList<PersonalNoteSummary>>.Ok(list);
    }

    // ---------------------------------------------------------------- get

    public async Task<AccessResult<PersonalNoteView>> GetAsync(Guid userId, Guid id, IReadOnlyCollection<Guid>? hidden = null, CancellationToken ct = default)
    {
        await using var conn = await dataSource.Value.OpenConnectionAsync(ct);
        return await FindAsync(conn, null, userId, id, false, ct, hidden) is { } v ? AccessResult<PersonalNoteView>.Ok(v) : NotFound<PersonalNoteView>();
    }

    /// <summary>The caller's own, visible note. Another user's note, an unknown id and a note of a company the caller has left are all null.</summary>
    private static async Task<PersonalNoteView?> FindAsync(NpgsqlConnection conn, NpgsqlTransaction? tx, Guid userId, Guid id, bool forUpdate, CancellationToken ct, IReadOnlyCollection<Guid>? hidden = null)
    {
        await using var cmd = new NpgsqlCommand(
            $"SELECT {FullColumns} FROM {N.Table} n WHERE n.{N.Id} = @i AND n.{N.UserId} = @u AND {VisibleSql("n", Any(hidden))}{(forUpdate ? " FOR UPDATE OF n" : "")}", conn, tx);
        if (Any(hidden)) cmd.Parameters.AddWithValue("hidden", hidden!.ToArray());
        cmd.Parameters.AddWithValue("i", id);
        cmd.Parameters.AddWithValue("u", userId);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? ReadFull(r) : null;
    }

    // ---------------------------------------------------------------- create

    /// <summary>Creates a note owned by <paramref name="userId"/>; a company-scoped note requires active membership (Forbidden otherwise). Past the per-user cap of VISIBLE notes: Conflict note_limit (notes hidden because the company was left are kept, not counted and not served).</summary>
    public async Task<AccessResult<PersonalNoteView>> CreateAsync(Guid userId, Guid? companyId, string? title, string? body, CancellationToken ct = default)
    {
        if (companyId == Guid.Empty) return Bad<PersonalNoteView>("invalid_scope");
        if (CheckText(title, body, out var cleanTitle) is { } bad) return Bad<PersonalNoteView>(bad);
        await using var conn = await dataSource.Value.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        if (!await MemberAsync(conn, tx, userId, companyId, ct)) return AccessResult<PersonalNoteView>.Fail(AccessStatus.Forbidden, "forbidden");
        await LockUserAsync(conn, tx, userId, ct);
        await using (var count = new NpgsqlCommand($"SELECT count(*) FROM {N.Table} n WHERE n.{N.UserId} = @u AND {VisibleSql("n")}", conn, tx))
        {
            count.Parameters.AddWithValue("u", userId);
            if ((long)(await count.ExecuteScalarAsync(ct))! >= limit.MaxNotesPerUser) return AccessResult<PersonalNoteView>.Fail(AccessStatus.Conflict, "note_limit");
        }
        var id = Guid.NewGuid();
        var now = clock.GetUtcNow();
        await using (var ins = new NpgsqlCommand(
            $"INSERT INTO {N.Table} ({N.Id}, {N.UserId}, {N.CompanyId}, {N.Title}, {N.Body}, {N.Revision}, {N.CreatedAtUtc}, {N.UpdatedAtUtc}) VALUES (@i, @u, @c, @t, @b, 1, @n, @n)", conn, tx))
        {
            ins.Parameters.AddWithValue("i", id);
            ins.Parameters.AddWithValue("u", userId);
            ins.Parameters.Add(new NpgsqlParameter("c", NpgsqlDbType.Uuid) { Value = (object?)companyId ?? DBNull.Value });
            ins.Parameters.AddWithValue("t", cleanTitle);
            ins.Parameters.AddWithValue("b", body!);
            ins.Parameters.AddWithValue("n", now);
            await ins.ExecuteNonQueryAsync(ct);
        }
        var stored = (await FindAsync(conn, tx, userId, id, false, ct))!;
        await tx.CommitAsync(ct);
        return AccessResult<PersonalNoteView>.Ok(stored);
    }

    // ---------------------------------------------------------------- update

    /// <summary>Replaces title and text. <paramref name="expectedRevision"/> is mandatory (absent: PreconditionRequired; mismatch: PreconditionFailed with the current revision). Owner and company never change.</summary>
    public async Task<AccessResult<PersonalNoteView>> UpdateAsync(Guid userId, Guid id, long? expectedRevision, string? title, string? body, CancellationToken ct = default, IReadOnlyCollection<Guid>? hidden = null)
    {
        if (expectedRevision is null) return AccessResult<PersonalNoteView>.Fail(AccessStatus.PreconditionRequired, "precondition_required");
        if (CheckText(title, body, out var cleanTitle) is { } bad) return Bad<PersonalNoteView>(bad);
        await using var conn = await dataSource.Value.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        await LockUserAsync(conn, tx, userId, ct);
        var current = await FindAsync(conn, tx, userId, id, true, ct, hidden);
        if (current is null) return NotFound<PersonalNoteView>();
        if (current.Revision != expectedRevision) return AccessResult<PersonalNoteView>.Stale(current.Revision);
        await using (var upd = new NpgsqlCommand($"UPDATE {N.Table} SET {N.Title} = @t, {N.Body} = @b, {N.Revision} = @r, {N.UpdatedAtUtc} = @n WHERE {N.Id} = @i AND {N.UserId} = @u", conn, tx))
        {
            upd.Parameters.AddWithValue("t", cleanTitle);
            upd.Parameters.AddWithValue("b", body!);
            upd.Parameters.AddWithValue("r", current.Revision + 1);
            upd.Parameters.AddWithValue("n", clock.GetUtcNow());
            upd.Parameters.AddWithValue("i", id);
            upd.Parameters.AddWithValue("u", userId);
            await upd.ExecuteNonQueryAsync(ct);
        }
        var stored = (await FindAsync(conn, tx, userId, id, false, ct))!;
        await tx.CommitAsync(ct);
        return AccessResult<PersonalNoteView>.Ok(stored);
    }

    // ---------------------------------------------------------------- delete

    public async Task<AccessResult<bool>> DeleteAsync(Guid userId, Guid id, long? expectedRevision, CancellationToken ct = default, IReadOnlyCollection<Guid>? hidden = null)
    {
        if (expectedRevision is null) return AccessResult<bool>.Fail(AccessStatus.PreconditionRequired, "precondition_required");
        await using var conn = await dataSource.Value.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        await LockUserAsync(conn, tx, userId, ct);
        var current = await FindAsync(conn, tx, userId, id, true, ct, hidden);
        if (current is null) return NotFound<bool>();
        if (current.Revision != expectedRevision) return AccessResult<bool>.Stale(current.Revision);
        await using var del = new NpgsqlCommand($"DELETE FROM {N.Table} WHERE {N.Id} = @i AND {N.UserId} = @u", conn, tx);
        del.Parameters.AddWithValue("i", id);
        del.Parameters.AddWithValue("u", userId);
        await del.ExecuteNonQueryAsync(ct);
        await tx.CommitAsync(ct);
        return AccessResult<bool>.Ok(true);
    }

    private static async Task LockUserAsync(NpgsqlConnection conn, NpgsqlTransaction tx, Guid userId, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtextextended(@k, 44))", conn, tx);
        cmd.Parameters.AddWithValue("k", "hasm-personal-note:" + userId.ToString("N"));
        await cmd.ExecuteNonQueryAsync(ct);
    }
}
