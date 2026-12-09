using Hasm.Infrastructure.CommercialAccounting;
using Hasm.Infrastructure.Taxes;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// Phase 3.13 S4d0 first slice (D-336, D-342): the pure tax-recognition matrix. The expected tables below are WRITTEN BY HAND from the design document (B2, R1-R5, OQ-4), never generated from the production code;
/// the completeness tests assert that the hand-written key set equals the cross product in both directions.
/// </summary>
public class TaxRecognitionMatrixTests
{
    private const string Ok = "ok", Gen = "tax_scenario_unsupported", R2 = "tax_trigger_requires_revenue_trigger", Unc = "tax_trigger_not_confirmed", Multi = "tax_multiple_codes_unsupported", Comp = "tax_compound_unsupported", Orig = "tax_original_recognition_missing", Mis = "tax_reconciliation_mismatch";
    private static readonly Guid TaxA = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001"), TaxB = Guid.Parse("bbbbbbbb-0000-0000-0000-000000000002");
    private static readonly TaxTriggerConfirmation Both = new(true, true), InvOnly = new(true, false), DelOnly = new(false, true);

    private static string Of(TaxRecognitionVerdict v) => v.Supported ? Ok : v.Reason!;

    // ---- items 1 and 2: mapping level, full cross product revenue {1,2} x tax {0,1,2} x confirmation {none, invoice only, delivery only, both} ----
    // key: revenue/tax/confirmation. Hand-written from R1 (invoice tax with either revenue trigger), R2 (delivery tax only with delivery revenue), OQ-4 (unconfirmed trigger refused), trigger 0 = no policy, not judged.
    private static readonly Dictionary<string, string> MappingExpected = new()
    {
        ["1/0/none"] = Ok, ["1/0/inv"] = Ok, ["1/0/del"] = Ok, ["1/0/both"] = Ok,
        ["2/0/none"] = Ok, ["2/0/inv"] = Ok, ["2/0/del"] = Ok, ["2/0/both"] = Ok,
        ["1/1/none"] = Unc, ["1/1/inv"] = Ok, ["1/1/del"] = Unc, ["1/1/both"] = Ok,
        ["2/1/none"] = Unc, ["2/1/inv"] = Ok, ["2/1/del"] = Unc, ["2/1/both"] = Ok,
        ["1/2/none"] = R2, ["1/2/inv"] = R2, ["1/2/del"] = R2, ["1/2/both"] = R2,
        ["2/2/none"] = Unc, ["2/2/inv"] = Unc, ["2/2/del"] = Ok, ["2/2/both"] = Ok,
    };

    private static TaxTriggerConfirmation? Conf(string k) => k switch { "none" => null, "inv" => InvOnly, "del" => DelOnly, "both" => Both, _ => throw new ArgumentException(k) };

    [Fact]
    public void Mapping_matrix_matches_the_hand_written_table_for_every_cell()
    {
        var cross = new List<string>();
        foreach (var rev in new[] { 1, 2 }) foreach (var tax in new[] { 0, 1, 2 }) foreach (var c in new[] { "none", "inv", "del", "both" }) cross.Add($"{rev}/{tax}/{c}");
        Assert.Equal(cross.Order(), MappingExpected.Keys.Order());   // completeness, both directions
        foreach (var (key, expected) in MappingExpected)
        {
            var p = key.Split('/');
            Assert.True(expected == Of(TaxRecognitionMatrix.JudgeMapping(int.Parse(p[0]), int.Parse(p[1]), Conf(p[2]))), key);
        }
    }

    [Fact]
    public void Mapping_default_confirmation_confirms_nothing_and_unknown_values_fail_closed()
    {
        Assert.Equal(Unc, Of(TaxRecognitionMatrix.JudgeMapping(1, 1)));
        Assert.Equal(Unc, Of(TaxRecognitionMatrix.JudgeMapping(2, 2, TaxTriggerConfirmation.NotConfirmed)));
        Assert.Equal(Gen, Of(TaxRecognitionMatrix.JudgeMapping(1, 3, Both)));
        Assert.Equal(Gen, Of(TaxRecognitionMatrix.JudgeMapping(1, -1, Both)));
        Assert.Equal(Gen, Of(TaxRecognitionMatrix.JudgeMapping(0, 1, Both)));
        Assert.Equal(Gen, Of(TaxRecognitionMatrix.JudgeMapping(3, 2, Both)));
    }

