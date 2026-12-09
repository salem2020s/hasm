using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Hasm.Infrastructure.Access;
using Npgsql;
using NpgsqlTypes;
using M = Hasm.Infrastructure.SystemDatabase.SystemSchema.UserCompanyAccess;
using P = Hasm.Infrastructure.SystemDatabase.SystemSchema.UserPreference;

namespace Hasm.Infrastructure.Preferences;

/// <summary>One stored preference. <see cref="Screen"/> is the empty string when it is not tied to a screen; <see cref="CompanyId"/> is null when it is global.</summary>
public sealed record PreferenceView(string Key, Guid? CompanyId, string Screen, JsonElement Value, long Revision, DateTimeOffset UpdatedAtUtc);

/// <summary>Which of the caller's rows a list or reset addresses. All members null/false = every row of the caller.</summary>
/// <summary><paramref name="HiddenCompanies"/>: companies whose rows are never listed or reset for this caller (C-1: the company's MFA policy requires MFA of a session that carries no proof); null or empty = none.</summary>
public sealed record PreferenceFilter(Guid? CompanyId, string? Screen, bool GlobalOnly, IReadOnlyCollection<Guid>? HiddenCompanies = null);

/// <summary>
/// Persistent per-user preferences in the SYSTEM database (owner decision of 2026-11-30, D-297). EVERY method takes the user id of the authenticated principal and touches only that user's rows
/// (the id is part of every WHERE clause and of every INSERT; nothing is ever addressed by row id), so no user can read or write another user's preferences. Keys, scopes and values are validated
/// against <see cref="UserPreferenceRegistry"/>; a company-scoped preference requires the user to be an ACTIVE member of that company. Each row has its own revision (optimistic concurrency, If-Match).
/// Presentation state only: it has no effect on authorization, accounting or inventory, so it is not audited (the audit policy covers security, access and accounting events). Writes of one user are
/// serialised by a per-user transaction lock, which also makes the row cap exact.
/// </summary>
public sealed class UserPreferenceService(Func<string> connectionStringFactory, TimeProvider clock) : IAsyncDisposable
{
    public UserPreferenceService(string connectionString, TimeProvider clock) : this(() => connectionString, clock) { }

    private readonly Lazy<NpgsqlDataSource> dataSource = new(() => NpgsqlDataSource.Create(connectionStringFactory()));
    public ValueTask DisposeAsync() => dataSource.IsValueCreated ? dataSource.Value.DisposeAsync() : ValueTask.CompletedTask;

    private static readonly JsonSerializerOptions Compact = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private static readonly string Columns = $"{P.PrefKey}, {P.CompanyId}, {P.Screen}, {P.Value}::text, {P.Revision}, {P.UpdatedAtUtc}";

    private static PreferenceView Read(NpgsqlDataReader r)
    {
        using var doc = JsonDocument.Parse(r.GetString(3));
        return new PreferenceView(r.GetString(0), r.IsDBNull(1) ? null : r.GetGuid(1), r.GetString(2), doc.RootElement.Clone(), r.GetInt64(4), r.GetFieldValue<DateTimeOffset>(5));
    }

    /// <summary>A row is VISIBLE when it is global or its company is one the user is an active member of (the same definition as every single-key operation).</summary>
    private static string VisibleSql(string alias) =>
        $"({alias}.{P.CompanyId} IS NULL OR {AccessService.ActiveMemberExistsSql($"{alias}.{P.UserId}", $"{alias}.{P.CompanyId}")})";

    /// <summary>C-1: with hidden companies the rows of <c>@hidden</c> (uuid[]) are excluded as well.</summary>
    private static string VisibleSql(string alias, PreferenceFilter f) => f.HiddenCompanies is { Count: > 0 } ? $"{VisibleSql(alias)} AND ({alias}.{P.CompanyId} IS NULL OR {alias}.{P.CompanyId} <> ALL(@hidden))" : VisibleSql(alias);
    private static void BindHidden(NpgsqlCommand cmd, PreferenceFilter f) { if (f.HiddenCompanies is { Count: > 0 } h) cmd.Parameters.AddWithValue("hidden", h.ToArray()); }

    private static AccessResult<T> Bad<T>(string code) => AccessResult<T>.Fail(AccessStatus.Invalid, code);

    /// <summary>Validates key and scope (no database access). Returns the definition or the failure code.</summary>
    private static string? CheckKeyAndScope(string? key, Guid? companyId, string? screen, out PreferenceKeyDefinition definition)
    {
        definition = null!;
        if (!UserPreferenceRegistry.TryGet(key, out definition)) return "unknown_key";
        return UserPreferenceRegistry.ScopeFits(definition, companyId, screen ?? "") ? null : "invalid_scope";
    }

