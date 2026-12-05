using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CommercialAccounting;
using Hasm.Infrastructure.CompanyDatabase;
using AER = Hasm.Infrastructure.CompanyDatabase.CompanySchema.AccountingEventRecord;
using AERL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.AccountingEventRecordLine;
using Audit_ = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BusinessAudit;
using JE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;
using JL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalLine;

namespace Hasm.Database.IntegrationTests;

/// <summary>Shared fixture of the S4d3-5h/5j classes: a direct-mode invoice with a REAL posted issue recorded with the clearing flag on, the facts seam and the effect runner.</summary>
public abstract class CogsReclassBase : AccountingEventBase
{
    protected sealed class Facts(Func<CogsReclassFacts, CogsReclassFacts> change, ICogsReclassFactsReader? real = null) : ICogsReclassFactsReader
    {
        public CogsReclassFacts? Base;
        public int Reads;
        public async Task<CogsReclassFacts> ReadAsync(CompanyAuditedWork work, CommercialDocumentView document, string docType, CancellationToken ct) { Reads++; return real is null ? change(Base!) : await real.ReadAsync(work, document, docType, ct); }
    }

    protected sealed class Stub(AccountingEffectResult result, string docType) : ICommercialAccountingEffect
    {
        public string DocType => docType;
        public Task<AccountingEffectResult> ApplyAsync(CompanyAuditedWork work, CommercialDocumentView document, SealedAccountingQuote quote, Guid approver, CancellationToken ct = default) => Task.FromResult(result);
    }

    protected Guid Kc;
    protected Fixture F = null!;
    protected Guid Ev;

    /// <summary>A direct-mode invoice with a REAL posted issue of two lines (2 and 1 units) recorded with the clearing flag on (holder = the company counter that the issue journal debited, mapping version).</summary>
    protected async Task Issue(bool clearing = true)
    {
        await PrepareEvent();
        Kc = K;                                                                                                                           // the holder the issue journal debited (the schema accepts reclass_required with the company counter as holder, the consistent pass-through)
        var doc = await Approved(1, 1, (Item, Unit, 2m), (Item2, Unit2, 1m));
        var stock = await PostedIssue((Item, Unit, 2m), (Item2, Unit2, 1m));
        F = new Fixture(doc, await LineId(doc.Id, 1), await LineId(doc.Id, 2), stock);
        Ev = Guid.NewGuid();
        Assert.Equal((null, ""), await TxAt(System.Data.IsolationLevel.ReadCommitted, [.. EventSqls(Ev, F), Rec(Ev, 1, F, holder: clearing ? Kc : K, reclass: clearing, mapping: clearing ? Mapping : null), Rec(Ev, 2, F, holder: clearing ? Kc : K, reclass: clearing, mapping: clearing ? Mapping : null)]));
    }

    protected async Task<CogsReclassFacts> BaseFacts(Func<CogsReclassFacts, CogsReclassFacts>? change = null)
    {
        var code = await Sql<string>($"SELECT trim({CompanySchema.CompanyCurrency.Code}) FROM {CompanySchema.CompanyCurrency.Table} WHERE {CompanySchema.CompanyCurrency.IsBase}");
        var issueDate = await Sql<DateOnly>($"SELECT {CompanySchema.StockDocument.DocumentDate} FROM {CompanySchema.StockDocument.Table} WHERE {CompanySchema.StockDocument.Id} = '{F.Stock.DocumentId}'");
        var cost1 = F.Stock.Lines.OrderBy(l => l.LineNo).ElementAt(0).Amount; var cost2 = F.Stock.Lines.OrderBy(l => l.LineNo).ElementAt(1).Amount;
        ClearingAccountFacts Acc(Guid id, Hasm.Infrastructure.CompanyConfiguration.AccountType t) => new(id, t, false, true, Hasm.Infrastructure.CompanyConfiguration.AccountCurrencyPolicy.Base, null);
        CogsReclassIssuedLine L(int no, decimal cost, decimal qty) => new(Ev, no, Kc, CostHolderKind.CompanyCounter, Acc(Kc, Hasm.Infrastructure.CompanyConfiguration.AccountType.Asset), true, cost, qty, false, issueDate);
        var f = new CogsReclassFacts(K, C, Acc(C, Hasm.Infrastructure.CompanyConfiguration.AccountType.Expense), Mapping, code, 3, [L(1, cost1, 2m), L(2, cost2, 1m)]);
        return change is null ? f : change(f);
    }

