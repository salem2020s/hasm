using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Purchasing;
using DL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.DocumentLink;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Phase 3.15 section 7.1 (D-492 follow-up, backlog B-8): the in-transaction link entry point <c>DocumentLinkService.CreateInWorkAsync</c> in the PURCHASE test composition. The hypothesis of 7.1 (status-then-link at READ COMMITTED passes the
/// unchanged guards) is established by the approvals of <see cref="PurchaseSkeletonLifecycleTests"/> (the stored sources become links AFTER the status update of the same transaction) and by the first test below, which also pins the level;
/// the refusal at every other level is the service-side check (the database guard 0039 refuses the same levels independently); the 16-way tolerance-0 case drives the entry point DIRECTLY (not through an approval).
/// </summary>
public class PurchaseLinkEntryPointTests : PurchaseSkeletonBase
{
    [PostgresFact]
    public async Task Status_then_link_in_one_read_committed_transaction_passes_the_unchanged_guards_and_the_level_is_pinned()
    {
        await PrepareSkeleton();
        var po = await Approved(PurchaseDocumentTypes.PurchaseOrder, [11m]);
        var s = await Submitted(PurchaseDocumentTypes.GoodsReceipt, [10m], _ => [Src(po.Id, 1, CommercialLinkKind.Fulfils, 10m)]);
        Assert.Equal(0L, await Rows(DL.Table));
        // the real approval: status update first, then the stored source becomes a link in the SAME transaction (nothing is committed in between)
        var approved = Ok(await PDocs.ApproveAsync(Approver, Company.Id, s.Id, s.Revision));
        Assert.Equal(CommercialStatus.Approved, approved.Status);
        Assert.Equal(1L, await Rows(DL.Table));
        // the unit of work of every application transaction is READ COMMITTED
        var gr = await Approved(PurchaseDocumentTypes.GoodsReceipt, [1m]);
        var tx = new CompanyAuditedTransactions(Resolver, Audit, Clock);
        var level = await tx.ExecuteAsync(Company.Id, async w =>
        {
            await using var cmd = new Npgsql.NpgsqlCommand("SELECT current_setting('transaction_isolation')", w.Connection, w.Transaction);
            var l = (string)(await cmd.ExecuteScalarAsync())!;
            await PLinks.CreateInWorkAsync(w, Admin.Id, po.Id, 1, gr.Id, 1, CommercialLinkKind.Fulfils, 1m, "lvl-probe-key");
            return l;
        });
        Assert.Equal("read committed", level);
        Assert.Equal(2L, await Rows(DL.Table));
        Assert.Equal(11m, await Sql<decimal>($"SELECT COALESCE(sum({DL.Quantity}), 0) FROM {DL.Table} WHERE {DL.Kind} = 1"));
        Assert.Equal((0L, 0L), await Effects());
    }

    [PostgresFact]
    public async Task The_entry_point_refuses_every_other_isolation_level_before_writing_anything()
    {
        await PrepareSkeleton();
        var po = await Approved(PurchaseDocumentTypes.PurchaseOrder, [10m]);
        var gr = await Approved(PurchaseDocumentTypes.GoodsReceipt, [10m]);   // approved without sources: the link comes from the entry point
        foreach (var level in new[] { System.Data.IsolationLevel.RepeatableRead, System.Data.IsolationLevel.Serializable, System.Data.IsolationLevel.ReadUncommitted })
        {
            await using var conn = await Resolver.OpenAsync(Company.Id);
            await using var tx = await conn.BeginTransactionAsync(level);
            var work = new CompanyAuditedWork(Company.Id, conn, tx, Audit, Clock);
            var ex = await Assert.ThrowsAsync<LinkRefusedException>(() => PLinks.CreateInWorkAsync(work, Admin.Id, po.Id, 1, gr.Id, 1, CommercialLinkKind.Fulfils, 1m, "iso-key-" + (int)level));
            Assert.Equal(ConfigStatus.Conflict, ex.Status);
            Assert.Equal("invariant_violation", ex.Code);
            await tx.RollbackAsync();
        }
        Assert.Equal(0L, await Rows(DL.Table));
        // the same call at READ COMMITTED is accepted
        var tx2 = new CompanyAuditedTransactions(Resolver, Audit, Clock);
        await tx2.ExecuteAsync(Company.Id, w => PLinks.CreateInWorkAsync(w, Admin.Id, po.Id, 1, gr.Id, 1, CommercialLinkKind.Fulfils, 1m, "iso-key-ok-1"));
        Assert.Equal(1L, await Rows(DL.Table));
    }

    [PostgresFact]
    public async Task Sixteen_concurrent_direct_entry_point_links_against_one_order_line_create_exactly_the_allowed_quantity_tolerance_zero()
    {
        await PrepareSkeleton();
        var po = await Approved(PurchaseDocumentTypes.PurchaseOrder, [10m]);
        var receipts = new List<CommercialDocumentView>();
        for (var i = 0; i < 16; i++) receipts.Add(await Approved(PurchaseDocumentTypes.GoodsReceipt, [1m]));
        var tx = new CompanyAuditedTransactions(Resolver, Audit, Clock);
        var results = await Task.WhenAll(receipts.Select(async (r, i) =>
        {
            try { await tx.ExecuteAsync(Company.Id, w => PLinks.CreateInWorkAsync(w, Admin.Id, po.Id, 1, r.Id, 1, CommercialLinkKind.Fulfils, 1m, $"par-key-{i:00}-x")); return true; }
            catch (LinkRefusedException) { return false; }   // refused by the service check or the guard (over-fulfilment)
            catch (Npgsql.PostgresException ex) when (ex.SqlState == "P0001") { return false; }
        }));
        Assert.Equal(10, results.Count(x => x));
        Assert.Equal(6, results.Count(x => !x));
        Assert.Equal(10m, await Sql<decimal>($"SELECT COALESCE(sum({DL.Quantity}), 0) FROM {DL.Table} WHERE {DL.Kind} = 1"));
        Assert.Equal(10L, await Rows(DL.Table));
        Assert.Equal((0L, 0L), await Effects());
    }
}
