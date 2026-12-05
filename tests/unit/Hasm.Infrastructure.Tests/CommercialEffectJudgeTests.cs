using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CommercialAccounting;
using Hasm.Infrastructure.Taxes;

namespace Hasm.Infrastructure.Tests;

/// <summary>
/// Phase 3.13 S4d-3: the pure effect-time judge. Expected values are written by hand from section 4 of the plan (revenue/mode cells, tax 0), the S4a COGS rule (equal to the latest issue counter) and the tax matrix rules; never produced by production code.
/// Key: role/mode/T_this/T_pair (I invoice, D delivery; d direct, s separate; n no paired line). Value: OK, or PEND:code, or REF:code.
/// </summary>
public class CommercialEffectJudgeTests
{
    private const string Tim = "cogs_revenue_timing_unproven", Unr = "accounting_trigger_unresolved", Cfg = "accounting_configuration_missing", RM = "accounting_carrier_role_mode_unsupported", TX = "accounting_tax_carrier_unresolved", Dis = "accounting_delivery_revenue_disabled", DiscMissing = "accounting_discount_account_missing", Inv = "accounting_carrier_input_invalid";
    private static readonly Guid Cogs = Guid.Parse("00000000-0000-0000-0000-0000000000c1"), Other = Guid.Parse("00000000-0000-0000-0000-0000000000c2"), TaxA = Guid.Parse("00000000-0000-0000-0000-0000000000a1"), TaxB = Guid.Parse("00000000-0000-0000-0000-0000000000a2");
    private static readonly InventoryIssueCounterState Counter = new(true, Cogs);
    private static readonly TaxRecognitionSnapshot Untaxed = new(TaxRecognitionOperation.SalesOutput, true, [new(1, false, [])]);
    private static TaxRecognitionSnapshot Standard(params (Guid id, string code)[] t) => new(TaxRecognitionOperation.SalesOutput, true, [new(1, false, t.Select(x => new TaxRecognitionComponent(x.id, x.code, TaxTreatment.Standard, 10m, 5m, false)).ToList())]);
    private static MappingLineView Line(int rev, int tax, Guid? cogs = null) => new("sales_invoice", rev, tax, 2, Guid.NewGuid(), Guid.NewGuid(), rev == 2 ? Guid.NewGuid() : null, null, tax > 0 ? Guid.NewGuid() : null, cogs);
    /// <summary>A GROSS-presentation line (presentation 1), with or without its discount account (plan Q6).</summary>
    private static MappingLineView GrossLine(int rev, int tax, Guid? discountAccount, Guid? cogs = null) => Line(rev, tax, cogs) with { DiscountPresentation = 1, DiscountAccountId = discountAccount };
    private static EffectJudgment Run(char r, char m, int t, int? p, int x = 0, Guid? cogs = null, InventoryIssueCounterState? counter = null, TaxRecognitionSnapshot? snap = null, TaxTriggerConfirmation? conf = null) =>
        CommercialEffectJudge.Judge(new EffectJudgeInput(r == 'I' ? CarrierDocumentRole.Invoice : CarrierDocumentRole.Delivery, m == 'd' ? CarrierFlowMode.Direct : CarrierFlowMode.Separate,
            Line(t, x, cogs), p is null ? null : Line(p.Value, x), counter ?? Counter, snap ?? Untaxed, null, conf));
    private static string Show(EffectJudgment j) => j.Kind switch { EffectJudgmentKind.Ok => "OK", EffectJudgmentKind.Pending => "PEND:" + j.Reason, _ => "REF:" + j.Reason };

    private static readonly Dictionary<string, string> Expected = new()
    {
        ["I/d/1/n"] = "OK", ["I/d/1/1"] = "OK", ["I/d/1/2"] = "OK",
        ["I/d/2/n"] = "PEND:" + Unr, ["I/d/2/1"] = "PEND:" + Unr, ["I/d/2/2"] = "PEND:" + Unr,
        ["I/s/1/n"] = "PEND:" + Cfg, ["I/s/1/1"] = "REF:" + Tim, ["I/s/1/2"] = "PEND:" + Unr,
        ["I/s/2/n"] = "PEND:" + Cfg, ["I/s/2/1"] = "PEND:" + Unr, ["I/s/2/2"] = "PEND:" + Dis,
        ["D/d/1/n"] = "PEND:" + RM, ["D/d/1/1"] = "PEND:" + RM, ["D/d/1/2"] = "PEND:" + RM,
        ["D/d/2/n"] = "PEND:" + RM, ["D/d/2/1"] = "PEND:" + RM, ["D/d/2/2"] = "PEND:" + RM,
        ["D/s/1/n"] = "PEND:" + Cfg, ["D/s/1/1"] = "PEND:" + Unr, ["D/s/1/2"] = "PEND:" + Unr,
        ["D/s/2/n"] = "PEND:" + Cfg, ["D/s/2/1"] = "PEND:" + Unr, ["D/s/2/2"] = "OK",   // S4d-5 (D-350): the delivery event of the symmetric pair is judged; the invoice side I/s/2/2 stays disabled (S4d-6)
    };

