using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Ledger;
using Npgsql;
using NpgsqlTypes;
using C = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Cheque;
using T = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ChequeTransition;

namespace Hasm.Infrastructure.Cheques;

/// <summary>Filter of the cheque register list. <see cref="OpenOnly"/> keeps the states that can still move (portfolio, deposited, under collection).</summary>
public sealed record ChequeListQuery(ChequeState? State = null, ChequeDirection? Direction = null, Guid? BranchId = null, Guid? PartyId = null, DateOnly? DueFrom = null, DateOnly? DueTo = null, bool OpenOnly = false, int Offset = 0, int Limit = ChequeReadService.DefaultLimit);

/// <summary>One page of the register: <see cref="Total"/> is the number of cheques that match and that the caller may see (never a count of hidden branches).</summary>
public sealed record ChequePage(IReadOnlyList<ChequeView> Items, long Total, int Offset, int Limit);

/// <summary>A due-soon row: an OPEN cheque due on or before the horizon; <see cref="DaysToDue"/> is negative when it is overdue.</summary>
public sealed record ChequeDueItem(ChequeView Cheque, int DaysToDue);

public sealed record ChequeDuePage(DateOnly AsOf, int Days, DateOnly Horizon, IReadOnlyList<ChequeDueItem> Items, long Total, int Offset, int Limit);

public sealed record ChequeDetail(ChequeView Cheque, IReadOnlyList<ChequeTransitionView> Transitions);

/// <summary>
/// READ-ONLY, authorized entry point to the cheque register (Phase 3.19 read slice; the register has no authorized write path yet, Q-CHQ-4). Needs <c>company.cheques.view</c>, BRANCH-scoped: a cheque of a branch the caller does not
/// hold is never listed, never counted and answers exactly like an unknown id (404). Permissions are re-read on every call. Nothing is written, posted or audited. Amounts are the exact stored decimals. Pagination is bounded
/// (<see cref="MaxLimit"/>), the order is deterministic (due date, number, id).
/// </summary>
public sealed class ChequeReadService(AccessService access, CompanyDatabaseResolver resolver, TimeProvider clock)
{
    public const int DefaultLimit = 50, MaxLimit = 200, MaxOffset = 100_000, DefaultDueDays = 7, MaxDueDays = 366;
    private const string Columns = $"{C.Id}, {C.Direction}, {C.State}, {C.BranchId}, {C.BankName}, {C.ChequeNumber}, {C.PartyId}, {C.CurrencyCode}, {C.Amount}, {C.IssueDate}, {C.DueDate}, {C.Revision}, {C.CreatedBy}, {C.CreatedAtUtc}, {C.UpdatedAtUtc}";
    private static readonly short[] OpenStates = [(short)ChequeState.Portfolio, (short)ChequeState.Deposited, (short)ChequeState.UnderCollection];

    private static ConfigResult<T1> Denied<T1>() => ConfigResult<T1>.Fail(ConfigStatus.Forbidden, "forbidden");

    private static ChequeView Read(NpgsqlDataReader r) => new(r.GetGuid(0), (ChequeDirection)(r.GetInt16(1) - 1), (ChequeState)r.GetInt16(2), r.GetGuid(3), r.GetString(4), r.GetString(5),
        r.IsDBNull(6) ? null : r.GetGuid(6), r.GetString(7).Trim(), r.GetDecimal(8), r.GetFieldValue<DateOnly>(9), r.GetFieldValue<DateOnly>(10), r.GetInt64(11), r.GetGuid(12),
        r.GetFieldValue<DateTimeOffset>(13), r.GetFieldValue<DateTimeOffset>(14));

    /// <summary>The validation of paging and filters: the field error of the first invalid value, or null.</summary>
    public static FieldError? Validate(ChequeListQuery q)
    {
        if (q.Offset < 0 || q.Offset > MaxOffset) return new("offset", "out_of_range");
        if (q.Limit < 1 || q.Limit > MaxLimit) return new("limit", "out_of_range");
        if (q.State is { } s && !Enum.IsDefined(s)) return new("state", "invalid");
        if (q.Direction is { } d && !Enum.IsDefined(d)) return new("direction", "invalid");
        if (q.DueFrom is { } f && q.DueTo is { } t && t < f) return new("dueTo", "out_of_range");
        return null;
    }

