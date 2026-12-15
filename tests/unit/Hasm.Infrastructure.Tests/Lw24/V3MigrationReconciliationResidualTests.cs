using Hasm.Infrastructure.DataMigration;
using Xunit;

namespace Hasm.Infrastructure.Tests.Lw24;

/// <summary>
/// LW-V3 T-MIG-003/T-MIG-004 (pure, non-posting): residual refusals of the opening validators and reconciliation that the Phase 3.27 M1 tests do not pin: a base currency that is not enabled,
/// subledger lines on the wrong or a non-control account, branch isolation of a null branch, a payable that does not reduce the credit control, and stock value that is not exactly the inventory control. Synthetic data only; nothing is rounded, plugged or posted.
/// </summary>
public sealed class V3MigrationReconciliationResidualTests
{
    private static readonly DateOnly Cutover = new(2027, 1, 1);
    private static readonly Dictionary<string, int> Minor = new() { ["SYP"] = 2, ["USD"] = 2 };
    private static readonly Dictionary<string, ControlKind> Controls = new() { ["1200"] = ControlKind.Receivable, ["2100"] = ControlKind.Payable, ["1300"] = ControlKind.Inventory };

    private static TrialBalanceLine L(int row, string acc, BalanceSide side, decimal fc, decimal @base, string cur = "SYP", string? branch = null) => new(row, "TB-" + row, acc, branch, cur, side, fc, @base);
    private static OpenItemLine Oi(int row, string acc, decimal v, string? branch = null) => new(row, "OI-" + row, "P" + row, acc, branch, new DateOnly(2026, 12, 1), null, null, "SYP", v, v);
    private static StockLayerLine St(int row, string acc, decimal value, string? branch = null) => new(row, "L-" + row, "IT" + row, "W1", "PCS", acc, branch, new DateOnly(2026, 11, 1), 1m, value);
    private static string[] Codes(IEnumerable<MigrationIssue> i) => [.. i.Select(x => x.Code)];

    [Fact]
    public void A_base_currency_that_is_not_enabled_refuses_every_line_and_never_defaults_a_scale()
    {
        var ctx = new MigrationContext("SYP", new Dictionary<string, int> { ["USD"] = 2 }, Cutover, true);
        Assert.Equal(["currency_not_enabled"], Codes(MigrationValidator.ValidateStock([St(2, "1300", 10m)], ctx)));
        Assert.Equal(["currency_not_enabled"], Codes(MigrationValidator.ValidateTrialBalance([L(2, "1100", BalanceSide.Debit, 1m, 1m, "USD")], ctx).Take(1)));
    }

    [Fact]
    public void A_payable_file_line_on_a_receivable_account_and_a_line_on_a_non_control_account_are_refused_by_kind()
    {
        List<TrialBalanceLine> tb = [L(2, "1200", BalanceSide.Debit, 50m, 50m), L(3, "3100", BalanceSide.Credit, 50m, 50m)];
        var wrongKind = MigrationReconciliation.Reconcile("SYP", tb, Controls, [], [Oi(2, "1200", 50m)], []);
        Assert.Contains("control_kind_mismatch", Codes(wrongKind.Issues));
        var nonControl = MigrationReconciliation.Reconcile("SYP", tb, Controls, [Oi(2, "3100", 50m)], [], []);
        Assert.Contains("subledger_account_not_control", Codes(nonControl.Issues));
        // the receivable control still shows its unmatched GL amount: nothing is netted away
        Assert.Contains("control_balance_mismatch", Codes(nonControl.Issues));
    }

    [Fact]
    public void A_null_branch_is_its_own_reconciliation_key_and_does_not_absorb_a_named_branch()
    {
        List<TrialBalanceLine> tb = [L(2, "1200", BalanceSide.Debit, 100m, 100m), L(3, "3100", BalanceSide.Credit, 100m, 100m)];
        // the subledger sits on branch B1 while the trial balance has no branch: two keys, each unreconciled
        var report = MigrationReconciliation.Reconcile("SYP", tb, Controls, [Oi(2, "1200", 100m, "B1")], [], []);
        Assert.Equal(2, report.Rows.Count(r => r.Kind == ControlKind.Receivable));
        Assert.Equal(2, report.Issues.Count(i => i.Code == "control_balance_mismatch"));
        Assert.Contains(report.Rows, r => r.BranchCode is null && r.GlBase == 100m && r.SubledgerBase == 0m);
        Assert.Contains(report.Rows, r => r.BranchCode == "B1" && r.GlBase == 0m && r.SubledgerBase == 100m);
    }

    [Fact]
    public void A_payable_open_item_reduces_the_credit_control_exactly_and_a_one_unit_excess_blocks()
    {
        List<TrialBalanceLine> tb = [L(2, "2100", BalanceSide.Credit, 70m, 70m), L(3, "3100", BalanceSide.Debit, 70m, 70m)];
        Assert.True(MigrationReconciliation.Reconcile("SYP", tb, Controls, [], [Oi(2, "2100", 70m)], []).Passed);
        var over = MigrationReconciliation.Reconcile("SYP", tb, Controls, [], [Oi(2, "2100", 71m)], []);
        Assert.Equal(["control_balance_mismatch"], Codes(over.Issues));
        Assert.Equal(1m, over.Rows.Single(r => r.Kind == ControlKind.Payable).BaseDifference);
    }

    [Fact]
    public void Stock_layers_must_equal_the_inventory_control_exactly_with_no_value_invented_for_an_empty_stock_file()
    {
        List<TrialBalanceLine> tb = [L(2, "1300", BalanceSide.Debit, 300m, 300m), L(3, "3100", BalanceSide.Credit, 300m, 300m)];
        Assert.True(MigrationReconciliation.Reconcile("SYP", tb, Controls, [], [], [St(2, "1300", 100m), St(3, "1300", 200m)]).Passed);
        var empty = MigrationReconciliation.Reconcile("SYP", tb, Controls, [], [], []);
        Assert.Equal(["control_balance_mismatch"], Codes(empty.Issues));
        Assert.Equal(300m, empty.Rows.Single().BaseDifference);
        var short1 = MigrationReconciliation.Reconcile("SYP", tb, Controls, [], [], [St(2, "1300", 100m), St(3, "1300", 199.99m)]);
        Assert.Equal(0.01m, short1.Rows.Single().BaseDifference);
    }

    [Fact]
    public void Reconciliation_is_deterministic_in_row_order_regardless_of_input_order()
    {
        List<TrialBalanceLine> tb = [L(2, "1200", BalanceSide.Debit, 10m, 10m, branch: "B2"), L(3, "1200", BalanceSide.Debit, 20m, 20m, branch: "B1"), L(4, "3100", BalanceSide.Credit, 30m, 30m)];
        var a = MigrationReconciliation.Reconcile("SYP", tb, Controls, [Oi(2, "1200", 10m, "B2"), Oi(3, "1200", 20m, "B1")], [], []);
        var b = MigrationReconciliation.Reconcile("SYP", [.. tb.AsEnumerable().Reverse()], Controls, [Oi(3, "1200", 20m, "B1"), Oi(2, "1200", 10m, "B2")], [], []);
        Assert.Equal(a.Rows.Select(r => (r.AccountCode, r.BranchCode)), b.Rows.Select(r => (r.AccountCode, r.BranchCode)));
        Assert.Equal(["B1", "B2"], a.Rows.Select(r => r.BranchCode));
        Assert.True(a.Passed && b.Passed);
    }
}