    [Fact]
    public void Expected_table_is_complete_in_both_directions()
    {
        var product = new HashSet<string>();
        foreach (var r in "ID") foreach (var m in "ds") foreach (var t in new[] { 1, 2 }) foreach (var p in new int?[] { null, 1, 2 }) product.Add($"{r}/{m}/{t}/{(p is null ? "n" : p.ToString())}");
        Assert.Equal(24, product.Count); Assert.Equal(24, Expected.Count); Assert.True(product.SetEquals(Expected.Keys));
    }

    [Fact]
    public void Every_untaxed_cell_matches_the_hand_written_table_with_and_without_a_cogs_account_equal_to_the_counter()
    {
        foreach (var (k, v) in Expected)
        {
            var q = k.Split('/');
            foreach (var cogs in new Guid?[] { null, Cogs })
            {
                var got = Show(Run(q[0][0], q[1][0], int.Parse(q[2]), q[3] == "n" ? null : int.Parse(q[3]), 0, cogs));
                Assert.True(v == got, $"{k} cogs={cogs}: expected {v} got {got}");
            }
        }
    }

    [Fact]
    public void Separate_invoice_on_trigger_1_is_refused_direct_invoice_on_trigger_2_is_pending_and_a_both_mode_type_still_approves_the_supported_cells()
    {
        var refused = Run('I', 's', 1, 1);
        Assert.True(refused.IsRefused); Assert.Equal(Tim, refused.Reason);
        var pending = Run('I', 'd', 2, null);
        Assert.True(pending.IsPending); Assert.Equal(Unr, pending.Reason);
        // the SAME invoice type line: direct on trigger 1 is Ok, separate on the symmetric trigger-2 pair is Ok (revenue on the delivery, reconciliation only on the invoice)
        Assert.Equal(CarrierKind.ThisDocument, Run('I', 'd', 1, 2).Carrier!.Revenue.Kind);
        // the symmetric trigger-2 pair: the DELIVERY is Ok (S4d-5, Q9/Q10 approved by D-350), the INVOICE side (reconciliation, Q1) stays PENDING delivery-disabled until S4d-6: a resolved carrier is not permission to post
        Assert.Equal(CarrierKind.UnbilledReconciliation, Run('I', 's', 2, 2).Carrier!.Revenue.Kind); Assert.Equal(Dis, Run('I', 's', 2, 2).Reason);
        Assert.Equal(CarrierKind.ThisDocument, Run('D', 's', 2, 2).Carrier!.Revenue.Kind); Assert.True(Run('D', 's', 2, 2).IsOk);
        // the delivery of an invoice-based pair is only pending (the paired invoice is the refused one)
        Assert.True(Run('D', 's', 1, 1).IsPending);
    }

    [Fact]
    public void Cogs_equality_has_one_definition_with_the_s4a_codes()
    {
        Assert.Null(CommercialEffectJudge.JudgeCogsEquality(null, false, null));
        Assert.Null(CommercialEffectJudge.JudgeCogsEquality(null, true, Cogs));
        Assert.Equal("cogs_issue_counter_unknown", CommercialEffectJudge.JudgeCogsEquality(Cogs, false, null));
        Assert.Equal("cogs_issue_counter_unknown", CommercialEffectJudge.JudgeCogsEquality(Cogs, false, Cogs));
        Assert.Null(CommercialEffectJudge.JudgeCogsEquality(Cogs, true, Cogs));
        Assert.Equal("cogs_clearing_not_supported", CommercialEffectJudge.JudgeCogsEquality(Cogs, true, Other));
        Assert.Equal("cogs_clearing_not_supported", CommercialEffectJudge.JudgeCogsEquality(Cogs, true, null));
    }

    [Fact]
    public void Stale_equality_after_an_inventory_version_change_is_refused_in_every_cell_and_takes_precedence_over_pending_and_timing()
    {
        foreach (var k in Expected.Keys)
        {
            var q = k.Split('/');
            var p = q[3] == "n" ? (int?)null : int.Parse(q[3]);
            var changed = Run(q[0][0], q[1][0], int.Parse(q[2]), p, 0, Cogs, new InventoryIssueCounterState(true, Other));
            Assert.Equal("REF:cogs_clearing_not_supported", Show(changed));
            var none = Run(q[0][0], q[1][0], int.Parse(q[2]), p, 0, Cogs, new InventoryIssueCounterState(false, null));
            Assert.Equal("REF:cogs_issue_counter_unknown", Show(none));
        }
        // a line with no COGS account is not judged for equality even without any inventory version
        Assert.True(Run('I', 'd', 1, null, 0, null, new InventoryIssueCounterState(false, null)).IsOk);
    }