    protected async Task<(AccountingEffectResult Result, Facts Reader)> Run(Func<CogsReclassFacts, CogsReclassFacts>? change = null, bool clearing = true, bool failAfter = false, AccountingEffectResult? innerResult = null, ICogsReclassFactsReader? real = null)
    {
        var reader = new Facts(f => f, real) { Base = real is null ? await BaseFacts(change) : null };
        var effect = new CommercialCogsReclassEffect(new Stub(innerResult ?? AccountingEffectResult.Journaled("x", Guid.NewGuid(), false), F.Doc.DocType), Journal, reader, new CommercialClearingOptions(clearing));
        AccountingEffectResult r = null!;
        try
        {
            await new CompanyAuditedTransactions(Resolver, Audit, Clock).ExecuteAsync(Company.Id, async work =>
            {
                r = await effect.ApplyAsync(work, F.Doc, new SealedAccountingQuote([], null!, true), Approver.Id);
                if (failAfter) throw new InvalidOperationException("forced failure after the effect");
                await work.AppendAuditAsync(new AuditEventData(CommercialAccountingAuditEvents.Edited, ActorUserId: Admin.Id, SubjectId: F.Doc.Id, Detail: "probe"), default);   // a business mutation must audit; the effect itself may write nothing
                return true;
            });
        }
        catch (InvalidOperationException) when (failAfter) { }
        return (r, reader);
    }

    protected async Task<string> State() => string.Join("|", await Headers(), await Lines(), await Sql<long>($"SELECT count(*) FROM {JE.Table} WHERE {JE.SourceKey} = '{KeyOf(F.Doc.Id)}'"), await Sql<long>($"SELECT count(*) FROM {Audit_.Table} WHERE {Audit_.EventType} = {CommercialAccountingAuditEvents.CogsReclassed}"));
}

/// <summary>
/// Phase 3.13 S4d3-5h part 2 (no migration, nothing registered in production, <c>ClearingEnabled</c> false there): the shape-1 cost of goods sold reclassification effect against real PostgreSQL. The issued lines are REAL (a posted stock issue, its commercial physical event and its per-issued-line
/// records of migration 0051 with the clearing flag on). The FACTS (a COGS account C that differs from the issue counter, and the mapping version that declares it) are supplied through the facts seam, because the database cannot yet hold such a mapping: the 0049 guard still refuses a COGS account
/// different from the issue counter until migration 4 (S4d3-5k), and this slice does not touch that guard. What waits for 5k is therefore the END-TO-END path through a real approval with a real differing-C mapping; everything else (judge, planner, period gate, journal, record, commit-time check, audit,
/// rollback) runs here for real. Expectations are hand-written. Disposable cluster only.
/// </summary>
public class CogsReclassEffectTests : CogsReclassBase
{
    [PostgresFact]
    public async Task A_reclass_required_issue_is_reclassified_into_a_draft_journal_with_its_record_and_audit_and_the_commit_time_check_passes()
    {
        await Issue();
        var cost1 = F.Stock.Lines.OrderBy(l => l.LineNo).ElementAt(0).Amount; var cost2 = F.Stock.Lines.OrderBy(l => l.LineNo).ElementAt(1).Amount;
        var (r, _) = await Run();
        Assert.False(r.IsRefused);
        var journal = await Sql<Guid>($"SELECT {JE.Id} FROM {JE.Table} WHERE {JE.SourceKey} = '{KeyOf(F.Doc.Id)}'");
        Assert.Equal((short)1, await Sql<short>($"SELECT {JE.Status} FROM {JE.Table} WHERE {JE.Id} = '{journal}'"));                    // a DRAFT in the ordinary workflow
        Assert.Equal(cost1 + cost2, await Sql<decimal>($"SELECT COALESCE(sum({JL.BaseDebit}), 0) FROM {JL.Table} WHERE {JL.Entry} = '{journal}' AND {JL.Account} = '{C}'"));   // Dr C
        Assert.Equal(cost1 + cost2, await Sql<decimal>($"SELECT COALESCE(sum({JL.BaseCredit}), 0) FROM {JL.Table} WHERE {JL.Entry} = '{journal}' AND {JL.Account} = '{Kc}'"));  // Cr the holder
        Assert.Equal((1L, 2L), (await Headers(), await Lines()));                                                                         // the record: one header, one attribution line per issued line
        Assert.Equal((Kc, C, Mapping, 1), (await Sql<Guid>($"SELECT {AER.HolderAccountId} FROM {AER.Table}"), await Sql<Guid>($"SELECT {AER.CogsAccountId} FROM {AER.Table}"), await Sql<Guid>($"SELECT {AER.MappingVersionId} FROM {AER.Table}"), await Sql<int>($"SELECT {AER.Attempt} FROM {AER.Table}")));
        Assert.Equal(cost1 + cost2, await Sql<decimal>($"SELECT sum({AERL.KAmount} + {AERL.OtherAmount}) FROM {AERL.Table}"));
        Assert.Equal(2L, await Sql<long>($"SELECT count(*) FROM {AERL.Table} WHERE {AERL.IsFinal}"));                                      // every line is wholly reclassified
        Assert.Equal(1L, await Sql<long>($"SELECT count(*) FROM {Audit_.Table} WHERE {Audit_.EventType} = {CommercialAccountingAuditEvents.CogsReclassed}"));
        // a second application (a replay) is an inconsistency, never a second reclass
        var before = await State();
        var (again, _) = await Run();
        Assert.Equal((true, CommercialAccountingEffectCodes.EffectInconsistent), (again.IsRefused, again.Code));
        Assert.Equal(before, await State());
    }

