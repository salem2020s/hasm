using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Ledger;
using Hasm.Infrastructure.Taxes;
using Npgsql;
using CC = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CompanyCurrency;
using CU = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Currency;
using JE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;

namespace Hasm.Infrastructure.CommercialAccounting;

/// <summary>
/// The direct-mode, invoice-based REVENUE accounting effect (Phase 3.13 S4d-4, docs/PHASE-3.13-S4D-IMPLEMENTATION-PLAN.md): called by <c>CommercialDocumentService.ApproveAsync</c> through <see cref="ICommercialAccountingEffect"/> in the approval transaction, after the physical effect.
/// INERT in production: registered only by a test composition (production registers no accounting effect until S4d-8). It invents no accounting rule: every step is the S4d-2 planner, the S4d-3 judge and the existing journal service.
/// <para>Steps, all inside the caller's transaction: (1) a journal already under the event key <c>commdoc:&lt;id&gt;:accounting:revenue</c> (any state but Cancelled, which frees the key; a Reversed one keeps it) is a REPLAY: the same journal is returned and nothing is created; (2) the EFFECTIVE mapping version, the
/// issue counter and the sealed quote are gathered (read only) and <see cref="CommercialEffectJudge.Judge"/> decides: a REFUSAL aborts the approval, a PENDING outcome writes nothing and does not abort (S4b keeps reporting the document pending), only Ok continues; (3) the sealed amounts are mapped to
/// the planner's event lines (gross and discount DERIVED from the sealed list price and net, exact, never rounded: otherwise Pending <c>accounting_snapshot_not_representable</c>); (4) <see cref="CommercialRevenuePlanner"/> plans the lines (any planner refusal, and an all-zero event, leave the document Pending with the planner's stable code; a malformed input THROWS and aborts the approval:
/// fail closed, nothing posts); (5) the posting date is the DOCUMENT date and its period must be open (<see cref="FiscalPeriodGate"/>, the gate of the approval itself, repeated); (6) the journal is created as a DRAFT through <see cref="JournalService.CreateInWorkAsync"/> as an Automatic document under the event key
/// (the pattern of the stock posting of 3.7B). It never commits, rolls back or audits on its own: the journal service writes the journal and its audit event in the caller's transaction.</para>
/// </summary>
public sealed class CommercialRevenueAccountingEffect : ICommercialAccountingEffect
{
    private readonly ICommercialDocumentTypeRegistry types;
    private readonly JournalService journal;
    private readonly bool reconcileSeparateInvoices;
    private readonly bool recognizeSeparateDeliveries;

    /// <param name="recognizeSeparateDeliveries">S4d-5b, default FALSE (fail closed): when true the SEPARATE-mode DELIVERY of a symmetric (2,2) pair recognises its revenue and the unbilled receivable on the ORIGINAL order-line terms through <see cref="CommercialDeliveryRevenueEffect"/> (a journal and an outcome 1 kind 1 record, or an outcome 2 record without a journal). When false the delivery stays Pending <c>accounting_delivery_revenue_disabled</c> exactly as before. Only a test composition passes true; production registers no accounting effect until S4d-8 (a test scans that no production source passes it).</param>
    /// <param name="reconcileSeparateInvoices">S4d-6d, default FALSE (fail closed): when true a SEPARATE-mode invoice of a symmetric (2,2) pair is reconciled against the recognition records of its delivery lines by <see cref="CommercialReconciliationEffect"/> (a journal and an outcome 1 record, or an outcome 2 record without a journal for a zero release). When false the invoice side stays Pending <c>accounting_delivery_revenue_disabled</c> exactly as before. Only a test composition passes true; production registers no accounting effect until S4d-8 (a test scans that no production source passes it).</param>
    public CommercialRevenueAccountingEffect(string docType, ICommercialDocumentTypeRegistry types, JournalService journal, bool reconcileSeparateInvoices = false, bool recognizeSeparateDeliveries = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(docType);
        DocType = docType;
        this.types = types ?? throw new ArgumentNullException(nameof(types));
        this.journal = journal ?? throw new ArgumentNullException(nameof(journal));
        this.reconcileSeparateInvoices = reconcileSeparateInvoices;
        this.recognizeSeparateDeliveries = recognizeSeparateDeliveries;
    }

    public string DocType { get; }

