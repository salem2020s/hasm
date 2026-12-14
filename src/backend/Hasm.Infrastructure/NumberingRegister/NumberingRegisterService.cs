using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Ledger;
using Npgsql;
using NpgsqlTypes;
using NI = Hasm.Infrastructure.CompanyDatabase.CompanySchema.NumberIssue;

namespace Hasm.Infrastructure.NumberingRegister;

/// <summary>One issued official number exactly as the register holds it. <see cref="BranchId"/> and <see cref="FiscalYearId"/> are null when the numbering rule does not use that scope (the register stores the all-zero uuid). User columns are ids only.</summary>
public sealed record NumberIssueRow(long Id, string DocType, string Number, Guid? BranchId, Guid? FiscalYearId, long Value, Guid DocumentId, DateTimeOffset IssuedAtUtc, Guid IssuedBy,
    DateTimeOffset? VoidedAtUtc, Guid? VoidedBy, string? VoidReason);

public sealed record NumberIssuePage(IReadOnlyList<NumberIssueRow> Items, long Total, int Offset, int Limit);

/// <summary>Filters of the register read. <see cref="State"/> is <c>issued</c> (not void), <c>voided</c> or <c>all</c> (default).</summary>
public sealed record NumberRegisterQuery(string? DocType = null, Guid? BranchId = null, Guid? FiscalYearId = null, string State = "all");

/// <summary>
/// The continuity facts of one counter scope (document type, branch, fiscal year as the numbering rule scopes it). <see cref="Issued"/> counts every number ever issued (voided ones included: a void keeps the row and the number is never reused);
/// <see cref="Voided"/> is the subset that is void. <see cref="MissingCount"/> is computed arithmetically (max - min + 1 - distinct values); <see cref="MissingValues"/> lists at most <see cref="NumberingRegisterService.MissingCap"/> values and <see cref="MissingTruncated"/> says when it was cut.
/// <see cref="FirstValueIsOne"/> is a fact about the start of the sequence; values below the minimum are NOT counted as missing. <see cref="PerBranch"/> and <see cref="PerFiscalYear"/> are the CURRENT rule flags (null when the document type is not a built-in numbering type).
/// </summary>
public sealed record NumberContinuity(string DocType, Guid? BranchId, Guid? FiscalYearId, bool? PerBranch, bool? PerFiscalYear, long Issued, long Voided, long MinValue, long MaxValue, bool FirstValueIsOne,
    long MissingCount, IReadOnlyList<long> MissingValues, bool MissingTruncated);

/// <summary>Pure gap arithmetic (kept separate so an independent oracle can check it).</summary>
public static class NumberGaps
{
    /// <summary>The values strictly between each (after, next) pair, in order, at most <paramref name="cap"/> of them; the flag says the list was cut. Never materializes a range beyond the cap.</summary>
    public static (List<long> Values, bool Truncated) Expand(IEnumerable<(long After, long Next)> ranges, int cap)
    {
        var values = new List<long>();
        foreach (var (after, next) in ranges)
            for (var v = after + 1; v < next; v++)
            {
                if (values.Count >= cap) return (values, true);
                values.Add(v);
            }
        return (values, false);
    }

    /// <summary>The exact number of integers in (min, max) that are not in the distinct present set: max - min + 1 - distinct count.</summary>
    public static long MissingCount(long min, long max, long distinctPresent) => max - min + 1 - distinctPresent;
}

/// <summary>
/// READ-ONLY reader over the document number issue register (company table of Phase 3.2B). The runtime role may SELECT it; nothing here writes. One repeatable-read snapshot per call. No authorization here: <see cref="NumberingRegisterManagementService"/> wraps it.
/// </summary>
public sealed class NumberingRegisterService(CompanyDatabaseResolver resolver, NumberingService numbering)
{
    public const int MaxLimit = 200, MissingCap = 1000, MaxOffset = 1_000_000;

    private static string Where(NumberRegisterQuery q) =>
        "WHERE (@d::varchar IS NULL OR " + NI.DocType + " = @d) AND (@b::uuid IS NULL OR " + NI.BranchId + " = @b) AND (@y::uuid IS NULL OR " + NI.FiscalYearId + " = @y)" +
        (q.State == "issued" ? $" AND {NI.VoidedAtUtc} IS NULL" : q.State == "voided" ? $" AND {NI.VoidedAtUtc} IS NOT NULL" : "");