    // ---- documents ----
    private static TaxRecognitionSnapshot Snap(TaxTreatment t, decimal rate, decimal amount, bool compound = false) =>
        new(TaxRecognitionOperation.SalesOutput, true, [new(1, false, [new(TaxA, "VAT", t, rate, amount, compound)])]);

    private static TaxRecognitionSnapshot Treated(TaxTreatment t) => t == TaxTreatment.Standard ? Snap(t, 10m, 5m) : Snap(t, 0m, 0m);

    // key: treatment/trigger with both triggers confirmed. Trigger 0 = no approved policy: a document carrying a Standard component is refused; explicit zero-rated, exempt and not-applicable components charge no tax and pass (P1-9, D-520). Triggers 1 and 2: all four treatments supported (non-compound, one code).
    private static readonly Dictionary<string, string> DocumentExpected = new()
    {
        ["Standard/0"] = Gen, ["ZeroRated/0"] = Ok, ["Exempt/0"] = Ok, ["NotApplicable/0"] = Ok,   // P1-9 (D-520): explicit zero-amount categories post under trigger 0
        ["Standard/1"] = Ok, ["ZeroRated/1"] = Ok, ["Exempt/1"] = Ok, ["NotApplicable/1"] = Ok,
        ["Standard/2"] = Ok, ["ZeroRated/2"] = Ok, ["Exempt/2"] = Ok, ["NotApplicable/2"] = Ok,
    };

    [Fact]
    public void Document_matrix_matches_the_hand_written_table_for_every_treatment_and_trigger()
    {
        var cross = new List<string>();
        foreach (var t in new[] { "Standard", "ZeroRated", "Exempt", "NotApplicable" }) foreach (var tr in new[] { 0, 1, 2 }) cross.Add($"{t}/{tr}");
        Assert.Equal(cross.Order(), DocumentExpected.Keys.Order());
        foreach (var (key, expected) in DocumentExpected)
        {
            var p = key.Split('/');
            Assert.True(expected == Of(TaxRecognitionMatrix.JudgeDocument(int.Parse(p[1]), Treated(Enum.Parse<TaxTreatment>(p[0])), null, false, Both)), key);
        }
    }

    [Fact]
    public void Document_trigger_zero_without_any_component_has_nothing_to_recognise_and_unconfirmed_triggers_are_refused()
    {
        var empty = new TaxRecognitionSnapshot(TaxRecognitionOperation.SalesOutput, true, [new(1, false, [])]);
        Assert.Equal(Ok, Of(TaxRecognitionMatrix.JudgeDocument(0, empty)));
        Assert.Equal(Gen, Of(TaxRecognitionMatrix.JudgeDocument(3, empty, null, false, Both)));
        foreach (var t in new[] { TaxTreatment.Standard, TaxTreatment.ZeroRated, TaxTreatment.Exempt, TaxTreatment.NotApplicable })
        {
            Assert.Equal(Unc, Of(TaxRecognitionMatrix.JudgeDocument(1, Treated(t))));
            Assert.Equal(Unc, Of(TaxRecognitionMatrix.JudgeDocument(2, Treated(t), null, false, InvOnly)));
            Assert.Equal(Unc, Of(TaxRecognitionMatrix.JudgeDocument(1, Treated(t), null, false, DelOnly)));
            Assert.Equal(Ok, Of(TaxRecognitionMatrix.JudgeDocument(2, Treated(t), null, false, DelOnly)));
            Assert.Equal(Ok, Of(TaxRecognitionMatrix.JudgeDocument(1, Treated(t), null, false, InvOnly)));
        }
    }