    /// <summary>The branches the caller may see: null = every branch (a company-wide grant), otherwise the branches the caller is granted. Empty = none (a holder of the code on no branch with cheques).</summary>
    private async Task<(bool Denied, Guid[]? Branches)> VisibleAsync(Guid userId, Guid companyId, CancellationToken ct)
    {
        var eff = await access.GetEffectivePermissionsAsync(userId, companyId, ct);
        if (!eff.HeldPermissionCodes.Contains(PermissionCatalog.Codes.ChequesView)) return (true, null);
        if (eff.HasCompanyWide(PermissionCatalog.Codes.ChequesView)) return (false, null);
        // V-21: the granted branches come from the caller's own grants (bounded by the number of assignments), never from a scan of the register; the query filters by them and the branch index of the register serves it.
        var ids = eff.Grants.Where(g => g.Scope == ScopeKind.Branch && g.ScopeId is not null && g.Permissions.Contains(PermissionCatalog.Codes.ChequesView)).Select(g => g.ScopeId!.Value)
            .Distinct().Where(b => eff.Has(PermissionCatalog.Codes.ChequesView, ScopeTarget.Branch(b))).ToArray();
        return (false, ids);
    }

    /// <summary>True when the caller holds the cheque view code at all (any scope). Endpoints call it BEFORE parsing query parameters so 403 precedes 400.</summary>
    public async Task<bool> CanViewAsync(Guid userId, Guid companyId, CancellationToken ct = default) =>
        (await access.GetEffectivePermissionsAsync(userId, companyId, ct)).HeldPermissionCodes.Contains(PermissionCatalog.Codes.ChequesView);

    public async Task<ConfigResult<ChequePage>> ListAsync(Guid userId, Guid companyId, ChequeListQuery query, CancellationToken ct = default)
    {
        var (denied, branches) = await VisibleAsync(userId, companyId, ct);     // permission first: a caller without the code never learns which parameter is invalid
        if (denied) return Denied<ChequePage>();
        if (Validate(query) is { } bad) return ConfigResult<ChequePage>.Invalid([bad]);
        var (items, total) = await QueryAsync(companyId, branches, query, ct);
        return ConfigResult<ChequePage>.Ok(new ChequePage(items, total, query.Offset, query.Limit));
    }

    /// <summary>Open cheques (portfolio, deposited, under collection) due on or before <c>asOf + days</c>, overdue ones included, earliest due date first. <paramref name="asOf"/> defaults to today (UTC).</summary>
    public async Task<ConfigResult<ChequeDuePage>> DueSoonAsync(Guid userId, Guid companyId, DateOnly? asOf, int? days, Guid? branchId, ChequeDirection? direction, int offset, int limit, CancellationToken ct = default)
    {
        var (denied, branches) = await VisibleAsync(userId, companyId, ct);     // permission first (see ListAsync)
        if (denied) return Denied<ChequeDuePage>();
        var d = days ?? DefaultDueDays;
        if (d < 0 || d > MaxDueDays) return ConfigResult<ChequeDuePage>.Invalid([new FieldError("days", "out_of_range")]);
        var query = new ChequeListQuery(null, direction, branchId, null, null, null, true, offset, limit);
        if (Validate(query) is { } bad) return ConfigResult<ChequeDuePage>.Invalid([bad]);
        var today = asOf ?? DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        var horizon = today.AddDays(d);
        var (items, total) = await QueryAsync(companyId, branches, query with { DueTo = horizon }, ct);
        return ConfigResult<ChequeDuePage>.Ok(new ChequeDuePage(today, d, horizon, [.. items.Select(c => new ChequeDueItem(c, c.DueDate.DayNumber - today.DayNumber))], total, offset, limit));
    }

