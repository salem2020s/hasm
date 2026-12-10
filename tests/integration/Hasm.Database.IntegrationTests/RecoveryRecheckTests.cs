using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CommercialAccounting;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Ledger;
using Audit_ = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BusinessAudit;
using JE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;
using JL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalLine;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Phase 3.13 S4d-8 slice R2 (docs/PHASE-3.13-S4D-8-RECOVERY-DESIGN.md 5.1, 11): the READ-ONLY recheck against the real revenue effect on a real PostgreSQL. The test composition registers the effect (production registers none until S4d-8); the sealed document and quote are captured at
/// approval (the way R3 will rebuild them is open question Q11). Every recheck must leave the database byte-for-byte unchanged (journals, lines, audit events), classify from the DRY RUN, and never write. Expectations are written by hand. Disposable cluster only.
/// </summary>
public class RecoveryRecheckTests : RevenueEffectBase
{
    private sealed class CapturingEffect(ICommercialAccountingEffect inner) : ICommercialAccountingEffect
    {
        public CommercialDocumentView? Document; public SealedAccountingQuote? Quote;
        public string DocType => inner.DocType;
        public async Task<AccountingEffectResult> ApplyAsync(CompanyAuditedWork work, CommercialDocumentView document, SealedAccountingQuote quote, Guid approver, CancellationToken ct = default)
        {
            Document = document; Quote = quote;
            return await inner.ApplyAsync(work, document, quote, approver, ct);
        }
    }

    private CapturingEffect capture = null!;

    private async Task<CommercialDocumentView> ApprovedWithCapture(bool withMapping)
    {
        await SetupRevenue(true, InvoiceType);
        if (withMapping) await ApproveMapping(Line(InvoiceType));
        capture = new CapturingEffect(new CommercialRevenueAccountingEffect(InvoiceType, Reg2(), Journal));
        ComposeWith(true, [capture]);
        return Ok(await Approve(await On(InvoiceType, 1, Day, 2m)));
    }

    private RecoveryRecheck Recheck(params ICommercialAccountingEffect[] effects) => new(Resolver, Audit, Clock, new CommercialAccountingEffectRegistry(effects));

    private Task<RecoveryRecheckResult> Run(RecoveryRecheck recheck, string? derived) => recheck.RecheckAsync(Company.Id, capture.Document!, capture.Quote!, derived);

    private async Task<string> Everything() => string.Join("|", await Everything2(), await Sql<long>($"SELECT count(*) FROM {Audit_.Table}"), await Sql<long>($"SELECT count(*) FROM {JE.Table}"), await Sql<long>($"SELECT count(*) FROM {JL.Table}"));

    [PostgresFact]
    public async Task A_pending_document_is_classified_from_the_dry_run_and_the_recheck_writes_nothing()
    {
        await ApprovedWithCapture(withMapping: false);
        Assert.Equal(["accounting_configuration_missing=1"], await Nonzero());
        var before = await Everything();
        var r = await Run(Recheck(capture), "accounting_configuration_missing");
        Assert.Equal(RecoveryDryRunKind.Pending, r.DryRun);
        Assert.Equal((RecoveryClass.A, RecoveryOperation.NotRecoverable, RecoveryCodes.NotApplicable), (r.Classification.Class, r.Classification.Operation, r.Classification.Code));
        Assert.Equal(before, await Everything());
        Assert.Equal(0L, await AccountingJournals());
    }

    [PostgresFact]
    public async Task When_the_cause_is_removed_the_dry_run_would_post_and_still_nothing_is_written_not_even_a_journal_or_an_audit_event()
    {
        await ApprovedWithCapture(withMapping: false);
        await ApproveMapping(Line(InvoiceType));                                                  // the class A cause (mapping) is removed after the approval
        var before = await Everything();
        var r = await Run(Recheck(capture), "accounting_effect_missing");
        Assert.Equal(RecoveryDryRunKind.WouldPost, r.DryRun);
        Assert.Equal((RecoveryClass.A, RecoveryOperation.Rerun, (string?)null), (r.Classification.Class, r.Classification.Operation, r.Classification.Code));
        Assert.Equal(before, await Everything());
        Assert.Empty(await KeyJournals(capture.Document!.Id));
        // repeatable: a second recheck gives the same answer (no state was consumed)
        Assert.Equal(RecoveryDryRunKind.WouldPost, (await Run(Recheck(capture), "accounting_effect_missing")).DryRun);
        Assert.Equal(before, await Everything());
    }

