namespace Hasm.Infrastructure.Purchasing;

/// <summary>Stable refusal codes of the expected-tax source (owner decision E-2, D-602, V-18, OR-19).</summary>
public static class ExpectedTaxRefusal
{
    /// <summary>No authoritative tax source is configured. The legal expected tax of a supplier invoice line is NOT derivable from the sealed order tax or a proportional receipt share (E-2), so the matching refuses instead of guessing.</summary>
    public const string SourceNotConfigured = "expected_tax_source_not_configured";
    /// <summary>A configured authoritative source disagrees with the invoice tax (E-2: the sealed order tax is not the authority, so this is NOT <c>tax_differs_from_order</c>).</summary>
    public const string DiffersFromExpectedSource = "tax_differs_from_expected_source";
    /// <summary>A source answered without a usable result (threw, returned nothing, a negative tax, or no evidence reference for the immutable snapshot). A seam never accepts an answer it cannot evidence: fail closed.</summary>
    public const string SourceAnswerUnusable = "expected_tax_source_answer_unusable";
}

/// <summary>What the source is asked about: one cleared receipt line of one supplier invoice line.</summary>
public sealed record ExpectedTaxRequest(Guid ReceiptDocumentId, int ReceiptLineNo, Guid? TaxId, decimal InvoiceBaseNet, decimal InvoiceBaseTax, DateOnly TaxPoint);

/// <summary>Either the authoritative expected tax (and whether the invoice tax is accepted) or a stable refusal code. A resolved result carries an evidence reference that an immutable snapshot can store.</summary>
public sealed record ExpectedTaxResult(decimal? ExpectedTax, string? EvidenceRef, string? RefusalCode)
{
    public bool Resolved => RefusalCode is null && ExpectedTax is not null;
    public static ExpectedTaxResult Refuse(string code) => new(null, null, code);
}

/// <summary>
/// The E-2 port: the ONLY place an authoritative expected tax can come from (effective-dated jurisdictional rule, tax point, recoverable versus non-recoverable split, approved rounding). No implementation exists because no evidence has been
/// supplied (OR-19, V-18 PENDING-EVIDENCE): the only implementation shipped is <see cref="UnconfiguredExpectedTaxSource"/>, which refuses. No Syrian tax rate or rounding rule is invented anywhere. INERT, not registered.
/// </summary>
public interface IExpectedTaxSource
{
    ExpectedTaxResult Resolve(ExpectedTaxRequest request);
}

/// <summary>Fail-closed default: always refuses with <see cref="ExpectedTaxRefusal.SourceNotConfigured"/>.</summary>
public sealed class UnconfiguredExpectedTaxSource : IExpectedTaxSource
{
    public ExpectedTaxResult Resolve(ExpectedTaxRequest request) => ExpectedTaxResult.Refuse(ExpectedTaxRefusal.SourceNotConfigured);
}

/// <summary>
/// The gate applied to an invoice BEFORE the matcher: a line that carries or expects any tax (invoice tax above zero, a declared tax id, or an expected tax on the receipt facts) needs a resolved source answer; an untaxed line
/// (no tax anywhere) needs none. A configured source must agree with the matcher's expected tax and the invoice tax, otherwise the invoice is refused: a valid supplier invoice is never forced into an unsupported cap, it is refused.
/// </summary>
public static class ExpectedTaxGate
{
    public static string? Check(SupplierInvoiceInput invoice, IReadOnlyList<ReceiptLineFacts> receipts, IExpectedTaxSource source, DateOnly taxPoint)
    {
        foreach (var l in invoice.Lines)
        {
            var r = receipts.FirstOrDefault(x => x.ReceiptDocumentId == l.ReceiptDocumentId && x.LineNo == l.ReceiptLineNo);
            var taxed = l.BaseTax > 0m || (r is not null && (r.ExpectedTax > 0m || r.TaxId is not null));
            if (!taxed) continue;
            ExpectedTaxResult? a;
            try { a = source.Resolve(new(l.ReceiptDocumentId, l.ReceiptLineNo, r?.TaxId, l.BaseNet, l.BaseTax, taxPoint)); }
            catch (Exception) { return ExpectedTaxRefusal.SourceAnswerUnusable; }
            if (a is null) return ExpectedTaxRefusal.SourceAnswerUnusable;
            if (!a.Resolved) return a.RefusalCode ?? ExpectedTaxRefusal.SourceNotConfigured;
            if (a.ExpectedTax < 0m || string.IsNullOrWhiteSpace(a.EvidenceRef)) return ExpectedTaxRefusal.SourceAnswerUnusable;
            if (a.ExpectedTax != l.BaseTax) return ExpectedTaxRefusal.DiffersFromExpectedSource;
        }
        return null;
    }
}
