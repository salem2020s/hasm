using System.Reflection;
using Hasm.Infrastructure.CommercialAccounting;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// Phase 3.13 O2-1: the PURE shape-2 hold-or-run classifier (docs/PHASE-3.13-SHAPE2-O2-DESIGN.md 3.2, 3.3; tests O2-T1, O2-T2, O2-T3). No database, no wiring.
/// Expected values are written by hand from the design table, never derived from the classifier.
/// </summary>
public class Shape2CogsHoldClassifierTests
{
    private static Shape2Decision Run(Shape2Mode mode, string[]? pending = null, Shape2RefusalHit[]? refusals = null, bool noReclass = false)
        => Shape2CogsHoldClassifier.Classify(new Shape2Facts(mode, refusals ?? [], pending ?? [], noReclass));

    private const string Zero = "accounting_zero_value_event";
    private const string Evidence = "accounting_control_evidence_missing";
    private const string CrossPeriod = "accounting_control_date_cross_period";
    private const string Split = "accounting_control_date_split";
    private const string Conditional = "accounting_contract_asset_unsupported";
    private const string Tax = "accounting_tax_not_supported";
    private const string Rounding = "accounting_snapshot_not_representable";

    [Fact]
    public void EmptyFailingSetPostsThePairAtControlDate()
    {
        var d = Run(Shape2Mode.Approval);
        Assert.Equal(Shape2OutcomeKind.Proceed, d.Kind);
        Assert.Equal(Shape2RevenueAction.PostAtControlDate, d.Revenue);
        Assert.Equal(Shape2ReclassAction.RunAtControlDate, d.Reclass);
        Assert.False(d.ZeroValueRevenue);
        Assert.Null(d.Code);
    }

    [Fact]
    public void ZeroValueAloneRunsTheReclassWithoutRevenue()   // O2-T3 (mutation O2-M2: treat zero value as an ordinary Pending)
    {
        foreach (var mode in new[] { Shape2Mode.Approval, Shape2Mode.Recovery })
        {
            var d = Run(mode, [Zero]);
            Assert.Equal(Shape2OutcomeKind.Proceed, d.Kind);
            Assert.Equal(Shape2RevenueAction.None, d.Revenue);
            Assert.Equal(Shape2ReclassAction.RunAtControlDate, d.Reclass);
            Assert.True(d.ZeroValueRevenue);
        }
        Assert.Equal(Shape2OutcomeKind.Proceed, Run(Shape2Mode.Approval, ["accounting_zero_value_recorded"]).Kind);
    }

    [Theory]   // zero value never masks another reason, and the shown reason is never the zero amount (3.3 row 94)
    [InlineData(Evidence)]
    [InlineData(CrossPeriod)]
    [InlineData(Split)]
    [InlineData(Conditional)]
    [InlineData(Tax)]
    [InlineData(Rounding)]
    public void ZeroValueWithAnyOtherConditionHoldsAndShowsTheOtherReason(string other)
    {
        var d = Run(Shape2Mode.Recovery, [Zero, other]);
        Assert.Equal(Shape2OutcomeKind.Hold, d.Kind);
        Assert.Equal(other, d.Code);
        Assert.Equal([other], d.Failing);
        Assert.Equal(Shape2ReclassAction.None, d.Reclass);
        Assert.Equal(Shape2RevenueAction.None, d.Revenue);
    }

    [Fact]
    public void EveryKnownNonZeroPendingCodeHoldsAlone()   // O2-T1
    {
        foreach (var code in Shape2CogsHoldClassifier.KnownPendingCodes.Where(c => c is not (Zero or "accounting_zero_value_recorded" or "accounting_control_after_invoice" or "accounting_control_period_closed")))
        {
            var d = Run(Shape2Mode.Approval, [code]);
            Assert.True(d.Kind == Shape2OutcomeKind.Hold, code);
            Assert.Equal(code, d.Code);
            Assert.Equal(Shape2ReclassAction.None, d.Reclass);
            Assert.Equal(Shape2RevenueAction.None, d.Revenue);
        }
    }

