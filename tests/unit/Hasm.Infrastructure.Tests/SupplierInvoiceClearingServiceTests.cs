using Hasm.Infrastructure.PurchaseAccounting;
using Hasm.Infrastructure.Purchasing;

namespace Hasm.Infrastructure.Tests;

/// <summary>CP-4a clearing orchestration: gate order (tax E-2, date E-5, matcher, partial policy E-7), concurrency and shared caps through the in-memory register double (invariants of the S6 revision 6 design; the SQL is not executed).</summary>
public class SupplierInvoiceClearingServiceTests
{
    private static readonly Guid Sup = Guid.NewGuid(), Grni = Guid.NewGuid(), Ctl = Guid.NewGuid();
    private static readonly ValidatedSupplierLiabilityAccount CtlV = new(Ctl, Sup, Guid.NewGuid());
    private static readonly ClearingPeriod March = new(new(2026, 3, 1), new(2026, 3, 31), true);
    private static readonly Dictionary<Guid, TaxDeclaration> NoTaxes = new();

    private static InMemoryClearingRegister Reg(out Guid doc, decimal qty = 10m, decimal val = 1000m, decimal tax = 0m, Guid? taxId = null)
    {
        var r = new InMemoryClearingRegister(); doc = Guid.NewGuid();
        r.Add(new(doc, 1, Sup, qty, val, tax, taxId, new ReceiptRecognitionFact(doc, new(2026, 3, 5), March)));
        return r;
    }
    private static SupplierInvoiceClearingRequest Q(Guid inv, Guid doc, decimal qty, decimal net, decimal tax = 0m, DateOnly? clearing = null) =>
        new(inv, new(Sup, "USD", null, 2, [new(doc, 1, qty, net, tax, 1)]), new(2026, 3, 1), clearing ?? new(2026, 3, 10), March, new(2026, 3, 10), Grni, CtlV, NoTaxes, "USD");

    [Fact]
    public void Final_invoice_is_planned_and_written_once()
    {
        var reg = Reg(out var doc); var svc = new SupplierInvoiceClearingService(reg, new UnconfiguredExpectedTaxSource());
        var p = svc.Plan(Q(Guid.NewGuid(), doc, 10m, 1000m));
        Assert.True(p.Accepted);
        var rows = p.Plan!.ToRows(Guid.NewGuid());
        Assert.True(reg.Append(rows, p.Plan.Snapshots).Appended);
        Assert.Equal(1000m, reg.Rows.Sum(x => x.GrniDebit)); Assert.True(rows[0].IsFinalResidual); Assert.Equal(Grni, rows[0].GrniAccountId);
    }

    [Fact]
    public void Partial_clearing_is_refused_by_default_and_accepted_in_the_verified_untaxed_mode()
    {
        var reg = Reg(out var doc);
        Assert.Equal(ClearingServiceRefusal.PartialInvoicePolicyNotVerified, new SupplierInvoiceClearingService(reg, new UnconfiguredExpectedTaxSource()).Plan(Q(Guid.NewGuid(), doc, 4m, 400m)).RefusalCode);
        Assert.True(SupplierInvoiceClearingService.ForUnverifiedPartialModeTestsOnly(reg, new UnconfiguredExpectedTaxSource()).Plan(Q(Guid.NewGuid(), doc, 4m, 400m)).Accepted);
    }

    [Fact]
    public void Taxed_line_is_refused_while_no_tax_source_exists_even_when_the_order_tax_matches()
    {
        var tax = Guid.NewGuid(); var reg = Reg(out var doc, tax: 150m, taxId: tax);
        var svc = new SupplierInvoiceClearingService(reg, new UnconfiguredExpectedTaxSource());
        Assert.Equal(ExpectedTaxRefusal.SourceNotConfigured, svc.Plan(Q(Guid.NewGuid(), doc, 10m, 1000m, 150m)).RefusalCode);
    }

    private sealed class AgreeingSource : IExpectedTaxSource { public ExpectedTaxResult Resolve(ExpectedTaxRequest r) => new(r.InvoiceBaseTax, "ev", null); }

    [Fact]
    public void Partial_taxed_clearing_is_refused_in_every_mode()
    {
        var tax = Guid.NewGuid(); var acc = Guid.NewGuid(); var reg = Reg(out var doc, tax: 150m, taxId: tax);
        var q = Q(Guid.NewGuid(), doc, 4m, 400m, 60m) with { Taxes = new Dictionary<Guid, TaxDeclaration> { [tax] = new(TaxRecoverability.FullyRecoverable, acc) } };
        var r = SupplierInvoiceClearingService.ForUnverifiedPartialModeTestsOnly(reg, new AgreeingSource()).Plan(q);
        Assert.Equal(ClearingServiceRefusal.PartialInvoiceTaxPolicyUnresolved, r.RefusalCode);
    }

