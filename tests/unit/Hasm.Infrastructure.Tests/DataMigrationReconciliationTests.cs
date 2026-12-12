using Hasm.Infrastructure.DataMigration;

namespace Hasm.Infrastructure.Tests;

/// <summary>Phase 3.27 slice M1: context validation, trial-balance totals, control-balance equality, FC residual, plan hash and evidence digest (pure; synthetic data only).</summary>
public sealed class DataMigrationReconciliationTests
{
    private static readonly DateOnly Cutover = new(2027, 1, 1);
    private static readonly Dictionary<string, int> Minor = new() { ["SYP"] = 2, ["USD"] = 2, ["JOD"] = 3 };
    private static MigrationContext Ctx(bool multi = true) => new("SYP", Minor, Cutover, multi);
    private static readonly Dictionary<string, ControlKind> Controls = new() { ["1200"] = ControlKind.Receivable, ["2100"] = ControlKind.Payable, ["1300"] = ControlKind.Inventory };

    private static TrialBalanceLine L(int row, string acc, BalanceSide side, decimal fc, decimal @base, string cur = "SYP", string? branch = null) =>
        new(row, "TB-" + row, acc, branch, cur, side, fc, @base);
    private static OpenItemLine Oi(int row, string acc, decimal fc, decimal @base, string cur = "SYP", DateOnly? doc = null, DateOnly? due = null, string? branch = null) =>
        new(row, "OI-" + row, "P" + row, acc, branch, doc ?? new DateOnly(2026, 12, 1), due, null, cur, fc, @base);
    private static StockLayerLine St(int row, string acc, decimal value, DateOnly? date = null) =>
        new(row, "L-" + row, "IT" + row, "W1", "PCS", acc, null, date ?? new DateOnly(2026, 11, 1), 1m, value);
    private static string[] Codes(IEnumerable<MigrationIssue> i) => [.. i.Select(x => x.Code)];

    // A balanced synthetic opening: AR 48,250.00 (incl. 100 USD carried at 9,000.00), AP 3,000.00, inventory 120,400.00, cash and equity.
    private static List<TrialBalanceLine> Tb() =>
    [
        L(2, "1200", BalanceSide.Debit, 39250m, 39250m),
        L(3, "1200", BalanceSide.Debit, 100m, 9000m, "USD"),
        L(4, "1300", BalanceSide.Debit, 120400m, 120400m),
        L(5, "1100", BalanceSide.Debit, 5000m, 5000m),
        L(6, "2100", BalanceSide.Credit, 3000m, 3000m),
        L(7, "3100", BalanceSide.Credit, 170650m, 170650m),
    ];
    private static List<OpenItemLine> Ar() => [Oi(2, "1200", 39000m, 39000m), Oi(3, "1200", 250m, 250m), Oi(4, "1200", 100m, 9000m, "USD")];
    private static List<OpenItemLine> Ap() => [Oi(2, "2100", 3000m, 3000m)];
    private static List<StockLayerLine> Stock() => [St(2, "1300", 120000m), St(3, "1300", 400m)];

    [Fact]
    public void Balanced_opening_reconciles_exactly()
    {
        var report = MigrationReconciliation.Reconcile("SYP", Tb(), Controls, Ar(), Ap(), Stock());
        Assert.True(report.Passed, string.Join(",", Codes(report.Issues)));
        Assert.True(report.Totals.Balanced);
        Assert.Equal(173650m, report.Totals.BaseDebit);
        Assert.Equal(173650m, report.Totals.BaseCredit);
        Assert.Equal(4, report.Rows.Count);
        Assert.All(report.Rows, r => Assert.True(r.Reconciled));
        var usd = report.Totals.ByCurrency.Single(c => c.Currency == "USD");
        Assert.Equal((100m, 0m, 9000m, 0m), (usd.FcDebit, usd.FcCredit, usd.BaseDebit, usd.BaseCredit));
        var ap = report.Rows.Single(r => r.Kind == ControlKind.Payable);
        Assert.Equal((-3000m, -3000m), (ap.GlBase, ap.SubledgerBase));
    }

    [Fact]
    public void Unbalanced_trial_balance_is_refused_with_the_exact_difference_and_never_plugged()
    {
        var tb = Tb(); tb[^1] = tb[^1] with { AmountFc = 170649.99m, AmountBase = 170649.99m };
        var report = MigrationReconciliation.Reconcile("SYP", tb, Controls, Ar(), Ap(), Stock());
        var issue = Assert.Single(report.Issues);
        Assert.Equal("trial_balance_not_balanced", issue.Code);
        Assert.Equal("0.01", issue.Detail);
    }

