using Hasm.Infrastructure.CommercialAccounting;
using Hasm.Infrastructure.CompanyConfiguration;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// Phase 3.13 S4d-8 R1: the PURE recovery classifier (docs/PHASE-3.13-S4D-8-RECOVERY-DESIGN.md sections 3, 5.2, 9). No database, no wiring.
/// Expected values are written by hand from the design, never derived from the classifier.
/// </summary>
public class RecoveryClassifierTests
{
    private static RecoveryClassification C(string? derived, RecoveryDryRunKind kind, string? code = null, bool reversed = false)
        => RecoveryClassifier.Classify(new RecoveryProbe(derived, kind, code, reversed));

    private static RecoveryClassification P(string code, string? derived = "accounting_effect_missing") => C(derived, RecoveryDryRunKind.Pending, code);

    public static IEnumerable<object[]> PendingTable() => new[]
    {
        // class A: configuration or calendar (design section 3)
        ("accounting_configuration_missing", RecoveryClass.A), ("accounting_trigger_unresolved", RecoveryClass.A), ("accounting_period_closed", RecoveryClass.A),
        ("accounting_period_missing", RecoveryClass.A), ("accounting_effect_missing", RecoveryClass.A),
        // class B: inherent to the sealed document
        ("accounting_snapshot_not_representable", RecoveryClass.B), ("accounting_residual_negative", RecoveryClass.B),
        // class B0: transitional zero value
        ("accounting_zero_value_event", RecoveryClass.B0),
        // class E: every other Pending code of the effect source
        ("accounting_tax_not_supported", RecoveryClass.E), ("accounting_currency_not_supported", RecoveryClass.E), ("accounting_delivery_revenue_disabled", RecoveryClass.E),
        ("accounting_configuration_invalid", RecoveryClass.E), ("accounting_tax_carrier_unresolved", RecoveryClass.E), ("accounting_carrier_role_mode_unsupported", RecoveryClass.E),
        ("accounting_event_exceeds_document", RecoveryClass.E), ("accounting_event_empty", RecoveryClass.E), ("tax_scenario_unsupported", RecoveryClass.E),
        ("tax_trigger_requires_revenue_trigger", RecoveryClass.E), ("tax_multiple_codes_unsupported", RecoveryClass.E), ("tax_compound_unsupported", RecoveryClass.E),
        ("tax_trigger_not_confirmed", RecoveryClass.E), ("tax_original_recognition_missing", RecoveryClass.E),
    }.Select(t => new object[] { t.Item1, t.Item2 });

    [Theory]
    [MemberData(nameof(PendingTable))]
    public void PendingDryRunCodeSelectsTheClassAndNeverARerun(string code, RecoveryClass cls)
    {
        var r = P(code);
        Assert.Equal(cls, r.Class);
        Assert.Equal(code, r.ReportedReason);
        Assert.NotEqual(RecoveryOperation.Rerun, r.Operation);
        Assert.Equal(cls == RecoveryClass.B ? RecoveryCodes.RequiresResolution : RecoveryCodes.NotApplicable, r.Code);
        Assert.Equal(cls == RecoveryClass.B ? RecoveryOperation.RequiresResolution : RecoveryOperation.NotRecoverable, r.Operation);
    }

    [Fact]
    public void ClassComesFromTheDryRunNotFromTheDerivedReason()   // review M-3: S4b says effect_missing for A, B, B0 and E alike
    {
        Assert.Equal(RecoveryClass.B, P("accounting_snapshot_not_representable", "accounting_effect_missing").Class);
        Assert.Equal(RecoveryClass.E, P("accounting_tax_not_supported", "accounting_effect_missing").Class);
        Assert.Equal(RecoveryClass.A, P("accounting_period_closed", "accounting_effect_missing").Class);
        Assert.Equal(RecoveryClass.B, P("accounting_snapshot_not_representable", null).Class);
    }

    [Fact]
    public void PendingTableCoversTheWholeEffectSource()
    {
        var fromSource = new HashSet<string>(CommercialEffectReasons.Pendings) { CommercialAccountingEffectCodes.SnapshotNotRepresentable, CommercialAccountingEffectCodes.ZeroValueEvent };
        foreach (var c in fromSource) Assert.NotEqual(RecoveryClass.Unclassified, P(c).Class);
        // and every code the table test pins is known to the classifier and the classifier knows nothing else
        var pinned = PendingTable().Select(o => (string)o[0]).ToHashSet();
        foreach (var c in fromSource) Assert.Contains(c, pinned);
    }