    [Fact]
    public void KnownPendingTableCoversTheWholeEffectSource()   // O2-T1 exhaustiveness: a code added to the effect source and not to the table fails here (mutation: remove a code from the table)
    {
        var fromSource = new HashSet<string>(CommercialEffectReasons.Pendings) { CommercialAccountingEffectCodes.SnapshotNotRepresentable, CommercialAccountingEffectCodes.ZeroValueEvent };
        foreach (var f in typeof(CommercialRevenueRefusals).GetFields(BindingFlags.Public | BindingFlags.Static).Where(f => f.IsLiteral)) fromSource.Add((string)f.GetRawConstantValue()!);
        // the classifier repeats the planner's codes (the planner must stay unreferenced, its inertness test): pin the copies equal
        var copies = typeof(Shape2ClassificationCodes).GetFields(BindingFlags.Public | BindingFlags.Static).Where(f => f.IsLiteral).Select(f => (string)f.GetRawConstantValue()!).ToHashSet();
        foreach (var f in typeof(CommercialRevenueRefusals).GetFields(BindingFlags.Public | BindingFlags.Static).Where(f => f.IsLiteral)) Assert.True(copies.Contains((string)f.GetRawConstantValue()!) || f.Name is "ConfigurationMissing" or "TriggerUnresolved", f.Name);
        var known = Shape2CogsHoldClassifier.KnownPendingCodes;
        Assert.True(fromSource.Count >= 14);
        foreach (var c in fromSource) Assert.Contains(c, known);
    }

    [Fact]
    public void UnknownPendingCodeIsARefusalNeverASilentHoldOrRun()
    {
        foreach (var mode in new[] { Shape2Mode.Approval, Shape2Mode.Recovery })
        {
            var d = Run(mode, ["some_future_code"]);
            Assert.Equal(Shape2OutcomeKind.Refused, d.Kind);
            Assert.Equal("accounting_cogs_hold_unclassified", d.Code);
            // also when mixed with known codes and with zero value
            Assert.Equal("accounting_cogs_hold_unclassified", Run(mode, [Zero, "some_future_code"]).Code);
            Assert.Equal("accounting_cogs_hold_unclassified", Run(mode, [Evidence, "some_future_code"]).Code);
        }
    }

    [Fact]
    public void ReasonShownIsTheFirstFailingTableRowAndTheWholeSetIsKept()   // O2-T2 masking
    {
        var d = Run(Shape2Mode.Recovery, [Tax, Split, Rounding, Evidence]);
        Assert.Equal(Evidence, d.Code);   // row 10
        Assert.Equal([Evidence, Split, Rounding, Tax], d.Failing);   // rows 10, 13, 16, 17
        Assert.True(d.ShownIsDateReason);
        var nonDate = Run(Shape2Mode.Recovery, [Tax, Rounding]);
        Assert.Equal(Rounding, nonDate.Code);
        Assert.False(nonDate.ShownIsDateReason);
        // a non-date reason does not hide a date reason in the set: the date reason ranks first
        Assert.True(Run(Shape2Mode.Recovery, [Rounding, CrossPeriod]).ShownIsDateReason);
    }

    [Fact]
    public void DuplicatesAreMergedButNullEmptyAndWhitespaceCodesAreRefusedNeverDropped()   // review M-1
    {
        Assert.Equal([Tax], Run(Shape2Mode.Approval, [Tax, Tax, Tax]).Failing);
        foreach (var bad in new string?[] { null, "", "  " })
        {
            foreach (var mode in new[] { Shape2Mode.Approval, Shape2Mode.Recovery })
            {
                Assert.Equal("accounting_cogs_hold_unclassified", Run(mode, [bad!]).Code);
                Assert.Equal(Shape2OutcomeKind.Refused, Run(mode, [Tax, bad!]).Kind);
                Assert.Equal(Shape2OutcomeKind.Refused, Run(mode, [Zero, bad!]).Kind);
            }
        }
    }

    [Fact]
    public void NullListsAndUndefinedModeAreProgrammingErrors()   // review M-1, L-1
    {
        Assert.Throws<ArgumentNullException>(() => Shape2CogsHoldClassifier.Classify(new Shape2Facts(Shape2Mode.Approval, null!, [])));
        Assert.Throws<ArgumentNullException>(() => Shape2CogsHoldClassifier.Classify(new Shape2Facts(Shape2Mode.Approval, [], null!)));
        Assert.Throws<ArgumentException>(() => Shape2CogsHoldClassifier.Classify(new Shape2Facts(Shape2Mode.Approval, [null!], [])));
        Assert.Throws<ArgumentOutOfRangeException>(() => Shape2CogsHoldClassifier.Classify(new Shape2Facts((Shape2Mode)0, [], [])));
        Assert.Throws<ArgumentOutOfRangeException>(() => Shape2CogsHoldClassifier.Classify(new Shape2Facts((Shape2Mode)99, [], [Zero])));
    }

