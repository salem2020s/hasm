using System.Security.Cryptography;
using System.Text;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CommercialAccounting;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Npgsql;
using NpgsqlTypes;
using A = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Account;
using V = Hasm.Infrastructure.CompanyDatabase.CompanySchema.InventoryAccountingVersion;
using VG = Hasm.Infrastructure.CompanyDatabase.CompanySchema.InventoryAccountingGroup;
using G = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemGroup;
using CC = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CompanyCurrency;
using NO = Hasm.Infrastructure.CompanyDatabase.CompanySchema.NegativeObligation;
using NG = Hasm.Infrastructure.CompanyDatabase.CompanySchema.NegativeStockGuard;
using KC = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialIssueCounter;

namespace Hasm.Infrastructure.Inventory;

/// <summary>Audit event of the inventory accounting configuration (1160 of the business stream).</summary>
public static class InventoryAccountingAuditEvents { public const short Saved = 1160; }

public sealed record InventoryAccountingGroupInput(Guid? GroupId, Guid? AccountId);
/// <summary>The complete configuration (every save is a full, immutable version). A null account means "not configured": nothing can be posted for it.
/// Phase 3.8B-2: <see cref="AdjustmentCounterAccountId"/> takes the other side of stock adjustments (stocktake shortages and surpluses); optional, but nothing with value can be adjusted until it is set.</summary>
/// Phase 3.8B-3: <see cref="ObligationAccountId"/> (O, a liability) holds negative-stock obligations until a receipt settles them and <see cref="VarianceAccountId"/> (V, optional; default the issue counter account) takes the settlement differences.
/// Phase 3.13 S4d3-5d: <see cref="CommercialIssueCounterAccountId"/> (KC, optional) is the commercial issue counter account of the COGS clearing (D-336 OQ-2). Until the clearing is activated (<see cref="CommercialClearingOptions.ClearingEnabled"/>, false in production) the service REFUSES to set it (<c>cogs_clearing_not_supported</c>).
public sealed record InventoryAccountingInput(Guid? DefaultInventoryAccountId, Guid? ReceiptCounterAccountId, Guid? IssueCounterAccountId, IReadOnlyList<InventoryAccountingGroupInput>? Groups, string? Note, Guid? AdjustmentCounterAccountId = null,
    Guid? ObligationAccountId = null, Guid? VarianceAccountId = null, Guid? CommercialIssueCounterAccountId = null);
public sealed record InventoryAccountingVersionView(Guid Id, int VersionNo, DateTimeOffset CreatedAtUtc, Guid CreatedBy, string? Note, int GroupCount, string ContentHash);
public sealed record InventoryAccountingView(InventoryAccountingVersionView? Version, Guid? DefaultInventoryAccountId, Guid? ReceiptCounterAccountId, Guid? IssueCounterAccountId, IReadOnlyDictionary<Guid, Guid> GroupAccounts, Guid? AdjustmentCounterAccountId = null,
    Guid? ObligationAccountId = null, Guid? VarianceAccountId = null, Guid? CommercialIssueCounterAccountId = null);
public sealed record InventoryAccountRef(Guid Id, string Code, string? NameAr, string? NameEn, int Type);
public sealed record InventoryAccountingLookups(IReadOnlyList<InventoryAccountRef> Accounts, IReadOnlyList<(Guid Id, string Code, string? NameAr, string? NameEn, Guid? ParentId)> Groups);

/// <summary>The accounts a posting would use for one item group under one configuration version.</summary>
public sealed record ResolvedInventoryAccounts(int VersionNo, Guid VersionId, Guid InventoryAccountId, Guid? ReceiptCounterAccountId, Guid? IssueCounterAccountId, Guid? AdjustmentCounterAccountId = null,
    Guid? ObligationAccountId = null, Guid? VarianceAccountId = null);

/// <summary>Pure resolution of the inventory account of a group: the nearest group on the chain (the group itself first, then its parents) with a mapping, otherwise the company default; null when none is configured.</summary>
public static class InventoryAccountResolver
{
    public static Guid? Resolve(IReadOnlyDictionary<Guid, Guid> groupAccounts, IEnumerable<Guid> chain, Guid? companyDefault)
    {
        foreach (var g in chain) if (groupAccounts.TryGetValue(g, out var account)) return account;
        return companyDefault;
    }
}

/// <summary>
/// The versioned company configuration of the inventory accounts (Phase 3.7A). <b>No authorization here by design:</b> <see cref="InventoryAccountingManagementService"/> wraps it. Every save creates a new IMMUTABLE version
/// holding the complete mapping (audited, optimistic concurrency by version number, serialised by an advisory lock); an unchanged configuration creates nothing; earlier versions are never touched, so a posting can always
/// be traced to the exact configuration it used. Nothing is hard-coded or seeded: an unconfigured company simply cannot post.
/// Validation against the LIVE chart at save time: inventory accounts must be active, postable (not group) ASSET accounts; counter accounts active and postable and never an inventory account of the same version;
/// no account may be limited to a foreign currency (stock is valued in the base currency). The posting slice validates again at posting time (the chart may have changed since).
/// </summary>
public sealed class InventoryAccountingService(CompanyDatabaseResolver resolver, CompanyAuditedTransactions transactions, TimeProvider clock, CommercialClearingOptions? clearing = null, ICommercialDocumentTypeRegistry? commercialTypes = null)
{
    private readonly CommercialClearingOptions clearingOptions = clearing ?? CommercialClearingOptions.Production;

