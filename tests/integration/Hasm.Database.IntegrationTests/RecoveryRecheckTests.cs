using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CommercialAccounting;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Ledger;
using System.Text.Json;
using CD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument;
using CDA = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentApproval;
using CDS = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentSnapshot;
using CL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentLine;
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

    private async Task<SealedQuoteRead> ReadSealed(Guid id)
    {
        await using var conn = await Resolver.OpenAsync(Company.Id);
        await using var tx = await conn.BeginTransactionAsync();
        await using (var ro = new Npgsql.NpgsqlCommand("SET TRANSACTION READ ONLY", conn, tx)) await ro.ExecuteNonQueryAsync();
        return await SealedQuoteReader.ReadAsync(conn, tx, id);
    }

    private async Task<(string Tax, string TaxHash, string Rate, (string? Json, string? Hash, decimal? Net)[] Lines)> Stored(Guid id) =>
        (await Sql<string>($"SELECT {CDA.TaxSnapshot}::text FROM {CD.Table} WHERE {CD.Id} = '{id}'"), (await Sql<string>($"SELECT {CDA.TaxHash} FROM {CD.Table} WHERE {CD.Id} = '{id}'")).Trim(), await Sql<string>($"SELECT {CDA.ExchangeRateRef} FROM {CD.Table} WHERE {CD.Id} = '{id}'"),
         [(await Sql<string>($"SELECT {CDS.PricingSnapshot}::text FROM {CL.Table} WHERE {CL.DocumentId} = '{id}'"), (await Sql<string>($"SELECT {CDS.PricingHash} FROM {CL.Table} WHERE {CL.DocumentId} = '{id}'")).Trim(), await Sql<decimal>($"SELECT {CDS.LineNet} FROM {CL.Table} WHERE {CL.DocumentId} = '{id}'"))]);

    [PostgresFact]
    public async Task The_stored_sealed_snapshots_rebuild_exactly_the_quote_the_approval_used_and_the_recheck_with_it_agrees_without_writing()
    {
        var inv = await ApprovedWithCapture(withMapping: false);
        var read = await ReadSealed(inv.Id);
        Assert.Null(read.Failure);
        Assert.Equal(JsonSerializer.Serialize(capture.Quote!), JsonSerializer.Serialize(read.Quote!));   // value-equal to the approval-time quote (pricing results, tax snapshot, base flag)
        Assert.Equal(capture.Quote!.IsBaseCurrency, read.Quote!.IsBaseCurrency);
        await ApproveMapping(Line(InvoiceType));
        var before = await Everything();
        var r = await Recheck(capture).RecheckAsync(Company.Id, capture.Document!, read.Quote!, "accounting_effect_missing");
        Assert.Equal((RecoveryDryRunKind.WouldPost, RecoveryOperation.Rerun), (r.DryRun, r.Classification.Operation));
        Assert.Equal(before, await Everything());
    }

    [PostgresFact]
    public async Task Any_tampered_missing_or_unverifiable_sealed_snapshot_fails_closed_with_no_quote()
    {
        var inv = await ApprovedWithCapture(withMapping: false);
        var s = await Stored(inv.Id);
        Assert.Null(SealedQuoteReader.Parse(s.Tax, s.TaxHash, s.Rate, s.Lines).Failure);   // the control: untouched data reads
        static string Flip(string h) => (h[0] == '0' ? '1' : '0') + h[1..];   // always changes the hash (a hash may itself start with 0)
        static void Bad(SealedQuoteRead r) => Assert.Equal((null, SealedQuoteReader.Unreadable), (r.Quote, r.Failure));
        var l = s.Lines[0];
        Bad(SealedQuoteReader.Parse(s.Tax, Flip(s.TaxHash), s.Rate, s.Lines));                                                   // stored tax hash differs from the snapshot's
        Bad(SealedQuoteReader.Parse(s.Tax.Replace("\"TotalNet\"", "\"TotalNex\""), s.TaxHash, s.Rate, s.Lines));                    // content altered
        Bad(SealedQuoteReader.Parse("{not json", s.TaxHash, s.Rate, s.Lines));
        Bad(SealedQuoteReader.Parse(null, s.TaxHash, s.Rate, s.Lines));
        Bad(SealedQuoteReader.Parse(s.Tax, s.TaxHash, null, s.Lines));
        Bad(SealedQuoteReader.Parse(s.Tax, s.TaxHash, s.Rate, []));                                                                  // no lines
        Bad(SealedQuoteReader.Parse(s.Tax, s.TaxHash, s.Rate, [(l.Json, Flip(l.Hash!), l.Net)]));                              // line hash column differs
        Bad(SealedQuoteReader.Parse(s.Tax, s.TaxHash, s.Rate, [(l.Json, l.Hash, l.Net + 1m)]));                                     // line net column differs
        Bad(SealedQuoteReader.Parse(s.Tax, s.TaxHash, s.Rate, [(null, l.Hash, l.Net)]));
        Bad(SealedQuoteReader.Parse(s.Tax, s.TaxHash, s.Rate, [(l.Json!.Replace("\"LineNet\"", "\"LineNex\""), l.Hash, l.Net)]));    // pricing content altered
        Bad(SealedQuoteReader.Parse(s.Tax, s.TaxHash, s.Rate, [(l.Json, l.Hash, l.Net), (l.Json, l.Hash, l.Net)]));                  // line count differs from the tax snapshot
        Bad(await ReadSealed(Guid.NewGuid()));                                                                                       // unknown document
    }
}
