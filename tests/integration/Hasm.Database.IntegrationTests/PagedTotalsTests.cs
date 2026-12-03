using System.Net;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Ledger;

namespace Hasm.Database.IntegrationTests;

/// <summary>PAGINATION-1 slice 4a-2 (D-367): the journal list total is computed by the page query itself (count(*) OVER ()) over the SAME permission-scoped WHERE, so it never counts hidden entries.</summary>
public class JournalListTotalTests : JournalTestBase
{
    private async Task<Paged<JournalEntrySummary>> Page(Guid user, JournalFilter f) => Ok(await JMg.ListPagedAsync(user, Company.Id, f));
    private static JournalFilter F(int limit = 500, int offset = 0, JournalStatus? status = null, DateOnly? from = null, DateOnly? to = null, Guid? branch = null, string? text = null) => new(status, from, to, branch, text, limit, offset);

    private async Task Seed()
    {
        await PrepareJournal();
        for (var i = 0; i < 7; i++) await Draft(new JournalInput(new DateOnly(2026, 3, 10), $"main-{i}", Main, [Dr(Cash.Id, 1m + i, branch: Main), Cr(Sales.Id, 1m + i, branch: Main)], null));
        for (var i = 0; i < 12; i++) await Draft(new JournalInput(new DateOnly(2026, 3, 10), $"b2-{i}", B2, [Dr(Cash.Id, 1m, branch: B2), Cr(Sales.Id, 1m, branch: B2)], null));
        await Draft(Entry("2026-03-11", Dr(Cash.Id, 2m, branch: B2), Cr(Sales.Id, 2m, branch: Main)));   // header Main, one line B2: hidden from a Main-only viewer
        await Posted(Simple("2026-04-02"));                                                               // a posted Main entry, a different date
    }

    [PostgresFact]
    public async Task The_total_of_a_restricted_user_counts_only_the_visible_entries_never_the_company_entries()
    {
        await Seed();
        var (mainUser, _) = await Member([PermissionCatalog.Codes.JournalView], ScopeKind.Branch, Main);
        Assert.Equal(21L, (await Page(Admin.Id, F())).Total);                        // 7 + 12 + 1 + 1
        var restricted = await Page(mainUser.Id, F(3));
        Assert.Equal(8L, restricted.Total);                                           // 7 Main drafts + the posted one; the mixed entry and the 12 of B2 are not counted
        Assert.Equal((3, 0, 3), (restricted.Items.Count, restricted.Offset, restricted.Limit));
        Assert.Equal(0L, (await Page(mainUser.Id, F(branch: B2))).Total);           // a filter never widens the scope
        // total across filters equals the count of the unpaged, filtered list, for both users
        foreach (var user in new[] { Admin.Id, mainUser.Id })
            foreach (var f in new[] { F(status: JournalStatus.Draft), F(status: JournalStatus.Posted), F(from: new DateOnly(2026, 4, 1)), F(to: new DateOnly(2026, 3, 31)), F(branch: Main), F(text: "main-"), F(text: "b2-3"), F(status: JournalStatus.Draft, to: new DateOnly(2026, 3, 10), text: "main") })
            {
                var all = await Page(user, f);
                Assert.Equal(all.Items.Count, all.Total);
                var small = await Page(user, f with { Limit = 2 });
                Assert.Equal(all.Total, small.Total);
            }
    }

    [PostgresFact]
    public async Task An_empty_page_and_an_offset_beyond_the_total_still_report_the_total_and_echo_offset_and_limit()
    {
        await Seed();
        var (mainUser, _) = await Member([PermissionCatalog.Codes.JournalView], ScopeKind.Branch, Main);
        var none = await Page(mainUser.Id, F(text: "no-such-text"));
        Assert.Equal((0, 0L), (none.Items.Count, none.Total));
        var beyond = await Page(mainUser.Id, F(5, 100));
        Assert.Equal((0, 8L, 100, 5), (beyond.Items.Count, beyond.Total, beyond.Offset, beyond.Limit));
        var beyondAdmin = await Page(Admin.Id, F(5, 21));
        Assert.Equal((0, 21L), (beyondAdmin.Items.Count, beyondAdmin.Total));
        var last = await Page(Admin.Id, F(5, 20));
        Assert.Equal((1, 21L), (last.Items.Count, last.Total));
    }