    /// <summary>Whether the COGS clearing is composed in (S4d3-5d). FALSE in production: KC cannot be set and the pairing check does not run.</summary>
    public bool ClearingEnabled => clearingOptions.ClearingEnabled;

    internal const int LockKey1 = 0x48494143;   // "HIAC"
    internal const int LockKey2 = 1;

    private sealed class Abort(ConfigStatus status, string code, long? current = null, IReadOnlyList<FieldError>? fields = null) : Exception(code)
    {
        public ConfigResult<T> To<T>() => new(status, code, default, fields, current);
    }
    private sealed class Unchanged(InventoryAccountingView view) : Exception("unchanged") { public InventoryAccountingView View { get; } = view; }

    private static string Cols(bool withKc = false) => $"{V.Id}, {V.VersionNo}, {V.CreatedAtUtc}, {V.CreatedBy}, {V.Note}, {V.DefaultAccountId}, {V.ReceiptCounterAccountId}, {V.IssueCounterAccountId}, {V.GroupCount}, {V.ContentHash}, {V.AdjustmentCounterAccountId}, {V.ObligationAccountId}, {V.VarianceAccountId}" + (withKc ? $", {KC.AccountId}" : "");

    public static async Task<InventoryAccountingView> ReadAsync(NpgsqlConnection conn, NpgsqlTransaction? tx, int? versionNo, CancellationToken ct, bool withKc = false)
    {
        InventoryAccountingVersionView? version = null; Guid? def = null, receipt = null, issue = null, adjustment = null, obligation = null, variance = null, commercial = null;
        await using (var cmd = new NpgsqlCommand($"SELECT {Cols(withKc)} FROM {V.Table} " + (versionNo is null ? $"ORDER BY {V.VersionNo} DESC LIMIT 1" : $"WHERE {V.VersionNo} = @n"), conn, tx))
        {
            if (versionNo is not null) cmd.Parameters.AddWithValue("n", versionNo.Value);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (await r.ReadAsync(ct))
            {
                version = new InventoryAccountingVersionView(r.GetGuid(0), r.GetInt32(1), new DateTimeOffset(r.GetDateTime(2), TimeSpan.Zero), r.GetGuid(3), r.IsDBNull(4) ? null : r.GetString(4), r.GetInt32(8), r.GetString(9).Trim());
                def = r.IsDBNull(5) ? null : r.GetGuid(5); receipt = r.IsDBNull(6) ? null : r.GetGuid(6); issue = r.IsDBNull(7) ? null : r.GetGuid(7); adjustment = r.IsDBNull(10) ? null : r.GetGuid(10);
                obligation = r.IsDBNull(11) ? null : r.GetGuid(11); variance = r.IsDBNull(12) ? null : r.GetGuid(12); if (withKc) commercial = r.IsDBNull(13) ? null : r.GetGuid(13);
            }
        }
        var groups = new Dictionary<Guid, Guid>();
        if (version is not null)
        {
            await using var cmd = new NpgsqlCommand($"SELECT {VG.GroupId}, {VG.AccountId} FROM {VG.Table} WHERE {VG.VersionId} = @v", conn, tx);
            cmd.Parameters.AddWithValue("v", version.Id);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) groups[r.GetGuid(0)] = r.GetGuid(1);
        }
        return new InventoryAccountingView(version, def, receipt, issue, groups, adjustment, obligation, variance, commercial);
    }

    public async Task<InventoryAccountingView> GetAsync(Guid companyId, int? versionNo = null, CancellationToken ct = default)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        return await ReadAsync(conn, null, versionNo, ct, clearingOptions.ClearingEnabled);
    }

    public async Task<IReadOnlyList<InventoryAccountingVersionView>> ListVersionsAsync(Guid companyId, CancellationToken ct = default)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        await using var cmd = new NpgsqlCommand($"SELECT {Cols()} FROM {V.Table} ORDER BY {V.VersionNo} DESC", conn);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        var list = new List<InventoryAccountingVersionView>();
        while (await r.ReadAsync(ct)) list.Add(new InventoryAccountingVersionView(r.GetGuid(0), r.GetInt32(1), new DateTimeOffset(r.GetDateTime(2), TimeSpan.Zero), r.GetGuid(3), r.IsDBNull(4) ? null : r.GetString(4), r.GetInt32(8), r.GetString(9).Trim()));
        return list;
    }

    /// <summary>The accounts and groups a configuration screen may pick: active postable accounts and all item groups.</summary>
    public async Task<InventoryAccountingLookups> LookupsAsync(Guid companyId, IReadOnlyCollection<Guid>? alsoInclude = null, CancellationToken ct = default)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        var accounts = new List<InventoryAccountRef>();
        await using (var q = new NpgsqlCommand($"SELECT {A.Id}, {A.Code}, {A.NameAr}, {A.NameEn}, {A.Type} FROM {A.Table} WHERE ({A.IsActive} AND NOT {A.IsGroup}) OR {A.Id} = ANY(@extra) ORDER BY {A.Code}", conn))
        {
            q.Parameters.Add(new NpgsqlParameter("extra", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = (alsoInclude ?? []).ToArray() });
        await using (var r = await q.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct)) accounts.Add(new InventoryAccountRef(r.GetGuid(0), r.GetString(1), r.IsDBNull(2) ? null : r.GetString(2), r.IsDBNull(3) ? null : r.GetString(3), r.GetInt16(4)));
        }
        var groups = new List<(Guid, string, string?, string?, Guid?)>();
        await using (var q = new NpgsqlCommand($"SELECT {G.Id}, {G.Code}, {G.NameAr}, {G.NameEn}, {G.ParentId} FROM {G.Table} ORDER BY {G.Code}", conn))
        await using (var r = await q.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct)) groups.Add((r.GetGuid(0), r.GetString(1), r.IsDBNull(2) ? null : r.GetString(2), r.IsDBNull(3) ? null : r.GetString(3), r.IsDBNull(4) ? null : r.GetGuid(4)));
        return new InventoryAccountingLookups(accounts, groups);
    }

    internal sealed record AccountRow(Guid Id, int Type, bool IsGroup, bool IsActive, int Policy, string? Currency);

    private static async Task<Dictionary<Guid, AccountRow>> AccountsAsync(NpgsqlConnection conn, NpgsqlTransaction tx, IEnumerable<Guid> ids, CancellationToken ct)
    {
        var map = new Dictionary<Guid, AccountRow>();
        await using var q = new NpgsqlCommand($"SELECT {A.Id}, {A.Type}, {A.IsGroup}, {A.IsActive}, {A.CurrencyPolicy}, {A.CurrencyCode} FROM {A.Table} WHERE {A.Id} = ANY(@ids) FOR SHARE", conn, tx);
        q.Parameters.Add(new NpgsqlParameter("ids", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = ids.Distinct().ToArray() });
        await using var r = await q.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) map[r.GetGuid(0)] = new AccountRow(r.GetGuid(0), r.GetInt16(1), r.GetBoolean(2), r.GetBoolean(3), r.GetInt16(4), r.IsDBNull(5) ? null : r.GetString(5).Trim());
        return map;
    }

    /// <summary>The adjustment counter account (3.8B-2) enters the hash only when it is set, so the hash of every configuration without one is exactly what it was before (an unchanged save stays a no-op).</summary>
    private static string Hash(InventoryAccountingInput n, IReadOnlyDictionary<Guid, Guid> groups) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{n.DefaultInventoryAccountId}|{n.ReceiptCounterAccountId}|{n.IssueCounterAccountId}|" + string.Join(";", groups.OrderBy(g => g.Key).Select(g => $"{g.Key}:{g.Value}"))
            + (n.AdjustmentCounterAccountId is { } adj ? $"|adjustment:{adj}" : "")
            + (n.ObligationAccountId is { } obl ? $"|obligation:{obl}" : "") + (n.VarianceAccountId is { } vr ? $"|variance:{vr}" : "")
            + (n.CommercialIssueCounterAccountId is { } kc ? $"|commercial-issue-counter:{kc}" : "")))).ToLowerInvariant();

    public async Task<ConfigResult<InventoryAccountingView>> SaveAsync(Guid actor, Guid companyId, long? expectedVersion, InventoryAccountingInput? input, CancellationToken ct = default)
    {
        if (expectedVersion is null) return ConfigResult<InventoryAccountingView>.Fail(ConfigStatus.PreconditionRequired, "precondition_required");
        if (input is null) return ConfigResult<InventoryAccountingView>.Invalid([new("body", "required")]);
        var errors = new List<FieldError>();
        var note = string.IsNullOrWhiteSpace(input.Note) ? null : input.Note.Trim();
        if (note is { Length: > 500 }) errors.Add(new("note", "too_long"));
        var groups = new Dictionary<Guid, Guid>();
        var supplied = input.Groups ?? [];
        for (var i = 0; i < supplied.Count; i++)
        {
            var g = supplied[i];
            if (g.GroupId is not { } gid || gid == Guid.Empty) { errors.Add(new($"groups[{i}].groupId", "required")); continue; }
            if (g.AccountId is not { } aid || aid == Guid.Empty) { errors.Add(new($"groups[{i}].accountId", "required")); continue; }
            if (!groups.TryAdd(gid, aid)) errors.Add(new($"groups[{i}].groupId", "duplicate_group"));
        }
        if (errors.Count > 0) return ConfigResult<InventoryAccountingView>.Invalid(errors);
        try
        {
            var saved = await transactions.ExecuteAsync(companyId, async work =>
            {
                await using (var lk = new NpgsqlCommand("SELECT pg_advisory_xact_lock(@a, @b)", work.Connection, work.Transaction))
                {
                    lk.Parameters.AddWithValue("a", LockKey1); lk.Parameters.AddWithValue("b", LockKey2);
                    await lk.ExecuteNonQueryAsync(ct);
                }
                var current = await ReadAsync(work.Connection, work.Transaction, null, ct, clearingOptions.ClearingEnabled);
                var currentNo = current.Version?.VersionNo ?? 0;
                if (currentNo != expectedVersion) throw new Abort(ConfigStatus.PreconditionFailed, "accounting_version_conflict", currentNo);
                // base currency: stock is valued in it, so no configured account may be limited to another currency
                string? baseCurrency;
                await using (var bq = new NpgsqlCommand($"SELECT {CC.Code} FROM {CC.Table} WHERE {CC.IsBase}", work.Connection, work.Transaction)) baseCurrency = (await bq.ExecuteScalarAsync(ct))?.ToString()?.Trim();
                var allIds = groups.Values.Concat(new[] { input.DefaultInventoryAccountId, input.ReceiptCounterAccountId, input.IssueCounterAccountId, input.AdjustmentCounterAccountId, input.ObligationAccountId, input.VarianceAccountId, input.CommercialIssueCounterAccountId }.Where(x => x is not null).Select(x => x!.Value)).ToList();
                var accounts = await AccountsAsync(work.Connection, work.Transaction, allIds, ct);
                var fields = new List<FieldError>();
                void Check(Guid? id, string field, bool inventory)
                {
                    if (id is not { } v) return;
                    if (!accounts.TryGetValue(v, out var a)) { fields.Add(new(field, "account_not_found")); return; }
                    if (a.IsGroup) fields.Add(new(field, "account_not_postable"));
                    else if (!a.IsActive) fields.Add(new(field, "account_inactive"));
                    else if (inventory && a.Type != (int)AccountType.Asset) fields.Add(new(field, "inventory_account_must_be_asset"));
                    else if (a.Policy == (int)AccountCurrencyPolicy.Specific && !string.Equals(a.Currency, baseCurrency, StringComparison.Ordinal)) fields.Add(new(field, "account_currency_not_base"));
                }
                Check(input.DefaultInventoryAccountId, "defaultInventoryAccountId", true);
                Check(input.ReceiptCounterAccountId, "receiptCounterAccountId", false);
                Check(input.IssueCounterAccountId, "issueCounterAccountId", false);
                Check(input.AdjustmentCounterAccountId, "adjustmentCounterAccountId", false);
                var groupIds = (await GroupIdsAsync(work, groups.Keys, ct));
                var index = 0;
                foreach (var (gid, aid) in groups)
                {
                    if (!groupIds.Contains(gid)) fields.Add(new($"groups[{index}].groupId", "group_not_found"));
                    Check(aid, $"groups[{index}].accountId", true);
                    index++;
                }
                var inventoryAccounts = groups.Values.Append(input.DefaultInventoryAccountId ?? Guid.Empty).Where(x => x != Guid.Empty).ToHashSet();
                if (input.ReceiptCounterAccountId is { } rc && inventoryAccounts.Contains(rc)) fields.Add(new("receiptCounterAccountId", "counter_equals_inventory_account"));
                if (input.IssueCounterAccountId is { } ic && inventoryAccounts.Contains(ic)) fields.Add(new("issueCounterAccountId", "counter_equals_inventory_account"));
                if (input.AdjustmentCounterAccountId is { } ac && inventoryAccounts.Contains(ac)) fields.Add(new("adjustmentCounterAccountId", "counter_equals_inventory_account"));
                // Phase 3.8B-3 (R8, R17): O is a liability, never an inventory account nor the issue or receipt counter; V never an inventory account, O or the receipt counter
                Check(input.ObligationAccountId, "obligationAccountId", false);
                Check(input.VarianceAccountId, "varianceAccountId", false);
                if (input.ObligationAccountId is { } oa)
                {
                    if (accounts.TryGetValue(oa, out var oacc) && oacc.Type != (int)AccountType.Liability) fields.Add(new("obligationAccountId", "obligation_account_must_be_liability"));
                    if (inventoryAccounts.Contains(oa)) fields.Add(new("obligationAccountId", "counter_equals_inventory_account"));
                    else if (oa == input.IssueCounterAccountId || oa == input.ReceiptCounterAccountId) fields.Add(new("obligationAccountId", "obligation_equals_counter_account"));
                }
                if (input.VarianceAccountId is { } va)
                {
                    if (inventoryAccounts.Contains(va)) fields.Add(new("varianceAccountId", "counter_equals_inventory_account"));
                    else if (va == input.ObligationAccountId) fields.Add(new("varianceAccountId", "variance_equals_obligation_account"));
                    else if (va == input.ReceiptCounterAccountId) fields.Add(new("varianceAccountId", "variance_equals_receipt_counter_account"));
                }
                // review M5: the receipt counter G that will settle the OPEN negative-stock obligations may not be the O or V they were issued with
                if (input.ReceiptCounterAccountId is { } liveG)
                {
                    await using var q = new NpgsqlCommand($"SELECT EXISTS (SELECT 1 FROM {NO.Table} o WHERE (o.{NO.ObligationAccountId} = @g OR o.{NO.VarianceAccountId} = @g) AND {NG.OpenQuantityFunction}(o.{NO.Id}) > 0)", work.Connection, work.Transaction);
                    q.Parameters.AddWithValue("g", liveG);
                    if ((bool)(await q.ExecuteScalarAsync(ct))!) fields.Add(new("receiptCounterAccountId", "receipt_counter_equals_open_obligation_account"));
                }
                // Phase 3.13 S4d3-5d (D-336 OQ-2): the commercial issue counter KC and the pairing consistency; BOTH inert while the clearing is not composed in (production)
                await ValidateClearingAsync(work, input, groups, current, accounts, baseCurrency, fields, ct);
                if (fields.Count > 0) throw new Abort(ConfigStatus.Invalid, "validation_failed", fields: fields);
                var hash = Hash(input, groups);
                if (current.Version is { } cv && cv.ContentHash == hash && (note is null || string.Equals(note, cv.Note, StringComparison.Ordinal))) throw new Unchanged(current);   // a new note on an identical mapping is still recorded as a version
                // PKG-FIN-04 (F-121, D-464): a mapping that changes the resolved inventory account of an item holding stock is refused (nothing is reclassified); judged under the lock every stock posting takes first
                await InventoryPolicyImpact.LockAsync(work.Connection, work.Transaction, ct);
                var policyBefore = await InventoryPolicyImpact.LoadAsync(work.Connection, work.Transaction, ct);
                if (InventoryPolicyImpact.Evaluate(policyBefore, policyBefore.WithAccounts(input.DefaultInventoryAccountId, groups)) is { } policyRefusal) throw new Abort(ConfigStatus.Conflict, policyRefusal);
                var versionId = Guid.NewGuid(); var no = currentNo + 1; var now = clock.GetUtcNow().UtcDateTime;
                // the KC column is named ONLY when KC is set (possible under the flag only): flag off, the statement is exactly the one before 0050
                var kcCol = input.CommercialIssueCounterAccountId is null ? "" : $", {KC.AccountId}"; var kcVal = input.CommercialIssueCounterAccountId is null ? "" : ", @kc";
                await using (var ins = new NpgsqlCommand($"INSERT INTO {V.Table} ({V.Id}, {V.VersionNo}, {V.CreatedAtUtc}, {V.CreatedBy}, {V.Note}, {V.DefaultAccountId}, {V.ReceiptCounterAccountId}, {V.IssueCounterAccountId}, {V.GroupCount}, {V.ContentHash}, {V.AdjustmentCounterAccountId}, {V.ObligationAccountId}, {V.VarianceAccountId}{kcCol}) VALUES (@id, @no, @now, @by, @note, @d, @r, @i, @c, @h, @adj, @obl, @var{kcVal})", work.Connection, work.Transaction))
                {
                    ins.Parameters.AddWithValue("id", versionId); ins.Parameters.AddWithValue("no", no); ins.Parameters.AddWithValue("now", now); ins.Parameters.AddWithValue("by", actor);
                    ins.Parameters.Add(new NpgsqlParameter("note", NpgsqlDbType.Varchar) { Value = (object?)note ?? DBNull.Value });
                    ins.Parameters.AddWithValue("d", (object?)input.DefaultInventoryAccountId ?? DBNull.Value); ins.Parameters.AddWithValue("r", (object?)input.ReceiptCounterAccountId ?? DBNull.Value);
                    ins.Parameters.AddWithValue("i", (object?)input.IssueCounterAccountId ?? DBNull.Value); ins.Parameters.AddWithValue("c", groups.Count); ins.Parameters.AddWithValue("h", hash);
                    ins.Parameters.Add(new NpgsqlParameter("adj", NpgsqlDbType.Uuid) { Value = (object?)input.AdjustmentCounterAccountId ?? DBNull.Value });
                    ins.Parameters.Add(new NpgsqlParameter("obl", NpgsqlDbType.Uuid) { Value = (object?)input.ObligationAccountId ?? DBNull.Value });
                    ins.Parameters.Add(new NpgsqlParameter("var", NpgsqlDbType.Uuid) { Value = (object?)input.VarianceAccountId ?? DBNull.Value });
                    if (input.CommercialIssueCounterAccountId is { } kcValue) ins.Parameters.Add(new NpgsqlParameter("kc", NpgsqlDbType.Uuid) { Value = kcValue });
                    await ins.ExecuteNonQueryAsync(ct);
                }
                foreach (var (gid, aid) in groups)
                {
                    await using var g = new NpgsqlCommand($"INSERT INTO {VG.Table} ({VG.VersionId}, {VG.GroupId}, {VG.AccountId}) VALUES (@v, @g, @a)", work.Connection, work.Transaction);
                    g.Parameters.AddWithValue("v", versionId); g.Parameters.AddWithValue("g", gid); g.Parameters.AddWithValue("a", aid);
                    await g.ExecuteNonQueryAsync(ct);
                }
                await work.AppendAuditAsync(new AuditEventData(InventoryAccountingAuditEvents.Saved, ActorUserId: actor, SubjectId: versionId, Detail: $"inventory accounting v{no} groups={groups.Count} hash={hash[..16]}" + (input.CommercialIssueCounterAccountId is { } kcAudit ? $" commercialIssueCounter={kcAudit}" : "")), ct);
                return await ReadAsync(work.Connection, work.Transaction, no, ct, clearingOptions.ClearingEnabled);
            }, ct);
            return ConfigResult<InventoryAccountingView>.Ok(saved);
        }
        catch (Unchanged same) { return ConfigResult<InventoryAccountingView>.Ok(same.View); }
        catch (Abort abort) { return abort.To<InventoryAccountingView>(); }
    }

    private const string KcField = "commercialIssueCounterAccountId";

    /// <summary>
    /// S4d3-5d. (1) KC set while the clearing is not composed in: <c>cogs_clearing_not_supported</c> on the KC field (the same code as the S4a mapping refusal), nothing else judged. (2) With the clearing composed in: the K-class rule of <see cref="IssueClearingJudges.JudgeClearingAccount"/> with the SAME stable codes as the
    /// database guard of migration 0050 (<see cref="KcRefusal"/>). (3) With the clearing composed in and K or KC changed against the current version: the pairing consistency (<c>cogs_pairing_inconsistent</c>, or <c>cogs_issue_counter_unknown</c>) of every registered delivery type and the invoice type paired with it, under the EFFECTIVE commercial accounting version.
    /// Only the NEW version is judged; a later K or KC change never refuses a document (design). The refusals are field errors; nothing is written.
    /// </summary>
    private async Task ValidateClearingAsync(CompanyAuditedWork work, InventoryAccountingInput input, IReadOnlyDictionary<Guid, Guid> groups, InventoryAccountingView current, IReadOnlyDictionary<Guid, AccountRow> accounts, string? baseCurrency, List<FieldError> fields, CancellationToken ct)
    {
        if (!clearingOptions.ClearingEnabled)
        {
            if (input.CommercialIssueCounterAccountId is not null) fields.Add(new(KcField, CommercialEffectReasons.CogsClearingNotSupported));
            return;
        }
        var versions = await CommercialAccountingService.ReadEffectiveVersionsAsync(work.Connection, work.Transaction, ct);
        if (input.CommercialIssueCounterAccountId is { } kc)
        {
            var cogs = versions.SelectMany(v => v.Lines).Where(l => l.CogsAccountId is not null).Select(l => l.CogsAccountId!.Value).Distinct().ToList();
            if (KcRefusal(input, kc, groups, accounts.TryGetValue(kc, out var row) ? row : null, baseCurrency, cogs) is { } code) fields.Add(new(KcField, code));
        }
        if (input.IssueCounterAccountId != current.IssueCounterAccountId || input.CommercialIssueCounterAccountId != current.CommercialIssueCounterAccountId)
            if (commercialTypes is not null && PairingRefusal(commercialTypes, versions, input.IssueCounterAccountId) is { } pairing)
                fields.Add(new(input.IssueCounterAccountId != current.IssueCounterAccountId ? "issueCounterAccountId" : KcField, pairing));
    }

    /// <summary>The K-class rule for KC as ONE stable code, in the order and with the codes of the database guard of migration 0050 (not postable / asset / base currency / equals the issue counter / the receipt counter / another configured account / a group inventory account), then, service only (design OQ-2: distinct from every C), <c>kc_equals_cogs_account</c>. Null = valid.</summary>
    internal static string? KcRefusal(InventoryAccountingInput input, Guid kc, IReadOnlyDictionary<Guid, Guid> groups, AccountRow? row, string? baseCurrency, IReadOnlyCollection<Guid> cogsAccountIds)
    {
        if (kc == Guid.Empty) return "kc_account_not_postable";
        var others = new[] { input.ReceiptCounterAccountId, input.DefaultInventoryAccountId, input.AdjustmentCounterAccountId, input.ObligationAccountId, input.VarianceAccountId }.Where(x => x is not null).Select(x => x!.Value).ToList();
        var facts = row is null ? null : new ClearingAccountFacts(row.Id, (AccountType)row.Type, row.IsGroup, row.IsActive, (AccountCurrencyPolicy)row.Policy, row.Currency);
        var v = IssueClearingJudges.JudgeClearingAccount(new ClearingAccountInput(kc, facts, baseCurrency, input.IssueCounterAccountId, [.. groups.Values], others, cogsAccountIds)).Violations;
        if (v.Contains(ClearingAccountViolation.NotFound) || v.Contains(ClearingAccountViolation.NotPostable) || v.Contains(ClearingAccountViolation.Inactive)) return "kc_account_not_postable";
        if (v.Contains(ClearingAccountViolation.NotAsset)) return "kc_account_not_asset";
        if (v.Contains(ClearingAccountViolation.CurrencyNotBase)) return "kc_account_currency_not_base";
        if (v.Contains(ClearingAccountViolation.EqualsCompanyCounter)) return "kc_equals_issue_counter";
        if (input.ReceiptCounterAccountId == kc) return "kc_equals_receipt_counter";
        if (v.Contains(ClearingAccountViolation.EqualsVersionAccount)) return "kc_equals_configured_account";
        if (v.Contains(ClearingAccountViolation.IsInventoryAccount)) return "kc_equals_inventory_account";
        if (v.Contains(ClearingAccountViolation.EqualsCogsAccount)) return "kc_equals_cogs_account";
        return null;
    }

    /// <summary>The pairing consistency (<see cref="IssueClearingJudges.JudgePairing"/>) of every registered pair of an always-executing (delivery) type and the invoice-trigger type it invoices into (an <c>Invoices</c> link pair), each type's COGS account taken from the EFFECTIVE commercial accounting version, against the NEW company counter K. First refusal wins; null = consistent or nothing paired.</summary>
    internal static string? PairingRefusal(ICommercialDocumentTypeRegistry types, IReadOnlyList<MappingVersionView> effectiveVersions, Guid? newCompanyCounter)
    {
        foreach (var p in types.LinkPairs.Where(p => p.Kind == (short)CommercialLinkKind.Invoices && types.RoleOf(p.Source) == PhysicalRole.ExecutesAlways && types.RoleOf(p.Target) == PhysicalRole.ExecutesInDirectMode))
        {
            var delivery = CommercialEffectJudge.EffectiveLine(effectiveVersions, p.Source)?.CogsAccountId;
            var invoice = CommercialEffectJudge.EffectiveLine(effectiveVersions, p.Target)?.CogsAccountId;
            if (IssueClearingJudges.JudgePairing(delivery, invoice, newCompanyCounter) is { } code) return code;
        }
        return null;
    }

    private static async Task<HashSet<Guid>> GroupIdsAsync(CompanyAuditedWork work, IEnumerable<Guid> ids, CancellationToken ct)
    {
        var set = new HashSet<Guid>();
        await using var q = new NpgsqlCommand($"SELECT {G.Id} FROM {G.Table} WHERE {G.Id} = ANY(@ids)", work.Connection, work.Transaction);
        q.Parameters.Add(new NpgsqlParameter("ids", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = ids.Distinct().ToArray() });
        await using var r = await q.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) set.Add(r.GetGuid(0));
        return set;
    }

    /// <summary>
    /// The accounts a posting for an item of <paramref name="groupId"/> uses under the CURRENT configuration, inside the caller's transaction (the posting slice calls this). Refuses with <c>inventory_account_not_configured</c>
    /// when no inventory account resolves; the counter account of the required document kind is checked by the caller with the same refusal style.
    /// </summary>
    public static async Task<ResolvedInventoryAccounts> ResolveAsync(CompanyAuditedWork work, Guid groupId, CancellationToken ct)
    {
        var cfg = await ReadAsync(work.Connection, work.Transaction, null, ct);
        if (cfg.Version is null) throw new InvalidOperationException("inventory_accounting_not_configured");
        var parents = new Dictionary<Guid, Guid?>();
        await using (var q = new NpgsqlCommand($"SELECT {G.Id}, {G.ParentId} FROM {G.Table}", work.Connection, work.Transaction))
        await using (var r = await q.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct)) parents[r.GetGuid(0)] = r.IsDBNull(1) ? null : r.GetGuid(1);
        var chain = new List<Guid>();
        for (Guid? cur = groupId; cur is { } id && parents.ContainsKey(id) && !chain.Contains(id); cur = parents[id]) chain.Add(id);
        var account = InventoryAccountResolver.Resolve(cfg.GroupAccounts, chain, cfg.DefaultInventoryAccountId) ?? throw new InvalidOperationException("inventory_account_not_configured");
        return new ResolvedInventoryAccounts(cfg.Version.VersionNo, cfg.Version.Id, account, cfg.ReceiptCounterAccountId, cfg.IssueCounterAccountId, cfg.AdjustmentCounterAccountId, cfg.ObligationAccountId, cfg.VarianceAccountId);
    }

    /// <summary>The single posting-time rule for one inventory (or counter) account, shared with the purchasing planners (S7-1 option B: the stock engine's mapping stays the one authority, no second rule). Pure; null when usable.</summary>
    internal static string? CheckPostingAccount(AccountRow? a, bool inventory, string? baseCurrency)
    {
        if (a is null) return "inventory_account_not_found";
        if (a.IsGroup) return "inventory_account_not_postable";
        if (!a.IsActive) return "inventory_account_inactive";
        if (inventory && a.Type != (int)AccountType.Asset) return "inventory_account_must_be_asset";
        if (a.Policy == (int)AccountCurrencyPolicy.Specific && !string.Equals(a.Currency, baseCurrency, StringComparison.Ordinal)) return "inventory_account_currency_not_base";
        return null;
    }

    /// <summary>
    /// Re-validates, at POSTING time and inside the caller's transaction, the accounts a posting is about to use against the live chart (the chart may have changed since the configuration was saved): inventory accounts must
    /// exist, be postable and active ASSET accounts, the counter account must exist, be postable and active, and none may be limited to a foreign currency. Returns the first refusal code, or null when all are usable.
    /// </summary>
    public static async Task<string?> ValidateForPostingAsync(CompanyAuditedWork work, IReadOnlyCollection<Guid> inventoryAccounts, Guid? counterAccount, CancellationToken ct)
    {
        string? baseCurrency;
        await using (var bq = new NpgsqlCommand($"SELECT {CC.Code} FROM {CC.Table} WHERE {CC.IsBase}", work.Connection, work.Transaction)) baseCurrency = (await bq.ExecuteScalarAsync(ct))?.ToString()?.Trim();
        var ids = inventoryAccounts.Concat(counterAccount is { } c ? [c] : []).ToList();
        var accounts = await AccountsAsync(work.Connection, work.Transaction, ids, ct);
        string? Check(Guid id, bool inventory) => CheckPostingAccount(accounts.TryGetValue(id, out var a) ? a : null, inventory, baseCurrency);
        foreach (var id in inventoryAccounts) if (Check(id, true) is { } e) return e;
        if (counterAccount is { } ca)
        {
            if (inventoryAccounts.Contains(ca)) return "counter_equals_inventory_account";
            if (Check(ca, false) is { } e) return e.Replace("inventory_account", "counter_account");
        }
        return null;
    }
}

