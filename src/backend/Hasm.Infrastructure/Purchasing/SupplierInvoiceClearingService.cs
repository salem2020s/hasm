using Hasm.Infrastructure.PurchaseAccounting;
namespace Hasm.Infrastructure.Purchasing;

/// <summary>
/// PostgreSQL orders <c>uuid</c> by memcmp of its 16 bytes in the textual (big-endian) order. This comparer states that order explicitly and independently of any .NET detail (SQL Server, for instance, orders differently); the register's ascending
/// write order (the lock order promise of the S6 SQL: ascending receipt document, receipt line) is produced with it. A test pins that it agrees with <see cref="Guid.CompareTo(Guid)"/> of the current runtime (it does, today).
/// </summary>
public sealed class PgUuidComparer : IComparer<Guid>
{
    public static readonly PgUuidComparer Instance = new();
    public int Compare(Guid x, Guid y) => x.ToByteArray(bigEndian: true).AsSpan().SequenceCompareTo(y.ToByteArray(bigEndian: true));
}

public enum ClearingKind { Invoice = 1, UninvoicedReturn = 2 }

/// <summary>Stable refusal codes added by the clearing service (the matcher keeps its own <see cref="SupplierInvoiceRefusal"/> codes).</summary>
public static class ClearingServiceRefusal
{
    /// <summary>Owner decision E-7 (D-607), V-47: a partial (non-final) clearing is refused while the partial-invoice policy is not verified.</summary>
    public const string PartialInvoicePolicyNotVerified = "partial_invoice_policy_not_verified";
    /// <summary>E-7 with E-2/V-18: a partial clearing that carries or expects tax stays refused until the tax source and allocation rule exist.</summary>
    public const string PartialInvoiceTaxPolicyUnresolved = "partial_invoice_tax_policy_unresolved";
    /// <summary>The register changed between planning and writing (another invoice, return or approval cleared the same receipt line): re-plan from fresh facts, never overwrite.</summary>
    public const string RegisterChangedConcurrently = "clearing_register_changed_concurrently";
    /// <summary>TEST-DOUBLE code only (the in-memory register): the real writer is the S6 SQL, which raises its own messages. Not part of the client contract.</summary>
    public const string CapExceeded = "clearing_cap_exceeded";
    public const string KindNotEnabled = "return_kind_not_enabled";
    /// <summary>TEST-DOUBLE code only (see <see cref="CapExceeded"/>).</summary>
    public const string ReceiptFactsMissing = "receipt_facts_missing";
    /// <summary>Review L-2: every invoice line carries its real, positive, unique line number (the register binds <c>clearing_line_no</c> to the sealed invoice line).</summary>
    public const string InvoiceLineNumberInvalid = "invoice_line_number_invalid";
}

/// <summary>One row of the (future) append-only clearing register, one per cleared receipt line per clearing document line (S6 revision 6 shape). <c>Kind</c> is explicit (E-1); both kinds consume the SAME caps.</summary>
public sealed record ClearingRow(Guid ClearingDocumentId, int ClearingLineNo, ClearingKind Kind, Guid ReceiptDocumentId, int ReceiptLineNo, decimal Quantity, decimal GrniDebit, decimal TaxDebit, Guid? TaxId,
    bool IsFinalResidual, int MinorUnits, Guid GrniAccountId, Guid JournalEntryId);

/// <summary>Read port: the receipt line facts, with the cleared and returned figures summed over ALL kinds of the register (shared caps), plus the receipt recognition dates (E-5).</summary>
public interface IClearingFactsReader
{
    IReadOnlyList<ReceiptLineFacts> ReadReceiptFacts(IReadOnlyCollection<(Guid ReceiptDocumentId, int LineNo)> keys);
    IReadOnlyList<ReceiptRecognitionFact> ReadReceiptRecognition(IReadOnlyCollection<Guid> receiptDocumentIds);
}

/// <summary>What the plan read for one receipt line: the writer refuses the append when the register no longer shows exactly this (optimistic concurrency, mirrors the database's lock-then-sum guard).</summary>
public sealed record ClearingSnapshot(Guid ReceiptDocumentId, int ReceiptLineNo, decimal QuantityConsumed, decimal AmountConsumed, decimal QuantityReceived, decimal RetainedValuationRounded);

