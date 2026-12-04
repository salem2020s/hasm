using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Pricing;
using Hasm.Infrastructure.Taxes;

namespace Hasm.Infrastructure.CommercialAccounting;

/// <summary>
/// The server-priced quote of the approval, as the accounting effect consumes it (Phase 3.13 S4d-4): the pricing results and the tax snapshot the approval just PROVED equal to the sealed ones (the fingerprint check), so nothing here is read from a client
/// or priced a second time. <paramref name="Pricing"/> has one result per document line in line order. <paramref name="IsBaseCurrency"/> is true when the document currency is the company base currency.
/// </summary>
public sealed record SealedAccountingQuote(IReadOnlyList<PricingResult> Pricing, TaxSnapshot Tax, bool IsBaseCurrency);

/// <summary>What the accounting seam did: nothing (the document is not of this effect's type), a Draft journal created (or, on a replay, found), the document left PENDING (nothing posted, the approval continues), a refusal (the caller aborts the whole approval) or, since S4d-6d, a legitimate
/// ZERO-VALUE event RECORDED without a journal (owner answer OWNER-S4D-6-ZERO-VALUE, option 2: an outcome 2 record, nothing owed to the ledger; never inferred from the absence of a journal).</summary>
public enum AccountingEffectKind { None = 0, Journaled = 1, Pending = 2, Refused = 3, ZeroValueRecorded = 4 }

/// <summary>
/// The outcome of one accounting effect. <paramref name="Code"/> is the stable reason of a Pending or Refused outcome (null otherwise). <paramref name="EventKey"/> and <paramref name="JournalId"/> are set when a journal exists under the event key.
/// <paramref name="Replayed"/> is true when that journal already existed (no second journal was created): inside an approval this is an inconsistency (a document cannot be approved twice), and the caller refuses it.
/// </summary>
public sealed record AccountingEffectResult(AccountingEffectKind Kind, string? Code, string? EventKey, Guid? JournalId, bool Replayed)
{
    public bool IsRefused => Kind == AccountingEffectKind.Refused;
    public bool IsPending => Kind == AccountingEffectKind.Pending;
    public static AccountingEffectResult None { get; } = new(AccountingEffectKind.None, null, null, null, false);
    public static AccountingEffectResult Journaled(string eventKey, Guid journalId, bool replayed) => new(AccountingEffectKind.Journaled, null, eventKey, journalId, replayed);
    public static AccountingEffectResult Pending(string code) => new(AccountingEffectKind.Pending, code, null, null, false);
    /// <summary>A zero-value event recorded WITHOUT a journal (outcome 2); <paramref name="replayed"/> is true when the record already existed (nothing was written).</summary>
    public static AccountingEffectResult ZeroValue(string eventKey, bool replayed) => new(AccountingEffectKind.ZeroValueRecorded, null, eventKey, null, replayed);
    public bool IsZeroValueRecorded => Kind == AccountingEffectKind.ZeroValueRecorded;
    public static AccountingEffectResult Refused(string code) => new(AccountingEffectKind.Refused, code, null, null, false);
}

/// <summary>Stable codes of the accounting seam itself (data; the refusal has AR/EN texts under <c>ca.error.*</c>, the pending codes get their display with the slice that wires the screens, like the S4b codes).</summary>
public static class CommercialAccountingEffectCodes
{
    /// <summary>REFUSED: a journal already exists under the event key of a document being approved (a document is approved once, so this is an inconsistency; nothing is posted twice and the approval is aborted).</summary>
    public const string EffectInconsistent = "accounting_effect_inconsistent";
    /// <summary>PENDING: the sealed amounts of the document cannot be expressed as whole minor units of the base currency, or gross, discount and net are not consistent (the gross and discount are DERIVED from the sealed list price and net, never rounded).</summary>
    public const string SnapshotNotRepresentable = "accounting_snapshot_not_representable";
    /// <summary>REFUSED (aborts the approval): a line amount, quantity or tax, or the document total, is above 10^15, the bound of the planner. A VALID user document can reach it (lines each within the pricing, quantity and tax limits whose total exceeds 10^15), so it is a stable refusal, never an exception.</summary>
    public const string AmountOutOfRange = "accounting_amount_out_of_range";
    /// <summary>PENDING: every amount of the event is zero, so the planner returns no lines; no empty journal is created and the document stays pending (how S4b should treat a zero-value document is an open point, plan S4d-4 report).</summary>
    public const string ZeroValueEvent = "accounting_zero_value_event";
}

/// <summary>
/// The accounting seam of a commercial document type (Phase 3.13 S4d-4, docs/PHASE-3.13-S4D-IMPLEMENTATION-PLAN.md section 2): what approving a document of this type does to the LEDGER. A second seam of the shape of <see cref="ICommercialPhysicalEffect"/>: called by
/// <c>CommercialDocumentService.ApproveAsync</c> from ONE site, AFTER the physical effect when there is one, INSIDE the approval transaction, and only for a type registered WITH an accounting effect (a separate-mode invoice has no physical event; the call is keyed on
/// the registration, not on a physical event occurring). Production registers NO accounting effect until S4d-8; the registry then answers "no effect" for every type and approval is unchanged.
/// </summary>
public interface ICommercialAccountingEffect
{
    /// <summary>The registered document type this effect belongs to (ordinal, exactly as <see cref="ICommercialDocumentTypeRegistry"/> spells it).</summary>
    string DocType { get; }

    /// <summary>
    /// Runs the effect INSIDE the caller's approval transaction (<paramref name="work"/>); it never commits or rolls back on its own. <paramref name="document"/> is the document AS APPROVED (status, official number and approver set). A refusal means the caller must refuse the whole approval
    /// and write nothing; a Pending outcome writes nothing and does NOT abort; an exception propagates and aborts the transaction (fail closed).
    /// </summary>
    Task<AccountingEffectResult> ApplyAsync(CompanyAuditedWork work, CommercialDocumentView document, SealedAccountingQuote quote, Guid approver, CancellationToken ct = default);
}

/// <summary>The registry of the accounting seam. Fail-closed: a type has an accounting effect only when an implementation for exactly that type is registered. Production registers none.</summary>
public interface ICommercialAccountingEffectRegistry
{
    bool HasAccountingEffect(string docType);
    /// <summary>The types that have an accounting effect (static registry data), ordered.</summary>
    IReadOnlyList<string> AccountingTypes { get; }
    /// <summary>The effect of the type, or null when it has none.</summary>
    ICommercialAccountingEffect? EffectOf(string docType);
}

public sealed class CommercialAccountingEffectRegistry(IEnumerable<ICommercialAccountingEffect> effects) : ICommercialAccountingEffectRegistry
{
    private readonly Dictionary<string, ICommercialAccountingEffect> byType = effects.ToDictionary(e => e.DocType, StringComparer.Ordinal);
    public bool HasAccountingEffect(string docType) => docType is not null && byType.ContainsKey(docType);
    public IReadOnlyList<string> AccountingTypes => [.. byType.Keys.Order(StringComparer.Ordinal)];
    public ICommercialAccountingEffect? EffectOf(string docType) => docType is not null && byType.TryGetValue(docType, out var e) ? e : null;
}