    public async Task<AccountingEffectResult> ApplyAsync(CompanyAuditedWork work, CommercialDocumentView document, SealedAccountingQuote quote, Guid approver, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(work);
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(quote);
        if (document.DocType != DocType) return AccountingEffectResult.None;
        // S4d-6d: the invoice side of a separate pair is the unbilled RECONCILIATION, only when the composition says so (its own key, replay, record and journal; the SAME judge call below, with the reconciliation lifted for this one case)
        var reconciling = reconcileSeparateInvoices && types.RoleOf(DocType) == PhysicalRole.ExecutesInDirectMode && document.Mode == CommercialMode.Separate;
        var recognizing = recognizeSeparateDeliveries && types.RoleOf(DocType) == PhysicalRole.ExecutesAlways && document.Mode == CommercialMode.Separate;   // S4d-5b: the delivery side of a separate pair, only when the composition says so
        var key = CommercialAccountingEventKey.Of(document.Id, reconciling ? CommercialAccountingEventKey.Reconciliation : CommercialAccountingEventKey.Revenue);

        // (1) replay: the event key is unique among non-cancelled journals (the database index), so a second effect for the same document can never post twice
        if (reconciling) { if (await CommercialReconciliationEffect.ReplayAsync(work, document.Id, key, ct) is { } replay) return replay; }
        else if (recognizing) { if (await CommercialDeliveryRevenueEffect.ReplayAsync(work, document.Id, key, ct) is { } replayed) return replayed; }
        else if (await FindJournalAsync(work, key, ct) is { } existing) return AccountingEffectResult.Journaled(key, existing, replayed: true);

        // (2) the judgment, from facts read in THIS transaction
        CarrierDocumentRole? role = types.RoleOf(DocType) switch { PhysicalRole.ExecutesInDirectMode => CarrierDocumentRole.Invoice, PhysicalRole.ExecutesAlways => CarrierDocumentRole.Delivery, _ => null };
        CarrierFlowMode? mode = document.Mode switch { CommercialMode.Direct => CarrierFlowMode.Direct, CommercialMode.Separate => CarrierFlowMode.Separate, _ => null };
        if (role is null || mode is null) return AccountingEffectResult.Refused(CommercialEffectReasons.InputInvalid);   // an effect registered for a role-0 or return type, or an unknown mode: never a legitimate state
        var versions = await CommercialAccountingService.ReadEffectiveVersionsAsync(work.Connection, work.Transaction, ct);
        var thisLine = CommercialEffectJudge.EffectiveLine(versions, DocType);
        var pairedLine = CommercialEffectJudge.EffectiveLine(versions, PairedType(role.Value));
        var counter = await CommercialAccountingService.ReadIssueCounterAsync(work.Connection, work.Transaction, ct);
        var judgment = CommercialEffectJudge.Judge(new EffectJudgeInput(role.Value, mode.Value, thisLine, pairedLine, counter, ToTaxRecognition(quote.Tax, quote.IsBaseCurrency), null, null,
            DocumentHasDiscount: quote.Pricing.Any(p => p.DiscountPercent > 0m), ReconciliationEnabled: reconciling));
        if (judgment.IsRefused) return AccountingEffectResult.Refused(judgment.Reason!);
        if (judgment.IsPending) return AccountingEffectResult.Pending(judgment.Reason!);
        if (!judgment.IsOk || thisLine is null) return AccountingEffectResult.Refused(CommercialEffectReasons.InputInvalid);   // unreachable: Ok implies a line; fail closed
        if (reconciling) return await CommercialReconciliationEffect.ApplyAsync(journal, work, document, quote, approver, thisLine, versions, t => CommercialEffectJudge.EffectiveLine(versions, t), judgment.Carrier?.Revenue.Kind ?? CarrierKind.Unresolved, key, ct);
        if (recognizing) return await CommercialDeliveryRevenueEffect.ApplyAsync(types, journal, work, document, quote, approver, thisLine, versions, key, ct);
        // S4d-5a: the judge now accepts the DELIVERY event of a symmetric pair, but this effect still posts only the direct-mode invoice. A delivery needs the cumulative recognised state per source line (prior gross and discount), which no approved record holds without a migration
        // (journals aggregate per account, not per line; S4d-6 design, separate owner migration approval), so the delivery stays Pending with the existing disabled code. Nothing posts, the approval continues.
        if (role.Value != CarrierDocumentRole.Invoice || mode.Value != CarrierFlowMode.Direct) return AccountingEffectResult.Pending(CommercialEffectReasons.DeliveryRevenueDisabled);

        // (3) the sealed amounts as event lines (whole minor units of the base currency only)
        var minor = await BaseMinorUnitsAsync(work, ct);
        if (minor is not (>= 0 and <= 8)) return AccountingEffectResult.Pending(CommercialAccountingPendingReasons.ConfigurationMissing);
        var mapped = EventLines(document, quote, minor.Value);
        if (mapped.Lines is null) return mapped.Failure == CommercialAccountingEffectCodes.AmountOutOfRange ? AccountingEffectResult.Refused(mapped.Failure) : AccountingEffectResult.Pending(mapped.Failure!);

        // (4) the plan; every planner refusal leaves the document pending, never an abort and never a guess
        // a malformed input (ArgumentException: duplicate or empty line keys, a quantity or amount the planner cannot parse; a total above 10^15 is refused earlier in EventLines as AmountOutOfRange) is a programming or data error, NEVER swallowed: it propagates and aborts the whole approval (D-346 "malformed input throws", PR 394 review L-a)
        var plan = CommercialRevenuePlanner.Plan(RecognitionTriggers.InvoiceApproval, new RevenueMapping(thisLine.RevenueTrigger, thisLine.TaxTrigger, thisLine.DiscountPresentation, thisLine.RevenueAccountId, thisLine.ReceivableAccountId,
            thisLine.UnbilledReceivableAccountId, thisLine.DiscountAccountId), quote.IsBaseCurrency, minor.Value, mapped.Lines);
        if (plan.IsRefused) return AccountingEffectResult.Pending(plan.Refusal!);
        if (plan.NoJournalRequired) return AccountingEffectResult.Pending(CommercialAccountingEffectCodes.ZeroValueEvent);

        // (5) the posting date is the DOCUMENT date; its period must be open (the gate the approval itself ran, repeated at the point of posting: DEFENCE IN DEPTH, the approval already holds the period row FOR SHARE, so this check cannot differ in practice)
        var gate = await FiscalPeriodGate.CheckAsync(work.Connection, work.Transaction!, document.DocumentDate, false, ct);
        if (!gate.Allowed) return AccountingEffectResult.Refused(gate.Reason!);

        // (6) the Draft journal under the event key (the pattern of the stock posting): an Automatic document, created in this transaction
        try
        {
            var lines = plan.Lines.Select(l => new JournalLineInput(l.AccountId, null, null, l.Debit > 0m ? l.Debit : null, l.Credit > 0m ? l.Credit : null, document.BranchId, null, null, null)).ToList();
            var entry = await journal.CreateInWorkAsync(work, approver, new JournalInput(document.DocumentDate, $"Commercial revenue {document.OfficialNumber ?? document.Id.ToString("D")}", document.BranchId, lines, null), false, DocumentSource.Automatic, key, ct);
            return AccountingEffectResult.Journaled(key, entry.Header.Id, replayed: false);
        }
        catch (JournalService.Abort a) { return AccountingEffectResult.Refused(a.Message == "duplicate_source" ? CommercialAccountingEffectCodes.EffectInconsistent : a.Message); }
    }

