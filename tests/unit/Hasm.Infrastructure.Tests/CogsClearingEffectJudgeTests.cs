using Hasm.Infrastructure.CommercialAccounting;
using Hasm.Infrastructure.CompanyConfiguration;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// Phase 3.13 S4d3-3: the PURE remaining judgments (effect-time re-check of C, K and the issue, the K-class and pairing rules from both sides, the shape-2 invoice link guard). No database, no wiring, nothing activated.
/// Expected values are written by hand from the design (docs/PHASE-3.13-S4D3-COGS-CLEARING-DESIGN.md C4, OQ-2) and the plan, never derived from the code.
/// </summary>
public class CogsClearingEffectJudgeTests
{
    private static readonly Guid K = Guid.Parse("00000000-0000-0000-0000-00000000000a");
    private static readonly Guid C = Guid.Parse("00000000-0000-0000-0000-0000000000c1");
    private static readonly Guid KC = Guid.Parse("00000000-0000-0000-0000-0000000000e1");
    private static readonly Guid H = KC;
    private static readonly DateOnly D1 = new(2026, 1, 10);
    private static readonly DateOnly D2 = new(2026, 2, 10);

    private static ClearingAccountFacts Cf(Guid id, AccountType t = AccountType.Expense, bool group = false, bool active = true, AccountCurrencyPolicy p = AccountCurrencyPolicy.Base, string? cur = null) => new(id, t, group, active, p, cur);
    private static EffectIssuedLine Line(bool reclass = true, Guid? holder = null, bool bad = false, DateOnly? date = null) => new(reclass, holder ?? H, bad, date ?? D1);

    private static EffectClearingInput Ok(Action<Builder>? tweak = null)
    {
        var b = new Builder();
        tweak?.Invoke(b);
        return new EffectClearingInput(b.K, b.KFacts, b.C, b.CFacts, "USD", b.Date, b.Lines);
    }

    public sealed class Builder
    {
        public Guid? K = CogsClearingEffectJudgeTests.K;
        public ClearingAccountFacts? KFacts = Cf(CogsClearingEffectJudgeTests.K, AccountType.Asset);
        public Guid? C = CogsClearingEffectJudgeTests.C;
        public ClearingAccountFacts? CFacts = Cf(CogsClearingEffectJudgeTests.C);
        public DateOnly Date = D2;
        public List<EffectIssuedLine> Lines = [Line()];
    }

    [Fact]
    public void Effect_time_valid_state_is_clean_and_non_reclass_lines_judge_nothing()
    {
        Assert.Null(CogsClearingEffectJudge.JudgeEffectTime(Ok()));
        // a legacy issue_on_company_k line has no obligation: C gone, K unknown, inactive accounts, cancelled journal, earlier date: nothing is judged
        var legacy = new EffectClearingInput(null, null, null, null, "USD", D1, [new EffectIssuedLine(false, K, true, D2)]);
        Assert.Null(CogsClearingEffectJudge.JudgeEffectTime(legacy));
        Assert.Null(CogsClearingEffectJudge.JudgeEffectTime(Ok(b => b.Lines = [])));
    }

    private static object[] Row(string n, Action<Builder> t, string e) => [n, t, e];