    /// <summary>Review M-2: the whole hold table pinned row by row, written by hand from design 3.2 (code, design row, date flag). Rows 17 and 18 order tax before currency; the zero-value codes are not rows of the failing set.</summary>
    public static IEnumerable<object[]> HoldTable() => new[]
    {
        ("accounting_control_after_invoice", 4, true), ("accounting_control_evidence_missing", 10, true), ("accounting_control_date_cross_period", 11, true),
        ("accounting_control_period_closed", 12, true), ("accounting_control_date_split", 13, true), ("accounting_contract_asset_unsupported", 14, false),
        ("accounting_partial_invoice_unsupported", 15, false), ("accounting_snapshot_not_representable", 16, false), ("accounting_tax_not_supported", 17, false),
        ("accounting_currency_not_supported", 18, false), ("accounting_configuration_missing", 19, false), ("accounting_configuration_invalid", 19, false),
        ("accounting_trigger_unresolved", 20, false), ("accounting_event_exceeds_document", 20, false), ("accounting_event_empty", 20, false), ("accounting_residual_negative", 20, false),
        ("accounting_carrier_role_mode_unsupported", 20, false), ("accounting_tax_carrier_unresolved", 20, false), ("accounting_delivery_revenue_disabled", 20, false),
        ("tax_scenario_unsupported", 20, false), ("tax_trigger_requires_revenue_trigger", 20, false), ("tax_multiple_codes_unsupported", 20, false),
        ("tax_compound_unsupported", 20, false), ("tax_trigger_not_confirmed", 20, false), ("tax_original_recognition_missing", 20, false),
    }.Select(t => new object[] { t.Item1, t.Item2, t.Item3 });

    [Theory]
    [MemberData(nameof(HoldTable))]
    public void HoldTableRowsAreExactlyThoseOfTheDesign(string code, int row, bool isDate)
    {
        // recovery mode so rows 4a and 12 are holds; alone the code holds and its date flag is exact
        var d = Run(Shape2Mode.Recovery, [code]);
        Assert.Equal(Shape2OutcomeKind.Hold, d.Kind);
        Assert.Equal(code, d.Code);
        Assert.Equal(isDate, d.ShownIsDateReason);
        // order: a code of a strictly later design row never shows before this one, and an earlier row always shows first
        var table = ((IEnumerable<object[]>)HoldTable()).Select(o => ((string)o[0], (int)o[1])).ToList();
        foreach (var (other, otherRow) in table.Where(t => t.Item1 != code))
        {
            var pair = Run(Shape2Mode.Recovery, [other, code]);
            if (otherRow < row) Assert.Equal(other, pair.Code);
            else if (otherRow > row) Assert.Equal(code, pair.Code);
            Assert.Equal(2, pair.Failing.Count);
        }
    }

    [Fact]
    public void HoldTableTestCoversEveryKnownCode()
    {
        var pinned = ((IEnumerable<object[]>)HoldTable()).Select(o => (string)o[0]).ToHashSet();
        var known = Shape2CogsHoldClassifier.KnownPendingCodes.Where(c => c is not (Zero or "accounting_zero_value_recorded")).ToHashSet();
        Assert.Equal(known.OrderBy(x => x), pinned.OrderBy(x => x));
    }