    [PostgresFact]
    public async Task Paging_with_equal_dates_is_stable_and_an_insert_between_pages_keeps_every_response_internally_consistent()
    {
        await Seed();
        var first = await Page(Admin.Id, F(500));
        var pages = new List<Guid>();
        for (var off = 0; off < 21; off += 5)
        {
            var p = await Page(Admin.Id, F(5, off));
            Assert.Equal(21L, p.Total);
            pages.AddRange(p.Items.Select(e => e.Id));
        }
        Assert.Equal(first.Items.Select(e => e.Id), pages);                          // ties on the date are broken by created-at, then id: no gap, no duplicate
        // an entry created between two page requests: each response is one statement, so its total and its rows agree (the last page ends exactly at the total)
        var p1 = await Page(Admin.Id, F(10, 0));
        await Draft(Simple("2026-03-10"));
        var p2 = await Page(Admin.Id, F(10, 10));
        Assert.Equal((21L, 22L), (p1.Total, p2.Total));
        Assert.Equal(10, p2.Items.Count);
        var p3 = await Page(Admin.Id, F(10, 20));
        Assert.Equal((2, 22L), (p3.Items.Count, p3.Total));
        Assert.Equal(p3.Total, p3.Offset + p3.Items.Count);
    }
}

/// <summary>PAGINATION-1 slice 4a-2 (D-367): cash voucher list totals over real HTTP; the branch restriction applies to the total.</summary>
public class CashVoucherListTotalTests : CashVoucherTestBase
{
    [PostgresFact]
    public async Task Voucher_list_total_is_branch_scoped_filter_aware_and_reports_offset_and_limit()
    {
        await StartV();
        var a = await MainBranch(); var b = (await Make("B2")).Id;
        var boxA = await Box("ca", a, "1101"); var boxB = await Box("cb", b, "1102"); var sales = await Gl("4101", 4);
        var wide = await AsMember(Clerk);
        var inA = new List<Guid>();
        for (var i = 0; i < 4; i++) inA.Add(IdOf(await Post(wide, Body("receipt", boxA, $"total-key-a{i:000}0001", Line(sales, 1m + i)))));
        for (var i = 0; i < 6; i++) await Post(wide, Body("receipt", boxB, $"total-key-b{i:000}0001", Line(sales, 1m)));
        Assert.Equal(HttpStatusCode.OK, (await Act(wide, inA[0], "submit", 1)).Status);
        var restricted = await AsMember(Clerk, ScopeKind.Branch, a);

        var company = await Send(HttpMethod.Get, $"{V}?limit=3&offset=0", cookie: wide);
        Assert.Equal((10L, 3, 0, 3), (company.Json.GetProperty("total").GetInt64(), company.Json.GetProperty("vouchers").GetArrayLength(), company.Json.GetProperty("offset").GetInt32(), company.Json.GetProperty("limit").GetInt32()));
        var mine = await Send(HttpMethod.Get, $"{V}?limit=3", cookie: restricted);
        Assert.Equal((4L, 3), (mine.Json.GetProperty("total").GetInt64(), mine.Json.GetProperty("vouchers").GetArrayLength()));   // never the 10 of the company
        Assert.Equal(0L, (await Send(HttpMethod.Get, $"{V}?branchId={b}", cookie: restricted)).Json.GetProperty("total").GetInt64());
        Assert.Equal(1L, (await Send(HttpMethod.Get, $"{V}?status=submitted", cookie: restricted)).Json.GetProperty("total").GetInt64());
        Assert.Equal(1L, (await Send(HttpMethod.Get, $"{V}?status=submitted", cookie: wide)).Json.GetProperty("total").GetInt64());
        var beyond = await Send(HttpMethod.Get, $"{V}?limit=5&offset=50", cookie: restricted);
        Assert.Equal((0, 4L, 50), (beyond.Json.GetProperty("vouchers").GetArrayLength(), beyond.Json.GetProperty("total").GetInt64(), beyond.Json.GetProperty("offset").GetInt32()));
        var ids = new List<Guid>();
        for (var off = 0; off < 6; off += 2) ids.AddRange((await Send(HttpMethod.Get, $"{V}?limit=2&offset={off}", cookie: restricted)).Json.GetProperty("vouchers").EnumerateArray().Select(x => x.GetProperty("id").GetGuid()));
        Assert.Equal(inA.Order(), ids.Order());
    }
}