    public static IEnumerable<object[]> RefusalTable()
    {
        yield return Row("K unknown", (b => { b.K = null; b.KFacts = null; }), "cogs_issue_counter_unknown");
        yield return Row("no effective C", b => { b.C = null; b.CFacts = null; }, "cogs_account_changed");
        yield return Row("C equals K", b => { b.C = K; b.CFacts = Cf(K); }, "cogs_account_changed");
        yield return Row("C equals recorded holder", b => b.Lines = [Line(holder: C)], "cogs_account_changed");
        yield return Row("C not found", b => b.CFacts = null, "cogs_account_changed");
        yield return Row("C facts of another account", b => b.CFacts = Cf(KC), "cogs_account_changed");
        yield return Row("C deactivated", b => b.CFacts = Cf(C, active: false), "cogs_account_changed");
        yield return Row("C became a group", b => b.CFacts = Cf(C, group: true), "cogs_account_changed");
        yield return Row("C no longer expense", b => b.CFacts = Cf(C, AccountType.Asset), "cogs_account_changed");
        yield return Row("C in a foreign currency", b => b.CFacts = Cf(C, p: AccountCurrencyPolicy.Specific, cur: "EUR"), "cogs_account_changed");
        yield return Row("K not found", b => b.KFacts = null, "cogs_account_changed");
        yield return Row("K deactivated", b => b.KFacts = Cf(K, AccountType.Asset, active: false), "cogs_account_changed");
        yield return Row("K became a group", b => b.KFacts = Cf(K, AccountType.Asset, group: true), "cogs_account_changed");
        yield return Row("issue journal cancelled or reversed", b => b.Lines = [Line(), Line(bad: true)], "cogs_issue_source_unreadable");
        yield return Row("revenue before issue", b => b.Lines = [Line(), Line(date: D2.AddDays(1))], "cogs_revenue_before_issue");
    }

    [Theory]
    [MemberData(nameof(RefusalTable))]
    public void Effect_time_refusal_table(string name, Action<Builder> tweak, string expected)
        => Assert.True(expected == CogsClearingEffectJudge.JudgeEffectTime(Ok(tweak)), name);

    [Fact]
    public void Effect_time_accepts_boundary_cases_and_specific_base_currency_and_class_variants_of_K()
    {
        Assert.Null(CogsClearingEffectJudge.JudgeEffectTime(Ok(b => b.Lines = [Line(date: D2)])));                                   // same day is not before
        Assert.Null(CogsClearingEffectJudge.JudgeEffectTime(Ok(b => b.CFacts = Cf(C, p: AccountCurrencyPolicy.Specific, cur: "USD"))));
        Assert.Null(CogsClearingEffectJudge.JudgeEffectTime(Ok(b => b.CFacts = Cf(C, p: AccountCurrencyPolicy.Any))));
        Assert.Null(CogsClearingEffectJudge.JudgeEffectTime(Ok(b => b.KFacts = Cf(K, AccountType.Expense))));                        // no class rule on K (OQ-2)
        Assert.Null(CogsClearingEffectJudge.JudgeEffectTime(Ok(b => b.Lines = [Line(), Line(reclass: false, holder: K, bad: true, date: D2.AddDays(5))]))); // a non-reclass line never refuses
    }

    [Fact]
    public void Effect_time_order_is_fixed_first_refusal_wins()
    {
        // everything wrong at once: K unknown comes first
        Assert.Equal("cogs_issue_counter_unknown", CogsClearingEffectJudge.JudgeEffectTime(Ok(b => { b.K = null; b.C = null; b.Lines = [Line(bad: true, date: D2.AddDays(1))]; })));
        // obligation before chart facts before journal before date
        Assert.Equal("cogs_account_changed", CogsClearingEffectJudge.JudgeEffectTime(Ok(b => { b.C = K; b.CFacts = Cf(K, active: false); b.Lines = [Line(bad: true, date: D2.AddDays(1))]; })));
        Assert.Equal("cogs_account_changed", CogsClearingEffectJudge.JudgeEffectTime(Ok(b => { b.CFacts = Cf(C, active: false); b.Lines = [Line(bad: true, date: D2.AddDays(1))]; })));
        Assert.Equal("cogs_issue_source_unreadable", CogsClearingEffectJudge.JudgeEffectTime(Ok(b => b.Lines = [Line(bad: true, date: D2.AddDays(1))])));
    }

    [Fact]
    public void Effect_time_is_deterministic_and_rejects_malformed_input()
    {
        Assert.Equal(CogsClearingEffectJudge.JudgeEffectTime(Ok(b => b.CFacts = null)), CogsClearingEffectJudge.JudgeEffectTime(Ok(b => b.CFacts = null)));
        Assert.Throws<ArgumentNullException>(() => CogsClearingEffectJudge.JudgeEffectTime(null!));
        Assert.Throws<ArgumentException>(() => CogsClearingEffectJudge.JudgeEffectTime(Ok(b => b.C = Guid.Empty)));
        Assert.Throws<ArgumentException>(() => CogsClearingEffectJudge.JudgeEffectTime(Ok(b => b.K = Guid.Empty)));
    }