    [Theory]
    [InlineData(0.01)]
    [InlineData(-0.01)]
    public void One_minor_unit_of_subledger_difference_blocks(double delta)
    {
        var ar = Ar(); ar[0] = ar[0] with { AmountFc = 39000m + (decimal)delta, AmountBase = 39000m + (decimal)delta };
        var report = MigrationReconciliation.Reconcile("SYP", Tb(), Controls, ar, Ap(), Stock());
        Assert.Equal(["control_balance_mismatch"], Codes(report.Issues));
        var row = report.Rows.Single(r => !r.Reconciled);
        Assert.Equal(-(decimal)delta, row.BaseDifference);
    }

    [Fact]
    public void Fc_and_base_are_reconciled_separately()
    {
        // same base value, different FC: still a mismatch (FC preserved, no revaluation)
        var ar = Ar(); ar[2] = ar[2] with { AmountFc = 101m };
        Assert.Equal(["control_balance_mismatch"], Codes(MigrationReconciliation.Reconcile("SYP", Tb(), Controls, ar, Ap(), Stock()).Issues));
    }

    [Fact]
    public void Duplicating_the_control_amount_through_a_subledger_is_detected()
    {
        // the AR control amount comes ONLY from the trial balance; loading the open items twice doubles the subledger and blocks
        var report = MigrationReconciliation.Reconcile("SYP", Tb(), Controls, [.. Ar(), .. Ar()], Ap(), Stock());
        Assert.Contains("control_balance_mismatch", Codes(report.Issues));
    }

    [Fact]
    public void Control_account_without_subledger_and_subledger_on_wrong_account_are_refused()
    {
        Assert.Contains("control_balance_mismatch", Codes(MigrationReconciliation.Reconcile("SYP", Tb(), Controls, Ar(), [], Stock()).Issues));
        Assert.Contains("subledger_account_not_control", Codes(MigrationReconciliation.Reconcile("SYP", Tb(), Controls, [.. Ar(), Oi(9, "1100", 1, 1)], Ap(), Stock()).Issues));
        Assert.Contains("control_kind_mismatch", Codes(MigrationReconciliation.Reconcile("SYP", Tb(), Controls, Ar(), [.. Ap(), Oi(9, "1200", 1, 1)], Stock()).Issues));
        Assert.Contains("control_kind_mismatch", Codes(MigrationReconciliation.Reconcile("SYP", Tb(), Controls, Ar(), Ap(), [.. Stock(), St(9, "2100", 1)]).Issues));
    }

    [Fact]
    public void Branches_are_reconciled_per_branch()
    {
        var tb = Tb(); tb[0] = tb[0] with { BranchCode = "B1" };
        var report = MigrationReconciliation.Reconcile("SYP", tb, Controls, Ar(), Ap(), Stock());
        Assert.Equal(2, Codes(report.Issues).Count(c => c == "control_balance_mismatch"));      // B1 has GL without subledger, no-branch has subledger without GL
        var ar = Ar(); ar[0] = ar[0] with { BranchCode = "B1" }; ar[1] = ar[1] with { BranchCode = "B1" };
        Assert.True(MigrationReconciliation.Reconcile("SYP", tb, Controls, ar, Ap(), Stock()).Passed);
    }

    [Fact]
    public void Inventory_control_in_foreign_currency_is_refused()
    {
        var tb = Tb(); tb.Add(L(8, "1300", BalanceSide.Debit, 1m, 90m, "USD")); tb.Add(L(9, "3100", BalanceSide.Credit, 90m, 90m));
        Assert.Contains("inventory_control_foreign_currency", Codes(MigrationReconciliation.Reconcile("SYP", tb, Controls, Ar(), Ap(), Stock()).Issues));
    }