    [PostgresFact]
    public async Task A_document_that_already_has_its_journal_is_already_satisfied_and_the_derived_effect_pending_state_is_class_C()
    {
        var inv = await ApprovedWithCapture(withMapping: true);
        var id = Assert.Single(await KeyJournals(inv.Id));
        var before = await Everything();
        var r = await Run(Recheck(capture), "accounting_effect_pending");
        Assert.Equal(RecoveryDryRunKind.AlreadyExists, r.DryRun);
        Assert.Equal((RecoveryClass.C, RecoveryOperation.NotRecoverable, RecoveryCodes.NotApplicable), (r.Classification.Class, r.Classification.Operation, r.Classification.Code));   // the derived state decides class C: the journal workflow posts the Draft
        // without a derived state the same dry run is the replay no-op (design section 7)
        var again = await Run(Recheck(capture), "accounting_effect_missing");
        Assert.Equal((RecoveryDryRunKind.AlreadyExists, RecoveryOperation.AlreadySatisfied, RecoveryCodes.AlreadySatisfied), (again.DryRun, again.Classification.Operation, again.Classification.Code));
        Assert.Equal(before, await Everything());
        Assert.Equal(JournalStatus.Draft, (await Journal.GetAsync(Company.Id, id))!.Header.Status);
    }

    [PostgresFact]
    public async Task A_cancelled_key_journal_frees_the_key_and_the_dry_run_would_post_class_C()
    {
        var inv = await ApprovedWithCapture(withMapping: true);
        var id = Assert.Single(await KeyJournals(inv.Id));
        var d = (await Journal.GetAsync(Company.Id, id))!;
        Ok(await Journal.CancelAsync(Admin.Id, Company.Id, id, d.Header.Revision));
        var before = await Everything();
        var r = await Run(Recheck(capture), "accounting_effect_failed");
        Assert.Equal((RecoveryDryRunKind.WouldPost, RecoveryClass.C, RecoveryOperation.Rerun), (r.DryRun, r.Classification.Class, r.Classification.Operation));
        Assert.Equal(before, await Everything());
    }

    [PostgresFact]
    public async Task A_reversed_key_journal_is_not_recoverable_while_the_owner_rule_Q3_is_open()
    {
        var inv = await ApprovedWithCapture(withMapping: true);
        var id = Assert.Single(await KeyJournals(inv.Id));
        await Post(id);
        var posted = (await Journal.GetAsync(Company.Id, id))!;
        var rev = Ok(await Journal.ReverseAsync(Admin.Id, Company.Id, id, posted.Header.Revision, new ReversalInput(Day, "recheck test")));
        await Post(rev.Header.Id);
        Assert.Equal(JournalStatus.Reversed, (await Journal.GetAsync(Company.Id, id))!.Header.Status);
        var before = await Everything();
        var r = await Run(Recheck(capture), "accounting_effect_failed");
        Assert.NotEqual(RecoveryOperation.Rerun, r.Classification.Operation);
        Assert.Equal((RecoveryClass.C, RecoveryOperation.NotRecoverable, RecoveryCodes.NotApplicable), (r.Classification.Class, r.Classification.Operation, r.Classification.Code));
        Assert.Equal(before, await Everything());
    }

    [PostgresFact]
    public async Task An_empty_effect_registry_answers_effect_not_registered_without_opening_a_write_and_a_non_approved_document_is_not_applicable()
    {
        await ApprovedWithCapture(withMapping: false);
        var none = await Run(Recheck(), "accounting_effect_missing");
        Assert.Equal((RecoveryDryRunKind.NoEffect, RecoveryOperation.EffectNotRegistered, RecoveryCodes.EffectNotRegistered), (none.DryRun, none.Classification.Operation, none.Classification.Code));
        var notApproved = await Recheck(capture).RecheckAsync(Company.Id, capture.Document! with { Status = CommercialStatus.Submitted }, capture.Quote!, "accounting_effect_missing");
        Assert.Equal((RecoveryDryRunKind.NotRun, RecoveryOperation.NotRecoverable, RecoveryCodes.NotApplicable), (notApproved.DryRun, notApproved.Classification.Operation, notApproved.Classification.Code));
    }
}