/// <summary>PAGINATION-1 slice 4a-2 (D-367): cash transfer list totals over real HTTP; the branch restriction applies to the total.</summary>
public class CashTransferListTotalTests : CashTransferTestBase
{
    [PostgresFact]
    public async Task Transfer_list_total_is_branch_scoped_filter_aware_and_reports_offset_and_limit()
    {
        await StartV();
        var a = await MainBranch(); var b = (await Make("B2")).Id;
        var a1 = await Box("ca1", a, "1101"); var a2 = await Box("ca2", a, "1102"); var b1 = await Box("cb1", b, "1103"); var b2 = await Box("cb2", b, "1104");
        var wide = await AsMember(Teller);
        var inA = new List<Guid>();
        for (var i = 0; i < 4; i++) inA.Add(IdOf(await PostT(wide, Tb(a1, a2, $"total-key-a{i:000}0001"))));
        for (var i = 0; i < 6; i++) await PostT(wide, Tb(b1, b2, $"total-key-b{i:000}0001"));
        var restricted = await AsMember(Teller, ScopeKind.Branch, a);

        var company = await Send(HttpMethod.Get, $"{T}?limit=3&offset=0", cookie: wide);
        Assert.Equal((10L, 3, 0, 3), (company.Json.GetProperty("total").GetInt64(), company.Json.GetProperty("transfers").GetArrayLength(), company.Json.GetProperty("offset").GetInt32(), company.Json.GetProperty("limit").GetInt32()));
        var mine = await Send(HttpMethod.Get, $"{T}?limit=3", cookie: restricted);
        Assert.Equal((4L, 3), (mine.Json.GetProperty("total").GetInt64(), mine.Json.GetProperty("transfers").GetArrayLength()));
        Assert.Equal(0L, (await Send(HttpMethod.Get, $"{T}?branchId={b}", cookie: restricted)).Json.GetProperty("total").GetInt64());
        Assert.Equal(4L, (await Send(HttpMethod.Get, $"{T}?cashAccountId={a1}", cookie: restricted)).Json.GetProperty("total").GetInt64());
        Assert.Equal(0L, (await Send(HttpMethod.Get, $"{T}?status=cancelled", cookie: wide)).Json.GetProperty("total").GetInt64());
        var beyond = await Send(HttpMethod.Get, $"{T}?limit=5&offset=50", cookie: restricted);
        Assert.Equal((0, 4L, 50), (beyond.Json.GetProperty("transfers").GetArrayLength(), beyond.Json.GetProperty("total").GetInt64(), beyond.Json.GetProperty("offset").GetInt32()));
        var ids = new List<Guid>();
        for (var off = 0; off < 6; off += 2) ids.AddRange((await Send(HttpMethod.Get, $"{T}?limit=2&offset={off}", cookie: restricted)).Json.GetProperty("transfers").EnumerateArray().Select(x => x.GetProperty("id").GetGuid()));
        Assert.Equal(inA.Order(), ids.Order());
    }
}