    // ---- configuration from both sides ----
    private static ClearingAccountInput Acc(Guid? kc, ClearingAccountFacts? facts, params Guid[] cogs) => new(kc, facts, "USD", K, [], [], cogs);
    private static ClearingAccountFacts Good => Cf(KC, AccountType.Asset);

    [Fact]
    public void Configuration_applies_only_where_clearing_is_enabled_on_that_side()
    {
        var bad = Acc(KC, null, C);     // KC not found
        // commercial side: applies when some C differs from K, regardless of KC; judged with the KC facts
        var r = CogsClearingEffectJudge.JudgeConfiguration(new(ClearingJudgeSide.CommercialVersion, bad, C, C));
        Assert.True(r.Applies); Assert.Equal([ClearingAccountViolation.NotFound], r.Violations); Assert.Null(r.PairingRefusal);
        // commercial side, every C equals K or none: not enabled, nothing judged even though KC is broken
        Assert.False(CogsClearingEffectJudge.JudgeConfiguration(new(ClearingJudgeSide.CommercialVersion, Acc(KC, null, K), K, K)).Applies);
        Assert.False(CogsClearingEffectJudge.JudgeConfiguration(new(ClearingJudgeSide.CommercialVersion, Acc(KC, null), null, null)).Applies);
        // inventory side: applies when KC set (judged even with no differing C), not when KC unset
        Assert.True(CogsClearingEffectJudge.JudgeConfiguration(new(ClearingJudgeSide.InventoryVersion, Acc(KC, null), null, null)).Applies);
        Assert.False(CogsClearingEffectJudge.JudgeConfiguration(new(ClearingJudgeSide.InventoryVersion, Acc(null, null, C), C, C)).Applies);
        // effect side: only with a reclass-required line
        Assert.False(CogsClearingEffectJudge.JudgeConfiguration(new(ClearingJudgeSide.Effect, bad, C, C)).Applies);
        Assert.True(CogsClearingEffectJudge.JudgeConfiguration(new(ClearingJudgeSide.Effect, bad, C, C, HasReclassRequiredLine: true)).Applies);
    }

    [Fact]
    public void Configuration_uses_the_same_k_class_and_pairing_rules_on_every_side()
    {
        foreach (var side in new[] { ClearingJudgeSide.CommercialVersion, ClearingJudgeSide.InventoryVersion, ClearingJudgeSide.Effect })
        {
            var ok = CogsClearingEffectJudge.JudgeConfiguration(new(side, Acc(KC, Good, C), C, C, true));
            Assert.True(ok.Applies); Assert.True(ok.IsValid);
            var asset = CogsClearingEffectJudge.JudgeConfiguration(new(side, Acc(KC, Cf(KC, AccountType.Expense), C), C, C, true));
            Assert.Equal([ClearingAccountViolation.NotAsset], asset.Violations);
            var eqC = CogsClearingEffectJudge.JudgeConfiguration(new(side, Acc(C, Cf(C, AccountType.Asset), C), C, C, true));
            Assert.Equal([ClearingAccountViolation.EqualsCogsAccount], eqC.Violations);
            var pair = CogsClearingEffectJudge.JudgeConfiguration(new(side, Acc(KC, Good, C), C, K, true));
            Assert.Empty(pair.Violations); Assert.Equal("cogs_pairing_inconsistent", pair.PairingRefusal); Assert.False(pair.IsValid);
            var both = CogsClearingEffectJudge.JudgeConfiguration(new(side, Acc(KC, null, C), null, C, true));
            Assert.Equal("cogs_pairing_inconsistent", both.PairingRefusal); Assert.Equal([ClearingAccountViolation.NotFound], both.Violations);
        }
        Assert.Throws<ArgumentOutOfRangeException>(() => CogsClearingEffectJudge.JudgeConfiguration(new((ClearingJudgeSide)9, Acc(KC, Good, C), C, C)));
        Assert.Throws<ArgumentNullException>(() => CogsClearingEffectJudge.JudgeConfiguration(null!));
    }