    // ---- item 3 ----
    [Fact]
    public void Compound_multiple_codes_and_out_of_scope_elements_are_refused_for_both_triggers()
    {
        foreach (var trig in new[] { 1, 2 })
        {
            Assert.Equal(Comp, Of(TaxRecognitionMatrix.JudgeDocument(trig, Snap(TaxTreatment.Standard, 10m, 5m, compound: true), null, false, Both)));
            Assert.Equal(Comp, Of(TaxRecognitionMatrix.JudgeDocument(trig, Snap(TaxTreatment.ZeroRated, 0m, 0m, compound: true), null, false, Both)));
            // two distinct Standard non-zero codes in one document (two lines, or two components of one line)
            var twoLines = new TaxRecognitionSnapshot(TaxRecognitionOperation.SalesOutput, true, [new(1, false, [new(TaxA, "VAT", TaxTreatment.Standard, 10m, 5m, false)]), new(2, false, [new(TaxB, "LUX", TaxTreatment.Standard, 20m, 9m, false)])]);
            var oneLine = new TaxRecognitionSnapshot(TaxRecognitionOperation.SalesOutput, true, [new(1, false, [new(TaxA, "VAT", TaxTreatment.Standard, 10m, 5m, false), new(TaxB, "LUX", TaxTreatment.Standard, 20m, 9m, false)])]);
            Assert.Equal(Multi, Of(TaxRecognitionMatrix.JudgeDocument(trig, twoLines, null, false, Both)));
            Assert.Equal(Multi, Of(TaxRecognitionMatrix.JudgeDocument(trig, oneLine, null, false, Both)));
            // same id but a different code text, and the same code text with another id: both ambiguous, refused
            var sameIdOtherCode = new TaxRecognitionSnapshot(TaxRecognitionOperation.SalesOutput, true, [new(1, false, [new(TaxA, "VAT", TaxTreatment.Standard, 10m, 5m, false), new(TaxA, "VAT2", TaxTreatment.Standard, 10m, 5m, false)])]);
            var sameCodeOtherId = new TaxRecognitionSnapshot(TaxRecognitionOperation.SalesOutput, true, [new(1, false, [new(TaxA, "VAT", TaxTreatment.Standard, 10m, 5m, false), new(TaxB, "VAT", TaxTreatment.Standard, 10m, 5m, false)])]);
            Assert.Equal(Multi, Of(TaxRecognitionMatrix.JudgeDocument(trig, sameIdOtherCode, null, false, Both)));
            Assert.Equal(Multi, Of(TaxRecognitionMatrix.JudgeDocument(trig, sameCodeOtherId, null, false, Both)));
            // one Standard code plus zero-rated and exempt lines of other codes: those do not count
            var mixed = new TaxRecognitionSnapshot(TaxRecognitionOperation.SalesOutput, true, [new(1, false, [new(TaxA, "VAT", TaxTreatment.Standard, 10m, 5m, false)]), new(2, false, [new(TaxB, "ZR", TaxTreatment.ZeroRated, 0m, 0m, false)]), new(3, false, [new(Guid.NewGuid(), "EX", TaxTreatment.Exempt, 0m, 0m, false)])]);
            Assert.Equal(Ok, Of(TaxRecognitionMatrix.JudgeDocument(trig, mixed, null, false, Both)));
            // out of scope: purchase input, foreign currency, inclusive price, null snapshot, unknown treatment, inconsistent amounts
            Assert.Equal(Gen, Of(TaxRecognitionMatrix.JudgeDocument(trig, Treated(TaxTreatment.Standard) with { Operation = TaxRecognitionOperation.PurchaseInput }, null, false, Both)));
            Assert.Equal(Gen, Of(TaxRecognitionMatrix.JudgeDocument(trig, Treated(TaxTreatment.Standard) with { IsBaseCurrency = false }, null, false, Both)));
            Assert.Equal(Gen, Of(TaxRecognitionMatrix.JudgeDocument(trig, new(TaxRecognitionOperation.SalesOutput, true, [new(1, true, [new(TaxA, "VAT", TaxTreatment.Standard, 10m, 5m, false)])]), null, false, Both)));
            Assert.Equal(Gen, Of(TaxRecognitionMatrix.JudgeDocument(trig, null, null, false, Both)));
            Assert.Equal(Gen, Of(TaxRecognitionMatrix.JudgeDocument(trig, Snap((TaxTreatment)9, 10m, 5m), null, false, Both)));
            Assert.Equal(Gen, Of(TaxRecognitionMatrix.JudgeDocument(trig, Snap(TaxTreatment.Exempt, 0m, 1m), null, false, Both)));
            Assert.Equal(Gen, Of(TaxRecognitionMatrix.JudgeDocument(trig, Snap(TaxTreatment.ZeroRated, 5m, 0m), null, false, Both)));
            Assert.Equal(Gen, Of(TaxRecognitionMatrix.JudgeDocument(trig, Snap(TaxTreatment.Standard, 10m, -1m), null, false, Both)));
            Assert.Equal(Gen, Of(TaxRecognitionMatrix.JudgeDocument(trig, Snap(TaxTreatment.Standard, 0m, 3m), null, false, Both)));
        }
    }