/// <summary>Authorized entry point: view needs <c>company.inventoryaccounting.view</c>, saving <c>company.inventoryaccounting.configure</c> (company-wide), re-read on every call.</summary>
public sealed class InventoryAccountingManagementService(AccessService access, InventoryAccountingService accounting)
{
    private static ConfigResult<T> Denied<T>() => ConfigResult<T>.Fail(ConfigStatus.Forbidden, "forbidden");
    private Task<bool> Can(Guid user, Guid company, string code, CancellationToken ct) => access.IsAllowedAsync(user, company, code, ScopeTarget.Company, ct);

    /// <summary>Whoever may configure may also read (the screen cannot be used otherwise).</summary>
    private async Task<bool> CanView(Guid user, Guid company, CancellationToken ct) => await Can(user, company, PermissionCatalog.Codes.InventoryAccountingView, ct) || await Can(user, company, PermissionCatalog.Codes.InventoryAccountingConfigure, ct);

    public async Task<ConfigResult<InventoryAccountingView>> GetAsync(Guid user, Guid company, CancellationToken ct = default) =>
        await CanView(user, company, ct) ? ConfigResult<InventoryAccountingView>.Ok(await accounting.GetAsync(company, null, ct)) : Denied<InventoryAccountingView>();

    public async Task<ConfigResult<IReadOnlyList<InventoryAccountingVersionView>>> VersionsAsync(Guid user, Guid company, CancellationToken ct = default) =>
        await CanView(user, company, ct) ? ConfigResult<IReadOnlyList<InventoryAccountingVersionView>>.Ok(await accounting.ListVersionsAsync(company, ct)) : Denied<IReadOnlyList<InventoryAccountingVersionView>>();