    [Fact]
    public void EveryDerivedReasonMapsExactlyAsTheDesign()   // exhaustive over CommercialAccountingPendingReasons.All
    {
        var expected = new Dictionary<string, (RecoveryClass, RecoveryOperation)>
        {
            ["accounting_effect_pending"] = (RecoveryClass.C, RecoveryOperation.NotRecoverable),
            ["accounting_cogs_inconsistent"] = (RecoveryClass.D, RecoveryOperation.Inconsistent),
            ["accounting_unbilled_inconsistent"] = (RecoveryClass.D, RecoveryOperation.Inconsistent),
            ["accounting_record_journal_conflict"] = (RecoveryClass.D, RecoveryOperation.Inconsistent),
            ["accounting_journal_without_record"] = (RecoveryClass.D, RecoveryOperation.Inconsistent),
        };
        var any = 0;
        foreach (var reason in CommercialAccountingPendingReasons.All)
        {
            var r = C(reason, RecoveryDryRunKind.WouldPost);
            Assert.NotEqual(RecoveryClass.Unclassified, r.Class);
            if (expected.TryGetValue(reason, out var e)) { Assert.Equal(e, (r.Class, r.Operation)); any++; }
            else Assert.Equal(RecoveryOperation.Rerun, r.Operation);   // class A candidates and a Cancelled failed journal qualify when the dry run would post
        }
        Assert.Equal(5, any);
        Assert.Equal(11, CommercialAccountingPendingReasons.All.Count);
    }

    [Fact]
    public void ClassDIsNeverARerunEvenIfTheDryRunWouldPost()
    {
        foreach (var d in new[] { "accounting_cogs_inconsistent", "accounting_unbilled_inconsistent", "accounting_record_journal_conflict", "accounting_journal_without_record" })
        {
            Assert.Equal(RecoveryCodes.Inconsistent, C(d, RecoveryDryRunKind.WouldPost).Code);
            Assert.Equal(RecoveryClass.D, C(d, RecoveryDryRunKind.AlreadyExists).Class);
        }
    }

    [Fact]
    public void WouldPostIsTheOnlyRerunAndCarriesNoCode()
    {
        var r = C("accounting_effect_missing", RecoveryDryRunKind.WouldPost);
        Assert.Equal(RecoveryOperation.Rerun, r.Operation);
        Assert.Equal(RecoveryClass.A, r.Class);
        Assert.Null(r.Code);
        var failed = C("accounting_effect_failed", RecoveryDryRunKind.WouldPost);   // Cancelled journal frees the key
        Assert.Equal((RecoveryClass.C, RecoveryOperation.Rerun), (failed.Class, failed.Operation));
        foreach (var kind in new[] { RecoveryDryRunKind.Pending, RecoveryDryRunKind.Refused, RecoveryDryRunKind.AlreadyExists, RecoveryDryRunKind.NoEffect, RecoveryDryRunKind.NotRun })
            Assert.NotEqual(RecoveryOperation.Rerun, C("accounting_effect_missing", kind, "accounting_amount_out_of_range").Operation);
    }

    [Fact]
    public void ReversedKeyJournalIsNotRecoverableUnderTheOpenQ3()
    {
        var r = C("accounting_effect_failed", RecoveryDryRunKind.WouldPost, null, reversed: true);
        Assert.Equal((RecoveryClass.C, RecoveryOperation.NotRecoverable, RecoveryCodes.NotApplicable), (r.Class, r.Operation, r.Code));
        Assert.Equal(RecoveryOperation.Rerun, C("accounting_effect_failed", RecoveryDryRunKind.WouldPost, null, reversed: false).Operation);
    }

    [Fact]
    public void DraftJournalIsAJournalWorkflowMatterNotARecovery()
    {
        var r = C("accounting_effect_pending", RecoveryDryRunKind.WouldPost);
        Assert.Equal((RecoveryClass.C, RecoveryOperation.NotRecoverable, RecoveryCodes.NotApplicable), (r.Class, r.Operation, r.Code));
    }