    [PostgresFact]
    public async Task Nothing_happens_with_the_clearing_off_for_lines_issued_on_the_company_counter_for_zero_cost_and_and_when_the_inner_effect_refuses()
    {
        await Issue();
        var before = await State();
        var (off, offReader) = await Run(clearing: false);
        Assert.Equal(0, offReader.Reads);                                                                                                  // ClearingEnabled false: the facts are not even read
        Assert.False(off.IsRefused);
        var (refused, refReader) = await Run(innerResult: AccountingEffectResult.Refused("inner_refused"));
        Assert.Equal(("inner_refused", 0), (refused.Code, refReader.Reads));
        var (none, _) = await Run(f => f with { Lines = [.. f.Lines.Select(l => l with { ReclassRequired = false })] });                    // issue_on_company_k: nothing to clear
        Assert.False(none.IsRefused);
        var (zero, _) = await Run(f => f with { Lines = [.. f.Lines.Select(l => l with { IssuedCost = 0m })] });                           // a zero cost books nothing and records nothing (the header needs a journal)
        Assert.False(zero.IsRefused);
        Assert.Equal(before, await State());
        Assert.Equal("0|0|0|0", before);
    }

    private async Task ReclassDespite(AccountingEffectResult inner)
    {
        // H-1: a zero sales amount (Pending accounting_zero_value_event, a zero-value record) or a Pending configuration never permits suppressing the COGS posting
        await Issue();
        var (r, reader) = await Run(innerResult: inner);
        Assert.Equal((inner.Kind, 1), (r.Kind, reader.Reads));                                                                             // the inner outcome is passed on unchanged
        Assert.Equal("1|2|1|1", await State());                                                                                            // and the reclass is journaled, recorded and audited exactly once
    }

    [PostgresFact] public Task A_zero_value_pending_revenue_never_suppresses_the_cogs_reclassification_owner_mandate_4() => ReclassDespite(AccountingEffectResult.Pending(CommercialAccountingEffectCodes.ZeroValueEvent));
    [PostgresFact] public Task A_configuration_pending_revenue_never_suppresses_the_cogs_reclassification() => ReclassDespite(AccountingEffectResult.Pending("accounting_configuration_missing"));
    [PostgresFact] public Task A_zero_value_recorded_revenue_never_suppresses_the_cogs_reclassification() => ReclassDespite(AccountingEffectResult.ZeroValue("x", false));

    [PostgresFact]
    public async Task A_base_currency_without_a_precision_refuses_instead_of_assuming_two_decimals()
    {
        await Issue();
        var (r, _) = await Run(f => f with { MinorUnits = -1 });
        Assert.Equal((true, "accounting_configuration_missing"), (r.IsRefused, r.Code));
        Assert.Equal("0|0|0|0", await State());
    }

    [PostgresFact]
    public async Task Every_effect_time_change_refuses_with_its_stable_code_and_leaves_nothing_behind()
    {
        await Issue();
        var before = await State();
        async Task Refuses(string code, Func<CogsReclassFacts, CogsReclassFacts> change)
        {
            var (r, _) = await Run(change);
            Assert.Equal((true, code), (r.IsRefused, r.Code));
            Assert.Equal(before, await State());
        }
        await Refuses("cogs_account_changed", f => f with { CogsAccountId = Kc, CogsFacts = f.CogsFacts! with { Id = Kc } });                  // C equal to the recorded holder: the clearing cannot be planned
        await Refuses("cogs_account_changed", f => f with { CogsFacts = f.CogsFacts! with { IsActive = false } });                          // C deactivated
        await Refuses("cogs_account_changed", f => f with { CogsFacts = f.CogsFacts! with { Type = Hasm.Infrastructure.CompanyConfiguration.AccountType.Asset } });   // C is no longer an expense account
        await Refuses("cogs_account_changed", f => f with { Lines = [.. f.Lines.Select(l => l with { HolderFacts = l.HolderFacts! with { IsActive = false } })] });   // the holder was deactivated
        await Refuses("cogs_issue_counter_unknown", f => f with { CompanyCounterId = null });
        await Refuses(CommercialAccountingEffectCodesProbe.IssueSourceUnreadable, f => f with { Lines = [.. f.Lines.Select(l => l with { IssueJournalCancelledOrReversed = true })] });   // the issue journal was cancelled or reversed
        await Refuses("cogs_revenue_before_issue", f => f with { Lines = [.. f.Lines.Select(l => l with { IssueDocumentDate = l.IssueDocumentDate.AddDays(1) })] });   // the invoice is dated before the issue
        // the period gate of the document date: a Soft Closed period refuses, nothing is written
        var year = (await Calendar.ListAsync(Company.Id)).Single();
        var p = year.Periods.Single(x => x.StartDate <= F.Doc.DocumentDate && F.Doc.DocumentDate <= x.EndDate);
        var soft = Ok(await Calendar.SoftCloseAsync(Admin.Id, Company.Id, p.Id, p.Revision));
        await Refuses("fiscal_period_soft_closed", f => f);
        Ok(await Calendar.FinalCloseAsync(Admin.Id, Company.Id, p.Id, soft.Revision));
        await Refuses("fiscal_period_final_closed", f => f);
    }