    /// <summary>
    /// The type paired with this one for the judge (the invoice type of a delivery, the delivery type of an invoice), from the registry's INVOICES link pairs whose other end declares the matching EXECUTING role (an order, role 0, is never the pair); null unless exactly one candidate
    /// exists (nothing is guessed: no pair means the judge reports the missing configuration as Pending). A direct-mode judgment ignores it.
    /// </summary>
    private string? PairedType(CarrierDocumentRole role) => CommercialAccountingPending.PairedTypeOf(types, DocType, role);

    private static async Task<Guid?> FindJournalAsync(CompanyAuditedWork work, string key, CancellationToken ct)
    {
        await using var q = new NpgsqlCommand($"SELECT {JE.Id} FROM {JE.Table} WHERE {JE.SourceKey} = @k AND {JE.Status} <> 6", work.Connection, work.Transaction);   // 6 = Cancelled, which frees the key (D-327)
        q.Parameters.AddWithValue("k", key);
        return await q.ExecuteScalarAsync(ct) as Guid?;
    }

    internal static async Task<int?> BaseMinorUnitsAsync(CompanyAuditedWork work, CancellationToken ct)
    {
        await using var q = new NpgsqlCommand($"SELECT cu.{CU.MinorUnits} FROM {CC.Table} cc JOIN {CU.Table} cu ON cu.{CU.Code} = cc.{CC.Code} WHERE cc.{CC.IsBase}", work.Connection, work.Transaction);
        return await q.ExecuteScalarAsync(ct) is short m ? m : null;
    }