    [Fact]
    public void Clearing_before_the_receipt_recognition_is_refused_before_the_matcher_runs()
    {
        var reg = Reg(out var doc);
        var r = new SupplierInvoiceClearingService(reg, new UnconfiguredExpectedTaxSource()).Plan(Q(Guid.NewGuid(), doc, 10m, 1m, clearing: new(2026, 3, 4)));
        Assert.Equal(ClearingDateRefusal.ClearingBeforeReceiptRecognition, r.RefusalCode); // net 1 would be refused by the matcher: the date rule answers first
    }

    [Fact] public void Unknown_receipt_is_refused_by_the_date_rule_fail_closed() => Assert.Equal(ClearingDateRefusal.ReceiptRecognitionUnknown, new SupplierInvoiceClearingService(Reg(out _), new UnconfiguredExpectedTaxSource()).Plan(Q(Guid.NewGuid(), Guid.NewGuid(), 10m, 1000m)).RefusalCode);

    [Fact]
    public void Value_differences_stay_refused_no_tolerance_no_write_off()
    {
        var reg = Reg(out var doc);
        Assert.Equal(SupplierInvoiceRefusal.ValueDiffersFromReceiptValuation, new SupplierInvoiceClearingService(reg, new UnconfiguredExpectedTaxSource()).Plan(Q(Guid.NewGuid(), doc, 10m, 1000.01m)).RefusalCode);
    }

    [Fact]
    public void Two_plans_from_the_same_facts_cannot_both_write()
    {
        var reg = Reg(out var doc); var svc = SupplierInvoiceClearingService.ForUnverifiedPartialModeTestsOnly(reg, new UnconfiguredExpectedTaxSource());
        var a = svc.Plan(Q(Guid.NewGuid(), doc, 6m, 600m)).Plan!; var b = svc.Plan(Q(Guid.NewGuid(), doc, 6m, 600m)).Plan!;
        Assert.True(reg.Append(a.ToRows(Guid.NewGuid()), a.Snapshots).Appended);
        Assert.Equal(ClearingServiceRefusal.RegisterChangedConcurrently, reg.Append(b.ToRows(Guid.NewGuid()), b.Snapshots).RefusalCode);
        Assert.Equal(600m, reg.Rows.Sum(x => x.GrniDebit));
        // after re-planning from fresh facts the over-quantity is refused by the matcher, not by luck
        Assert.Equal(SupplierInvoiceRefusal.QuantityExceedsReceived, svc.Plan(Q(Guid.NewGuid(), doc, 6m, 600m)).RefusalCode);
    }

    [Fact]
    public void Parallel_writers_of_the_same_snapshot_commit_exactly_one()
    {
        var reg = Reg(out var doc); var svc = SupplierInvoiceClearingService.ForUnverifiedPartialModeTestsOnly(reg, new UnconfiguredExpectedTaxSource());
        var plans = Enumerable.Range(0, 16).Select(_ => svc.Plan(Q(Guid.NewGuid(), doc, 10m, 1000m)).Plan!).ToList();
        var ok = 0; Parallel.ForEach(plans, p => { if (reg.Append(p.ToRows(Guid.NewGuid()), p.Snapshots).Appended) Interlocked.Increment(ref ok); });
        Assert.Equal(1, ok); Assert.Equal(1000m, reg.Rows.Sum(x => x.GrniDebit));
    }

    [Fact]
    public void Return_kind_rows_share_the_caps_with_invoice_rows_once_the_kind_is_enabled_and_are_refused_until_then()
    {
        var reg = Reg(out var doc); var ret = new ClearingRow(Guid.NewGuid(), 1, ClearingKind.UninvoicedReturn, doc, 1, 4m, 400m, 0m, null, false, 2, Grni, Guid.NewGuid());
        Assert.Equal(ClearingServiceRefusal.KindNotEnabled, reg.Append([ret], []).RefusalCode);
        reg.ReturnKindEnabled = true;
        Assert.True(reg.Append([ret], []).Appended);
        var svc = SupplierInvoiceClearingService.ForUnverifiedPartialModeTestsOnly(reg, new UnconfiguredExpectedTaxSource());
        Assert.Equal(SupplierInvoiceRefusal.QuantityExceedsReceived, svc.Plan(Q(Guid.NewGuid(), doc, 7m, 700m)).RefusalCode);
        var ok = svc.Plan(Q(Guid.NewGuid(), doc, 6m, 600m));
        Assert.True(ok.Accepted); Assert.True(ok.Plan!.Clearing.Lines[0].IsFinalResidual); Assert.Equal(600m, ok.Plan.Clearing.Lines[0].GrniDebit);
    }