public sealed record ClearingAppendResult(bool Appended, string? RefusalCode)
{
    public static ClearingAppendResult Ok { get; } = new(true, null);
    public static ClearingAppendResult Refuse(string code) => new(false, code);
}

/// <summary>Write port: appends ALL rows of one clearing document atomically (one transaction) or none. The database implementation is the S6 SQL (authorization pending); the in-memory test double mirrors its invariants.</summary>
public interface IClearingRegisterWriter
{
    ClearingAppendResult Append(IReadOnlyList<ClearingRow> rows, IReadOnlyList<ClearingSnapshot> expected);
}

public enum PartialInvoiceMode
{
    /// <summary>Default (E-7): only a clearing that completes the received quantity of a line (final residual) is accepted; every partial one is refused. The documented interim behaviour.</summary>
    FailClosed = 0,
    /// <summary>Partial UNTAXED clearings are accepted (exact cumulative allocation, E-6). Selectable only after the value policy is independently verified; taxed partials stay refused in every mode.</summary>
    UntaxedVerified = 1,
}

public sealed record SupplierInvoiceClearingRequest(Guid InvoiceDocumentId, SupplierInvoiceInput Invoice, DateOnly SupplierInvoiceDate, DateOnly ClearingDate, ClearingPeriod ClearingPeriod, DateOnly TaxPoint,
    Guid? GrniAccountId, ValidatedSupplierLiabilityAccount? SupplierControlAccount, IReadOnlyDictionary<Guid, TaxDeclaration> Taxes, string BaseCurrency);

/// <summary>An accepted plan: the matched lines and journal, the snapshots the writer must still find, and the rows to append once the journal entry exists.</summary>
public sealed record SupplierInvoiceClearingPlan(Guid InvoiceDocumentId, SupplierInvoiceClearing Clearing, IReadOnlyList<ClearingSnapshot> Snapshots, Guid GrniAccountId, int MinorUnits, IReadOnlyList<int> InvoiceLineNumbers)
{
    public IReadOnlyList<ClearingRow> ToRows(Guid journalEntryId) =>
        Clearing.Lines.Select((l, i) => new ClearingRow(InvoiceDocumentId, InvoiceLineNumbers[i], ClearingKind.Invoice, l.ReceiptDocumentId, l.ReceiptLineNo, l.Quantity, l.GrniDebit, l.TaxDebit, l.TaxId, l.IsFinalResidual, MinorUnits, GrniAccountId, journalEntryId))
            .OrderBy(r => r.ReceiptDocumentId, PgUuidComparer.Instance).ThenBy(r => r.ReceiptLineNo).ToList();
}

public sealed record SupplierInvoiceClearingPlanResult(SupplierInvoiceClearingPlan? Plan, string? RefusalCode, int? RefusedLine)
{
    public bool Accepted => Plan is not null;
    public static SupplierInvoiceClearingPlanResult Refuse(string code, int? line = null) => new(null, code, line);
}

/// <summary>
/// S7/S8 clearing orchestration as code behind interfaces (Phase 3.15 CP-4a): reads the receipt facts through <see cref="IClearingFactsReader"/> (shared caps over all register kinds), applies in a FIXED order the expected-tax gate (E-2,
/// fail-closed while no source exists), the clearing date rule (E-5), the unchanged <see cref="SupplierInvoiceMatcher"/> (exact match, tolerance disabled, base currency only, no reversal) and the partial-invoice policy (E-7); returns a plan or ONE stable
/// refusal code. Creates no stock, posts nothing, writes nothing: the caller posts the journal and then calls <see cref="IClearingRegisterWriter.Append"/> in one transaction. UNREGISTERED: nothing references it in production wiring (D-214 stays closed;
/// purchase types stay unregistered).
/// </summary>
public sealed class SupplierInvoiceClearingService
{
    private readonly IClearingFactsReader facts;
    private readonly IExpectedTaxSource taxSource;
    private readonly PartialInvoiceMode partialMode;

