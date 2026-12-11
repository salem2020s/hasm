using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Cash;
using Hasm.Infrastructure.Ledger;

namespace Hasm.Infrastructure.Tests;

/// <summary>PA-5 (D-545, D-212; review H1 and M2 of PR 736): the rule of <see cref="CashApprovalPolicy"/> without the database. Every matching policy applies; role grants count only company-wide or for the document's own branch.</summary>
public class CashApprovalPolicyRuleTests
{
    private static readonly Guid Branch = Guid.NewGuid(), Other = Guid.NewGuid(), RoleA = Guid.NewGuid(), RoleB = Guid.NewGuid();
    private static GrantedRole Grant(Guid role, ScopeKind scope = ScopeKind.Company, Guid? scopeId = null) => new(Guid.NewGuid(), role, scope, scopeId, new HashSet<string>());
    private static CashApprovalPolicy.Candidate Policy(Guid? role, int required = 1, int stages = 1) =>
        new(Guid.NewGuid(), [.. Enumerable.Range(1, stages).Select(i => (i, required, i == 1 ? role : null))]);

    [Fact]
    public void No_matching_policy_adds_no_restriction_and_a_no_role_policy_adds_nothing()
    {
        Assert.Null(CashApprovalPolicy.Evaluate([], Branch, null));
        Assert.Null(CashApprovalPolicy.Evaluate([Policy(null), Policy(null)], Branch, []));
    }

    [Fact]
    public void Every_role_bound_policy_must_be_satisfied_whatever_the_order_so_an_older_policy_never_overrides_a_newer_one()
    {
        var roleA = Policy(RoleA); var roleB = Policy(RoleB); var noRole = Policy(null);
        IReadOnlyList<GrantedRole> onlyA = [Grant(RoleA)], both = [Grant(RoleA), Grant(RoleB)];
        foreach (var order in new[] { new[] { roleA, roleB }, new[] { roleB, roleA }, new[] { noRole, roleB }, new[] { roleB, noRole }, new[] { noRole, roleA, roleB } })
        {
            if (order.Any(p => p.Stages[0].Role == RoleB)) Assert.Equal("approval_policy_role_required", CashApprovalPolicy.Evaluate(order, Branch, onlyA));
            Assert.Null(CashApprovalPolicy.Evaluate(order, Branch, both));
        }
        Assert.Equal("approval_policy_role_required", CashApprovalPolicy.Evaluate([noRole, roleB], Branch, null));   // a plain approver is not let through by an older no-role policy
    }

    [Fact]
    public void A_policy_that_is_not_a_single_step_is_refused_whatever_else_matches()
    {
        Assert.Equal("approval_policy_not_single_step", CashApprovalPolicy.Evaluate([Policy(RoleA, required: 2)], Branch, [Grant(RoleA)]));
        Assert.Equal("approval_policy_not_single_step", CashApprovalPolicy.Evaluate([Policy(RoleA, stages: 2)], Branch, [Grant(RoleA)]));
        Assert.Equal("approval_policy_not_single_step", CashApprovalPolicy.Evaluate([Policy(null), Policy(RoleA, required: 2)], Branch, [Grant(RoleA)]));
    }

    [Fact]
    public void A_role_counts_only_company_wide_or_for_the_documents_own_branch_never_for_another_branch_a_warehouse_or_a_cost_center()
    {
        Assert.True(CashApprovalPolicy.Holds([Grant(RoleA)], RoleA, Branch));
        Assert.True(CashApprovalPolicy.Holds([Grant(RoleA, ScopeKind.Branch, Branch)], RoleA, Branch));
        Assert.False(CashApprovalPolicy.Holds([Grant(RoleA, ScopeKind.Branch, Other)], RoleA, Branch));
        Assert.False(CashApprovalPolicy.Holds([Grant(RoleA, ScopeKind.Warehouse, Branch)], RoleA, Branch));
        Assert.False(CashApprovalPolicy.Holds([Grant(RoleA, ScopeKind.CostCenter, Branch)], RoleA, Branch));
        Assert.False(CashApprovalPolicy.Holds([Grant(RoleB)], RoleA, Branch));
        Assert.False(CashApprovalPolicy.Holds(null, RoleA, Branch));
    }
}