    [Fact]
    public void Uuid_comparer_is_the_big_endian_byte_order_and_agrees_with_the_runtime_guid_order()
    {
        for (var i = 0; i < 2000; i++)
        {
            var x = Guid.NewGuid(); var y = Guid.NewGuid();
            var byBytes = x.ToByteArray(bigEndian: true).AsSpan().SequenceCompareTo(y.ToByteArray(bigEndian: true));
            Assert.Equal(Math.Sign(byBytes), Math.Sign(PgUuidComparer.Instance.Compare(x, y)));
            Assert.Equal(Math.Sign(x.CompareTo(y)), Math.Sign(PgUuidComparer.Instance.Compare(x, y)));
            Assert.Equal(string.CompareOrdinal(x.ToString(), y.ToString()) switch { < 0 => -1, > 0 => 1, _ => 0 }, Math.Sign(PgUuidComparer.Instance.Compare(x, y)));
        }
    }

    [Fact]
    public void Descending_receipt_order_is_refused_by_the_register_double()
    {
        var reg = new InMemoryClearingRegister(); var lo = Guid.Parse("00000000-0001-0000-0000-000000000000"); var hi = Guid.Parse("00000001-0000-0000-0000-000000000000");
        reg.Add(new(lo, 1, Sup, 1m, 10m, 0m, null, null)); reg.Add(new(hi, 1, Sup, 1m, 10m, 0m, null, null));
        var inv = Guid.NewGuid(); var j = Guid.NewGuid();
        ClearingRow Row(Guid d, int no) => new(inv, no, ClearingKind.Invoice, d, 1, 1m, 10m, 0m, null, true, 2, Grni, j);
        Assert.Equal("rows_not_in_ascending_receipt_line_order", reg.Append([Row(hi, 1), Row(lo, 2)], []).RefusalCode);
        Assert.True(reg.Append([Row(lo, 1), Row(hi, 2)], []).Appended);
    }

    [Fact]
    public void Multi_line_invoice_plan_rows_follow_the_postgresql_order()
    {
        var reg = new InMemoryClearingRegister(); var a = Guid.Parse("00000001-0000-0000-0000-000000000000"); var b = Guid.Parse("00000000-0001-0000-0000-000000000000");
        foreach (var d in new[] { a, b }) reg.Add(new(d, 1, Sup, 1m, 10m, 0m, null, new ReceiptRecognitionFact(d, new(2026, 3, 1), March)));
        var q = new SupplierInvoiceClearingRequest(Guid.NewGuid(), new(Sup, "USD", null, 2, [new(a, 1, 1m, 10m, 0m, 1), new(b, 1, 1m, 10m, 0m, 2)]), new(2026, 3, 1), new(2026, 3, 10), March, new(2026, 3, 10), Grni, CtlV, NoTaxes, "USD");
        var p = new SupplierInvoiceClearingService(reg, new UnconfiguredExpectedTaxSource()).Plan(q).Plan!;
        Assert.True(reg.Append(p.ToRows(Guid.NewGuid()), p.Snapshots).Appended);
        Assert.Equal([b, a], reg.Rows.Select(r => r.ReceiptDocumentId).ToArray()); Assert.Equal([2, 1], reg.Rows.Select(r => r.ClearingLineNo).ToArray()); // the real invoice line numbers travel with the rows (L-2) // b (00000000-0001...) sorts before a (00000001-...) in uuid order
    }

    [Fact] public void Unverified_partial_mode_cannot_be_selected_by_the_public_constructor() =>
        Assert.Throws<ArgumentException>(() => new SupplierInvoiceClearingService(Reg(out _), new UnconfiguredExpectedTaxSource(), PartialInvoiceMode.UntaxedVerified));

    [Fact]
    public void Invoice_line_numbers_must_be_positive_and_unique()
    {
        var reg = Reg(out var doc); var svc = new SupplierInvoiceClearingService(reg, new UnconfiguredExpectedTaxSource());
        var zero = Q(Guid.NewGuid(), doc, 10m, 1000m) with { Invoice = new(Sup, "USD", null, 2, [new(doc, 1, 10m, 1000m, 0m)]) };
        Assert.Equal(ClearingServiceRefusal.InvoiceLineNumberInvalid, svc.Plan(zero).RefusalCode);
        var dup = Q(Guid.NewGuid(), doc, 10m, 1000m) with { Invoice = new(Sup, "USD", null, 2, [new(doc, 1, 5m, 500m, 0m, 1), new(Guid.NewGuid(), 1, 5m, 500m, 0m, 1)]) };
        Assert.Equal(ClearingServiceRefusal.InvoiceLineNumberInvalid, svc.Plan(dup).RefusalCode);
    }
}
