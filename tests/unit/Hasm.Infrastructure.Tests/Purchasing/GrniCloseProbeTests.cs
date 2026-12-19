using Hasm.Infrastructure.Purchasing;

namespace Hasm.Infrastructure.Tests.Purchasing;

public class GrniCloseProbeTests
{
    private static readonly Guid Sup = Guid.NewGuid();
    private static GrniRegisterReport Rep(decimal value = 100m) => GrniRegister.Build([new GrniReceiptLine(Guid.NewGuid(), 1, Sup, "JOD", 10m, value, 0m, 0m)], "JOD");

    [Fact] public void Holds_and_none_pending_is_clear() { var v = GrniCloseProbe.Probe(100m, Rep(), 0); Assert.True(v.Clear); Assert.Empty(v.Codes); }
    [Fact] public void Identity_broken_has_its_own_code() { var v = GrniCloseProbe.Probe(99m, Rep(), 0); Assert.False(v.Clear); Assert.Equal(["grni_identity_broken"], v.Codes); Assert.Equal(-1m, v.Reconciliation.Difference); }
    [Fact] public void Pending_has_its_own_code() { var v = GrniCloseProbe.Probe(100m, Rep(), 2); Assert.Equal(["purchase_accounting_pending"], v.Codes); Assert.Equal(2, v.PendingEntries); }
    [Fact] public void Both_failures_reported_together_identity_first() { Assert.Equal(["grni_identity_broken", "purchase_accounting_pending"], GrniCloseProbe.Probe(1m, Rep(), 1).Codes); }
    [Fact] public void Inconsistent_register_never_holds() { var bad = GrniRegister.Build([new GrniReceiptLine(Guid.NewGuid(), 1, Sup, "USD", 1m, 5m, 0m, 0m)], "JOD"); var v = GrniCloseProbe.Probe(0m, bad, 0); Assert.False(v.Clear); Assert.Contains("grni_identity_broken", v.Codes); }
    [Fact] public void Empty_register_with_zero_balance_is_clear() { Assert.True(GrniCloseProbe.Probe(0m, GrniRegister.Build([], "JOD"), 0).Clear); }
    [Fact] public void Negative_pending_refused() { Assert.Throws<ArgumentOutOfRangeException>(() => GrniCloseProbe.Probe(0m, Rep(), -1)); }
    [Fact] public void Uses_existing_reconcile_result() { var r = Rep(); Assert.Equal(GrniRegister.Reconcile(100m, r), GrniCloseProbe.Probe(100m, r, 0).Reconciliation); }
}
