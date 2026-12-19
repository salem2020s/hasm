using Hasm.Infrastructure.Ledger;

namespace Hasm.Database.IntegrationTests;

/// <summary>UI19 H-8 (QA-039) and H-10 (QA-038): adjustments and reversals are discoverable from the original through authoritative metadata (the list filters the journal detail endpoint uses), the original stays unchanged and
/// multiple adjustments are all preserved. Each company has its own database, so the filters can only ever see this company's entries. Disposable cluster only.</summary>
public class Ui19JournalLinkTests : JournalTestBase
{
    private static JournalFilter By(Guid? adjusts = null, Guid? reverses = null) => new(null, null, null, null, null, AdjustsId: adjusts, ReversesId: reverses);

    [PostgresFact]
    public async Task The_original_lists_all_its_adjustments_and_other_entries_are_not_confused_with_them()
    {
        await PrepareJournal();
        var original = await Posted();
        var other = await Posted();
        var a1 = Ok(await Journal.CreateDraftAsync(Maker, Company.Id, Simple(amount: 30m) with { AdjustsId = original.Header.Id }, false));
        var a2 = Ok(await Journal.CreateDraftAsync(Maker, Company.Id, Simple(amount: 40m) with { AdjustsId = original.Header.Id }, false));
        var a3 = Ok(await Journal.CreateDraftAsync(Maker, Company.Id, Simple(amount: 50m) with { AdjustsId = other.Header.Id }, false));

        var list = await Journal.ListAsync(Company.Id, By(adjusts: original.Header.Id));
        Assert.Equal(new[] { a1.Header.Id, a2.Header.Id }.Order(), list.Select(e => e.Id).Order());       // both adjustments preserved, a3 belongs to the other entry
        Assert.Equal([a3.Header.Id], (await Journal.ListAsync(Company.Id, By(adjusts: other.Header.Id))).Select(e => e.Id));
        Assert.Empty(await Journal.ListAsync(Company.Id, By(adjusts: Guid.NewGuid())));                   // unknown id: nothing, no error
        Assert.Equal(2, (await Journal.ListAsync(Company.Id, By())).Count(e => e.Id == a1.Header.Id || e.Id == a2.Header.Id));
    }

    [PostgresFact]
    public async Task A_reversal_links_both_ways_carries_the_system_description_and_leaves_the_original_unchanged()
    {
        await PrepareJournal();
        var p = await Posted(Entry("2026-03-10", Dr(UsdOnly.Id, 1000m, "USD"), Cr(Sales.Id, 710m)));
        var r = Ok(await Journal.ReverseAsync(Maker, Company.Id, p.Header.Id, p.Header.Revision, new ReversalInput(new DateOnly(2026, 4, 2), null)));

        Assert.Equal((JournalType.Reversal, p.Header.Id), (r.Header.Type, r.Header.ReversesId));                               // reversal -> original
        Assert.Equal([r.Header.Id], (await Journal.ListAsync(Company.Id, By(reverses: p.Header.Id))).Select(e => e.Id));      // original -> reversal
        Assert.Empty(await Journal.ListAsync(Company.Id, By(reverses: r.Header.Id)));
        Assert.Equal(JournalService.DefaultReversalDescription(p.Header.Number!), r.Header.Description);                       // generated text, recognised only by equality with the number
        var after = (await Journal.GetAsync(Company.Id, p.Header.Id))!;
        Assert.Equal((p.Header.Description, p.Header.Number, p.Header.Type), (after.Header.Description, after.Header.Number, after.Header.Type));
        Assert.Equal(p.Lines.Select(l => (l.AccountId, l.Debit, l.Credit)), after.Lines.Select(l => (l.AccountId, l.Debit, l.Credit)));

        var custom = await Posted(Entry("2026-03-11", Dr(UsdOnly.Id, 10m, "USD"), Cr(Sales.Id, 7.1m)));
        var rc = Ok(await Journal.ReverseAsync(Maker, Company.Id, custom.Header.Id, custom.Header.Revision, new ReversalInput(new DateOnly(2026, 4, 2), "my own reason")));
        Assert.Equal("my own reason", rc.Header.Description);
        Assert.NotEqual(JournalService.DefaultReversalDescription(custom.Header.Number!), rc.Header.Description);              // not marked as generated
    }
}