    [Theory]
    [InlineData(0, 5)]      // FC nets to zero, base does not: unexplained residual
    [InlineData(5, 0)]      // base nets to zero, FC does not
    public void Fc_residual_is_never_tolerated(int fcNet, int baseNet)
    {
        // Defence in depth (review L-2): the reader and validator already refuse such input (an FC-0 line is amount_not_positive, a second line per key duplicate_balance_key);
        // the calculator is fed directly here to prove the check itself.
        List<TrialBalanceLine> tb =
        [
            L(2, "1150", BalanceSide.Debit, 100m + fcNet, 9000m + baseNet, "USD"),
            L(3, "1150", BalanceSide.Credit, 100m, 9000m, "USD"),
            L(4, "3100", BalanceSide.Credit, baseNet, baseNet),
        ];
        if (baseNet == 0) tb.RemoveAt(2);
        var report = MigrationReconciliation.Reconcile("SYP", tb, Controls, [], [], []);
        Assert.Contains("fc_residual_unexplained", Codes(report.Issues));
    }

    [Fact]
    public void Validation_refuses_rounding_conversion_and_entitlement_gaps()
    {
        List<TrialBalanceLine> tb =
        [
            L(2, "1100", BalanceSide.Debit, 1.005m, 1.005m),                 // SYP has 2 minor units: never rounded
            L(3, "1101", BalanceSide.Debit, 10m, 10.01m),                     // base currency line with different FC and base
            L(4, "1100", BalanceSide.Debit, 1m, 1m, "EUR"),                   // not enabled
            L(5, "1150", BalanceSide.Debit, 1m, 1m, "JOD"),
            L(6, "1150", BalanceSide.Debit, 2m, 2m, "JOD"),                   // duplicate (account, branch, currency)
        ];
        Assert.Equal(["amount_precision_exceeds_currency", "amount_precision_exceeds_currency", "base_currency_amount_mismatch", "currency_not_enabled", "duplicate_balance_key"],
            Codes(MigrationValidator.ValidateTrialBalance(tb, Ctx())));
        Assert.Equal(["multi_currency_not_entitled"], Codes(MigrationValidator.ValidateTrialBalance([L(2, "1150", BalanceSide.Debit, 1m, 90m, "USD")], Ctx(multi: false))));
        Assert.Empty(MigrationValidator.ValidateTrialBalance([L(2, "1150", BalanceSide.Debit, 1.250m, 1.5m, "JOD")], Ctx()));
    }

    [Fact]
    public void Open_items_and_layers_must_lie_before_the_cutover()
    {
        var issues = MigrationValidator.ValidateOpenItems(
            [Oi(2, "1200", 1, 1, doc: Cutover), Oi(3, "1200", 1, 1, doc: new DateOnly(2026, 12, 31), due: new DateOnly(2026, 12, 30)), Oi(4, "1200", 1, 1, doc: new DateOnly(2026, 12, 31))], Ctx());
        Assert.Equal(["document_on_or_after_cutover", "due_before_document"], Codes(issues));
        Assert.Equal(["layer_on_or_after_cutover"], Codes(MigrationValidator.ValidateStock([St(2, "1300", 1, Cutover), St(3, "1300", 1, Cutover.AddDays(-1))], Ctx())));
        Assert.Equal(["amount_precision_exceeds_currency"], Codes(MigrationValidator.ValidateStock([St(2, "1300", 1.001m)], Ctx())));
    }

    [Fact]
    public void Scale_ignores_trailing_zeros()
    {
        Assert.Equal(1, MigrationValidator.Scale(1.50m));
        Assert.Equal(0, MigrationValidator.Scale(100.000m));
        Assert.Equal(6, MigrationValidator.Scale(0.000001m));
    }

    [Fact]
    public void Plan_hash_is_deterministic_and_binds_every_input()
    {
        var a = new MigrationEvidence.FileRef(MigrationTemplates.OpeningTrialBalanceV1, new string('a', 64));
        var b = new MigrationEvidence.FileRef(MigrationTemplates.OpeningReceivablesV1, new string('b', 64));
        var h = MigrationEvidence.PlanHash([a, b], Cutover, "Asia/Damascus");
        Assert.Equal(h, MigrationEvidence.PlanHash([b, a], Cutover, "Asia/Damascus"));
        Assert.NotEqual(h, MigrationEvidence.PlanHash([a, b], Cutover.AddMonths(1), "Asia/Damascus"));
        Assert.NotEqual(h, MigrationEvidence.PlanHash([a, b], Cutover, "Europe/Vienna"));
        Assert.NotEqual(h, MigrationEvidence.PlanHash([a, b with { FileSha256 = new string('c', 64) }], Cutover, "Asia/Damascus"));
        Assert.NotEqual(h, MigrationEvidence.PlanHash([a], Cutover, "Asia/Damascus"));
        Assert.Matches("^[0-9a-f]{64}$", h);
    }