    /// <summary>Review L-3: <see cref="PartialInvoiceMode.UntaxedVerified"/> is NOT selectable here; E-7 keeps partial paths fail-closed until the value policy (Q-CP4a-1) and the independent accounting review are recorded. Passing it throws.</summary>
    public SupplierInvoiceClearingService(IClearingFactsReader facts, IExpectedTaxSource taxSource, PartialInvoiceMode partialMode = PartialInvoiceMode.FailClosed)
    {
        if (partialMode != PartialInvoiceMode.FailClosed) throw new ArgumentException("the partial-invoice policy is not verified (E-7, Q-CP4a-1)", nameof(partialMode));
        this.facts = facts; this.taxSource = taxSource; this.partialMode = partialMode;
    }

    private SupplierInvoiceClearingService(IClearingFactsReader facts, IExpectedTaxSource taxSource, PartialInvoiceMode partialMode, bool _) { this.facts = facts; this.taxSource = taxSource; this.partialMode = partialMode; }

    /// <summary>Tests only (internal): builds the service in the unverified partial mode to prove its arithmetic; production code cannot reach it.</summary>
    internal static SupplierInvoiceClearingService ForUnverifiedPartialModeTestsOnly(IClearingFactsReader facts, IExpectedTaxSource taxSource) => new(facts, taxSource, PartialInvoiceMode.UntaxedVerified, true);

    public SupplierInvoiceClearingPlanResult Plan(SupplierInvoiceClearingRequest q)
    {
        var inv = q.Invoice;
        var nos = inv.Lines.Select(l => l.InvoiceLineNo).ToList();
        if (nos.Any(n => n < 1) || nos.Distinct().Count() != nos.Count) return SupplierInvoiceClearingPlanResult.Refuse(ClearingServiceRefusal.InvoiceLineNumberInvalid);
        var keys = inv.Lines.Select(l => (l.ReceiptDocumentId, l.ReceiptLineNo)).Distinct().ToList();
        var receipts = facts.ReadReceiptFacts(keys);

        var taxRefusal = ExpectedTaxGate.Check(inv, receipts, taxSource, q.TaxPoint);
        if (taxRefusal is not null) return SupplierInvoiceClearingPlanResult.Refuse(taxRefusal);

        var recognition = facts.ReadReceiptRecognition(keys.Select(k => k.ReceiptDocumentId).Distinct().ToList());
        var wanted = keys.Select(k => k.ReceiptDocumentId).Distinct().Select(id => recognition.FirstOrDefault(r => r.ReceiptDocumentId == id) ?? new ReceiptRecognitionFact(id, null, null)).ToList();
        var date = ClearingDatePolicy.Evaluate(q.ClearingDate, q.ClearingPeriod, wanted);
        if (!date.Accepted) return SupplierInvoiceClearingPlanResult.Refuse(date.RefusalCode!);

        var m = SupplierInvoiceMatcher.Match(inv, receipts, q.Taxes, q.GrniAccountId, q.SupplierControlAccount, q.BaseCurrency);
        if (!m.Accepted) return SupplierInvoiceClearingPlanResult.Refuse(m.RefusalCode!, m.RefusedLine);

        for (var i = 0; i < m.Clearing!.Lines.Count; i++)
        {
            var c = m.Clearing.Lines[i];
            if (c.IsFinalResidual) continue;
            if (c.TaxDebit > 0m || c.TaxId is not null) return SupplierInvoiceClearingPlanResult.Refuse(ClearingServiceRefusal.PartialInvoiceTaxPolicyUnresolved, i + 1);
            if (partialMode != PartialInvoiceMode.UntaxedVerified) return SupplierInvoiceClearingPlanResult.Refuse(ClearingServiceRefusal.PartialInvoicePolicyNotVerified, i + 1);
        }

        var snaps = receipts.Where(r => keys.Contains((r.ReceiptDocumentId, r.LineNo)))
            .Select(r => new ClearingSnapshot(r.ReceiptDocumentId, r.LineNo, r.QuantityAlreadyCleared + r.QuantityReturned, r.AmountAlreadyCleared + r.AmountReturned, r.QuantityReceived,
                Math.Round(r.RetainedValuation, inv.BaseMinorUnits, MidpointRounding.AwayFromZero)))
            .OrderBy(s => s.ReceiptDocumentId, PgUuidComparer.Instance).ThenBy(s => s.ReceiptLineNo).ToList();
        return new(new SupplierInvoiceClearingPlan(q.InvoiceDocumentId, m.Clearing, snaps, q.GrniAccountId!.Value, inv.BaseMinorUnits, nos), null, null);
    }
}