    public async Task<ConfigResult<ChequeDetail>> GetAsync(Guid userId, Guid companyId, Guid id, CancellationToken ct = default)
    {
        var eff = await access.GetEffectivePermissionsAsync(userId, companyId, ct);
        if (!eff.HeldPermissionCodes.Contains(PermissionCatalog.Codes.ChequesView)) return Denied<ChequeDetail>();
        ChequeView? cheque = null;
        var transitions = new List<ChequeTransitionView>();
        await using (var conn = await resolver.OpenAsync(companyId, ct))
        {
            await using (var q = new NpgsqlCommand($"SELECT {Columns} FROM {C.Table} WHERE {C.Id} = @id", conn))
            {
                q.Parameters.AddWithValue("id", id);
                await using var rd = await q.ExecuteReaderAsync(ct);
                if (await rd.ReadAsync(ct)) cheque = Read(rd);
            }
            if (cheque is null || !eff.Has(PermissionCatalog.Codes.ChequesView, ScopeTarget.Branch(cheque.BranchId))) return ConfigResult<ChequeDetail>.Fail(ConfigStatus.NotFound, "cheque_not_found");
            await using var tq = new NpgsqlCommand($"SELECT {T.Id}, {T.ChequeId}, {T.FromState}, {T.ToState}, {T.ActorId}, {T.OccurredAtUtc}, {T.Note} FROM {T.Table} WHERE {T.ChequeId} = @id ORDER BY {T.OccurredAtUtc}, {T.FromState}, {T.Id}", conn);
            tq.Parameters.AddWithValue("id", id);
            await using var tr = await tq.ExecuteReaderAsync(ct);
            while (await tr.ReadAsync(ct))
                transitions.Add(new ChequeTransitionView(tr.GetGuid(0), tr.GetGuid(1), (ChequeState)tr.GetInt16(2), (ChequeState)tr.GetInt16(3), tr.GetGuid(4), tr.GetFieldValue<DateTimeOffset>(5), tr.IsDBNull(6) ? null : tr.GetString(6)));
        }
        return ConfigResult<ChequeDetail>.Ok(new ChequeDetail(cheque, transitions));
    }

    private async Task<(IReadOnlyList<ChequeView> Items, long Total)> QueryAsync(Guid companyId, Guid[]? branches, ChequeListQuery f, CancellationToken ct)
    {
        var items = new List<ChequeView>(); long total = 0;
        if (branches is { Length: 0 }) return (items, 0);
        await using var conn = await resolver.OpenAsync(companyId, ct);
        await using var q = new NpgsqlCommand(
            $"SELECT {Columns}, count(*) OVER () FROM {C.Table} WHERE (@branches::uuid[] IS NULL OR {C.BranchId} = ANY(@branches)) AND (@branch::uuid IS NULL OR {C.BranchId} = @branch) " +
            $"AND (@party::uuid IS NULL OR {C.PartyId} = @party) AND (@state::smallint IS NULL OR {C.State} = @state) AND (@dir::smallint IS NULL OR {C.Direction} = @dir) " +
            $"AND (@from::date IS NULL OR {C.DueDate} >= @from) AND (@to::date IS NULL OR {C.DueDate} <= @to) AND (NOT @open OR {C.State} = ANY(@openStates)) " +
            $"ORDER BY {C.DueDate}, {C.ChequeNumber}, {C.Id} OFFSET @off LIMIT @lim", conn);
        q.Parameters.Add(new NpgsqlParameter("branches", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = (object?)branches ?? DBNull.Value });
        q.Parameters.Add(new NpgsqlParameter("branch", NpgsqlDbType.Uuid) { Value = (object?)f.BranchId ?? DBNull.Value });
        q.Parameters.Add(new NpgsqlParameter("party", NpgsqlDbType.Uuid) { Value = (object?)f.PartyId ?? DBNull.Value });
        q.Parameters.Add(new NpgsqlParameter("state", NpgsqlDbType.Smallint) { Value = f.State is { } s ? (short)s : DBNull.Value });
        q.Parameters.Add(new NpgsqlParameter("dir", NpgsqlDbType.Smallint) { Value = f.Direction is { } d ? (short)((int)d + 1) : DBNull.Value });
        q.Parameters.Add(new NpgsqlParameter("from", NpgsqlDbType.Date) { Value = f.DueFrom is { } a ? a : DBNull.Value });
        q.Parameters.Add(new NpgsqlParameter("to", NpgsqlDbType.Date) { Value = f.DueTo is { } b ? b : DBNull.Value });
        q.Parameters.AddWithValue("open", f.OpenOnly);
        q.Parameters.Add(new NpgsqlParameter("openStates", NpgsqlDbType.Array | NpgsqlDbType.Smallint) { Value = OpenStates });
        q.Parameters.AddWithValue("off", f.Offset); q.Parameters.AddWithValue("lim", f.Limit);
        await using var rd = await q.ExecuteReaderAsync(ct);
        while (await rd.ReadAsync(ct)) { items.Add(Read(rd)); total = rd.GetInt64(15); }
        if (items.Count == 0 && f.Offset > 0) total = await CountAsync(companyId, branches, f, ct);
        return (items, total);
    }

    /// <summary>A page past the end has no rows to carry the window count: the total is counted separately so the client still learns it.</summary>
    private async Task<long> CountAsync(Guid companyId, Guid[]? branches, ChequeListQuery f, CancellationToken ct)
    {
        var page = await QueryAsync(companyId, branches, f with { Offset = 0, Limit = 1 }, ct);
        return page.Total;
    }
}