    [Fact]
    public void Tax_matrix_codes_are_pending_not_refused_and_taxed_documents_never_reach_ok()
    {
        // plan Q7 and S4d0 line 16: a taxed document stays PENDING with the matrix reason (never aborts the approval). Default confirmation: nothing confirmed.
        Assert.Equal("PEND:tax_trigger_not_confirmed", Show(Run('I', 'd', 1, null, 1, snap: Standard((TaxA, "VAT")))));
        Assert.Equal("PEND:tax_trigger_requires_revenue_trigger", Show(Run('I', 'd', 1, null, 2, snap: Standard((TaxA, "VAT")))));
        // tax trigger 0 with a taxed snapshot or no snapshot: pending (no approved policy)
        Assert.Equal("PEND:tax_scenario_unsupported", Show(Run('I', 'd', 1, null, 0, snap: Standard((TaxA, "VAT")))));
        Assert.Equal("PEND:tax_scenario_unsupported", Show(CommercialEffectJudge.Judge(new EffectJudgeInput(CarrierDocumentRole.Invoice, CarrierFlowMode.Direct, Line(1, 0), null, Counter, null))));
        // the carrier's unresolved revenue reason comes before the tax reasons
        Assert.Equal("PEND:" + Unr, Show(Run('I', 'd', 2, null, 2, snap: Standard((TaxA, "VAT")))));
        // delivery-based shapes: the invoice side stays disabled first; the delivery is judged like the direct invoice (taxed: matrix reason, the delivery tax trigger 2 is confirmed by neither default)
        Assert.Equal("PEND:" + Dis, Show(Run('I', 's', 2, 2, 1, snap: Standard((TaxA, "VAT")))));
        Assert.Equal("PEND:tax_trigger_not_confirmed", Show(Run('D', 's', 2, 2, 2, snap: Standard((TaxA, "VAT")))));
        Assert.Equal("PEND:" + Unr, Show(Run('D', 's', 1, 1, 2, snap: Standard((TaxA, "VAT")))));   // the unresolved carrier of (1,1) comes first
        Assert.Equal("PEND:" + TX, Show(Run('D', 's', 2, 2, 2, snap: Standard((TaxA, "VAT")), conf: new TaxTriggerConfirmation(true, true))));
        // refusals still come first: timing, then COGS equality
        Assert.Equal("REF:" + Tim, Show(Run('I', 's', 1, 1, 1, snap: Standard((TaxA, "VAT")))));
        Assert.Equal("REF:cogs_clearing_not_supported", Show(Run('I', 'd', 1, null, 1, Cogs, new InventoryIssueCounterState(true, Other), Standard((TaxA, "VAT")))));
    }

    [Fact]
    public void Confirmed_tax_is_judged_by_the_matrix_and_stays_pending_until_the_tax_carrier_exists()
    {
        var both = new TaxTriggerConfirmation(true, true);
        Assert.Equal("PEND:" + TX, Show(Run('I', 'd', 1, null, 1, snap: Standard((TaxA, "VAT")), conf: both)));
        Assert.Equal("PEND:tax_trigger_not_confirmed", Show(Run('I', 'd', 1, null, 1, snap: Standard((TaxA, "VAT")), conf: new TaxTriggerConfirmation(false, true))));
        Assert.Equal("PEND:tax_multiple_codes_unsupported", Show(Run('I', 'd', 1, null, 1, snap: Standard((TaxA, "VAT"), (TaxB, "LUX")), conf: both)));
        var compound = new TaxRecognitionSnapshot(TaxRecognitionOperation.SalesOutput, true, [new(1, false, [new(TaxA, "VAT", TaxTreatment.Standard, 10m, 5m, true)])]);
        Assert.Equal("PEND:tax_compound_unsupported", Show(Run('I', 'd', 1, null, 1, snap: compound, conf: both)));
        var foreign = new TaxRecognitionSnapshot(TaxRecognitionOperation.SalesOutput, false, [new(1, false, [])]);
        Assert.Equal("PEND:tax_scenario_unsupported", Show(Run('I', 'd', 1, null, 1, snap: foreign, conf: both)));
        // asymmetric TAX triggers across a separate pair (tax 0 here): the delivery-based shape is pending first
        var j = CommercialEffectJudge.Judge(new EffectJudgeInput(CarrierDocumentRole.Delivery, CarrierFlowMode.Separate, Line(2, 0), Line(2, 1), Counter, Untaxed));
        Assert.True(j.IsPending);
    }

