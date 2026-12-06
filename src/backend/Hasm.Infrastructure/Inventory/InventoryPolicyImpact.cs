using Hasm.Infrastructure.CompanyConfiguration;
using Npgsql;
using CP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostPosition;
using G = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ItemGroup;
using I = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Item;
using S = Hasm.Infrastructure.CompanyDatabase.CompanySchema.InventorySettings;

namespace Hasm.Infrastructure.Inventory;

/// <summary>One item that holds at least one cost position: its group, the stored cost methods of its positions, and whether any position holds a non-zero quantity or value.</summary>
internal sealed record PolicyPositionItem(Guid ItemId, Guid GroupId, IReadOnlySet<short> StoredMethods, bool HasStock);

/// <summary>The inputs that decide how every item resolves its valuation method and its inventory account, read under one transaction (PKG-FIN-04, D-464).</summary>
internal sealed record PolicySnapshot(
    int? DefaultValuation,
    IReadOnlyDictionary<Guid, (Guid? Parent, int? Valuation)> Groups,
    IReadOnlyDictionary<Guid, long> GoodsItemsPerGroup,
    IReadOnlyList<PolicyPositionItem> PositionItems,
    Guid? DefaultAccount,
    IReadOnlyDictionary<Guid, Guid> GroupAccounts)
{
    /// <summary>The same snapshot with another inventory-account mapping (a mapping save is judged against the mapping it would create, without writing first).</summary>
    public PolicySnapshot WithAccounts(Guid? defaultAccount, IReadOnlyDictionary<Guid, Guid> groupAccounts) => this with { DefaultAccount = defaultAccount, GroupAccounts = groupAccounts };
}

/// <summary>
/// PKG-FIN-04 (findings F-350 and F-121; owner decision OD-FIN-C option (a), recorded as D-464): the ONE fail-closed guard of every configuration write that changes how an item resolves its valuation method or its
/// inventory GL account (company default valuation, group valuation, group parent, item group, inventory-accounting version) while cost positions depend on the old resolution. Nothing is reclassified and no
/// method is converted: the change is refused. (1) The method of an item with ANY cost position (even at quantity 0, because the costing engine refuses every later movement of a position whose stored method differs from
/// the resolution) may not change, except back to the method its positions already hold (the recovery of a position frozen by an earlier unguarded change); (2) a method that was decided may not become undecided while
/// a goods item resolves through it; (3) the inventory account of an item with a non-zero quantity or value may not change (a later issue would credit another account than the receipt debited).
/// The writers take the branch-structure advisory lock that every stock posting takes first, so a receipt cannot commit between this check and the save. A service guard, not a trigger (D-464).
/// </summary>
internal static class InventoryPolicyImpact
{
    public const string PolicyInUse = "valuation_policy_in_use";
    public const string MethodUnresolved = "valuation_method_unresolved";
    public const string AccountChangeHasStock = "inventory_account_change_item_has_stock";

    /// <summary>The lock every stock posting, reversal, adjustment and document entry takes first (lock order: the writer's own lock, then this one; no posting path takes the inventory locks).</summary>
    public static async Task LockAsync(NpgsqlConnection conn, NpgsqlTransaction tx, CancellationToken ct)
    {
        await using var lk = new NpgsqlCommand("SELECT pg_advisory_xact_lock(@a, @b)", conn, tx);
        lk.Parameters.AddWithValue("a", CompanyBranchService.LockKey1);
        lk.Parameters.AddWithValue("b", CompanyBranchService.LockKey2);
        await lk.ExecuteNonQueryAsync(ct);
    }

