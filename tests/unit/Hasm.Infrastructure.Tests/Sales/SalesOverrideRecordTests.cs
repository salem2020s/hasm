using Hasm.Infrastructure.Sales;

namespace Hasm.Infrastructure.Tests.Sales;

public class SalesOverrideRecordTests
{
    private static readonly Guid Actor = Guid.NewGuid(), Approver = Guid.NewGuid();
    private static SalesOverrideRecord R(string reason = "customer agreement", string perm = "caller.supplied.code", decimal o = 100m, decimal n = 90m, Guid? approver = null, Guid? actor = null) =>
        new(Guid.NewGuid(), actor ?? Actor, reason, perm, o, n, approver ?? Approver);
    private static string? V(SalesOverrideRecord r, bool enabled = true) => SalesOverrideValidator.Validate(new SalesOverrideGate(enabled), r);

    [Fact] public void Default_gate_is_off() { Assert.False(new SalesOverrideGate().Enabled); Assert.Equal("sales_override_not_enabled", SalesOverrideValidator.Validate(new SalesOverrideGate(), R())); }
    [Fact] public void Valid_when_enabled() { Assert.Null(V(R())); }
    [Theory] [InlineData("")] [InlineData("   ")]
    public void Reason_required(string reason) { Assert.Equal("sales_override_reason_required", V(R(reason))); }
    [Fact] public void Reason_bounded() { Assert.Null(V(R(new string('x', 500)))); Assert.Equal("sales_override_reason_too_long", V(R(new string('x', 501)))); }
    [Fact] public void Self_approval_refused() { Assert.Equal("sales_override_self_approval", V(R(approver: Actor))); }
    [Fact] public void Missing_approver_refused() { Assert.Equal("sales_override_approver_required", V(R(approver: Guid.Empty))); }
    [Fact] public void Unchanged_value_refused() { Assert.Equal("sales_override_value_unchanged", V(R(o: 5m, n: 5m))); }
    [Fact] public void Permission_code_must_be_supplied() { Assert.Equal("sales_override_permission_missing", V(R(perm: " "))); }
    [Fact] public void Negative_values_refused() { Assert.Equal("sales_override_value_invalid", V(R(n: -1m))); }
    [Fact] public void Log_is_append_only_and_refuses_when_off()
    {
        var off = new SalesOverrideLog(new SalesOverrideGate()); Assert.Equal("sales_override_not_enabled", off.Append(R())); Assert.Empty(off.Rows);
        var on = new SalesOverrideLog(new SalesOverrideGate(true)); Assert.Null(on.Append(R(" why "))); Assert.Equal("why", on.Rows.Single().Reason); Assert.Equal("sales_override_self_approval", on.Append(R(approver: Actor))); Assert.Single(on.Rows);
    }
    [Fact] public void No_mutating_members_on_log() { Assert.DoesNotContain(typeof(SalesOverrideLog).GetMethods().Select(m => m.Name), n => n.StartsWith("Remove") || n.StartsWith("Update") || n.StartsWith("Delete") || n == "Clear"); }
}