    [PostgresFact]
    public async Task A_failure_after_the_effect_rolls_the_journal_the_record_and_the_audit_event_back()
    {
        await Issue();
        var before = await State();
        await Run(failAfter: true);
        Assert.Equal(before, await State());                                                                                               // nothing survives
        var (r, _) = await Run();
        Assert.False(r.IsRefused);                                                                                                         // the retry succeeds exactly once
        Assert.Equal("1|2|1|1", await State());
    }

    [PostgresFact]
    public async Task The_real_reader_reads_the_issued_lines_and_a_line_issued_on_the_company_counter_is_never_reclassified()
    {
        await Issue(clearing: false);                                                                                                        // records with the flag off: issue_on_company_k
        var (r, _) = await Run(real: new DbCogsReclassFactsReader());
        Assert.False(r.IsRefused);
        Assert.Equal("0|0|0|0", await State());
    }

    [PostgresFact]
    public async Task With_reclass_required_lines_the_real_reader_finds_no_differing_C_in_any_mapping_and_the_effect_refuses_and_never_invents_one()
    {
        await Issue();                                                                                                                       // reclass_required rows, holder = the company counter
        var before = await State();
        var (r, _) = await Run(real: new DbCogsReclassFactsReader());
        Assert.Equal((true, "cogs_account_changed"), (r.IsRefused, r.Code));                                                                  // no effective differing C exists until migration 4 (S4d3-5k)
        Assert.Equal(before, await State());
    }

    [PostgresFact] public Task The_real_reader_reports_a_reversed_issue_journal_M2() => ReaderMapsStatus(5);
    [PostgresFact] public Task The_real_reader_reports_a_cancelled_issue_journal_M2() => ReaderMapsStatus(6);

    private async Task ReaderMapsStatus(short status)
    {
        await Issue();
        async Task<CogsReclassIssuedLine[]> Read()
        {
            CogsReclassIssuedLine[] lines = null!;
            await new CompanyAuditedTransactions(Resolver, Audit, Clock).ExecuteAsync(Company.Id, async work =>
            {
                lines = [.. (await new DbCogsReclassFactsReader().ReadAsync(work, F.Doc, F.Doc.DocType, default)).Lines];
                await work.AppendAuditAsync(new AuditEventData(CommercialAccountingAuditEvents.Edited, ActorUserId: Admin.Id, SubjectId: F.Doc.Id, Detail: "probe"), default);
                return true;
            });
            return lines;
        }
        var issueDate = await Sql<DateOnly>($"SELECT {CompanySchema.StockDocument.DocumentDate} FROM {CompanySchema.StockDocument.Table} WHERE {CompanySchema.StockDocument.Id} = '{F.Stock.DocumentId}'");
        var ok = await Read();
        Assert.All(ok, l => Assert.Equal((true, false, issueDate, CostHolderKind.CompanyCounter), (l.ReclassRequired, l.IssueJournalCancelledOrReversed, l.IssueDocumentDate, l.Holder)));
        Assert.Equal(2, ok.Length);
        var jid = await Sql<Guid>($"SELECT {CompanySchema.IssueLineRecord.JournalEntryId} FROM {CompanySchema.IssueLineRecord.Table} LIMIT 1");
        if (status == 6) Assert.Equal((null, ""), await TxAt(System.Data.IsolationLevel.ReadCommitted, [$"UPDATE {JE.Table} SET {JE.Status} = 6 WHERE {JE.Id} = '{jid}'"]));   // Draft to Cancelled
        else await ReverseJournal(jid);                                                                                                       // Posted to Reversed through the real reversal workflow
        Assert.Contains(await Read(), l => l.IssueJournalCancelledOrReversed);                                                              // Reversed (5) and Cancelled (6) are both reported
    }
}

/// <summary>The one refusal code of the judge that the test names without a second definition.</summary>
internal static class CommercialAccountingEffectCodesProbe { public const string IssueSourceUnreadable = IssueClearingRefusals.IssueSourceUnreadable; }