    public static async Task<PolicySnapshot> LoadAsync(NpgsqlConnection conn, NpgsqlTransaction tx, CancellationToken ct)
    {
        int? def = null;
        await using (var q = new NpgsqlCommand($"SELECT {S.DefaultValuation} FROM {S.Table}", conn, tx))
        {
            var v = await q.ExecuteScalarAsync(ct);
            if (v is short s) def = s;
        }
        var groups = new Dictionary<Guid, (Guid? Parent, int? Valuation)>();
        await using (var q = new NpgsqlCommand($"SELECT {G.Id}, {G.ParentId}, {G.Valuation} FROM {G.Table}", conn, tx))
        await using (var r = await q.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct)) groups[r.GetGuid(0)] = (r.IsDBNull(1) ? null : r.GetGuid(1), r.IsDBNull(2) ? null : r.GetInt16(2));
        var goods = new Dictionary<Guid, long>();
        await using (var q = new NpgsqlCommand($"SELECT {I.GroupId}, count(*) FROM {I.Table} WHERE {I.ItemType} = 1 GROUP BY {I.GroupId}", conn, tx))
        await using (var r = await q.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct)) goods[r.GetGuid(0)] = r.GetInt64(1);
        var positions = new List<PolicyPositionItem>();
        await using (var q = new NpgsqlCommand(
            $"SELECT p.{CP.ItemId}, i.{I.GroupId}, array_agg(DISTINCT p.{CP.Method}), bool_or(p.{CP.Quantity} <> 0 OR p.{CP.Value} <> 0) FROM {CP.Table} p JOIN {I.Table} i ON i.{I.Id} = p.{CP.ItemId} GROUP BY p.{CP.ItemId}, i.{I.GroupId}", conn, tx))
        await using (var r = await q.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct)) positions.Add(new PolicyPositionItem(r.GetGuid(0), r.GetGuid(1), r.GetFieldValue<short[]>(2).ToHashSet(), r.GetBoolean(3)));
        var accounting = await InventoryAccountingService.ReadAsync(conn, tx, null, ct);
        return new PolicySnapshot(def, groups, goods, positions, accounting.DefaultInventoryAccountId, accounting.GroupAccounts);
    }

    private static IEnumerable<Guid> Chain(IReadOnlyDictionary<Guid, (Guid? Parent, int? Valuation)> groups, Guid groupId)
    {
        var seen = new HashSet<Guid>();
        for (Guid? cur = groupId; cur is { } id && groups.ContainsKey(id) && seen.Add(id); cur = groups[id].Parent) yield return id;
    }

    /// <summary>The method an item of the group resolves to: the nearest group on the chain with its own method, else the company default.</summary>
    public static int? Method(PolicySnapshot s, Guid groupId)
    {
        foreach (var g in Chain(s.Groups, groupId)) if (s.Groups[g].Valuation is { } v) return v;
        return s.DefaultValuation;
    }

    /// <summary>The inventory account an item of the group resolves to: the nearest group on the chain with a mapping, else the company default (the rule of <see cref="InventoryAccountResolver"/>).</summary>
    public static Guid? Account(PolicySnapshot s, Guid groupId) => InventoryAccountResolver.Resolve(s.GroupAccounts, Chain(s.Groups, groupId), s.DefaultAccount);

    /// <summary>The first refusal code of the change from <paramref name="before"/> to <paramref name="after"/>, or null when no existing cost position or goods item depends on what changed.</summary>
    public static string? Evaluate(PolicySnapshot before, PolicySnapshot after)
    {
        // (2) a decided method that becomes undecided while a goods item uses the group
        foreach (var (group, count) in after.GoodsItemsPerGroup)
            if (count > 0 && Method(before, group) is not null && Method(after, group) is null) return MethodUnresolved;
        var groupBefore = before.PositionItems.ToDictionary(x => x.ItemId, x => x.GroupId);
        // (1) the method of an item with any cost position may not change (back to the stored one is allowed: recovery)
        foreach (var item in after.PositionItems)
        {
            var was = groupBefore.GetValueOrDefault(item.ItemId, item.GroupId);
            var mb = Method(before, was);
            var ma = Method(after, item.GroupId);
            if (mb is not null && ma is not null && mb != ma && item.StoredMethods.Any(m => m != ma)) return PolicyInUse;
        }
        // (3) the inventory account of an item that holds stock may not change
        foreach (var item in after.PositionItems.Where(x => x.HasStock))
        {
            var was = groupBefore.GetValueOrDefault(item.ItemId, item.GroupId);
            if (Account(before, was) is { } ab && ab != Account(after, item.GroupId)) return AccountChangeHasStock;
        }
        return null;
    }
}
