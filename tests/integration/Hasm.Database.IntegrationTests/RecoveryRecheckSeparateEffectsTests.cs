using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CommercialAccounting;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Ledger;
using Audit_ = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BusinessAudit;
using JE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;
using JL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalLine;
using RR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.RevenueRecognitionRecord;
using RRL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.RevenueRecognitionRecordLine;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Phase 3.13 S4d-8 slice R2 follow-up (design 5.1; verifies the reasoning of <see cref="RecoveryRecheck"/>): for the SEPARATE-mode delivery effect (5b) and the invoice reconciliation effect (6d) the first write of the effect comes after every judgment, so the read-only
/// refusal (SQLSTATE 25006) means "would post / would record". Each document is first approved while its effect is switched OFF (Pending <c>accounting_delivery_revenue_disabled</c>), then rechecked with the effect switched ON; the recheck must say WouldPost and write NOTHING (no journal, no
/// recognition record, no audit event). Includes the no-journal (outcome 2 zero value) path, whose first write is the record header. Test composition only. Disposable cluster only.
/// </summary>
public class RecoveryRecheckSeparateEffectsTests : DeliveryRevenueBase
{
    private sealed class Capturing(ICommercialAccountingEffect inner) : ICommercialAccountingEffect
    {
        public CommercialDocumentView? Document; public SealedAccountingQuote? Quote; public AccountingEffectResult? Result;
        public string DocType => inner.DocType;
        public async Task<AccountingEffectResult> ApplyAsync(CompanyAuditedWork work, CommercialDocumentView document, SealedAccountingQuote quote, Guid approver, CancellationToken ct = default)
        {
            Document = document; Quote = quote;
            Result = await inner.ApplyAsync(work, document, quote, approver, ct); return Result;
        }
    }

    private async Task<string> World() => string.Join("|", await Everything2(), await Sql<long>($"SELECT count(*) FROM {Audit_.Table}"), await Sql<long>($"SELECT count(*) FROM {JE.Table}"), await Sql<long>($"SELECT count(*) FROM {JL.Table}"),
        await Sql<long>($"SELECT count(*) FROM {RR.Table}"), await Sql<long>($"SELECT count(*) FROM {RRL.Table}"));

    private async Task<RecoveryRecheckResult> RecheckWith(ICommercialAccountingEffect effect, Capturing doc)
    {
        var before = await World();
        var r = await new RecoveryRecheck(Resolver, Audit, Clock, new CommercialAccountingEffectRegistry([effect])).RecheckAsync(Company.Id, doc.Document!, doc.Quote!, "accounting_effect_missing");
        Assert.Equal(before, await World());                                                                  // nothing written, whatever the answer
        return r;
    }

    [PostgresFact]
    public async Task A_delivery_whose_effect_was_off_would_post_its_journal_and_record_and_the_recheck_writes_neither()
    {
        await PrepareDelivery(recognize: false);
        var off = new Capturing(new CommercialRevenueAccountingEffect(DeliveryType, Reg2(), Journal, false, false));
        ComposeWith(true, [off]);
        var d = await Deliver(await ApprovedOrder(10m), 4m);
        Assert.Equal((AccountingEffectKind.Pending, CommercialEffectReasons.DeliveryRevenueDisabled), (off.Result!.Kind, off.Result.Code));
        var on = new CommercialRevenueAccountingEffect(DeliveryType, Reg2(), Journal, false, true);
        var r = await RecheckWith(on, off);
        Assert.Equal((RecoveryDryRunKind.WouldPost, RecoveryOperation.Rerun), (r.DryRun, r.Classification.Operation));
        Assert.Empty(await KeyJournals(d.Id));
    }

    [PostgresFact]
    public async Task A_zero_net_delivery_would_record_outcome_2_and_the_recheck_stops_at_the_record_header_without_writing()
    {
        await PrepareDelivery(recognize: false);
        await SetPolicy(4, 3);
        await SetPrice(0m);
        var off = new Capturing(new CommercialRevenueAccountingEffect(DeliveryType, Reg2(), Journal, false, false));
        ComposeWith(true, [off]);
        await Deliver(await ApprovedOrder(2m), 2m);
        var r = await RecheckWith(new CommercialRevenueAccountingEffect(DeliveryType, Reg2(), Journal, false, true), off);
        Assert.Equal(RecoveryDryRunKind.WouldPost, r.DryRun);
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {RR.Table}"));
    }

    [PostgresFact]
    public async Task An_invoice_whose_reconciliation_was_off_would_post_its_reconciliation_and_the_recheck_writes_nothing()
    {
        await PrepareDelivery();
        var order = await ApprovedOrder(10m);
        var d = await Deliver(order, 4m);
        await Post(await RevJournal(d.Id));
        var off = new Capturing(new CommercialRevenueAccountingEffect(InvoiceType, Reg2(), Journal, false, false));
        ComposeWith(true, [off]);
        var inv = Ok(await Approve(await Submitted(InvoiceType, 2, 4m, From(d, 4m, kind: 2))));
        Assert.Equal((AccountingEffectKind.Pending, CommercialEffectReasons.DeliveryRevenueDisabled), (off.Result!.Kind, off.Result.Code));
        var r = await RecheckWith(new CommercialRevenueAccountingEffect(InvoiceType, Reg2(), Journal, true), off);
        Assert.Equal((RecoveryDryRunKind.WouldPost, RecoveryOperation.Rerun), (r.DryRun, r.Classification.Operation));
        Assert.Equal(0L, await Sql<long>($"SELECT count(*) FROM {JE.Table} WHERE {JE.SourceKey} = '{CommercialAccountingEventKey.Of(inv.Id, CommercialAccountingEventKey.Reconciliation)}'"));
    }
}