    private static string Fp => MigrationEvidence.ContextFingerprint(Ctx(), Controls);

    [Fact]
    public void Evidence_digest_binds_the_company_context()
    {
        var report = MigrationReconciliation.Reconcile("SYP", Tb(), Controls, Ar(), Ap(), Stock());
        var d = MigrationEvidence.EvidenceDigest("p", Fp, report);
        string With(MigrationContext ctx, IReadOnlyDictionary<string, ControlKind>? controls = null) => MigrationEvidence.EvidenceDigest("p", MigrationEvidence.ContextFingerprint(ctx, controls ?? Controls), report);
        Assert.Equal(d, With(new MigrationContext("SYP", new Dictionary<string, int> { ["JOD"] = 3, ["USD"] = 2, ["SYP"] = 2 }, Cutover, true)));     // insertion order is irrelevant
        Assert.NotEqual(d, With(Ctx() with { BaseCurrency = "USD" }));
        Assert.NotEqual(d, With(Ctx() with { MultiCurrencyEntitled = false }));
        Assert.NotEqual(d, With(Ctx() with { Cutover = Cutover.AddMonths(1) }));
        Assert.NotEqual(d, With(Ctx() with { CurrencyMinorUnits = new Dictionary<string, int>(Minor) { ["USD"] = 3 } }));
        Assert.NotEqual(d, With(Ctx() with { CurrencyMinorUnits = new Dictionary<string, int>(Minor) { ["EUR"] = 2 } }));
        Assert.NotEqual(d, With(Ctx(), new Dictionary<string, ControlKind>(Controls) { ["1200"] = ControlKind.Payable }));
        Assert.NotEqual(d, With(Ctx(), new Dictionary<string, ControlKind>(Controls) { ["1210"] = ControlKind.Receivable }));
    }

    [Fact]
    public void A_difference_of_one_minor_unit_of_a_three_decimal_currency_blocks()
    {
        // review L-1: a difference below 0.01 must still block (tolerance is exactly zero)
        List<TrialBalanceLine> tb = [new(2, "TB-2", "1200", null, "JOD", BalanceSide.Debit, 10.001m, 10.001m), new(3, "TB-3", "3100", null, "JOD", BalanceSide.Credit, 10.001m, 10.001m)];
        var report = MigrationReconciliation.Reconcile("JOD", tb, Controls, [Oi(2, "1200", 10m, 10m, "JOD")], [], []);
        Assert.Equal(["control_balance_mismatch"], Codes(report.Issues));
        Assert.Equal(0.001m, report.Rows.Single().BaseDifference);
        Assert.True(MigrationReconciliation.Reconcile("JOD", tb, Controls, [Oi(2, "1200", 10.001m, 10.001m, "JOD")], [], []).Passed);
        // and in the trial balance itself
        List<TrialBalanceLine> off = [tb[0], tb[1] with { AmountFc = 10m, AmountBase = 10m }];
        Assert.Equal("0.001", MigrationReconciliation.Reconcile("JOD", off, new Dictionary<string, ControlKind>(), [], [], []).Issues.Single().Detail);
    }

    [Fact]
    public void Evidence_digest_is_deterministic_and_changes_with_any_amount()
    {
        var report = MigrationReconciliation.Reconcile("SYP", Tb(), Controls, Ar(), Ap(), Stock());
        var again = MigrationReconciliation.Reconcile("SYP", [.. Enumerable.Reverse(Tb())], Controls, [.. Enumerable.Reverse(Ar())], Ap(), Stock());
        var d = MigrationEvidence.EvidenceDigest("p", Fp, report);
        Assert.Equal(d, MigrationEvidence.EvidenceDigest("p", Fp, again));
        Assert.NotEqual(d, MigrationEvidence.EvidenceDigest("q", Fp, report));
        var ar = Ar(); ar[0] = ar[0] with { AmountFc = 38999.99m, AmountBase = 38999.99m };
        Assert.NotEqual(d, MigrationEvidence.EvidenceDigest("p", Fp, MigrationReconciliation.Reconcile("SYP", Tb(), Controls, ar, Ap(), Stock())));
        // culture never changes the digest
        var saved = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("ar-SY");
            Assert.Equal(d, MigrationEvidence.EvidenceDigest("p", Fp, MigrationReconciliation.Reconcile("SYP", Tb(), Controls, Ar(), Ap(), Stock())));
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = saved; }
    }
}
