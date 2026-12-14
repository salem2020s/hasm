using Hasm.Infrastructure.InterBranch;
using Hasm.Infrastructure.InterBranch.Api;

namespace Hasm.Infrastructure.Tests.Lw13;

/// <summary>LW-M13 M-C: the pure computation (<see cref="ClearingBalanceReport"/>, unchanged) and the view mapping of the read service with stub data. The database read is covered by the PostgreSQL class ClearingBalanceEndpointTests.</summary>
public sealed class ClearingBalanceTests
{
    private static readonly Guid A1 = new("00000000-0000-0000-0000-0000000000a1"), A2 = new("00000000-0000-0000-0000-0000000000a2"), Other = new("00000000-0000-0000-0000-0000000000ff");
    private static readonly Guid B1 = new("00000000-0000-0000-0000-0000000000b1"), B2 = new("00000000-0000-0000-0000-0000000000b2"), B3 = new("00000000-0000-0000-0000-0000000000b3");
    private static readonly DateOnly From = new(2026, 1, 1), To = new(2026, 12, 31);

    private static ClearingLine L(Guid account, Guid branch, string cur, decimal dr, decimal cr) => new(account, branch, cur, dr, cr);

    [Fact]
    public void A_balanced_pair_between_two_branches_nets_to_zero_and_shows_the_net_by_branch()
    {
        var r = ClearingBalanceReport.Compute([L(A1, B1, "JOD", 0, 100m), L(A1, B2, "JOD", 100m, 0)], new HashSet<Guid> { A1 });
        var n = Assert.Single(r);
        Assert.True(n.NetsToZero); Assert.Equal(0m, n.Total);
        Assert.Equal([(B1, -100m), (B2, 100m)], n.ByBranch.Select(b => (b.BranchId, b.Net)));
    }

    [Fact]
    public void A_non_zero_total_is_shown_never_adjusted()
    {
        var n = Assert.Single(ClearingBalanceReport.Compute([L(A1, B1, "JOD", 0, 100m), L(A1, B2, "JOD", 130.5m, 0)], new HashSet<Guid> { A1 }));
        Assert.False(n.NetsToZero); Assert.Equal(30.5m, n.Total);
        Assert.Equal(30.5m, n.ByBranch.Sum(b => b.Net));
    }

    [Fact]
    public void Currencies_are_kept_separate_never_summed_together()
    {
        var r = ClearingBalanceReport.Compute([L(A1, B1, "USD", 0, 100m), L(A1, B2, "JOD", 100m, 0)], new HashSet<Guid> { A1 });
        Assert.Equal(2, r.Count);
        Assert.Equal(["JOD", "USD"], r.Select(x => x.Currency));                      // ordinal, deterministic
        Assert.All(r, x => Assert.False(x.NetsToZero));                                // 100 JOD and -100 USD do not offset
    }

    [Fact]
    public void Only_the_supplied_accounts_are_included_and_the_order_is_deterministic_whatever_the_input_order()
    {
        var lines = new[] { L(A2, B3, "JOD", 5m, 0), L(Other, B1, "JOD", 9m, 0), L(A1, B2, "JOD", 1m, 0), L(A1, B1, "JOD", 0, 1m), L(A2, B1, "JOD", 0, 5m) };
        var set = new HashSet<Guid> { A1, A2 };
        var a = ClearingBalanceReport.Compute(lines, set);
        var b = ClearingBalanceReport.Compute(lines.Reverse(), set);
        Assert.Equal(a.Select(x => (x.AccountId, x.Currency, x.Total, string.Join(",", x.ByBranch.Select(y => $"{y.BranchId}:{y.Net}")))), b.Select(x => (x.AccountId, x.Currency, x.Total, string.Join(",", x.ByBranch.Select(y => $"{y.BranchId}:{y.Net}")))));
        Assert.Equal([A1, A2], a.Select(x => x.AccountId));
        Assert.DoesNotContain(a, x => x.AccountId == Other);
        Assert.Equal([B1, B2], a[0].ByBranch.Select(x => x.BranchId));
    }

    [Fact]
    public void Exact_decimals_are_kept()
    {
        var n = Assert.Single(ClearingBalanceReport.Compute([L(A1, B1, "JOD", 0.0001m, 0), L(A1, B2, "JOD", 0, 0.0001m), L(A1, B1, "JOD", 123456789012.3456m, 0)], new HashSet<Guid> { A1 }));
        Assert.Equal(123456789012.3456m, n.Total);
    }

    [Fact]
    public void A_full_scope_view_asserts_netting_and_a_partial_scope_view_never_does()
    {
        var lines = new[] { L(A1, B1, "JOD", 0, 100m), L(A1, B2, "JOD", 100m, 0) };
        var full = ClearingBalanceViews.Build(lines, [A1], partialScope: false, From, To);
        Assert.False(full.PartialScope); Assert.True(Assert.Single(full.Accounts).NetsToZero);
        var partial = ClearingBalanceViews.Build([L(A1, B1, "JOD", 0, 100m)], [A1], partialScope: true, From, To);   // only branch B1 is visible
        Assert.True(partial.PartialScope);
        var a = Assert.Single(partial.Accounts);
        Assert.Null(a.NetsToZero);                                  // not computable from a partial view: not asserted either way
        Assert.Equal(-100m, a.Total);
        Assert.Equal([B1], a.ByBranch.Select(b => b.BranchId));
    }

    [Fact]
    public void A_requested_account_without_lines_is_listed_as_no_activity_and_is_never_invented_as_zero()
    {
        var v = ClearingBalanceViews.Build([L(A1, B1, "JOD", 1m, 0)], [A2, A1], false, From, To);
        Assert.Equal([A1], v.Accounts.Select(a => a.AccountId));
        Assert.Equal([A2], v.NoActivityAccounts);
        Assert.Empty(ClearingBalanceViews.Build([], [A1, A2], false, From, To).Accounts);
    }

    [Fact]
    public void Lines_of_an_account_that_was_not_requested_are_ignored_by_the_view()
    {
        var v = ClearingBalanceViews.Build([L(Other, B1, "JOD", 50m, 0), L(A1, B1, "JOD", 1m, 0)], [A1], false, From, To);
        Assert.Equal([A1], v.Accounts.Select(a => a.AccountId));
    }
}
