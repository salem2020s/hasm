using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Npgsql;
using D = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ReportDesign;
using V = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ReportDesignVersion;

namespace Hasm.Infrastructure.Reporting.Designer;

/// <summary>
/// M-RPT-01/02: the PostgreSQL <see cref="IReportDesignStore"/> over the installed company migration 0077 (physical names only from <see cref="CompanySchema"/>). The company is the DATABASE: <see cref="CompanyDatabaseResolver"/> opens the resolved company's
/// own database with its least-privilege runtime role, so an id of another company is simply not found (there is no company column to forget). Header and first version are ONE transaction (the deferred 0077 triggers make "current version = highest version"
/// true at commit); a new version takes the header row <c>FOR NO KEY UPDATE</c> first (the same lock the version trigger takes, header-first order), so concurrent writers serialise and the second one sees the new revision and is refused as stale.
/// Versions are INSERT only and nothing is deleted (the runtime role holds no UPDATE on versions and no DELETE anywhere). A database rule refusal surfaces as <see cref="ReportDesignStoreRuleViolationException"/> carrying the constraint name only.
/// NEVER registered here: registration is a Cloud step; until then the designer endpoints answer 501.
/// </summary>
public sealed class SqlReportDesignStore(CompanyDatabaseResolver resolver) : IReportDesignStore
{
    private const string HeaderColumns = $"{D.Id}, {D.OwnerUserId}, {D.NameAr}, {D.NameEn}, {D.BaseDefinitionId}, {D.Visibility}, {D.IsDisabled}, {D.CurrentVersion}, {D.Revision}";
    private const string VersionColumns = $"{V.DesignId}, {V.Number}, {V.SchemaVersion}, {V.BodyJson}, {V.BodySha256}, {V.AuthorUserId}, {V.CreatedAtUtc}";

    private static ReportDesignHeader ReadHeader(NpgsqlDataReader r, Guid companyId) =>
        new(r.GetGuid(0), companyId, r.GetGuid(1), r.GetString(2), r.GetString(3), r.GetString(4), (ReportDesignVisibility)r.GetInt16(5), r.GetBoolean(6), r.GetInt32(7), checked((int)r.GetInt64(8)));

    private static ReportDesignVersion ReadVersion(NpgsqlDataReader r) =>
        new(r.GetGuid(0), r.GetInt32(1), r.GetInt32(2), r.GetString(3), r.GetString(4).Trim(), r.GetGuid(5), r.GetFieldValue<DateTimeOffset>(6));

    private static ReportDesignStoreRuleViolationException Rule(PostgresException ex) => new(ex.ConstraintName ?? ex.TableName ?? "database_guard");
    private static bool IsRule(PostgresException ex) => ex.SqlState is PostgresErrorCodes.RaiseException or PostgresErrorCodes.CheckViolation or PostgresErrorCodes.ForeignKeyViolation or PostgresErrorCodes.StringDataRightTruncation or PostgresErrorCodes.InvalidTextRepresentation;

    private static NpgsqlCommand Cmd(string sql, NpgsqlConnection c, NpgsqlTransaction? t, params (string Name, object Value)[] p)
    {
        var cmd = new NpgsqlCommand(sql, c, t);
        foreach (var (n, v) in p) cmd.Parameters.AddWithValue(n, v);
        return cmd;
    }

    private static async Task InsertVersionAsync(NpgsqlConnection c, NpgsqlTransaction t, Guid design, int number, ReportDesignBody body, string json, string sha, Guid author, DateTimeOffset now, CancellationToken ct)
    {
        await using var ins = Cmd($"INSERT INTO {V.Table} ({VersionColumns}) VALUES (@d, @n, @sv, @b, @h, @a, @now)", c, t,
            ("d", design), ("n", number), ("sv", body.SchemaVersion), ("b", json), ("h", sha), ("a", author), ("now", now));
        await ins.ExecuteNonQueryAsync(ct);
    }

