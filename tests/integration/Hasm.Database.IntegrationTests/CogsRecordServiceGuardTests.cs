using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Ledger;
using DL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.DocumentLink;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Phase 3.13 S4d3-5h, part 1 (no migration, nothing activated, no effect registered): the SERVICE side of the accounting event record of migration 0052. The link service refuses an Invoices link into an invoice that has a LIVE record, or
/// (separate mode) a non-cancelled revenue journal, with the stable code <c>invoice_link_after_accounting</c> (the 0052 trigger re-enforces it for every other writer), and the document stays uncancellable while a journal exists under the
/// cost of goods sold key or a live record exists (<c>document_has_effects</c>). The record rows are written by direct SQL (the writer is part 2 of the slice). Disposable cluster only.
/// </summary>
public class CogsRecordServiceGuardTests : AccountingEventBase
{
    private const string Code = "invoice_link_after_accounting";

    /// <summary>A two-line separate-mode invoice covered by a delivery that issued (a shape-2 pair with the link of line 1 only); the candidate is the link of line 2.</summary>
    private async Task<(Shape2 Pair, DocumentLinkInput Candidate)> TwoLine()
    {
        var doc = await Approved(2, 2, (Item, Unit, 2m), (Item2, Unit2, 1m));
        var stock = await PostedIssue((Item, Unit, 2m), (Item2, Unit2, 1m));
        var delivery = new Fixture(doc, await LineId(doc.Id, 1), await LineId(doc.Id, 2), stock);
        var ev = await Issued(delivery);
        var invoice = await Approved(2, 1, (Item, Unit, 2m), (Item2, Unit2, 1m));
        var link = Guid.NewGuid();
        Assert.Equal((null, ""), await Rc(LinkSqlWithId(link, doc.Id, delivery.Line1, invoice.Id, await LineId(invoice.Id, 1), 2, "2")));
        return (new Shape2(delivery, ev, invoice, link), new DocumentLinkInput(doc.Id, 2, invoice.Id, 2, 2, 1m, "late-" + Guid.NewGuid().ToString("N")));
    }

    private async Task<Guid> Recorded(Shape2 pair)
    {
        var j = await NewJournal(pair.Invoice.Id, 20m);
        Assert.Equal((null, ""), await Rc(Head(pair.Invoice.Id, 1, j), Line(pair.Invoice.Id, 1, 1, pair.DeliveryEvent, 1, pair.Link, 2m, 20m)));
        return j;
    }

    private async Task<long> LinkCount() => await Sql<long>($"SELECT count(*) FROM {DL.Table}");

    private async Task Refuses(DocumentLinkInput input)
    {
        var before = await LinkCount();
        var r = await Links.CreateAsync(Admin.Id, Company.Id, input);
        Assert.Equal((ConfigStatus.Conflict, Code), (r.Status, r.Code));
        Assert.Equal(before, await LinkCount());                                                                   // nothing was written
    }

    [PostgresFact]
    public async Task The_link_service_refuses_an_invoice_link_after_a_live_record_or_a_live_revenue_journal_on_a_separate_mode_invoice_and_accepts_it_otherwise()
    {
        await PrepareEvent();
        // clause 1: a record whose journal is Draft, Posted or Reversed is live
        var (pair, candidate) = await TwoLine();
        var j = await Recorded(pair);
        await Refuses(candidate);
        await PostJournal(j);
        await Refuses(candidate);
        var (pair2, candidate2) = await TwoLine();
        var j2 = await Recorded(pair2);
        await ReverseJournal(j2);
        await Refuses(candidate2);
        // a record whose journal is CANCELLED is history: the same link is accepted by the service
        var (pair3, candidate3) = await TwoLine();
        var j3 = await Recorded(pair3);
        await CancelJournal(j3);
        Ok(await Links.CreateAsync(Admin.Id, Company.Id, candidate3));
        // clause 2: a non-cancelled revenue journal on a SEPARATE-mode invoice (shape 2), Draft or Posted
        var (pair4, candidate4) = await TwoLine();
        JournalLineInput L(Guid account, bool debit) => new(account, null, "jod", debit ? 5m : null, debit ? null : 5m, Branch, null, null, null);
        var receivable = await Make("asset"); var revenue = await Make("revenue");
        var rev = Ok(await Journal.CreateAutomaticAsync(Admin.Id, Company.Id, new AutomaticJournalInput($"commdoc:{pair4.Invoice.Id:D}:accounting:revenue", new JournalInput(Day, "revenue", Branch, [L(receivable, true), L(revenue, false)], null)), false)).Header.Id;
        await Refuses(candidate4);
        await CancelJournal(rev);                                                                              // cancelling frees the key
        Ok(await Links.CreateAsync(Admin.Id, Company.Id, candidate4));
        // no record and no revenue journal: accepted as before (the legacy and plain cases)
        var (pair5, candidate5) = await TwoLine();
        Ok(await Links.CreateAsync(Admin.Id, Company.Id, candidate5));
        Assert.NotEqual(pair.Invoice.Id, pair5.Invoice.Id);
    }