    [Fact]
    public void The_verdict_is_a_pure_function_of_the_sealed_values()
    {
        // determinism only: the input type holds sealed values and no live tax reference (rate-change behaviour belongs to the wiring slice)
        var sealedSnap = Snap(TaxTreatment.Standard, 10m, 5m);
        Assert.Equal(Of(TaxRecognitionMatrix.JudgeDocument(1, sealedSnap, null, false, Both)), Of(TaxRecognitionMatrix.JudgeDocument(1, sealedSnap, null, false, Both)));
    }

    // ---- item 5: returns ----
    [Fact]
    public void Returns_follow_the_original_trigger_and_an_original_without_recording_is_refused()
    {
        foreach (var original in new[] { 1, 2 })
        foreach (var passedTrigger in new[] { 0, 1, 2, 7 })
        {
            // the trigger of the original is not re-judged: the passed trigger and the (absent) confirmation are irrelevant
            Assert.Equal(Ok, Of(TaxRecognitionMatrix.JudgeDocument(passedTrigger, Treated(TaxTreatment.Standard), new(original), true)));
            Assert.Equal(Ok, Of(TaxRecognitionMatrix.JudgeDocument(passedTrigger, Treated(TaxTreatment.ZeroRated), new(original), true)));
        }
        // an untaxed original and return (no component at all) is accepted like an untaxed document, with or without a recorded recognition
        var untaxed = new TaxRecognitionSnapshot(TaxRecognitionOperation.SalesOutput, true, [new(1, false, [])]);
        Assert.Equal(Ok, Of(TaxRecognitionMatrix.JudgeDocument(0, untaxed, null, true)));
        Assert.Equal(Ok, Of(TaxRecognitionMatrix.JudgeDocument(1, untaxed, new(0), true)));
        Assert.Equal(Gen, Of(TaxRecognitionMatrix.JudgeDocument(0, untaxed with { IsBaseCurrency = false }, null, true)));
        foreach (var bad in new[] { 0, 3, -1 }) Assert.Equal(Orig, Of(TaxRecognitionMatrix.JudgeDocument(1, Treated(TaxTreatment.Standard), new(bad), true, Both)));
        Assert.Equal(Orig, Of(TaxRecognitionMatrix.JudgeDocument(1, Treated(TaxTreatment.Standard), null, true, Both)));
        Assert.Equal(Orig, Of(TaxRecognitionMatrix.JudgeDocument(1, Treated(TaxTreatment.ZeroRated), null, true)));   // PR 386 review 2 N1: a ZeroRated-only return with no original is refused too
        // the snapshot elements of a return are still judged
        Assert.Equal(Comp, Of(TaxRecognitionMatrix.JudgeDocument(1, Snap(TaxTreatment.Standard, 10m, 5m, compound: true), new(1), true)));
        Assert.Equal(Gen, Of(TaxRecognitionMatrix.JudgeDocument(1, Treated(TaxTreatment.Standard) with { IsBaseCurrency = false }, new(2), true)));
        Assert.Equal(Gen, Of(TaxRecognitionMatrix.JudgeDocument(1, Treated(TaxTreatment.Standard) with { Operation = TaxRecognitionOperation.PurchaseInput }, new(1), true)));
        // an original supplied for a NON-return is ignored: the document's own trigger and confirmation apply
        Assert.Equal(Unc, Of(TaxRecognitionMatrix.JudgeDocument(1, Treated(TaxTreatment.Standard), new(1), false)));
    }