    [Fact]
    public void EffectRefusalsKeepTheirOwnCodeAndUnknownRefusalsAreUnclassified()
    {
        foreach (var code in CommercialEffectReasons.Refusals.Concat(["accounting_amount_out_of_range", "accounting_effect_inconsistent"]))
        {
            var r = C("accounting_effect_missing", RecoveryDryRunKind.Refused, code);
            Assert.Equal((RecoveryOperation.RefusedByEffect, code), (r.Operation, r.Code));
        }
        foreach (var bad in new string?[] { "some_future_refusal", "", null })
            Assert.Equal(RecoveryCodes.Unclassified, C("accounting_effect_missing", RecoveryDryRunKind.Refused, bad).Code);
    }

    [Fact]
    public void AlreadyExistsAndNoEffectAreNoOpsWithTheirCodes()
    {
        Assert.Equal((RecoveryOperation.AlreadySatisfied, RecoveryCodes.AlreadySatisfied), (C("accounting_effect_missing", RecoveryDryRunKind.AlreadyExists).Operation, C("accounting_effect_missing", RecoveryDryRunKind.AlreadyExists).Code));
        Assert.Equal((RecoveryOperation.EffectNotRegistered, RecoveryCodes.EffectNotRegistered), (C("accounting_effect_missing", RecoveryDryRunKind.NoEffect).Operation, C("accounting_effect_missing", RecoveryDryRunKind.NoEffect).Code));
    }

    [Fact]
    public void UnknownCodesFailClosedAsUnclassifiedNeverAsClassDOrRecoverable()
    {
        foreach (var bad in new string?[] { "some_future_code", "", null, "ACCOUNTING_EFFECT_MISSING" })
        {
            var p = C("accounting_effect_missing", RecoveryDryRunKind.Pending, bad);
            Assert.Equal((RecoveryClass.Unclassified, RecoveryOperation.Unclassified, RecoveryCodes.Unclassified), (p.Class, p.Operation, p.Code));
        }
        foreach (var derived in new[] { "some_future_reason", "", "ACCOUNTING_EFFECT_PENDING" })
            Assert.Equal(RecoveryClass.Unclassified, C(derived, RecoveryDryRunKind.WouldPost).Class);
        Assert.Equal(RecoveryClass.Unclassified, C("accounting_effect_missing", RecoveryDryRunKind.NotRun).Class);
    }

    [Fact]
    public void NullProbeAndUndefinedKindAreProgrammingErrors()
    {
        Assert.Throws<ArgumentNullException>(() => RecoveryClassifier.Classify(null!));
        Assert.Throws<ArgumentOutOfRangeException>(() => RecoveryClassifier.Classify(new RecoveryProbe("accounting_effect_missing", (RecoveryDryRunKind)77, null, false)));
    }

    [Fact]
    public void ANullDerivedReasonNeverAllowsARerunWhateverTheDryRunSays()   // review M-1: the document is not in the S4b pending list
    {
        foreach (var kind in Enum.GetValues<RecoveryDryRunKind>())
            foreach (var code in new string?[] { null, "accounting_amount_out_of_range", "accounting_period_closed", "accounting_tax_not_supported" })
                foreach (var reversed in new[] { false, true })
                    Assert.NotEqual(RecoveryOperation.Rerun, C(null, kind, code, reversed).Operation);
        Assert.Equal(RecoveryClass.Unclassified, C(null, RecoveryDryRunKind.WouldPost).Class);
        Assert.Equal(RecoveryCodes.Unclassified, C(null, RecoveryDryRunKind.WouldPost).Code);
    }

    [Fact]
    public void RerunIsOnlyEverProducedForClassAReasonsOrACancelledFailedJournal()
    {
        var reruns = new List<string>();
        foreach (var reason in CommercialAccountingPendingReasons.All)
            foreach (var reversed in new[] { false, true })
                if (C(reason, RecoveryDryRunKind.WouldPost, null, reversed).Operation == RecoveryOperation.Rerun) reruns.Add(reason + (reversed ? ":reversed" : ""));
        Assert.Equal(new[] { "accounting_configuration_missing", "accounting_configuration_missing:reversed", "accounting_effect_failed", "accounting_effect_missing", "accounting_effect_missing:reversed", "accounting_period_closed", "accounting_period_closed:reversed", "accounting_period_missing", "accounting_period_missing:reversed", "accounting_trigger_unresolved", "accounting_trigger_unresolved:reversed" }.OrderBy(x => x), reruns.OrderBy(x => x));
    }