    /// <summary>The accounts and groups to show or pick: every active postable account plus the ones the given configuration already uses (so an account deactivated later is still named). Viewers and configurers.</summary>
    public async Task<ConfigResult<InventoryAccountingLookups>> LookupsAsync(Guid user, Guid company, IReadOnlyCollection<Guid>? referenced = null, CancellationToken ct = default) =>
        await Can(user, company, PermissionCatalog.Codes.InventoryAccountingView, ct) || await Can(user, company, PermissionCatalog.Codes.InventoryAccountingConfigure, ct) ? ConfigResult<InventoryAccountingLookups>.Ok(await accounting.LookupsAsync(company, referenced, ct)) : Denied<InventoryAccountingLookups>();

    public async Task<ConfigResult<InventoryAccountingView>> SaveAsync(Guid user, Guid company, long? expectedVersion, InventoryAccountingInput? input, CancellationToken ct = default) =>
        await Can(user, company, PermissionCatalog.Codes.InventoryAccountingConfigure, ct) ? await accounting.SaveAsync(user, company, expectedVersion, input, ct) : Denied<InventoryAccountingView>();

    /// <summary>Whether the COGS clearing is composed in (the screen shows the KC field only then; always false in production).</summary>
    public bool ClearingEnabled => accounting.ClearingEnabled;

    public async Task<bool> CanConfigureAsync(Guid user, Guid company, CancellationToken ct = default) => await Can(user, company, PermissionCatalog.Codes.InventoryAccountingConfigure, ct);
}