    [Fact]
    public void ClassifierIsPureAndNothingCallsItYet()   // review L-4
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "backend"))) dir = dir.Parent;
        Assert.NotNull(dir);
        var back = Path.Combine(dir!.FullName, "src", "backend");
        var sep = Path.DirectorySeparatorChar;
        var files = Directory.GetFiles(back, "*.cs", SearchOption.AllDirectories).Where(f => !f.Contains($"{sep}obj{sep}") && !f.Contains($"{sep}bin{sep}")).ToList();
        var own = files.Single(f => f.EndsWith("Shape2CogsHoldClassifier.cs", StringComparison.Ordinal));
        var mine = File.ReadAllText(own);
        foreach (var banned in new[] { "Npgsql", "DateTime", "DateOnly.FromDateTime", "Guid.NewGuid", "Random", "HttpClient", "File.", "Environment.", "Task", "await ", "SELECT ", "INSERT " })
            Assert.DoesNotContain(banned, mine, StringComparison.Ordinal);
        foreach (var f in files.Where(f => f != own))
            Assert.DoesNotContain("Shape2CogsHoldClassifier", File.ReadAllText(f), StringComparison.Ordinal);
    }

    [Fact]
    public void AnyRefusalWinsOverEverythingAndTheLowestRowIsShown()
    {
        var d = Run(Shape2Mode.Approval, [Evidence, Zero],
        [
            new(Shape2RefusalRow.AmountOutOfRange), new(Shape2RefusalRow.InvoiceExceedsUnrecognised), new(Shape2RefusalRow.AttestorConflict),
        ]);
        Assert.Equal(Shape2OutcomeKind.Refused, d.Kind);
        Assert.Equal("cogs_invoice_exceeds_unrecognised", d.Code);
        Assert.Equal("accounting_amount_out_of_range", Run(Shape2Mode.Approval, [], [new(Shape2RefusalRow.AmountOutOfRange), new(Shape2RefusalRow.LinkIssueUnresolved)]).Code);
        Assert.Equal(Shape2ReclassAction.None, d.Reclass);
        Assert.Equal(Shape2RevenueAction.None, d.Revenue);
    }

    [Fact]
    public void FixedAndCarriedRefusalCodes()
    {
        Assert.Equal("cogs_revenue_before_issue", Run(Shape2Mode.Approval, [], [new(Shape2RefusalRow.RevenueBeforeIssue)]).Code);
        Assert.Equal("accounting_right_classification_required", Run(Shape2Mode.Approval, [], [new(Shape2RefusalRow.RightClassificationMissing)]).Code);
        Assert.Equal("cogs_link_issue_unresolved", Run(Shape2Mode.Recovery, [], [new(Shape2RefusalRow.LinkIssueUnresolved)]).Code);
        Assert.Equal("period_x", Run(Shape2Mode.Approval, [], [new(Shape2RefusalRow.InvoicePeriodClosed, "period_x")]).Code);
        Assert.Equal("guard_y", Run(Shape2Mode.Approval, [], [new(Shape2RefusalRow.ExclusivityGuard, "guard_y")]).Code);
        Assert.Equal("no_delivery_z", Run(Shape2Mode.Approval, [], [new(Shape2RefusalRow.NoExecutingDelivery, "no_delivery_z")]).Code);
        Assert.Equal("judge_w", Run(Shape2Mode.Approval, [], [new(Shape2RefusalRow.EffectRefusal, "judge_w")]).Code);
        foreach (var row in new[] { Shape2RefusalRow.NoExecutingDelivery, Shape2RefusalRow.ExclusivityGuard, Shape2RefusalRow.InvoicePeriodClosed, Shape2RefusalRow.EffectRefusal })
            Assert.Throws<ArgumentException>(() => Run(Shape2Mode.Approval, [], [new(row)]));
    }

    [Fact]
    public void SeparationOfDutiesCodeDependsOnTheMode()   // P-SOD, D-553
    {
        Assert.Equal("accounting_attestor_not_independent", Run(Shape2Mode.Approval, [], [new(Shape2RefusalRow.AttestorConflict)]).Code);
        Assert.Equal("recovery_attestor_conflict", Run(Shape2Mode.Recovery, [], [new(Shape2RefusalRow.AttestorConflict)]).Code);
    }

    [Fact]
    public void ControlAfterInvoiceIsARefusalAtApprovalAndAHoldAtRecovery()   // rows 4 and 4a
    {
        var approval = Run(Shape2Mode.Approval, ["accounting_control_after_invoice"]);
        Assert.Equal(Shape2OutcomeKind.Refused, approval.Kind);
        Assert.Equal("cogs_revenue_before_issue", approval.Code);
        var recovery = Run(Shape2Mode.Recovery, ["accounting_control_after_invoice"]);
        Assert.Equal(Shape2OutcomeKind.Hold, recovery.Kind);
        Assert.Equal("accounting_control_after_invoice", recovery.Code);
        Assert.True(recovery.ShownIsDateReason);
    }

    [Fact]
    public void ControlPeriodNotOpenIsARefusalAtApprovalAndAHoldAtRecovery()   // row 12
    {
        var approval = Run(Shape2Mode.Approval, ["accounting_control_period_closed"]);
        Assert.Equal(Shape2OutcomeKind.Refused, approval.Kind);
        Assert.Equal("accounting_control_period_closed", approval.Code);
        var recovery = Run(Shape2Mode.Recovery, ["accounting_control_period_closed"]);
        Assert.Equal(Shape2OutcomeKind.Hold, recovery.Kind);
        Assert.Equal(Shape2ReclassAction.None, recovery.Reclass);
    }

    [Fact]
    public void NoReclassRequiredKeepsRevenueAndDropsTheReclassWithoutHolding()   // 3.3 rows 97 and 98
    {
        var pair = Run(Shape2Mode.Approval, [], null, noReclass: true);
        Assert.Equal(Shape2OutcomeKind.Proceed, pair.Kind);
        Assert.Equal(Shape2RevenueAction.PostAtControlDate, pair.Revenue);
        Assert.Equal(Shape2ReclassAction.None, pair.Reclass);
        var zero = Run(Shape2Mode.Approval, [Zero], null, noReclass: true);
        Assert.Equal(Shape2ReclassAction.None, zero.Reclass);
        Assert.True(zero.ZeroValueRevenue);
    }

    [Fact]
    public void ClassifierIsDeterministicAndPure()
    {
        var facts = new Shape2Facts(Shape2Mode.Recovery, [], [Tax, Evidence, Zero]);
        Assert.Equal(Shape2CogsHoldClassifier.Classify(facts).Failing, Shape2CogsHoldClassifier.Classify(facts).Failing);
        Assert.Throws<ArgumentNullException>(() => Shape2CogsHoldClassifier.Classify(null!));
    }
}
