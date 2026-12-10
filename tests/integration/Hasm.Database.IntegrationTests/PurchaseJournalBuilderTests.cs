using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Inventory;
using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.PurchaseAccounting;
using CO = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostOperation;
using EN = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CostEntry;
using SP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockPosting;
using SPE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.StockPostingEvent;
using JE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;
using Audit_ = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BusinessAudit;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Phase 3.15 S4 (no migration, DORMANT: no production caller passes the request): <c>StockPostingService.PostInWorkAsync</c> accepts an optional <c>PurchaseCounterRequest</c>. Absent, the posting is unchanged (pinned by the whole existing
/// stock posting suites); present, a receipt credits the GRNI account and an issue debits the return clearing account of the effective approved purchase mapping version, re-judged at posting time (S4a L-4); every refusal leaves nothing behind.
/// Disposable cluster only.
/// </summary>
public class PurchaseJournalBuilderTests : NegativeStockTestBase
{
    private CompanyAuditedTransactions Tx => new(Resolver, Audit, Clock);
    private PurchaseAccountingService Map = null!;
    private AccountView GrniAcc = null!, RetAcc = null!;

    private async Task Prepare()
    {
        await PrepareNegative();
        Map = new PurchaseAccountingService(Resolver, Tx, Clock);
        GrniAcc = Ok(await Chart.CreateAsync(Admin.Id, Company.Id, new AccountInput("2310", null, "بضاعة مستلمة غير مفوترة", "Goods received not invoiced", "liability", null, false, null, null)));
        RetAcc = Ok(await Chart.CreateAsync(Admin.Id, Company.Id, new AccountInput("2311", null, "تسوية مرتجعات", "Purchase return clearing", "liability", null, false, null, null)));
    }

    private async Task<PurchaseMappingVersionView> Version(bool withReturn = true)
    {
        var d = Ok(await Map.CreateDraftAsync(Admin.Id, Company.Id, new PurchaseMappingDraftInput("m", GrniAcc.Id, withReturn ? RetAcc.Id : null, null, [])));
        var s = Ok(await Map.SubmitAsync(Admin.Id, Company.Id, d.Id, d.Revision));
        return Ok(await Map.ApproveAsync(Excepter.Id, Company.Id, d.Id, s.Revision));
    }

    private async Task<(long Ops, long Entries, long Postings, long Journals, long Events, long Audit)> Snapshot() =>
        (await Rows(CO.Table), await Rows(EN.Table), await Rows(SP.Table), await Rows(JE.Table), await Rows(SPE.Table), await Rows(Audit_.Table));

    private Task<StockPostingView> PostP(StockDocumentView doc, PurchaseCounterRequest? p, StockPostInput? input = null) =>
        Tx.ExecuteAsync(Company.Id, work => Posting.PostInWorkAsync(work, Admin.Id, doc.Id, doc.Revision, input, default, null, null, p));

    private async Task<string> Refusal(StockDocumentView doc, PurchaseCounterRequest? p, StockPostInput? input = null) =>
        (await Assert.ThrowsAsync<StockDocumentService.Abort>(() => PostP(doc, p, input))).Message;

    private async Task<List<(Guid Account, decimal Debit, decimal Credit)>> JournalLines(StockPostingView v) =>
        [.. (await Journal.GetAsync(Company.Id, v.JournalEntryId!.Value))!.Lines.OrderByDescending(l => l.BaseDebit).ThenBy(l => l.AccountId).Select(l => (l.AccountId, l.BaseDebit, l.BaseCredit))];

    [PostgresFact]
    public async Task Without_a_request_the_receipt_journal_is_the_generic_one()
    {
        await Prepare();
        var v = await PostP(await Approved(Receipt(W1, "2026-03-10", L(Fifo, Pcs, 5))), null, Amounts(50m));
        Assert.Equal([(StockAcc.Id, 50m, 0m), (GoodsAcc.Id, 0m, 50m)], await JournalLines(v));
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {Audit_.Table} WHERE {Audit_.Detail} LIKE '%purchase_mapping_version%'"));
    }

    [PostgresFact]
    public async Task No_approved_mapping_refuses_the_purchase_receipt_and_writes_nothing()
    {
        await Prepare();
        var doc = await Approved(Receipt(W1, "2026-03-10", L(Fifo, Pcs, 5)));
        var before = await Snapshot();
        Assert.Equal(PurchaseCounterRefusals.MappingNotConfigured, await Refusal(doc, new PurchaseCounterRequest(), Amounts(50m)));
        Assert.Equal(before, await Snapshot());
        Ok(await Post(doc, Amounts(50m)));                                                                     // the document still posts generically
    }

    [PostgresFact]
    public async Task A_purchase_receipt_credits_GRNI_with_one_movement_one_costing_and_records_the_version()
    {
        await Prepare();
        var ver = await Version();
        var doc = await Approved(Receipt(W1, "2026-03-10", L(Fifo, Pcs, 5), L(Avg, Pcs, 2)));
        var before = await Snapshot();
        var v = await PostP(doc, new PurchaseCounterRequest(ver.Id), Amounts(50m, 20m));
        Assert.Equal([(StockAcc.Id, 70m, 0m), (GrniAcc.Id, 0m, 70m)], await JournalLines(v));
        Assert.True((await Journal.GetAsync(Company.Id, v.JournalEntryId!.Value))!.Balanced);
        var after = await Snapshot();
        Assert.Equal(before.Postings + 1, after.Postings);
        Assert.Equal(before.Journals + 1, after.Journals);
        Assert.Equal(before.Ops + 1, after.Ops);
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {Audit_.Table} WHERE {Audit_.Detail} LIKE '%purchase_mapping_version=1'"));
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
    }

    [PostgresFact]
    public async Task A_purchase_return_debits_the_return_clearing_account_and_a_missing_one_is_refused()
    {
        await Prepare();
        await ReceiveDoc(Fifo, 10m, 100m, "2026-03-10");
        await Version(withReturn: false);
        var doc = await Approved(Issue(W1, "2026-03-12", L(Fifo, Pcs, 4)));
        var before = await Snapshot();
        Assert.Equal(PurchaseCounterRefusals.ReturnClearingNotConfigured, await Refusal(doc, new PurchaseCounterRequest()));
        Assert.Equal(before, await Snapshot());
        await Version();                                                                                       // version 2 names the return clearing account
        var v = await PostP(doc, new PurchaseCounterRequest());
        Assert.Equal([(RetAcc.Id, 40m, 0m), (StockAcc.Id, 0m, 40m)], await JournalLines(v));
        Assert.Empty(await Cost.ReconcileAsync(Company.Id));
    }

    [PostgresFact]
    public async Task A_pinned_version_that_is_no_longer_the_effective_one_is_refused()
    {
        await Prepare();
        var v1 = await Version();
        await Version();
        var doc = await Approved(Receipt(W1, "2026-03-10", L(Fifo, Pcs, 5)));
        var before = await Snapshot();
        Assert.Equal(PurchaseCounterRefusals.VersionChanged, await Refusal(doc, new PurchaseCounterRequest(v1.Id), Amounts(50m)));
        Assert.Equal(before, await Snapshot());
    }

    [PostgresFact]
    public async Task L4_an_account_that_no_longer_passes_the_rule_at_posting_time_is_refused()
    {
        await Prepare();
        await Version();
        Ok(await Chart.DeactivateAsync(Admin.Id, Company.Id, GrniAcc.Id, GrniAcc.Revision));                 // the mapping is immutable history; the account changed afterwards
        var doc = await Approved(Receipt(W1, "2026-03-10", L(Fifo, Pcs, 5)));
        var before = await Snapshot();
        Assert.Equal(PurchaseCounterRefusals.AccountInvalid, await Refusal(doc, new PurchaseCounterRequest(), Amounts(50m)));
        Assert.Equal(before, await Snapshot());
    }

    [PostgresFact]
    public async Task Unsupported_variants_are_refused_before_anything_is_written()
    {
        await Prepare();
        await Version();
        await ReceiveDoc(Avg, 3m, 15m, "2026-03-10");
        await ReceiveDoc(Fifo, 3m, 30m, "2026-03-10");
        var transfer = await Approved(Transfer(W1, W2, "2026-03-12", L(Fifo, Pcs, 1)));
        var negative = await Exceptional(Avg, 10m, "2026-03-12");
        var issue = await Approved(Issue(W1, "2026-03-12", L(Fifo, Pcs, 1)));
        var before = (await Snapshot(), await NegCounts());
        Assert.Equal(PurchaseCounterRefusals.VariantUnsupported, await Refusal(transfer, new PurchaseCounterRequest()));
        Assert.Equal(PurchaseCounterRefusals.VariantUnsupported, await Refusal(negative, new PurchaseCounterRequest()));
        Assert.Equal(before, (await Snapshot(), await NegCounts()));
        var e = await Assert.ThrowsAsync<StockDocumentService.Abort>(() => Tx.ExecuteAsync(Company.Id, work => Posting.PostInWorkAsync(work, Admin.Id, issue.Id, issue.Revision, null, default, new IssueCounterOverride(GoodsAcc.Id, "r"), null, new PurchaseCounterRequest())));
        Assert.Equal(PurchaseCounterRefusals.VariantUnsupported, e.Message);
        Assert.Equal(before.Item1, await Snapshot());
    }

    [PostgresFact]
    public async Task A_purchase_receipt_that_would_settle_an_open_negative_stock_obligation_is_refused_and_writes_nothing()
    {
        await Prepare();
        await Version();
        await Emptied(Avg, 3m, 15m);
        var issue = await Exceptional(Avg, 7m, "2026-03-12");
        Ok(await Post(issue));                                                                                 // an open obligation of 7
        var receipt = await Approved(Receipt(W1, "2026-03-13", L(Avg, Pcs, 7m)));
        var before = (await Snapshot(), await NegCounts());
        Assert.Equal(PurchaseCounterRefusals.VariantUnsupported, await Refusal(receipt, new PurchaseCounterRequest(), Amounts(42m)));
        Assert.Equal(before, (await Snapshot(), await NegCounts()));
        Ok(await Post(receipt, Amounts(42m)));                                                                 // generically it still settles
        Assert.Single(await SettlementsOf(receipt));
    }

    [PostgresFact]
    public async Task An_epoch_scope_combined_with_the_purchase_request_is_refused_before_anything_is_written()
    {
        await Prepare();
        await Version();
        var doc = await Approved(Receipt(W1, "2026-03-10", L(Fifo, Pcs, 5)));
        var before = await Snapshot();
        var e = await Assert.ThrowsAsync<StockDocumentService.Abort>(() => Tx.ExecuteAsync(Company.Id, work =>
            Posting.PostInWorkAsync(work, Admin.Id, doc.Id, doc.Revision, Amounts(50m), default, null, Hasm.Infrastructure.Costing.EpochWriteScope.EpochWriteScopeFactory.Create(work, Guid.NewGuid()), new PurchaseCounterRequest())));
        Assert.Equal(PurchaseCounterRefusals.VariantUnsupported, e.Message);
        Assert.Equal(before, await Snapshot());
    }

    [PostgresFact]
    public async Task A_replay_posts_nothing_twice()
    {
        await Prepare();
        await Version();
        var doc = await Approved(Receipt(W1, "2026-03-10", L(Fifo, Pcs, 5)));
        var first = await PostP(doc, new PurchaseCounterRequest(), Amounts(50m));
        var after = await Snapshot();
        var again = await Tx.ExecuteAsync(Company.Id, async work =>
        {
            var v = await Posting.PostInWorkAsync(work, Admin.Id, doc.Id, doc.Revision, Amounts(50m), default, null, null, new PurchaseCounterRequest());
            await work.AppendAuditAsync(new AuditEventData(1999, ActorUserId: Admin.Id, Detail: "caller append"));
            return v;
        });
        Assert.True(again.Replayed);
        Assert.Equal((first.Id, first.JournalEntryId), (again.Id, again.JournalEntryId));
        Assert.Equal(after with { Audit = after.Audit + 1 }, await Snapshot());
    }
}
