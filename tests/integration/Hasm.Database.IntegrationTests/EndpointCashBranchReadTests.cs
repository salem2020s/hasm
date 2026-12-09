using System.Net;
using Hasm.Infrastructure.Access;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Read-endpoint branch scope of the cash documents (audit F-142, roadmap B-2 follow-up of PR 652), over real HTTP in the read-matrix style: a user whose grant is restricted to branch X reads a cash voucher or a
/// cash transfer of branch Y through its by-id route and is answered 404 (<c>cash_voucher_not_found</c> / <c>cash_transfer_not_found</c>), exactly like an unknown id (nothing reveals that the record exists; the journal
/// answers 403 instead, asserted in <see cref="EndpointReadPermissionMatrixTests"/>), and the paged lists carry only the granted branch, in their rows AND in their total, whatever filter is sent. Disposable cluster only.
/// </summary>
public class EndpointCashBranchReadTests : CashTransferTestBase
{
    [PostgresFact]
    public async Task A_user_restricted_to_one_branch_cannot_read_the_cash_vouchers_of_another_branch_by_id_and_lists_carry_only_the_granted_branch()
    {
        await StartV();
        var a = await MainBranch(); var b = (await Make("B2")).Id;
        var boxA = await Box("ca", a, "1101"); var boxB = await Box("cb", b, "1102"); var sales = await Gl("4101", 4);
        var wide = await AsMember(Clerk);
        var inA = IdOf(await Post(wide, Body("receipt", boxA, "read-key-a001", Line(sales, 1m))));
        var inB = IdOf(await Post(wide, Body("receipt", boxB, "read-key-b001", Line(sales, 1m))));
        var cookieA = await AsMember(Clerk, ScopeKind.Branch, a);
        var cookieB = await AsMember(Clerk, ScopeKind.Branch, b);

        Assert.Equal(HttpStatusCode.OK, (await Read(cookieA, inA)).Status);
        Assert.Equal(HttpStatusCode.OK, (await Read(cookieB, inB)).Status);
        foreach (var (cookie, foreignId) in new[] { (cookieA, inB), (cookieB, inA) })
        {
            var denied = await Read(cookie, foreignId);
            Assert.Equal((HttpStatusCode.NotFound, "cash_voucher_not_found"), Refusal(denied));
            Assert.DoesNotContain(foreignId.ToString(), denied.Body);
            var unknown = await Read(cookie, Guid.NewGuid());
            Assert.Equal(Refusal(denied), Refusal(unknown));                                                   // no existence probing
        }
        foreach (var (cookie, own, foreign, foreignBranch) in new[] { (cookieA, inA, inB, b), (cookieB, inB, inA, a) })
        {
            foreach (var path in new[] { V, $"{V}?branchId={foreignBranch}", $"{V}?limit=1&offset=0" })
            {
                var list = await Send(HttpMethod.Get, path, cookie: cookie);
                Assert.Equal(HttpStatusCode.OK, list.Status);
                Assert.DoesNotContain(foreign.ToString(), list.Body);
                Assert.Equal(path.Contains("branchId") ? 0 : 1, list.Json.GetProperty("vouchers").GetArrayLength());
                Assert.Equal(path.Contains("branchId") ? 0 : 1, list.Json.GetProperty("total").GetInt32());   // the total never counts the other branch
                if (!path.Contains("branchId")) Assert.Equal(own, list.Json.GetProperty("vouchers")[0].GetProperty("id").GetGuid());
            }
        }
        var all = await Send(HttpMethod.Get, V, cookie: wide);                                                 // a company-wide holder sees both
        Assert.Equal(2, all.Json.GetProperty("total").GetInt32());
        Assert.Contains(inA.ToString(), all.Body); Assert.Contains(inB.ToString(), all.Body);
    }

    [PostgresFact]
    public async Task A_user_restricted_to_one_branch_cannot_read_the_cash_transfers_of_another_branch_by_id_and_lists_carry_only_the_granted_branch()
    {
        await StartV();
        var a = await MainBranch(); var b = (await Make("B2")).Id;
        var a1 = await Box("ca1", a, "1101"); var a2 = await Box("ca2", a, "1102"); var b1 = await Box("cb1", b, "1103"); var b2 = await Box("cb2", b, "1104");
        var wide = await AsMember(Teller);
        var inA = IdOf(await PostT(wide, Tb(a1, a2, "read-key-a001")));
        var inB = IdOf(await PostT(wide, Tb(b1, b2, "read-key-b001")));
        var cookieA = await AsMember(Teller, ScopeKind.Branch, a);
        var cookieB = await AsMember(Teller, ScopeKind.Branch, b);

        Assert.Equal(HttpStatusCode.OK, (await ReadT(cookieA, inA)).Status);
        Assert.Equal(HttpStatusCode.OK, (await ReadT(cookieB, inB)).Status);
        foreach (var (cookie, foreignId) in new[] { (cookieA, inB), (cookieB, inA) })
        {
            var denied = await ReadT(cookie, foreignId);
            Assert.Equal((HttpStatusCode.NotFound, "cash_transfer_not_found"), Refusal(denied));
            Assert.DoesNotContain(foreignId.ToString(), denied.Body);
            var unknown = await ReadT(cookie, Guid.NewGuid());
            Assert.Equal(Refusal(denied), Refusal(unknown));
        }
        foreach (var (cookie, own, foreign, foreignBranch, foreignBox) in new[] { (cookieA, inA, inB, b, b1), (cookieB, inB, inA, a, a1) })
        {
            foreach (var path in new[] { T, $"{T}?branchId={foreignBranch}", $"{T}?cashAccountId={foreignBox}", $"{T}?limit=1&offset=0" })
            {
                var list = await Send(HttpMethod.Get, path, cookie: cookie);
                Assert.Equal(HttpStatusCode.OK, list.Status);
                Assert.DoesNotContain(foreign.ToString(), list.Body);
                var filtered = path.Contains("branchId") || path.Contains("cashAccountId");
                Assert.Equal(filtered ? 0 : 1, list.Json.GetProperty("transfers").GetArrayLength());
                Assert.Equal(filtered ? 0 : 1, list.Json.GetProperty("total").GetInt32());
                if (!filtered) Assert.Equal(own, list.Json.GetProperty("transfers")[0].GetProperty("id").GetGuid());
            }
        }
        var all = await Send(HttpMethod.Get, T, cookie: wide);
        Assert.Equal(2, all.Json.GetProperty("total").GetInt32());
        Assert.Contains(inA.ToString(), all.Body); Assert.Contains(inB.ToString(), all.Body);
    }
}