    private static void Bind(NpgsqlCommand c, NumberRegisterQuery q)
    {
        c.Parameters.Add(new NpgsqlParameter("d", NpgsqlDbType.Varchar) { Value = (object?)q.DocType ?? DBNull.Value });
        c.Parameters.Add(new NpgsqlParameter("b", NpgsqlDbType.Uuid) { Value = (object?)q.BranchId ?? DBNull.Value });
        c.Parameters.Add(new NpgsqlParameter("y", NpgsqlDbType.Uuid) { Value = (object?)q.FiscalYearId ?? DBNull.Value });
    }

    private static List<FieldError> Check(NumberRegisterQuery q)
    {
        var e = new List<FieldError>();
        if (q.State is not ("issued" or "voided" or "all")) e.Add(new("state", "invalid_value"));
        if (q.DocType is { } d && (d.Length is 0 or > 64 || !d.All(ch => char.IsAsciiLetterOrDigit(ch) || ch is '_' or '-' or '.'))) e.Add(new("docType", "invalid_value"));
        return e;
    }

    private static Guid? Scope(Guid g) => g == Guid.Empty ? null : g;

    /// <summary>The register rows, ordered by document type, branch, fiscal year, value (total order: the value is unique per scope). <paramref name="limit"/> null returns every row (exports) up to <paramref name="maxRows"/> else <c>export_too_large</c>.</summary>
    public async Task<ConfigResult<NumberIssuePage>> ListAsync(Guid companyId, NumberRegisterQuery query, int offset, int? limit, int maxRows = 50_000, CancellationToken ct = default)
    {
        var errors = Check(query);
        if (offset < 0 || offset > MaxOffset) errors.Add(new("offset", "out_of_range"));
        if (limit is < 1 or > MaxLimit) errors.Add(new("limit", "out_of_range"));
        if (errors.Count > 0) return ConfigResult<NumberIssuePage>.Invalid(errors);
        await using var conn = await resolver.OpenAsync(companyId, ct);
        await using var snapshot = await conn.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, ct);
        long total;
        await using (var c = new NpgsqlCommand($"SELECT count(*) FROM {NI.Table} {Where(query)}", conn, snapshot)) { Bind(c, query); total = (long)(await c.ExecuteScalarAsync(ct))!; }
        if (limit is null && total > maxRows) return ConfigResult<NumberIssuePage>.Fail(ConfigStatus.Conflict, "export_too_large");
        var rows = new List<NumberIssueRow>();
        await using (var q = new NpgsqlCommand(
            $"SELECT {NI.Id}, {NI.DocType}, {NI.Number}, {NI.BranchId}, {NI.FiscalYearId}, {NI.Value}, {NI.DocumentId}, {NI.IssuedAtUtc}, {NI.IssuedBy}, {NI.VoidedAtUtc}, {NI.VoidedBy}, {NI.VoidReason} FROM {NI.Table} {Where(query)} " +
            $"ORDER BY {NI.DocType}, {NI.BranchId}, {NI.FiscalYearId}, {NI.Value}" + (limit is null ? "" : " OFFSET @o LIMIT @l"), conn, snapshot))
        {
            Bind(q, query);
            if (limit is { } l) { q.Parameters.AddWithValue("o", limit is null ? 0 : offset); q.Parameters.AddWithValue("l", l); }
            await using var r = await q.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
                rows.Add(new NumberIssueRow(r.GetInt64(0), r.GetString(1), r.GetString(2), Scope(r.GetGuid(3)), Scope(r.GetGuid(4)), r.GetInt64(5), r.GetGuid(6), Utc(r.GetDateTime(7)), r.GetGuid(8),
                    r.IsDBNull(9) ? null : Utc(r.GetDateTime(9)), r.IsDBNull(10) ? null : r.GetGuid(10), r.IsDBNull(11) ? null : r.GetString(11)));
        }
        await snapshot.CommitAsync(ct);
        return ConfigResult<NumberIssuePage>.Ok(new NumberIssuePage(rows, total, limit is null ? 0 : offset, limit ?? rows.Count));
    }

    private static DateTimeOffset Utc(DateTime d) => new(DateTime.SpecifyKind(d, DateTimeKind.Utc));

    /// <summary>The continuity facts per counter scope. The state filter is ignored on purpose: voided numbers count as present (a void keeps the row).</summary>
    public async Task<ConfigResult<IReadOnlyList<NumberContinuity>>> SummaryAsync(Guid companyId, NumberRegisterQuery query, CancellationToken ct = default)
    {
        var errors = Check(query);
        if (errors.Count > 0) return ConfigResult<IReadOnlyList<NumberContinuity>>.Invalid(errors);
        var scope = query with { State = "all" };
        await using var conn = await resolver.OpenAsync(companyId, ct);
        await using var snapshot = await conn.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, ct);
        var groups = new List<(string Doc, Guid Branch, Guid Year, long Issued, long Voided, long Min, long Max, long Distinct)>();
        await using (var q = new NpgsqlCommand(
            $"SELECT {NI.DocType}, {NI.BranchId}, {NI.FiscalYearId}, count(*), count(*) FILTER (WHERE {NI.VoidedAtUtc} IS NOT NULL), min({NI.Value}), max({NI.Value}), count(DISTINCT {NI.Value}) FROM {NI.Table} {Where(scope)} " +
            $"GROUP BY {NI.DocType}, {NI.BranchId}, {NI.FiscalYearId} ORDER BY {NI.DocType}, {NI.BranchId}, {NI.FiscalYearId}", conn, snapshot))
        {
            Bind(q, scope);
            await using var r = await q.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) groups.Add((r.GetString(0), r.GetGuid(1), r.GetGuid(2), r.GetInt64(3), r.GetInt64(4), r.GetInt64(5), r.GetInt64(6), r.GetInt64(7)));
        }
        // consecutive present values with a hole between them (computed by the database; only the holes are read)
        var ranges = new Dictionary<(string, Guid, Guid), List<(long, long)>>();
        await using (var q = new NpgsqlCommand(
            $"SELECT g_doc, g_branch, g_fy, v, next_v FROM (SELECT {NI.DocType} AS g_doc, {NI.BranchId} AS g_branch, {NI.FiscalYearId} AS g_fy, {NI.Value} AS v, lead({NI.Value}) OVER (PARTITION BY {NI.DocType}, {NI.BranchId}, {NI.FiscalYearId} ORDER BY {NI.Value}) AS next_v " +
            $"FROM {NI.Table} {Where(scope)}) t WHERE next_v IS NOT NULL AND next_v - v > 1 ORDER BY g_doc, g_branch, g_fy, v", conn, snapshot))
        {
            Bind(q, scope);
            await using var r = await q.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                var key = (r.GetString(0), r.GetGuid(1), r.GetGuid(2));
                if (!ranges.TryGetValue(key, out var list)) ranges[key] = list = [];
                if (list.Sum(x => Math.Min(x.Item2 - x.Item1 - 1, MissingCap + 1L)) <= MissingCap) list.Add((r.GetInt64(3), r.GetInt64(4)));   // enough ranges to fill the cap and prove truncation
            }
        }
        await snapshot.CommitAsync(ct);
        var result = new List<NumberContinuity>();
        foreach (var g in groups)
        {
            var (values, truncated) = NumberGaps.Expand(ranges.TryGetValue((g.Doc, g.Branch, g.Year), out var rs) ? rs : [], MissingCap);
            var rule = await numbering.GetAsync(companyId, g.Doc, ct);
            result.Add(new NumberContinuity(g.Doc, Scope(g.Branch), Scope(g.Year), rule?.PerBranch, rule?.PerFiscalYear, g.Issued, g.Voided, g.Min, g.Max, g.Min == 1, NumberGaps.MissingCount(g.Min, g.Max, g.Distinct), values, truncated));
        }
        return ConfigResult<IReadOnlyList<NumberContinuity>>.Ok(result);
    }
}