    // ---- items 4 and 4a: the pure parts ----
    [Fact]
    public void Reconciliation_posts_no_further_tax_when_equal_and_refuses_every_difference()
    {
        Assert.True(TaxRecognitionMatrix.JudgeReconciliation(12.34m, 12.34m).Supported);
        Assert.True(TaxRecognitionMatrix.JudgeReconciliation(0m, 0m).Supported);
        foreach (var (a, b) in new[] { (12.34m, 12.35m), (12.35m, 12.34m), (0m, 0.01m), (100m, 0m), (-1m, -1m), (-1m, 1m) })
        {
            var r = TaxRecognitionMatrix.JudgeReconciliation(a, b);
            Assert.False(r.Supported); Assert.Equal(Mis, r.Reason);
        }
    }

    [Fact]
    public void Reconciliation_judges_hand_computed_event_sums_only_C4_allocation_belongs_to_the_allocation_slice()
    {
        // hand computed: invoice tax 10.00 over three partial events of 1/3 each, half away from zero, residual on the final event (D-204 method)
        decimal[] events = [3.33m, 3.33m, 3.34m];
        Assert.Equal(10.00m, events.Sum());
        Assert.Equal(10.00m, new[] { 10.00m }.Sum());
        // equal totals reconcile; one minor unit more or less is refused; cumulative recognised never exceeds the invoice total at any prefix
        Assert.True(TaxRecognitionMatrix.JudgeReconciliation(events.Sum(), 10.00m).Supported);
        Assert.False(TaxRecognitionMatrix.JudgeReconciliation(events.Sum() + 0.01m, 10.00m).Supported);
        Assert.False(TaxRecognitionMatrix.JudgeReconciliation(events.Sum() - 0.01m, 10.00m).Supported);
        decimal run = 0; foreach (var e in events) { run += e; Assert.True(run <= 10.00m); }
        // per-line rounding differing from per-document rounding: 3 lines of 0.005 tax each, half away from zero = 0.01 x 3 = 0.03 versus one rounded document total 0.02 (0.015 rounded half away from zero is 0.02): mismatch refused
        Assert.False(TaxRecognitionMatrix.JudgeReconciliation(0.03m, 0.02m).Supported);
    }

    // ---- item 6 (pure part): fail closed, no hidden default ----
    [Fact]
    public void Nothing_is_supported_by_default_and_the_matrix_is_inert()
    {
        foreach (var rev in new[] { 1, 2 }) foreach (var tax in new[] { 1, 2 }) Assert.False(TaxRecognitionMatrix.JudgeMapping(rev, tax).Supported);
        foreach (var tax in new[] { 1, 2 }) Assert.False(TaxRecognitionMatrix.JudgeDocument(tax, Treated(TaxTreatment.Standard)).Supported);
        Assert.False(TaxTriggerConfirmation.NotConfirmed.InvoiceApprovalConfirmed || TaxTriggerConfirmation.NotConfirmed.DeliveryApprovalConfirmed);
        // inert: no production source other than the matrix file itself and the UNWIRED effect judge (S4d-3, itself asserted inert by CommercialEffectJudgeTests) refers to it, and S4a still refuses every declared tax policy
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "backend"))) dir = dir.Parent;
        Assert.NotNull(dir);
        var src = Directory.GetFiles(Path.Combine(dir!.FullName, "src", "backend"), "*.cs", SearchOption.AllDirectories).Where(f => !f.EndsWith("TaxRecognitionMatrix.cs", StringComparison.Ordinal) && Path.GetRelativePath(Path.Combine(dir!.FullName, "src", "backend"), f).Replace('\\', '/') != "Hasm.Infrastructure/CommercialAccounting/CommercialEffectJudge.cs" && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"));
        Assert.DoesNotContain(src, f => File.ReadAllText(f).Contains("TaxRecognitionMatrix", StringComparison.Ordinal));
        // the refusal itself is asserted by the S4a tests (CommercialAccountingMappingTests: taxTrigger 1 and 2 give tax_scenario_unsupported); here the service source must still hold the unconditional TaxTrigger > 0 refusal
        Assert.Matches(@"l\.TaxTrigger > 0\) errors\.Add\(new\(F\(""taxTrigger""\), ""tax_scenario_unsupported""\)\)", File.ReadAllText(Path.Combine(dir.FullName, "src", "backend", "Hasm.Infrastructure", "CommercialAccounting", "CommercialAccountingService.cs")));
        Assert.Equal(Ok, Of(TaxRecognitionMatrix.JudgeMapping(7, 0)));   // revenue trigger validation stays with S4a
    }
}