    [Fact]
    public void Every_refusal_code_has_an_arabic_and_an_english_ca_error_text()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "backend"))) dir = dir.Parent;
        Assert.NotNull(dir);
        var text = File.ReadAllText(Path.Combine(dir!.FullName, "src", "frontend", "apps", "web", "src", "messages.commercialaccounting.ts"));
        var split = text.IndexOf("export const commercialAccountingEn", StringComparison.Ordinal);
        Assert.True(split > 0);
        var ar = text[..split]; var en = text[split..];
        foreach (var code in CommercialEffectReasons.Refusals)
        {
            foreach (var part in new[] { ar, en })
            {
                var m = System.Text.RegularExpressions.Regex.Match(part, $"\"ca\\.error\\.{code}\": \"([^\"]+)\"");
                Assert.True(m.Success && m.Groups[1].Value.Length > 10, code);
            }
        }
        // the tax codes the matrix can return as pending reasons also have texts for the wiring slices
        foreach (var code in CommercialEffectReasons.Pendings.Where(c => c.StartsWith("tax_", StringComparison.Ordinal)))
            Assert.True(ar.Contains($"\"ca.error.{code}\"") && en.Contains($"\"ca.error.{code}\""), code);
    }

    [Fact]
    public void Original_record_is_a_pure_input_ignored_for_a_non_return()
    {
        foreach (var o in new OriginalTaxRecognition?[] { null, new(0), new(1), new(2), new(9) })
            Assert.True(CommercialEffectJudge.Judge(new EffectJudgeInput(CarrierDocumentRole.Invoice, CarrierFlowMode.Direct, Line(1, 0), null, Counter, Untaxed, o)).IsOk);
    }

    [Fact]
    public void Malformed_input_is_refused_not_pending()
    {
        Assert.Equal("REF:" + Inv, Show(CommercialEffectJudge.Judge(null)));
        Assert.Equal("REF:" + Inv, Show(CommercialEffectJudge.Judge(new EffectJudgeInput(CarrierDocumentRole.Invoice, CarrierFlowMode.Direct, Line(1, 0), null, null!, Untaxed))));
        Assert.Equal("REF:" + Inv, Show(CommercialEffectJudge.Judge(new EffectJudgeInput((CarrierDocumentRole)0, CarrierFlowMode.Direct, Line(1, 0), null, Counter, Untaxed))));
        Assert.Equal("REF:" + Inv, Show(CommercialEffectJudge.Judge(new EffectJudgeInput(CarrierDocumentRole.Invoice, (CarrierFlowMode)7, Line(1, 0), null, Counter, Untaxed))));
        foreach (var bad in new[] { Line(0, 0), Line(3, 0), Line(1, 3), Line(1, -1) })
        {
            Assert.Equal("REF:" + Inv, Show(CommercialEffectJudge.Judge(new EffectJudgeInput(CarrierDocumentRole.Invoice, CarrierFlowMode.Separate, bad, Line(1, 0), Counter, Untaxed))));
            Assert.Equal("REF:" + Inv, Show(CommercialEffectJudge.Judge(new EffectJudgeInput(CarrierDocumentRole.Invoice, CarrierFlowMode.Direct, Line(1, 0), bad, Counter, Untaxed))));
        }
        // a missing this line is pending configuration, with or without a snapshot
        Assert.Equal("PEND:" + Cfg, Show(CommercialEffectJudge.Judge(new EffectJudgeInput(CarrierDocumentRole.Invoice, CarrierFlowMode.Direct, null, null, Counter, null))));
    }

    [Fact]
    public void Exhaustive_property_every_result_has_a_closed_code_and_ok_is_only_the_supported_untaxed_cells()
    {
        var lines = new List<MappingLineView?> { null };
        foreach (var rv in new[] { 1, 2 }) foreach (var tx in new[] { 0, 1, 2 }) foreach (var c in new Guid?[] { null, Cogs, Other }) lines.Add(Line(rv, tx, c));
        lines.Add(Line(3, 0)); lines.Add(Line(1, 3));   // malformed lines
        lines.Add(GrossLine(1, 0, null)); lines.Add(GrossLine(1, 0, Guid.NewGuid())); lines.Add(GrossLine(2, 0, null));
        lines.Add(Line(2, 0) with { UnbilledReceivableAccountId = null }); lines.Add(Line(2, 0) with { ReceivableAccountId = Guid.Empty }); lines.Add(Line(2, 0) with { UnbilledReceivableAccountId = Guid.Empty });   // Q10: the delivery's unbilled account and the paired invoice's receivable account must exist; gross presentation without and with its discount account (Q6, Pending for deliveries: see D-353)
        var compound = new TaxRecognitionSnapshot(TaxRecognitionOperation.SalesOutput, true, [new(1, false, [new(TaxA, "VAT", TaxTreatment.Standard, 10m, 5m, true)])]);
        var snaps = new TaxRecognitionSnapshot?[] { null, Untaxed, Standard((TaxA, "VAT")), Standard((TaxA, "VAT"), (TaxB, "LUX")), compound };
        var confs = new TaxTriggerConfirmation?[] { null, TaxTriggerConfirmation.NotConfirmed, new(true, false), new(false, true), new(true, true) };
        var counters = new InventoryIssueCounterState[] { new(false, null), new(true, null), new(true, Cogs), new(true, Other) };
        var seenRefusals = new HashSet<string>(); var seenPendings = new HashSet<string>(); var oks = 0; var oksDelivery = 0; var n = 0;
        foreach (var role in new[] { CarrierDocumentRole.Invoice, CarrierDocumentRole.Delivery }) foreach (var mode in new[] { CarrierFlowMode.Direct, CarrierFlowMode.Separate })
            foreach (var li in lines) foreach (var lp in lines) foreach (var s in snaps) foreach (var cf in confs) foreach (var ct in counters) foreach (var disc in new[] { false, true })
            {
                n++;
                var j = CommercialEffectJudge.Judge(new EffectJudgeInput(role, mode, li, lp, ct, s, null, cf, disc));
                switch (j.Kind)
                {
                    case EffectJudgmentKind.Ok:
                        oks++;
                        Assert.Null(j.Reason);
                        Assert.NotNull(li);
                        Assert.Equal(0, li!.TaxTrigger);                                   // a taxed type never reaches Ok before S4d-7
                        Assert.NotNull(s); Assert.True(s!.Lines.All(l => l.Components.Count == 0));
                        Assert.True(li.CogsAccountId is null || (ct.VersionExists && ct.IssueCounterAccountId == li.CogsAccountId));
                        Assert.Equal(CarrierKind.ThisDocument, j.Carrier!.Revenue.Kind);
                        // the only Ok shapes: a direct-mode invoice on trigger 1, or (S4d-5) the DELIVERY of a separate symmetric pair (both trigger 2) with the unbilled account and the paired receivable account present
                        if (role == CarrierDocumentRole.Invoice) { Assert.Equal(CarrierFlowMode.Direct, mode); Assert.Equal(1, li.RevenueTrigger); }
                        else
                        {
                            oksDelivery++;
                            Assert.Equal(CarrierDocumentRole.Delivery, role); Assert.Equal(CarrierFlowMode.Separate, mode);
                            Assert.Equal(2, li.RevenueTrigger); Assert.Equal(2, lp!.RevenueTrigger);
                            Assert.NotNull(li.UnbilledReceivableAccountId); Assert.NotEqual(Guid.Empty, li.UnbilledReceivableAccountId!.Value); Assert.NotEqual(Guid.Empty, lp.ReceivableAccountId);
                        }
                        Assert.Equal(CarrierKind.NoEvent, j.Carrier.Tax.Kind);
                        Assert.False(disc && li.DiscountPresentation == 1 && li.DiscountAccountId is null);   // plan Q6: a discount with a gross mapping lacking its account is never Ok   // (invoice: refused; delivery: pending configuration)
                        break;
                    case EffectJudgmentKind.Pending: Assert.Contains(j.Reason!, CommercialEffectReasons.Pendings); seenPendings.Add(j.Reason!); break;
                    case EffectJudgmentKind.Refused: Assert.Contains(j.Reason!, CommercialEffectReasons.Refusals); seenRefusals.Add(j.Reason!); break;
                    default: Assert.Fail("kind"); break;
                }
                // the timing refusal only ever comes from a separate-mode invoice
                // the Q6 refusal comes only from a direct-mode invoice carrying revenue, with a discount, on a gross mapping without a discount account; and every such document is refused (never pending, never Ok)
                if (j.Reason == DiscMissing) { Assert.Equal(CarrierDocumentRole.Invoice, role); Assert.Equal(CarrierFlowMode.Direct, mode); Assert.True(disc); Assert.Equal(1, li!.RevenueTrigger); Assert.Equal((1, (Guid?)null), (li.DiscountPresentation, li.DiscountAccountId)); }
                if (disc && role == CarrierDocumentRole.Invoice && mode == CarrierFlowMode.Direct && li is { RevenueTrigger: 1, DiscountPresentation: 1, DiscountAccountId: null } && j.Reason != Inv)
                {
                    var cogsRefusal = li.CogsAccountId is not null && !(ct.VersionExists && ct.IssueCounterAccountId == li.CogsAccountId);
                    if (!cogsRefusal) Assert.Equal("REF:" + DiscMissing, Show(j));   // refused whatever else is pending (tax, snapshot, confirmation)
                }
                if (j.Reason == Tim) { Assert.Equal(CarrierDocumentRole.Invoice, role); Assert.Equal(CarrierFlowMode.Separate, mode); Assert.Equal(1, li!.RevenueTrigger); Assert.Equal(1, lp!.RevenueTrigger); }
            }
        Assert.True(oks > 0); Assert.True(oksDelivery > 0); Assert.True(n > 10000);
        // completeness both ways: every listed code is reachable, none is outside the lists
        // every pending code is reachable except the return-only one (this judge never judges a return)
        Assert.True(seenPendings.SetEquals(CommercialEffectReasons.Pendings.Where(c => c != "tax_original_recognition_missing")), string.Join(",", seenPendings));
        Assert.True(seenRefusals.SetEquals(CommercialEffectReasons.Refusals), string.Join(",", seenRefusals));
        Assert.True(seenPendings.IsSubsetOf(CommercialEffectReasons.Pendings));
        Assert.Equal(CommercialEffectReasons.Refusals.Count, CommercialEffectReasons.Refusals.Distinct().Count());
        Assert.Equal(CommercialEffectReasons.Pendings.Count, CommercialEffectReasons.Pendings.Distinct().Count());
        Assert.Empty(CommercialEffectReasons.Refusals.Intersect(CommercialEffectReasons.Pendings));
    }

    [Fact]
    public void Plan_Q6_a_discount_on_a_gross_mapping_without_its_discount_account_is_refused_only_for_the_posting_shape_and_the_net_presentation_is_untouched()
    {
        const string DiscMissing = CommercialEffectReasons.DiscountAccountMissing;
        EffectJudgment J(MappingLineView? line, bool discount, CarrierDocumentRole role = CarrierDocumentRole.Invoice, CarrierFlowMode mode = CarrierFlowMode.Direct, MappingLineView? paired = null, InventoryIssueCounterState? counter = null) =>
            CommercialEffectJudge.Judge(new EffectJudgeInput(role, mode, line, paired, counter ?? Counter, Untaxed, null, null, discount));
        var account = Guid.NewGuid();
        // hand-written table: (line, document has a discount) -> result for a direct-mode invoice on invoice-based revenue
        Assert.Equal("REF:" + DiscMissing, Show(J(GrossLine(1, 0, null), true)));         // gross, no account, a discount: refused
        Assert.Equal("OK", Show(J(GrossLine(1, 0, null), false)));                         // gross, no account, no discount: nothing to post as a discount
        Assert.Equal("OK", Show(J(GrossLine(1, 0, account), true)));                       // gross with its account: fine
        Assert.Equal("OK", Show(J(Line(1, 0), true)));                                     // net presentation: allowed whatever the discount
        // refused beats pending: a refusal wins over a tax pending of the same document, and the earlier refusals keep their precedence
        Assert.Equal("REF:" + DiscMissing, Show(J(GrossLine(1, 1, null), true)));          // tax trigger 1 (pending otherwise)
        Assert.Equal("REF:" + Inv, Show(J(GrossLine(1, 0, null), true, paired: Line(3, 0))));                                  // malformed input first
        Assert.Equal("REF:" + "cogs_clearing_not_supported", Show(J(GrossLine(1, 0, null, Other), true)));                    // COGS equality before Q6
        // not the posting shape: a delivery, a separate-mode document and a delivery-based line never reach Q6
        Assert.Equal("PEND:" + RM, Show(J(GrossLine(1, 0, null), true, CarrierDocumentRole.Delivery)));
        Assert.Equal("PEND:" + Cfg, Show(J(GrossLine(1, 0, null), true, mode: CarrierFlowMode.Separate)));
        Assert.Equal("PEND:" + Unr, Show(J(GrossLine(2, 0, null), true)));                  // direct invoice on delivery-based revenue: unresolved, not a discount refusal
        // the timing refusal keeps its place before Q6 for a separate invoice
        Assert.Equal("REF:" + Tim, Show(J(GrossLine(1, 0, null), true, mode: CarrierFlowMode.Separate, paired: Line(1, 0))));
        // the code is a refusal with AR and EN texts (parity test above) and is not a pending reason
        Assert.Contains(DiscMissing, CommercialEffectReasons.Refusals); Assert.DoesNotContain(DiscMissing, CommercialEffectReasons.Pendings);
    }

    [Fact]
    public void Effective_line_is_the_highest_approved_version_and_ambiguity_fails_closed()
    {
        MappingVersionView V(int n, params MappingLineView[] ls) => new(Guid.NewGuid(), n, Guid.NewGuid(), null, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UnixEpoch, Guid.NewGuid(), DateTimeOffset.UnixEpoch, "h", ls);
        var a = Line(1, 0); var b = Line(2, 0);
        Assert.Null(CommercialEffectJudge.EffectiveLine(null, "sales_invoice"));
        Assert.Null(CommercialEffectJudge.EffectiveLine([], "sales_invoice"));
        Assert.Null(CommercialEffectJudge.EffectiveLine([V(1, a)], null));
        Assert.Same(a, CommercialEffectJudge.EffectiveLine([V(1, b), V(2, a)], "sales_invoice"));
        Assert.Same(a, CommercialEffectJudge.EffectiveLine([V(2, a), V(1, b)], "sales_invoice"));
        // the highest version has no line for the type: the older version is NOT consulted
        Assert.Null(CommercialEffectJudge.EffectiveLine([V(1, b), V(2, a)], "delivery_note"));
        Assert.Null(CommercialEffectJudge.EffectiveLine([V(1, a), V(1, b)], "sales_invoice"));
        Assert.Null(CommercialEffectJudge.EffectiveLine([V(3, a), V(3, b)], "sales_invoice"));
        Assert.Null(CommercialEffectJudge.EffectiveLine([V(1, a, a)], "sales_invoice"));   // two lines of one type in the highest version: ambiguous, no exception
    }

    private static string Rel(string f) => Path.GetRelativePath(Root(), f).Replace('\\', '/');
    private static string Root() { var d = new DirectoryInfo(AppContext.BaseDirectory); while (d is not null && !Directory.Exists(Path.Combine(d.FullName, "src", "backend"))) d = d.Parent; return Path.Combine(d!.FullName, "src", "backend"); }
    private static bool IsJudge(string f) => Rel(f) == "Hasm.Infrastructure/CommercialAccounting/CommercialEffectJudge.cs";
    private static bool IsService(string f) => Rel(f) == "Hasm.Infrastructure/CommercialAccounting/CommercialAccountingService.cs";

    [Fact]
    public void Delivery_event_is_judged_only_for_a_symmetric_pair_with_the_Q10_accounts_and_the_invoice_side_stays_disabled()
    {
        // OK cell and the invoice-side cell, hand-written from the owner text (D-350 Q9, Q10): delivery (D/s/2/2) is judged, invoice (I/s/2/2) is the S4d-6 reconciliation and stays disabled
        Assert.Equal("OK", Show(Run('D', 's', 2, 2)));
        Assert.Equal("PEND:" + Dis, Show(Run('I', 's', 2, 2)));
        // asymmetric or absent pair: nothing posts
        Assert.Equal("PEND:" + Unr, Show(Run('D', 's', 2, 1)));
        Assert.Equal("PEND:" + Cfg, Show(Run('D', 's', 2, null)));
        // Q10: the delivery's unbilled account and the paired invoice's receivable account must exist, else pending configuration
        EffectJudgment J(MappingLineView thisLine, MappingLineView? paired) => CommercialEffectJudge.Judge(new EffectJudgeInput(CarrierDocumentRole.Delivery, CarrierFlowMode.Separate, thisLine, paired, Counter, Untaxed));
        Assert.True(J(Line(2, 0), Line(2, 0)).IsOk);
        Assert.Equal("PEND:" + Cfg, Show(J(Line(2, 0) with { UnbilledReceivableAccountId = null }, Line(2, 0))));
        Assert.Equal("PEND:" + Cfg, Show(J(Line(2, 0) with { UnbilledReceivableAccountId = Guid.Empty }, Line(2, 0))));
        Assert.Equal("PEND:" + Cfg, Show(J(Line(2, 0), Line(2, 0) with { ReceivableAccountId = Guid.Empty })));
        // a delivery never carries the Q6 invoice REFUSAL (no invented refusal): a discount on a gross mapping without a discount account is PENDING configuration, without a discount or with the account it is Ok
        var gross = GrossLine(2, 0, null);
        Assert.Equal("PEND:" + Cfg, Show(CommercialEffectJudge.Judge(new EffectJudgeInput(CarrierDocumentRole.Delivery, CarrierFlowMode.Separate, gross, Line(2, 0), Counter, Untaxed, DocumentHasDiscount: true))));
        Assert.True(CommercialEffectJudge.Judge(new EffectJudgeInput(CarrierDocumentRole.Delivery, CarrierFlowMode.Separate, gross, Line(2, 0), Counter, Untaxed, DocumentHasDiscount: false)).IsOk);
        Assert.True(CommercialEffectJudge.Judge(new EffectJudgeInput(CarrierDocumentRole.Delivery, CarrierFlowMode.Separate, GrossLine(2, 0, Guid.NewGuid()), Line(2, 0), Counter, Untaxed, DocumentHasDiscount: true)).IsOk);
        // refusals still take precedence over the delivery judgment: COGS equality
        Assert.Equal("REF:cogs_clearing_not_supported", Show(Run('D', 's', 2, 2, 0, Cogs, new InventoryIssueCounterState(true, Other))));
        // taxed deliveries never reach Ok before S4d-7
        Assert.False(Run('D', 's', 2, 2, 2, snap: Standard((TaxA, "VAT")), conf: new TaxTriggerConfirmation(true, true)).IsOk);
    }

    [Fact]
    public void Timing_code_has_one_definition_and_the_judge_is_inert_pure_and_read_only()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "backend"))) dir = dir.Parent;
        Assert.NotNull(dir);
        var sep = Path.DirectorySeparatorChar;
        var all = Directory.GetFiles(Path.Combine(dir!.FullName, "src", "backend"), "*.cs", SearchOption.AllDirectories).Where(f => !f.Contains($"{sep}obj{sep}") && !f.Contains($"{sep}bin{sep}")).ToList();
        // ONE definition of each code literal
        foreach (var code in new[] { "cogs_revenue_timing_unproven", "cogs_issue_counter_unknown", "cogs_clearing_not_supported" })
        {
            var defs = all.Where(f => File.ReadAllLines(f).Any(l => l.Contains("const string") && l.Contains($"\"{code}\""))).ToList();
            Assert.Single(defs); Assert.EndsWith("CommercialEffectJudge.cs", defs[0]);
        }
        Assert.Equal(Tim, CommercialEffectReasons.CogsRevenueTimingUnproven);
        Assert.Equal("cogs_issue_counter_unknown", CommercialEffectReasons.CogsIssueCounterUnknown);
        Assert.Equal("cogs_clearing_not_supported", CommercialEffectReasons.CogsClearingNotSupported);
        // INERT: no production source other than the judge refers to it, except the S4a service, which uses only the shared equality
        // S4d-4: the registered seam implementation (CommercialRevenueAccountingEffect) is the ONE additional referrer, and it is the only one
        var referrers = new List<string>();
        foreach (var f in all.Where(f => !IsJudge(f)))
        {
            var text = File.ReadAllText(f);
            if (Rel(f) == "Hasm.Infrastructure/CommercialAccounting/CommercialRevenueAccountingEffect.cs") { referrers.Add(Rel(f)); continue; }
            // S4d3-5d: the inventory accounting service reads the effective mapping line for the pairing check: it may use EffectiveLine ONLY (never the judge, its input or its result)
            if (Rel(f) == "Hasm.Infrastructure/Inventory/InventoryAccounting.cs")
            {
                foreach (var sym in new[] { "CommercialEffectJudge.Judge(", "EffectJudgeInput", "EffectJudgment", "JudgeCogsEquality" }) Assert.False(text.Contains(sym, StringComparison.Ordinal), $"{f} refers to {sym}");
                referrers.Add(Rel(f)); continue;
            }
            // S4d3-5h: the shape-1 reclass effect facts reader (exact path) reads the effective mapping line like the inventory accounting service: EffectiveLine ONLY, never the judge, its input or result
            if (Rel(f) == "Hasm.Infrastructure/CommercialAccounting/CommercialCogsReclassEffect.cs")
            {
                foreach (var sym in new[] { "CommercialEffectJudge.Judge(", "EffectJudgeInput", "EffectJudgment", "JudgeCogsEquality" }) Assert.False(text.Contains(sym, StringComparison.Ordinal), $"{f} refers to {sym}");
                referrers.Add(Rel(f)); continue;
            }
            foreach (var sym in new[] { "CommercialEffectJudge.Judge(", "CommercialEffectJudge.EffectiveLine", "EffectJudgeInput", "EffectJudgment" })
                Assert.False(text.Contains(sym, StringComparison.Ordinal), $"{f} refers to {sym}");
            if (!IsService(f)) Assert.DoesNotContain("CommercialEffectJudge", text);
        }
        Assert.Equal(["Hasm.Infrastructure/CommercialAccounting/CommercialCogsReclassEffect.cs", "Hasm.Infrastructure/CommercialAccounting/CommercialRevenueAccountingEffect.cs", "Hasm.Infrastructure/Inventory/InventoryAccounting.cs"], referrers.Order(StringComparer.Ordinal).ToList());
        var svc = File.ReadAllText(Path.Combine(dir.FullName, "src", "backend", "Hasm.Infrastructure", "CommercialAccounting", "CommercialAccountingService.cs"));
        Assert.Equal(1, svc.Split("CommercialEffectJudge").Length - 1);   // the identifier occurs exactly once in the service ...
        Assert.Equal(1, svc.Split("CommercialEffectJudge.JudgeCogsEquality(").Length - 1);   // ... and that occurrence is the shared equality call
        Assert.Contains("CommercialEffectJudge.JudgeCogsEquality(", svc);
        // no approval or document service refers to the judge (the seam implementation does, through the registered ICommercialAccountingEffect only)
        Assert.DoesNotContain(all, f => f.Contains("CommercialDocumentService", StringComparison.Ordinal) && File.ReadAllText(f).Contains("CommercialEffect", StringComparison.Ordinal));
        var own = File.ReadAllText(Path.Combine(dir.FullName, "src", "backend", "Hasm.Infrastructure", "CommercialAccounting", "CommercialEffectJudge.cs"));
        foreach (var banned in new[] { "System.IO", "DateTime", "Npgsql", "SELECT ", "INSERT ", "UPDATE ", "DELETE ", "Random", "async " }) Assert.DoesNotContain(banned, own);
    }
}