    [Theory]   // review M-2: the effect repeats the period gate and refuses with the gate codes; at recovery that is Pending class A
    [InlineData("no_fiscal_period", "accounting_period_missing")]
    [InlineData("fiscal_period_final_closed", "accounting_period_closed")]
    [InlineData("fiscal_period_soft_closed", "accounting_period_closed")]
    public void PeriodGateRefusalsAreClassAPendingNotRefusalsAndNotUnclassified(string gate, string reported)
    {
        var r = C("accounting_effect_missing", RecoveryDryRunKind.Refused, gate);
        Assert.Equal((RecoveryClass.A, RecoveryOperation.NotRecoverable, RecoveryCodes.NotApplicable, reported), (r.Class, r.Operation, r.Code, r.ReportedReason));
    }

    [Fact]
    public void JournalServiceAbortCodesStayUnclassified()
    {
        foreach (var code in new[] { "journal_not_balanced", "account_not_postable" })
            Assert.Equal(RecoveryCodes.Unclassified, C("accounting_effect_missing", RecoveryDryRunKind.Refused, code).Code);
    }

    [Fact]
    public void CopiedCodesEqualTheirSources()   // review L-2
    {
        var planner = typeof(RecoveryClassifier).GetNestedType("Planner", System.Reflection.BindingFlags.NonPublic)!;
        foreach (var (mine, theirs) in new[]
        {
            ("ResidualNegative", CommercialRevenueRefusals.ResidualNegative), ("TaxNotSupported", CommercialRevenueRefusals.TaxNotSupported), ("CurrencyNotSupported", CommercialRevenueRefusals.CurrencyNotSupported),
            ("ConfigurationInvalid", CommercialRevenueRefusals.ConfigurationInvalid), ("EventExceedsDocument", CommercialRevenueRefusals.EventExceedsDocument), ("EventEmpty", CommercialRevenueRefusals.EventEmpty),
        })
            Assert.Equal(theirs, (string)planner.GetField(mine)!.GetRawConstantValue()!);
        Assert.Equal(6, planner.GetFields().Length);
        var period = typeof(RecoveryClassifier).GetNestedType("Period", System.Reflection.BindingFlags.NonPublic)!;
        Assert.Equal(PostingPeriodCheck.NoPeriod, (string)period.GetField("None")!.GetRawConstantValue()!);
        Assert.Equal(PostingPeriodCheck.FinalClosed, (string)period.GetField("FinalClosed")!.GetRawConstantValue()!);
        Assert.Equal(PostingPeriodCheck.SoftClosed, (string)period.GetField("SoftClosed")!.GetRawConstantValue()!);
    }

    [Fact]
    public void CodeSetIsPinned()
    {
        Assert.Equal(
            ["recovery_not_applicable", "recovery_requires_resolution", "recovery_inconsistent", "recovery_unclassified", "recovery_already_satisfied", "recovery_effect_not_registered", "recovery_mapping_version_changed", "recovery_issue_version_changed", "recovery_busy"],
            RecoveryCodes.All);
    }

    [Fact]
    public void ClassifierIsPureAndOnlyTheReadOnlyRecheckCallsIt()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "backend"))) dir = dir.Parent;
        Assert.NotNull(dir);
        var sep = Path.DirectorySeparatorChar;
        var files = Directory.GetFiles(Path.Combine(dir!.FullName, "src", "backend"), "*.cs", SearchOption.AllDirectories).Where(f => !f.Contains($"{sep}obj{sep}") && !f.Contains($"{sep}bin{sep}")).ToList();
        var own = files.Single(f => f.EndsWith("RecoveryClassifier.cs", StringComparison.Ordinal));
        var mine = File.ReadAllText(own);
        foreach (var banned in new[] { "Npgsql", "DateTime", "Guid.NewGuid", "Random", "HttpClient", "File.", "Environment.", "await ", "SELECT ", "INSERT " })
            Assert.DoesNotContain(banned, mine, StringComparison.Ordinal);
        // R2: the ONLY production caller is the read-only recheck
        foreach (var f in files.Where(f => f != own && !f.EndsWith("RecoveryRecheck.cs", StringComparison.Ordinal)))
            Assert.DoesNotContain("RecoveryClassifier", File.ReadAllText(f), StringComparison.Ordinal);
    }
}