    private static async Task<bool> MemberAsync(NpgsqlConnection conn, NpgsqlTransaction? tx, Guid userId, Guid? companyId, CancellationToken ct)
        => companyId is not { } c || await AccessService.IsActiveMemberAsync(conn, tx, userId, c, ct);

    // ---------------------------------------------------------------- list

    /// <summary>
    /// The caller's preferences, optionally narrowed by company, screen or global-only. Company-scoped rows of a company the user is no longer an active member of are never returned.
    /// Naming a company the user cannot access is refused (Forbidden).
    /// </summary>
    public async Task<AccessResult<IReadOnlyList<PreferenceView>>> ListAsync(Guid userId, PreferenceFilter filter, CancellationToken ct = default)
    {
        if (filter.GlobalOnly && (filter.CompanyId is not null)) return Bad<IReadOnlyList<PreferenceView>>("invalid_scope");
        if (filter.CompanyId == Guid.Empty || (filter.Screen is { Length: > 0 } s && !UserPreferenceRegistry.ScreenPattern.IsMatch(s))) return Bad<IReadOnlyList<PreferenceView>>("invalid_scope");
        await using var conn = await dataSource.Value.OpenConnectionAsync(ct);
        if (!await MemberAsync(conn, null, userId, filter.CompanyId, ct)) return AccessResult<IReadOnlyList<PreferenceView>>.Fail(AccessStatus.Forbidden, "forbidden");
        var sql = new StringBuilder($"SELECT {Columns} FROM {P.Table} p WHERE p.{P.UserId} = @u");
        sql.Append($" AND {VisibleSql("p", filter)}");
        await using var cmd = new NpgsqlCommand { Connection = conn };
        cmd.Parameters.AddWithValue("u", userId);
        BindHidden(cmd, filter);
        if (filter.GlobalOnly) sql.Append($" AND p.{P.CompanyId} IS NULL AND p.{P.Screen} = ''");
        if (filter.CompanyId is { } c) { sql.Append($" AND p.{P.CompanyId} = @c"); cmd.Parameters.AddWithValue("c", c); }
        if (filter.Screen is { } sc) { sql.Append($" AND p.{P.Screen} = @s"); cmd.Parameters.AddWithValue("s", sc); }
        sql.Append($" ORDER BY p.{P.PrefKey}, p.{P.CompanyId} NULLS FIRST, p.{P.Screen}");
        cmd.CommandText = sql.ToString();
        var list = new List<PreferenceView>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) list.Add(Read(r));
        return AccessResult<IReadOnlyList<PreferenceView>>.Ok(list);
    }

    // ---------------------------------------------------------------- get

    public async Task<AccessResult<PreferenceView>> GetAsync(Guid userId, string? key, Guid? companyId, string? screen, CancellationToken ct = default)
    {
        if (CheckKeyAndScope(key, companyId, screen, out _) is { } bad) return Bad<PreferenceView>(bad);
        await using var conn = await dataSource.Value.OpenConnectionAsync(ct);
        if (!await MemberAsync(conn, null, userId, companyId, ct)) return AccessResult<PreferenceView>.Fail(AccessStatus.Forbidden, "forbidden");
        return await FindAsync(conn, null, userId, key!, companyId, screen ?? "", false, ct) is { } v ? AccessResult<PreferenceView>.Ok(v) : AccessResult<PreferenceView>.Fail(AccessStatus.NotFound, "not_found");
    }

    private static async Task<PreferenceView?> FindAsync(NpgsqlConnection conn, NpgsqlTransaction? tx, Guid userId, string key, Guid? companyId, string screen, bool forUpdate, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand(
            $"SELECT {Columns} FROM {P.Table} WHERE {P.UserId} = @u AND {P.PrefKey} = @k AND {P.CompanyId} IS NOT DISTINCT FROM @c AND {P.Screen} = @s{(forUpdate ? " FOR UPDATE" : "")}", conn, tx);
        cmd.Parameters.AddWithValue("u", userId);
        cmd.Parameters.AddWithValue("k", key);
        cmd.Parameters.Add(new NpgsqlParameter("c", NpgsqlDbType.Uuid) { Value = (object?)companyId ?? DBNull.Value });
        cmd.Parameters.AddWithValue("s", screen);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? Read(r) : null;
    }

    // ---------------------------------------------------------------- put

    /// <summary>
    /// Creates or replaces one preference. <paramref name="expectedRevision"/> is mandatory: 0 means "I expect no row" (create), n >= 1 the revision being replaced. Absent: PreconditionRequired. A mismatch: PreconditionFailed with the current
    /// revision (0 when there is no row). The value is validated against the key's schema and byte limit and stored in compact form.
    /// </summary>
    public async Task<AccessResult<PreferenceView>> PutAsync(Guid userId, string? key, Guid? companyId, string? screen, long? expectedRevision, JsonElement value, CancellationToken ct = default)
    {
        if (CheckKeyAndScope(key, companyId, screen, out var def) is { } bad) return Bad<PreferenceView>(bad);
        if (expectedRevision is null) return AccessResult<PreferenceView>.Fail(AccessStatus.PreconditionRequired, "precondition_required");
        string json;
        try
        {
            // compact, UTF-8 (not \u-escaped) form: what is measured is what PostgreSQL stores (jsonb text adds at most one space per ':' and ','; the table CHECK leaves room for it)
            json = JsonNode.Parse(value.GetRawText())?.ToJsonString(Compact) ?? "null";
            if (Encoding.UTF8.GetByteCount(json) > def.MaxBytes) return Bad<PreferenceView>("value_too_large");
            if (!def.Schema.IsValid(value)) return Bad<PreferenceView>("invalid_value");
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or ArgumentException or FormatException) { return Bad<PreferenceView>("invalid_value"); }   // e.g. an unpaired surrogate: the caller's data, never a 500

        var scopeScreen = screen ?? "";
        await using var conn = await dataSource.Value.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        if (!await MemberAsync(conn, tx, userId, companyId, ct)) return AccessResult<PreferenceView>.Fail(AccessStatus.Forbidden, "forbidden");
        await LockUserAsync(conn, tx, userId, ct);
        var current = await FindAsync(conn, tx, userId, def.Key, companyId, scopeScreen, true, ct);
        if ((current?.Revision ?? 0) != expectedRevision) return AccessResult<PreferenceView>.Stale(current?.Revision ?? 0);
        var now = clock.GetUtcNow();
        long revision;
        if (current is null)
        {
            await using (var count = new NpgsqlCommand($"SELECT count(*) FROM {P.Table} WHERE {P.UserId} = @u", conn, tx))
            {
                count.Parameters.AddWithValue("u", userId);
                if ((long)(await count.ExecuteScalarAsync(ct))! >= UserPreferenceRegistry.MaxRowsPerUser) return AccessResult<PreferenceView>.Fail(AccessStatus.Conflict, "preference_limit");
            }
            revision = 1;
            await using var ins = new NpgsqlCommand(
                $"INSERT INTO {P.Table} ({P.Id}, {P.UserId}, {P.PrefKey}, {P.CompanyId}, {P.Screen}, {P.Value}, {P.Revision}, {P.CreatedAtUtc}, {P.UpdatedAtUtc}) VALUES (@id, @u, @k, @c, @s, @v, 1, @t, @t)", conn, tx);
            ins.Parameters.AddWithValue("id", Guid.NewGuid());
            ins.Parameters.AddWithValue("u", userId);
            ins.Parameters.AddWithValue("k", def.Key);
            ins.Parameters.Add(new NpgsqlParameter("c", NpgsqlDbType.Uuid) { Value = (object?)companyId ?? DBNull.Value });
            ins.Parameters.AddWithValue("s", scopeScreen);
            ins.Parameters.Add(new NpgsqlParameter("v", NpgsqlDbType.Jsonb) { Value = json });
            ins.Parameters.AddWithValue("t", now);
            await ins.ExecuteNonQueryAsync(ct);
        }
        else
        {
            revision = current.Revision + 1;
            await using var upd = new NpgsqlCommand(
                $"UPDATE {P.Table} SET {P.Value} = @v, {P.Revision} = @r, {P.UpdatedAtUtc} = @t WHERE {P.UserId} = @u AND {P.PrefKey} = @k AND {P.CompanyId} IS NOT DISTINCT FROM @c AND {P.Screen} = @s", conn, tx);
            upd.Parameters.Add(new NpgsqlParameter("v", NpgsqlDbType.Jsonb) { Value = json });
            upd.Parameters.AddWithValue("r", revision);
            upd.Parameters.AddWithValue("t", now);
            upd.Parameters.AddWithValue("u", userId);
            upd.Parameters.AddWithValue("k", def.Key);
            upd.Parameters.Add(new NpgsqlParameter("c", NpgsqlDbType.Uuid) { Value = (object?)companyId ?? DBNull.Value });
            upd.Parameters.AddWithValue("s", scopeScreen);
            await upd.ExecuteNonQueryAsync(ct);
        }
        var stored = (await FindAsync(conn, tx, userId, def.Key, companyId, scopeScreen, false, ct))!;
        await tx.CommitAsync(ct);
        return AccessResult<PreferenceView>.Ok(stored);
    }

    // ---------------------------------------------------------------- delete / reset

    /// <summary>Deletes one preference (resets it to the default). If-Match revision mandatory; an absent row is NotFound.</summary>
    public async Task<AccessResult<bool>> DeleteAsync(Guid userId, string? key, Guid? companyId, string? screen, long? expectedRevision, CancellationToken ct = default)
    {
        if (CheckKeyAndScope(key, companyId, screen, out var def) is { } bad) return Bad<bool>(bad);
        if (expectedRevision is null) return AccessResult<bool>.Fail(AccessStatus.PreconditionRequired, "precondition_required");
        await using var conn = await dataSource.Value.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        if (!await MemberAsync(conn, tx, userId, companyId, ct)) return AccessResult<bool>.Fail(AccessStatus.Forbidden, "forbidden");
        await LockUserAsync(conn, tx, userId, ct);
        var current = await FindAsync(conn, tx, userId, def.Key, companyId, screen ?? "", true, ct);
        if (current is null) return AccessResult<bool>.Fail(AccessStatus.NotFound, "not_found");
        if (current.Revision != expectedRevision) return AccessResult<bool>.Stale(current.Revision);
        await using var del = new NpgsqlCommand($"DELETE FROM {P.Table} WHERE {P.UserId} = @u AND {P.PrefKey} = @k AND {P.CompanyId} IS NOT DISTINCT FROM @c AND {P.Screen} = @s", conn, tx);
        del.Parameters.AddWithValue("u", userId);
        del.Parameters.AddWithValue("k", def.Key);
        del.Parameters.Add(new NpgsqlParameter("c", NpgsqlDbType.Uuid) { Value = (object?)companyId ?? DBNull.Value });
        del.Parameters.AddWithValue("s", screen ?? "");
        await del.ExecuteNonQueryAsync(ct);
        await tx.CommitAsync(ct);
        return AccessResult<bool>.Ok(true);
    }

    /// <summary>
    /// Deletes every row of the caller that matches <paramref name="filter"/> (reset a scope). A filter that names nothing is refused: wiping every preference needs an explicit scope. Returns the number of rows deleted.
    /// </summary>
    public async Task<AccessResult<int>> ResetAsync(Guid userId, PreferenceFilter filter, CancellationToken ct = default)
    {
        if (filter is { CompanyId: null, Screen: null, GlobalOnly: false } || (filter.GlobalOnly && filter.CompanyId is not null)
            || filter.CompanyId == Guid.Empty || (filter.Screen is { } s && s.Length > 0 && !UserPreferenceRegistry.ScreenPattern.IsMatch(s)))
            return Bad<int>("invalid_scope");
        await using var conn = await dataSource.Value.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        if (!await MemberAsync(conn, tx, userId, filter.CompanyId, ct)) return AccessResult<int>.Fail(AccessStatus.Forbidden, "forbidden");
        await LockUserAsync(conn, tx, userId, ct);
        var sql = new StringBuilder($"DELETE FROM {P.Table} p WHERE p.{P.UserId} = @u AND {VisibleSql("p", filter)}");   // rows of a company the caller has left are hidden and are never deleted by a reset of another scope
        await using var cmd = new NpgsqlCommand { Connection = conn, Transaction = tx };
        cmd.Parameters.AddWithValue("u", userId);
        BindHidden(cmd, filter);
        if (filter.GlobalOnly) sql.Append($" AND p.{P.CompanyId} IS NULL AND p.{P.Screen} = ''");
        if (filter.CompanyId is { } c) { sql.Append($" AND p.{P.CompanyId} = @c"); cmd.Parameters.AddWithValue("c", c); }
        if (filter.Screen is { } sc) { sql.Append($" AND p.{P.Screen} = @s"); cmd.Parameters.AddWithValue("s", sc); }
        cmd.CommandText = sql.ToString();
        var n = await cmd.ExecuteNonQueryAsync(ct);
        await tx.CommitAsync(ct);
        return AccessResult<int>.Ok(n);
    }

    private static async Task LockUserAsync(NpgsqlConnection conn, NpgsqlTransaction tx, Guid userId, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtextextended(@k, 43))", conn, tx);
        cmd.Parameters.AddWithValue("k", "hasm-user-preference:" + userId.ToString("N"));
        await cmd.ExecuteNonQueryAsync(ct);
    }
}
