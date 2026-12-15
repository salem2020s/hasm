using Hasm.Infrastructure.Purchasing;

namespace Hasm.Infrastructure.Tests.Purchasing;

public class LandedCostContractVersionTests
{
    private static readonly Guid Au = Guid.NewGuid(), Ap = Guid.NewGuid();
    private static LandedCostChargeType T(string code = "FREIGHT", LandedChargeSign s = LandedChargeSign.Cost, params AllocationBase[] bases) =>
        new(code, "شحن", "Freight", s, new HashSet<AllocationBase>(bases.Length == 0 ? [AllocationBase.Value, AllocationBase.Quantity] : bases));

    [Fact] public void Nothing_is_seeded_and_missing_contract_refused() { var v = new LandedCostContractVersions(); Assert.Equal(0, v.Count); Assert.Null(v.CurrentApproved()); Assert.Equal("landed_cost_contract_missing", v.CheckCharge("FREIGHT", AllocationBase.Value)); }
    [Fact] public void Draft_alone_is_not_current() { var v = new LandedCostContractVersions(); v.Append(Au, [T()]); Assert.Equal("landed_cost_contract_missing", v.CheckCharge("FREIGHT", AllocationBase.Value)); }
    [Fact] public void Self_approval_refused() { var v = new LandedCostContractVersions(); var n = v.Append(Au, [T()]).Number!.Value; Assert.Equal("landed_cost_contract_self_approval", v.Approve(n, Au)); Assert.False(v.Get(n)!.IsApproved); }
    [Fact] public void Independent_approval_makes_it_current() { var v = new LandedCostContractVersions(); var n = v.Append(Au, [T()]).Number!.Value; Assert.Null(v.Approve(n, Ap)); Assert.Null(v.CheckCharge("FREIGHT", AllocationBase.Value)); Assert.Equal(Ap, v.CurrentApproved()!.ApprovedBy); }
    [Fact] public void Approved_version_is_immutable_and_cannot_be_approved_twice() { var v = new LandedCostContractVersions(); var n = v.Append(Au, [T()]).Number!.Value; v.Approve(n, Ap); var h = v.Get(n)!.ContentHash; Assert.Equal("landed_cost_contract_already_approved", v.Approve(n, Guid.NewGuid())); Assert.Equal(h, v.Get(n)!.ContentHash); Assert.Equal(Ap, v.Get(n)!.ApprovedBy); }
    [Fact] public void Hash_covers_whole_type_list() { var a = LandedCostContractVersions.Hash([T()]); Assert.NotEqual(a, LandedCostContractVersions.Hash([T(), T("INS")])); Assert.NotEqual(a, LandedCostContractVersions.Hash([T(s: LandedChargeSign.Reduction)])); Assert.NotEqual(a, LandedCostContractVersions.Hash([T(bases: AllocationBase.Explicit)])); Assert.Equal(a, LandedCostContractVersions.Hash([T()])); }
    [Fact] public void Hash_independent_of_type_order() { Assert.Equal(LandedCostContractVersions.Hash([T("A"), T("B")]), LandedCostContractVersions.Hash([T("B"), T("A")])); }
    [Fact] public void Unknown_type_is_not_capitalisable_existing_code() { var v = new LandedCostContractVersions(); v.Approve(v.Append(Au, [T()]).Number!.Value, Ap); Assert.Equal("charge_type_not_capitalisable", v.CheckCharge("OTHER", AllocationBase.Value)); }
    [Fact] public void Base_not_permitted_refused() { var v = new LandedCostContractVersions(); v.Approve(v.Append(Au, [T(bases: AllocationBase.Value)]).Number!.Value, Ap); Assert.Equal("landed_cost_allocation_base_not_permitted", v.CheckCharge("FREIGHT", AllocationBase.Quantity)); }
    [Fact] public void Newer_approved_version_supersedes_for_checks_but_old_stays() { var v = new LandedCostContractVersions(); var n1 = v.Append(Au, [T()]).Number!.Value; v.Approve(n1, Ap); var n2 = v.Append(Au, [T("INS")]).Number!.Value; v.Approve(n2, Ap); Assert.Equal(n2, v.CurrentApproved()!.Number); Assert.NotNull(v.Get(n1)); Assert.Equal("charge_type_not_capitalisable", v.CheckCharge("FREIGHT", AllocationBase.Value)); }
    [Fact] public void Invalid_versions_refused() { var v = new LandedCostContractVersions(); Assert.Equal("landed_cost_contract_invalid", v.Append(Au, []).Code); Assert.Equal("landed_cost_contract_invalid", v.Append(Au, [T(), T()]).Code); Assert.Equal("landed_cost_contract_invalid", v.Append(Guid.Empty, [T()]).Code); Assert.Equal("landed_cost_contract_invalid", v.Append(Au, [new("X", "", "x", LandedChargeSign.Cost, new HashSet<AllocationBase> { AllocationBase.Value })]).Code); Assert.Equal("landed_cost_contract_invalid", v.Append(Au, [new("X", "a", "x", LandedChargeSign.Cost, new HashSet<AllocationBase>())]).Code); Assert.Equal(0, v.Count); }
    [Fact] public void Unknown_version_not_found() { Assert.Equal("landed_cost_contract_version_not_found", new LandedCostContractVersions().Approve(1, Ap)); }
    [Fact] public void Caller_mutating_input_set_does_not_change_stored_version() { var set = new HashSet<AllocationBase> { AllocationBase.Value }; var v = new LandedCostContractVersions(); var n = v.Append(Au, [new("F", "ش", "F", LandedChargeSign.Cost, set)]).Number!.Value; set.Add(AllocationBase.Explicit); Assert.Single(v.Get(n)!.Types[0].PermittedBases); }
    [Fact] public void Approved_version_exposes_read_only_copies_that_cannot_change_it()
    {
        var v = new LandedCostContractVersions(); var n = v.Append(Au, [T()]).Number!.Value; v.Approve(n, Ap);
        var got = v.CurrentApproved()!; var h = got.ContentHash;
        Assert.False(got.Types is List<LandedCostChargeType>);
        var list = (IList<LandedCostChargeType>)got.Types; Assert.True(list.IsReadOnly); Assert.Throws<NotSupportedException>(() => list.Clear());
        var bases = (ISet<AllocationBase>)got.Types[0].PermittedBases; Assert.True(bases.IsReadOnly); Assert.Throws<NotSupportedException>(() => bases.Add(AllocationBase.Explicit));
        Assert.Equal(h, LandedCostContractVersions.Hash(v.Get(n)!.Types)); Assert.Equal(h, v.Get(n)!.ContentHash);
        Assert.Equal("landed_cost_allocation_base_not_permitted", v.CheckCharge("FREIGHT", AllocationBase.Explicit));
    }
}
