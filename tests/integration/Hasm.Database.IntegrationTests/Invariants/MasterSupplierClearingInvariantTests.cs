using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.Purchasing;
using SIC = Hasm.Infrastructure.CompanyDatabase.CompanySchema.SupplierInvoiceClearing;
using PO = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostPosition;
using JE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// M-QA-05 LOCAL EVIDENCE (real PostgreSQL, 0076 installed, fixtures of the existing 0076 case class: real receipts, a real approved separate-mode invoice with Kind 2 links and a posted automatic journal that is the TEST FIXTURE of the posting outside this module):
/// the register writer never appends twice, never beyond the caps, never half of a multi-line clearing, a racing append writes once, the register is append-only at the database, and an append has no stock and no journal effect of its own.
/// </summary>
public class MasterSupplierClearingInvariantTests : MasterSupplierClearingFixtureBase
{
    private async Task<(decimal Stock, long Journals)> Effects() =>
        (await Sql<decimal>($"SELECT coalesce(sum({PO.Quantity}), 0) FROM {PO.Table}"), await Sql<long>($"SELECT count(*) FROM {JE.Table}"));

    [PostgresRoleFact]
    public async Task Q01_a_replay_and_a_cap_violation_append_nothing_and_an_append_has_no_stock_or_journal_effect()
    {
        await Setup(); var f = await Std();
        var before = await Effects();
        Assert.True((await AppendTx(f, [Row(f)], [Snap(f)])).Appended);
        Assert.Equal(before, await Effects());                                 // no stock effect, no journal of its own
        Assert.Equal(1L, await Rows());
        var replay = await AppendTx(f, [Row(f)], [Snap(f)]);
        Assert.Equal((false, ClearingServiceRefusal.RegisterChangedConcurrently), (replay.Appended, replay.RefusalCode));
        var cap = await AppendTx(f, [Row(f, qty: 1m, grni: 10m)], [Snap(f, 10m, 100m)]);
        Assert.Equal((false, ClearingServiceRefusal.CapExceeded), (cap.Appended, cap.RefusalCode));
        Assert.Equal((1L, before), (await Rows(), await Effects()));
    }

    [PostgresRoleFact]
    public async Task Q02_a_multi_line_clearing_with_one_refused_row_commits_none_of_its_rows()
    {
        await Setup();
        var r = await Receipt((3m, 30m), (4m, 40m));
        var inv = await Invoice(2, (3m, 10m, [(r.Doc, 1, 3m)]), (4m, 10m, [(r.Doc, 2, 4m)]));
        var f = new Fl(r, inv, await Je(inv, 70m));
        ClearingRow R(int n, decimal q, decimal g) => new(inv, n, ClearingKind.Invoice, r.Doc, n, q, g, 0m, null, true, Minor, Grni, f.Je);
        var snaps = new[] { new ClearingSnapshot(r.Doc, 1, 0m, 0m, 3m, 30m), new ClearingSnapshot(r.Doc, 2, 0m, 0m, 4m, 40m) };
        var rows = new[] { R(1, 3m, 30m), R(2, 4m, 39.999m) };                // the second row's value differs from the sealed invoice line: the database guard refuses it
        var bad = await AppendTx(f, rows, snaps);
        Assert.False(bad.Appended);
        Assert.Equal(0L, await Rows());                                        // the first row was rolled back to the savepoint with it: no partial commit
        var good = await AppendTx(f, [R(1, 3m, 30m), R(2, 4m, 40m)], snaps);
        Assert.True(good.Appended, good.RefusalCode);
        Assert.Equal(2L, await Rows());
    }

    [PostgresRoleFact]
    public async Task Q03_racing_appends_of_the_same_plan_write_once_and_the_register_stays_append_only_at_the_database()
    {
        await Setup(); var f = await Std();
        var results = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Task.Run(() => AppendTx(f, [Row(f)], [Snap(f)]))));
        Assert.Equal(1, results.Count(x => x.Appended));
        Assert.All(results.Where(x => !x.Appended), x => Assert.Equal(ClearingServiceRefusal.RegisterChangedConcurrently, x.RefusalCode));
        Assert.Equal(1L, await Rows());
        Assert.NotNull(await InTx($"UPDATE {SIC.Table} SET {SIC.GrniDebit} = {SIC.GrniDebit} + 1"));
        Assert.NotNull(await InTx($"DELETE FROM {SIC.Table}"));
        Assert.Equal(1L, await Rows());
    }
}