    /// <summary>
    /// The sealed quote as planner lines, or the stable failure. Per document line: net is the sealed line net; with a zero discount percent gross = net and discount = 0 (no derivation); with a discount gross = sealed list unit price x quantity (EXACT) and discount = gross - net. Every amount must be a whole
    /// number of minor units of the base currency and 0 <= discount <= gross, and the tax snapshot must carry the same net for the line, else <see cref="CommercialAccountingEffectCodes.SnapshotNotRepresentable"/> (nothing is rounded: no rounding rule is invented). A quantity, line amount, tax or the document total above 10^15 (the planner's bound; reachable by a valid document) is <see cref="CommercialAccountingEffectCodes.AmountOutOfRange"/>, a REFUSAL. The event is the whole document (event quantity = line quantity).
    /// </summary>
    internal static (IReadOnlyList<RevenueEventLine>? Lines, string? Failure) EventLines(CommercialDocumentView document, SealedAccountingQuote quote, int minorUnits)
    {
        const string Fail = CommercialAccountingEffectCodes.SnapshotNotRepresentable;
        const decimal Max = 1_000_000_000_000_000m;   // the planner's bound (10^15) on every input and on the document total
        if (document.Lines.Count == 0 || quote.Pricing.Count != document.Lines.Count || quote.Tax.Result.Lines.Count != document.Lines.Count) return (null, Fail);
        bool Whole(decimal v) => v >= 0m && decimal.Round(v, minorUnits, MidpointRounding.AwayFromZero) == v;
        var lines = new List<RevenueEventLine>();
        decimal total = 0m;
        for (var i = 0; i < document.Lines.Count; i++)
        {
            var p = quote.Pricing[i]; var t = quote.Tax.Result.Lines[i]; var q = document.Lines[i].Quantity;
            var net = p.LineNet;
            var gross = p.DiscountPercent > 0m ? p.ListUnitPrice * q : net;
            var discount = gross - net;
            if (q > Max || net > Max || gross > Max || t.TaxTotal > Max) return (null, CommercialAccountingEffectCodes.AmountOutOfRange);   // before any exactness check: a stable refusal, not an exception
            total += gross;
            if (total > Max) return (null, CommercialAccountingEffectCodes.AmountOutOfRange);
            if (q <= 0m || t.Net != net || !Whole(net) || !Whole(gross) || !Whole(discount) || !Whole(t.TaxTotal) || discount > gross) return (null, Fail);
            lines.Add(new RevenueEventLine((i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), q, gross, discount, net, t.TaxTotal, q, 0m, 0m, 0m));
        }
        return (lines, null);
    }

    /// <summary>The sealed tax snapshot as the matrix judges it: the components are the RESULT's tax amounts of each line; a component is compound when the input component of the same tax includes earlier taxes in its base.</summary>
    internal static TaxRecognitionSnapshot ToTaxRecognition(TaxSnapshot tax, bool isBaseCurrency)
    {
        var lines = new List<TaxRecognitionLine>();
        for (var i = 0; i < tax.Result.Lines.Count; i++)
        {
            var input = i < tax.Lines.Count ? tax.Lines[i] : null;
            var components = tax.Result.Lines[i].Taxes.Select(a => new TaxRecognitionComponent(a.TaxId, a.Code, a.Treatment, a.RatePercent, a.Amount,
                input?.Taxes.Any(c => c.TaxId == a.TaxId && c.IncludesInBase is { Count: > 0 }) ?? false)).ToList();
            lines.Add(new TaxRecognitionLine(tax.Result.Lines[i].LineNo, input?.PriceIncludesTax ?? false, components));
        }
        return new TaxRecognitionSnapshot(TaxRecognitionOperation.SalesOutput, isBaseCurrency, lines);
    }
}
