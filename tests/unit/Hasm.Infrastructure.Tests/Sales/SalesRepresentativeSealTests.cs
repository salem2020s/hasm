using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.Sales;

namespace Hasm.Infrastructure.Tests.Sales;

public class SalesRepresentativeSealTests
{
    private static readonly Guid A = Guid.NewGuid(), B = Guid.NewGuid();

    [Fact] public void Draft_change_allowed() { Assert.Null(SalesRepresentativeSeal.Check(new(CommercialStatus.Draft, A, B))); }
    [Fact] public void Approved_change_refused() { Assert.Equal("sales_representative_sealed", SalesRepresentativeSeal.Check(new(CommercialStatus.Approved, A, B))); }
    [Theory] [InlineData(CommercialStatus.Submitted)] [InlineData(CommercialStatus.Rejected)] [InlineData(CommercialStatus.Cancelled)]
    public void Fail_closed_after_draft(CommercialStatus s) { Assert.Equal("sales_representative_sealed", SalesRepresentativeSeal.Check(new(s, A, B))); }
    [Fact] public void Null_representative_stays_allowed() { Assert.Null(SalesRepresentativeSeal.Check(new(CommercialStatus.Draft, A, null))); Assert.Null(SalesRepresentativeSeal.Check(new(CommercialStatus.Draft, null, null))); }
    [Fact] public void Clearing_after_approval_is_a_change_and_refused() { Assert.Equal("sales_representative_sealed", SalesRepresentativeSeal.Check(new(CommercialStatus.Approved, A, null))); }
    [Fact] public void Unchanged_value_after_approval_is_fine() { Assert.Null(SalesRepresentativeSeal.Check(new(CommercialStatus.Approved, A, A))); }
    [Fact] public void No_commission_or_target_member_exists() { var names = new[] { typeof(SalesRepresentativeChange), typeof(SalesRepresentativeSeal) }.SelectMany(t => t.GetMembers()).Select(m => m.Name.ToLowerInvariant()); Assert.DoesNotContain(names, n => n.Contains("commission") || n.Contains("target") || n.Contains("quota")); }
}