    // ---- shape-2 invoice link guard ----
    [Theory]
    [InlineData(ClearingShape.Shape1, true, 4, 4, 1, null)]                                   // shape 1 is never refused by it, even with nothing left
    [InlineData(ClearingShape.Shape1, true, 4, 0, 4, null)]
    [InlineData(ClearingShape.Shape2, true, 4, 0, 4, null)]                                   // the whole executed quantity is unrecognised
    [InlineData(ClearingShape.Shape2, true, 4, 3, 1, null)]                                   // exactly the remainder
    [InlineData(ClearingShape.Shape2, true, 4, 3, 2, "cogs_invoice_exceeds_unrecognised")]
    [InlineData(ClearingShape.Shape2, true, 4, 4, 1, "cogs_invoice_exceeds_unrecognised")]    // return everything, then invoice the same quantity (K consumed by the returns)
    [InlineData(ClearingShape.Shape2, false, 4, 4, 1, "cogs_invoice_exceeds_unrecognised")]
    [InlineData(ClearingShape.Unresolved, true, 4, 0, 1, "cogs_revenue_timing_unproven")]
    [InlineData(ClearingShape.Unresolved, false, 4, 0, 1, null)]
    public void Shape2_invoice_link_guard_table(ClearingShape shape, bool declared, double exec, double consumed, double link, string? expected)
        => Assert.Equal(expected, CogsClearingEffectJudge.JudgeInvoiceLinkGuard(shape, declared, (decimal)exec, (decimal)consumed, (decimal)link));

    [Fact]
    public void Guard_rejects_malformed_quantities_and_agrees_with_the_planner()
    {
        Assert.Throws<ArgumentException>(() => CogsClearingEffectJudge.JudgeInvoiceLinkGuard(ClearingShape.Shape2, true, 0m, 0m, 1m));
        Assert.Throws<ArgumentException>(() => CogsClearingEffectJudge.JudgeInvoiceLinkGuard(ClearingShape.Shape2, true, 4m, 5m, 1m));
        Assert.Throws<ArgumentException>(() => CogsClearingEffectJudge.JudgeInvoiceLinkGuard(ClearingShape.Shape2, true, 4m, 0m, 0m));
        Assert.Throws<ArgumentOutOfRangeException>(() => CogsClearingEffectJudge.JudgeInvoiceLinkGuard((ClearingShape)7, true, 4m, 0m, 1m));
        // same code and same boundary as the planner's own arithmetic
        foreach (var (consumed, qty) in new[] { (0m, 4m), (3m, 1m), (3m, 2m), (4m, 1m) })
        {
            var line = new CogsDeliveryLineState("L", 100m, 4m, consumed, consumed * 25m, 0m, H, true);
            var plan = CogsClearingPlanner.PlanReclass([new CogsLinkInput("k", line, qty, C)], 2);
            var guard = CogsClearingEffectJudge.JudgeInvoiceLinkGuard(ClearingShape.Shape2, true, 4m, consumed, qty);
            Assert.Equal(plan.Refusal, guard);
        }
    }

    [Fact]
    public void New_code_is_defined_once_and_nothing_calls_the_judge_in_production_code()
    {
        Assert.Equal("cogs_revenue_before_issue", CogsEffectJudgeRefusals.RevenueBeforeIssue);
        var root = AppContext.BaseDirectory;
        var dir = new DirectoryInfo(root);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "backend"))) dir = dir.Parent;
        Assert.NotNull(dir);
        var src = Path.Combine(dir!.FullName, "src", "backend");
        var hits = Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories).Where(f => !f.EndsWith("CogsClearingEffectJudge.cs", StringComparison.Ordinal) && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .Where(f => File.ReadAllText(f).Contains("CogsClearingEffectJudge", StringComparison.Ordinal)).ToList();
        Assert.Empty(hits);
        var codeDefs = Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories).Where(f => File.ReadAllText(f).Contains("\"cogs_revenue_before_issue\"", StringComparison.Ordinal)).ToList();
        Assert.Single(codeDefs);
    }
}
