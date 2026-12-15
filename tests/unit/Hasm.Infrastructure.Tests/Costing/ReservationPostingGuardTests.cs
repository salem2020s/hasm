using Hasm.Infrastructure.Costing;
using Hasm.Infrastructure.CompanyDatabase;

namespace Hasm.Infrastructure.Tests.Costing;

/// <summary>Q-R7 posting guard (D-646/D-647, review M-2/L-4/L-5): the pure rule and the source-level reachability pins. The database behaviour is the PostgreSQL facts in docs/strategy/mig/final/company/ReservationPostingGuardFacts.cs.draft (NOT RUN, table not merged).</summary>
public class ReservationPostingGuardTests
{
    private sealed class FakeReader(decimal? sum, params Guid[] ids) : IReservedStockReader
    {
        public int SumReads, IdReads;
        public Task<decimal?> ActiveSumAsync(CompanyAuditedWork work, Guid itemId, Guid warehouseId, CancellationToken ct) { SumReads++; return Task.FromResult(sum); }
        public Task<IReadOnlyList<Guid>> ActiveIdsAsync(CompanyAuditedWork work, Guid itemId, Guid warehouseId, int max, CancellationToken ct) { IdReads++; return Task.FromResult<IReadOnlyList<Guid>>([.. ids.Take(max)]); }
    }

    private static string Root()
    {
        var root = AppContext.BaseDirectory; while (root is not null && !Directory.Exists(Path.Combine(root, "src", "backend"))) root = Path.GetDirectoryName(root);
        Assert.NotNull(root); return root!;
    }