    public async Task<(ReportDesignHeader Header, ReportDesignVersion Version)> CreateAsync(Guid companyId, Guid owner, ReportDesignBody body, string canonicalJson, string sha256, DateTimeOffset now, CancellationToken ct, bool createDisabled = false)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        var id = Guid.NewGuid();
        try
        {
            await using (var ins = Cmd($"INSERT INTO {D.Table} ({HeaderColumns}, {D.CreatedAtUtc}, {D.UpdatedAtUtc}) VALUES (@id, @o, @na, @ne, @base, 1, false, 1, 1, @now, @now)", conn, tx,
                ("id", id), ("o", owner), ("na", body.NameAr), ("ne", body.NameEn), ("base", body.BaseDefinitionId), ("now", now)))
                await ins.ExecuteNonQueryAsync(ct);
            await InsertVersionAsync(conn, tx, id, 1, body, canonicalJson, sha256, owner, now, ct);
            // Disabled-on-create (N-9/F6) with NO schema change: the version trigger of 0077 accepts a version only for an ENABLED header, so the header is inserted enabled, the version follows, and the SAME transaction
            // disables it (the header trigger needs the revision to advance by one: 1 -> 2). The commit is the only point at which another session can see the design, and it sees it disabled; any failure rolls everything back.
            if (createDisabled)
                await using (var off = Cmd($"UPDATE {D.Table} SET {D.IsDisabled} = true, {D.Revision} = {D.Revision} + 1, {D.UpdatedAtUtc} = @now WHERE {D.Id} = @id", conn, tx, ("now", now), ("id", id)))
                    await off.ExecuteNonQueryAsync(ct);
            await tx.CommitAsync(ct);   // the deferred consistency triggers run here
        }
        catch (PostgresException ex) when (IsRule(ex)) { throw Rule(ex); }
        return (new ReportDesignHeader(id, companyId, owner, body.NameAr, body.NameEn, body.BaseDefinitionId, ReportDesignVisibility.Private, createDisabled, 1, createDisabled ? 2 : 1),
                new ReportDesignVersion(id, 1, body.SchemaVersion, canonicalJson, sha256, owner, now));
    }

    /// <summary>Locks the header row for the rest of the transaction; null when it does not exist in this company's database.</summary>
    private static async Task<ReportDesignHeader?> LockHeaderAsync(NpgsqlConnection c, NpgsqlTransaction t, Guid companyId, Guid designId, CancellationToken ct)
    {
        await using var q = Cmd($"SELECT {HeaderColumns} FROM {D.Table} WHERE {D.Id} = @id FOR NO KEY UPDATE", c, t, ("id", designId));
        await using var r = await q.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? ReadHeader(r, companyId) : null;
    }

    public async Task<ConfigResult<(ReportDesignHeader Header, ReportDesignVersion Version)>> AddVersionAsync(Guid companyId, Guid designId, int expectedRevision, ReportDesignBody body, string canonicalJson, string sha256, Guid author, DateTimeOffset now, CancellationToken ct)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        try
        {
            var h = await LockHeaderAsync(conn, tx, companyId, designId, ct);
            if (h is null) return ConfigResult<(ReportDesignHeader, ReportDesignVersion)>.Fail(ConfigStatus.NotFound, "design_not_found");
            if (h.Revision != expectedRevision) return ConfigResult<(ReportDesignHeader, ReportDesignVersion)>.Fail(ConfigStatus.PreconditionFailed, "stale_revision", h.Revision);
            if (h.Disabled) return ConfigResult<(ReportDesignHeader, ReportDesignVersion)>.Fail(ConfigStatus.Conflict, "design_disabled");
            if (!string.Equals(body.BaseDefinitionId, h.BaseDefinitionId, StringComparison.Ordinal)) throw new ReportDesignStoreRuleViolationException("owner_base_definition_never_change");
            var n = h.CurrentVersion + 1;
            await InsertVersionAsync(conn, tx, designId, n, body, canonicalJson, sha256, author, now, ct);
            await using (var upd = Cmd($"UPDATE {D.Table} SET {D.NameAr} = @na, {D.NameEn} = @ne, {D.CurrentVersion} = @n, {D.Revision} = {D.Revision} + 1, {D.UpdatedAtUtc} = @now WHERE {D.Id} = @id", conn, tx,
                ("na", body.NameAr), ("ne", body.NameEn), ("n", n), ("now", now), ("id", designId)))
                await upd.ExecuteNonQueryAsync(ct);
            await tx.CommitAsync(ct);
            return ConfigResult<(ReportDesignHeader, ReportDesignVersion)>.Ok((h with { NameAr = body.NameAr, NameEn = body.NameEn, CurrentVersion = n, Revision = h.Revision + 1 },
                new ReportDesignVersion(designId, n, body.SchemaVersion, canonicalJson, sha256, author, now)));
        }
        catch (PostgresException ex) when (IsRule(ex)) { throw Rule(ex); }
    }

    private async Task<ConfigResult<ReportDesignHeader>> UpdateHeaderAsync(Guid companyId, Guid designId, int expectedRevision, string setClause, (string, object)[] parameters, Func<ReportDesignHeader, ReportDesignHeader> project, CancellationToken ct)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        try
        {
            var h = await LockHeaderAsync(conn, tx, companyId, designId, ct);
            if (h is null) return ConfigResult<ReportDesignHeader>.Fail(ConfigStatus.NotFound, "design_not_found");
            if (h.Revision != expectedRevision) return ConfigResult<ReportDesignHeader>.Fail(ConfigStatus.PreconditionFailed, "stale_revision", h.Revision);
            await using (var upd = Cmd($"UPDATE {D.Table} SET {setClause}, {D.Revision} = {D.Revision} + 1, {D.UpdatedAtUtc} = now() WHERE {D.Id} = @id", conn, tx, [.. parameters, ("id", designId)]))
                await upd.ExecuteNonQueryAsync(ct);
            await tx.CommitAsync(ct);
            return ConfigResult<ReportDesignHeader>.Ok(project(h) with { Revision = h.Revision + 1 });
        }
        catch (PostgresException ex) when (IsRule(ex)) { throw Rule(ex); }
    }

    public Task<ConfigResult<ReportDesignHeader>> SetVisibilityAsync(Guid companyId, Guid designId, int expectedRevision, ReportDesignVisibility visibility, CancellationToken ct) =>
        UpdateHeaderAsync(companyId, designId, expectedRevision, $"{D.Visibility} = @v", [("v", (short)visibility)], h => h with { Visibility = visibility }, ct);

    public Task<ConfigResult<ReportDesignHeader>> SetDisabledAsync(Guid companyId, Guid designId, int expectedRevision, bool disabled, CancellationToken ct) =>
        UpdateHeaderAsync(companyId, designId, expectedRevision, $"{D.IsDisabled} = @x", [("x", disabled)], h => h with { Disabled = disabled }, ct);

    public async Task<ReportDesignHeader?> GetAsync(Guid companyId, Guid designId, CancellationToken ct)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        await using var q = Cmd($"SELECT {HeaderColumns} FROM {D.Table} WHERE {D.Id} = @id", conn, null, ("id", designId));
        await using var r = await q.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? ReadHeader(r, companyId) : null;
    }

    public async Task<ReportDesignVersion?> GetVersionAsync(Guid companyId, Guid designId, int? number, CancellationToken ct)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        // one statement: the current version is resolved inside it, so the header and the version are read at one snapshot instant
        await using var q = number is null
            ? Cmd($"SELECT {VersionColumns} FROM {V.Table} WHERE {V.DesignId} = @id AND {V.Number} = (SELECT {D.CurrentVersion} FROM {D.Table} WHERE {D.Id} = @id)", conn, null, ("id", designId))
            : Cmd($"SELECT {VersionColumns} FROM {V.Table} WHERE {V.DesignId} = @id AND {V.Number} = @n", conn, null, ("id", designId), ("n", number.Value));
        await using var r = await q.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? ReadVersion(r) : null;
    }

    public async Task<IReadOnlyList<ReportDesignHeader>> ListAsync(Guid companyId, CancellationToken ct)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        await using var q = Cmd($"SELECT {HeaderColumns} FROM {D.Table}", conn, null);
        await using var r = await q.ExecuteReaderAsync(ct);
        var list = new List<ReportDesignHeader>();
        while (await r.ReadAsync(ct)) list.Add(ReadHeader(r, companyId));
        return [.. list.OrderBy(h => h.NameEn, StringComparer.Ordinal).ThenBy(h => h.Id)];   // ordinal in memory: the same order as the in-memory store, independent of the database collation
    }

    public async Task<IReadOnlyList<ReportDesignVersion>> ListVersionsAsync(Guid companyId, Guid designId, CancellationToken ct)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        await using var q = Cmd($"SELECT {VersionColumns} FROM {V.Table} WHERE {V.DesignId} = @id ORDER BY {V.Number}", conn, null, ("id", designId));
        await using var r = await q.ExecuteReaderAsync(ct);
        var list = new List<ReportDesignVersion>();
        while (await r.ReadAsync(ct)) list.Add(ReadVersion(r));
        return list;
    }
}