/// <summary>Authorization in front of the register: the company-wide <c>company.numbering.view</c> (existing code). No branch narrowing is invented (the code has company scope only).</summary>
public sealed class NumberingRegisterManagementService(AccessService access, NumberingRegisterService register)
{
    private static ConfigResult<T> Denied<T>() => ConfigResult<T>.Fail(ConfigStatus.Forbidden, "forbidden");
    public Task<bool> CanViewAsync(Guid user, Guid company, CancellationToken ct = default) => access.IsAllowedAsync(user, company, PermissionCatalog.Codes.NumberingView, ScopeTarget.Company, ct);

    public async Task<ConfigResult<NumberIssuePage>> ListAsync(Guid user, Guid company, NumberRegisterQuery query, int offset, int? limit, CancellationToken ct = default) =>
        await CanViewAsync(user, company, ct) ? await register.ListAsync(company, query, offset, limit, ct: ct) : Denied<NumberIssuePage>();

    public async Task<ConfigResult<IReadOnlyList<NumberContinuity>>> SummaryAsync(Guid user, Guid company, NumberRegisterQuery query, CancellationToken ct = default) =>
        await CanViewAsync(user, company, ct) ? await register.SummaryAsync(company, query, ct) : Denied<IReadOnlyList<NumberContinuity>>();
}