    [PostgresFact]
    public async Task An_approved_document_stays_uncancellable_while_a_cogs_journal_or_a_live_record_exists()
    {
        await PrepareEvent();
        // a journal under the cost of goods sold key (any state but Cancelled), with no record and no link
        var plain = await Approved(1, 1, (Item, Unit, 2m));
        var cogs = await NewJournal(plain.Id, 5m);
        var r1 = await Docs.CancelAsync(Admin.Id, Company.Id, plain.Id, plain.Revision, "should not cancel");
        Assert.Equal((ConfigStatus.Conflict, "document_has_effects"), (r1.Status, r1.Code));
        await CancelJournal(cogs);                                                                              // cancelling the journal frees the key: the document may be cancelled again
        Ok(await Docs.CancelAsync(Admin.Id, Company.Id, plain.Id, plain.Revision, "now cancellable"));
        // a live record: the document has effects before it has links (the effect check comes first), and a cancelled record is history
        var (pair, _) = await TwoLine();
        var j = await Recorded(pair);
        var r2 = await Docs.CancelAsync(Admin.Id, Company.Id, pair.Invoice.Id, pair.Invoice.Revision, "should not cancel");
        Assert.Equal((ConfigStatus.Conflict, "document_has_effects"), (r2.Status, r2.Code));
        await CancelJournal(j);
        var r3 = await Docs.CancelAsync(Admin.Id, Company.Id, pair.Invoice.Id, pair.Invoice.Revision, "links remain");
        Assert.Equal((ConfigStatus.Conflict, "document_has_links"), (r3.Status, r3.Code));                       // no longer an effect, still linked
    }

    [PostgresFact]
    public async Task A_direct_mode_invoice_with_a_live_revenue_journal_and_no_record_is_still_linkable_because_clause_2_judges_the_separate_mode_only()
    {
        await PrepareEvent();
        var order = await Approved(1, 0, (Item, Unit, 10m));
        var direct = await Approved(1, 1, (Item, Unit, 10m));
        JournalLineInput L(Guid account, bool debit) => new(account, null, "jod", debit ? 5m : null, debit ? null : 5m, Branch, null, null, null);
        var receivable = await Make("asset"); var revenue = await Make("revenue");
        Ok(await Journal.CreateAutomaticAsync(Admin.Id, Company.Id, new AutomaticJournalInput($"commdoc:{direct.Id:D}:accounting:revenue", new JournalInput(Day, "revenue", Branch, [L(receivable, true), L(revenue, false)], null)), false));   // a live revenue journal on a DIRECT-mode invoice: its own revenue, not a shape-2 invoice
        var link = Ok(await Links.CreateAsync(Admin.Id, Company.Id, new DocumentLinkInput(order.Id, 1, direct.Id, 1, 2, 1m, "direct-" + Guid.NewGuid().ToString("N"))));
        Assert.Equal(1L, await LinkCount());
        Assert.NotEqual(Guid.Empty, link.Id);
    }
}
