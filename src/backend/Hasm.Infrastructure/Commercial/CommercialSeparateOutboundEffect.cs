using Hasm.Infrastructure.CommercialAccounting;
using Hasm.Infrastructure.Inventory;

namespace Hasm.Infrastructure.Commercial;

/// <summary>
/// The separate-mode OUTBOUND physical effect of a DELIVERY document type (Phase 3.13 slice S3d, docs/PHASE-3.13.md section 6.2 "Separate mode"): approving a delivery document executes its ONE physical event
/// (<c>commdoc:&lt;id&gt;:physical:1</c>, kind outbound, mode separate, ordinal 1) and ONE stock Issue document in the SAME transaction, with exactly the steps, lock order, authority check, mapping, atomicity and audit of
/// <see cref="CommercialDirectOutboundEffect"/> (S3c; this class only selects the mode). INERT in production: registered by a test composition only. A direct-mode document of the delivery type is REFUSED (<c>delivery_requires_separate_mode</c>); the approval of a
/// separate-mode INVOICE (another type, registered with the S3c effect) has no effect. Partial delivery is one delivery document per shipment, each with its own event. The counting hook has NO call site in separate mode (O-4).
/// </summary>
public sealed class CommercialSeparateOutboundEffect(string docType, CommercialStockAuthorityCheck authority, StockDocumentService stockDocuments, StockPostingService posting, IPostedBusinessTransactionCounter counter, TimeProvider clock,
    CommercialClearingOptions? clearing = null, IIssueClearingFactsProvider? clearingFacts = null)
    : CommercialDirectOutboundEffect(docType, authority, stockDocuments, posting, counter, clock, CommercialMode.Separate, clearing, clearingFacts)
{
    /// <summary>Fail closed (review M2 of PR 271, D-272 (6)): a document of a delivery type approved in DIRECT mode would approve with no event and no stock effect, so it is refused <c>delivery_requires_separate_mode</c>; nothing is written.</summary>
    protected override PhysicalEffectResult OtherModeResult(CommercialDocumentView document) => PhysicalEffectResult.Refused("delivery_requires_separate_mode");
}