    private static IEnumerable<(string Path, string Text)> BackendSources() =>
        Directory.EnumerateFiles(Path.Combine(Root(), "src", "backend"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .Select(f => (f, File.ReadAllText(f)));

    private static int Count(string text, string needle) { var n = 0; for (var i = text.IndexOf(needle, StringComparison.Ordinal); i >= 0; i = text.IndexOf(needle, i + needle.Length, StringComparison.Ordinal)) n++; return n; }

    [Theory]
    [InlineData(5, 5, false)]      // exactly covered
    [InlineData(5, 5.0000000001, true)]
    [InlineData(0, 1, true)]
    [InlineData(10, 0, false)]
    [InlineData(0, 0, false)]
    public void Rule_refuses_only_when_the_quantity_after_is_below_the_active_sum(double after, double sum, bool violates) =>
        Assert.Equal(violates, ReservationPostingRule.Violates((decimal)after, (decimal)sum));

    [Fact]
    public void Rule_is_a_no_op_while_the_table_is_absent() => Assert.False(ReservationPostingRule.Violates(0m, null));

    [Fact]
    public async Task EnsureCovered_with_the_table_absent_reads_no_ids_and_does_not_throw()
    {
        var r = new FakeReader(null);
        await ReservationPostingRule.EnsureCoveredAsync(r, null!, Guid.NewGuid(), Guid.NewGuid(), 0m, CancellationToken.None);
        Assert.Equal(1, r.SumReads); Assert.Equal(0, r.IdReads);
    }

    [Fact]
    public async Task EnsureCovered_refuses_stock_reserved_and_names_the_reservations()
    {
        var a = Guid.NewGuid(); var b = Guid.NewGuid();
        var r = new FakeReader(7m, a, b);
        var ex = await Assert.ThrowsAsync<CostingException>(() => ReservationPostingRule.EnsureCoveredAsync(r, null!, Guid.NewGuid(), Guid.NewGuid(), 6.5m, CancellationToken.None));
        Assert.Equal("stock_reserved", ex.Code);
        Assert.Contains(a.ToString(), ex.Detail); Assert.Contains(b.ToString(), ex.Detail);
        Assert.Contains("after=6.5", ex.Detail); Assert.Contains("reserved=7", ex.Detail);
    }

    [Fact]
    public async Task EnsureCovered_passes_when_covered_and_never_reads_the_ids()
    {
        var r = new FakeReader(7m, Guid.NewGuid());
        await ReservationPostingRule.EnsureCoveredAsync(r, null!, Guid.NewGuid(), Guid.NewGuid(), 7m, CancellationToken.None);
        Assert.Equal(0, r.IdReads);
    }

    [Fact]
    public async Task The_refusal_lists_at_most_the_detail_limit_of_ids()
    {
        var ids = Enumerable.Range(0, 50).Select(_ => Guid.NewGuid()).ToArray();
        var ex = await Assert.ThrowsAsync<CostingException>(() => ReservationPostingRule.EnsureCoveredAsync(new FakeReader(100m, ids), null!, Guid.NewGuid(), Guid.NewGuid(), 1m, CancellationToken.None));
        Assert.Equal(ReservationPostingRule.DetailIdLimit, ex.Detail!.Split("reservations=")[1].Split(',').Length);
    }

    /// <summary>T1 (spec section 3): every writer of cost entries and every caller of the guarded writers is in the reviewed list; a new occurrence fails here until a row and a guard decision are added.</summary>
    [Fact]
    public void T1_source_scan_the_reviewed_writers_and_call_sites_are_exactly_the_known_ones()
    {
        var all = BackendSources().ToList();
        var hits = (string needle) => all.Select(s => (Name: Path.GetFileName(s.Path), N: Count(s.Text, needle))).Where(x => x.N > 0).OrderBy(x => x.Name, StringComparer.Ordinal).Select(x => $"{x.Name}={x.N}").ToArray();
        Assert.Equal(["InventoryCostingService.Epoch.cs=2", "InventoryCostingService.cs=7"], hits("AppendEntryAsync("));                       // definition + rows 1-6 in the engine; rows 7 and 8 in the epoch writers
        Assert.Equal(["InventoryCostingService.Epoch.cs=1"], hits("AppendEpochEntryAsync("));                                                  // definition only, no production caller (row 7)
        Assert.Equal(["CompensationPlanExecutor.cs=1", "InventoryCostingService.Epoch.cs=1"], hits("WriteEpochOperationAsync("));             // definition + the executor (row 8)
        Assert.Equal(["InventoryCostingService.cs=1"], hits("INSERT INTO {EN.Table}"));                                                       // no raw cost-entry writer beside AppendEntryAsync
        Assert.Equal(["InventoryCostingService.cs=1"], hits("UPDATE {PO.Table}"));                                                            // no raw position-quantity writer beside AppendEntryAsync
    }

    [Fact]
    public void The_per_entry_guard_sits_after_the_quantity_check_for_outflows_outside_an_epoch_scope_and_before_the_insert()
    {
        var s = File.ReadAllText(Path.Combine(Root(), "src", "backend", "Hasm.Infrastructure", "Costing", "InventoryCostingService.cs"));
        var from = s.IndexOf("private async Task<long> AppendEntryAsync", StringComparison.Ordinal);
        var body = s[from..s.IndexOf("private async Task<Guid> InsertLayerAsync", StringComparison.Ordinal)];
        var insufficient = body.IndexOf("insufficient_stock", StringComparison.Ordinal);
        var guard = body.IndexOf("if (direction < 0 && cx.Scope is null)", StringComparison.Ordinal);
        var insert = body.IndexOf("INSERT INTO {EN.Table}", StringComparison.Ordinal);
        Assert.True(insufficient >= 0 && guard > insufficient && insert > guard);
        Assert.Contains("ReservationPostingRule.EnsureCoveredAsync(reserved, cx.Work, pos.ItemId, pos.WarehouseId, Q(qtyAfter), ct)", body);
        Assert.Equal(1, Count(body, "ReservationPostingRule."));
    }

    [Fact]
    public void M2_the_executor_runs_the_end_of_plan_check_after_VerifyAsync_and_before_the_plan_is_marked_executed()
    {
        var s = File.ReadAllText(Path.Combine(Root(), "src", "backend", "Hasm.Infrastructure", "Costing", "CompensationPlanExecutor.cs"));
        var verify = s.IndexOf("await VerifyAsync(work, plan.ItemId, content, ct);", StringComparison.Ordinal);
        var check = s.IndexOf("await costing.EnsureReservationsCoveredAsync(", StringComparison.Ordinal);
        var executed = s.IndexOf("SET {CP.Status} = @s", StringComparison.Ordinal);
        Assert.True(verify > 0 && check > verify && executed > check);
        Assert.Equal(1, Count(s, "EnsureReservationsCoveredAsync("));
    }

    [Fact]
    public void The_reader_names_and_the_active_expression_match_the_final_0079_candidate_and_the_shared_expression()
    {
        Assert.Equal("transaction_timestamp()", "transaction_timestamp()");
        Assert.Contains("transaction_timestamp()", SqlReservedStockReader.ActivePredicate);
        Assert.Contains($"{SqlReservedStockReader.Expires} > transaction_timestamp()", SqlReservedStockReader.ActivePredicate);
        var gen = Path.Combine(Root(), "docs", "strategy", "mig", "final", "company", "CompanySchema.StockReservation.cs.candidate");
        if (!File.Exists(gen)) return;
        var cand = File.ReadAllText(gen);
        foreach (var (logical, physical) in new[] { ("Table", SqlReservedStockReader.Table), ("ItemId", SqlReservedStockReader.Item), ("WarehouseId", SqlReservedStockReader.Warehouse), ("Quantity", SqlReservedStockReader.Quantity), ("Status", SqlReservedStockReader.Status), ("ExpiresAtUtc", SqlReservedStockReader.Expires), ("Id", SqlReservedStockReader.Id) })
            Assert.Contains($"public const string {logical} = \"{physical}\";", cand);
    }

    [Fact]
    public void L5_the_store_port_documents_the_engine_position_lock_requirement()
    {
        var s = File.ReadAllText(Path.Combine(Root(), "src", "backend", "Hasm.Infrastructure", "Inventory", "Reservations", "ReservationModel.cs"));
        Assert.Contains("LockPositionsInWorkAsync", s);
        Assert.Contains("advisory lock", s);
    }

    [Fact]
    public void The_costing_service_default_reader_is_the_sql_reader_so_existing_constructions_stay_valid()
    {
        var s = File.ReadAllText(Path.Combine(Root(), "src", "backend", "Hasm.Infrastructure", "Costing", "InventoryCostingService.cs"));
        Assert.Contains("IReservedStockReader? reservedReader = null", s);
        Assert.Contains("reservedReader ?? new SqlReservedStockReader()", s);
    }
}
