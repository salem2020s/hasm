using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CommercialAccounting;
using Hasm.Infrastructure.CompanyDatabase;

namespace Hasm.Infrastructure.FlowMode;

/// <summary>
/// The AG-5 evidence provider (Phase 3.13 S4c, D-331; D-314 (6)): a policy that allows BOTH modes needs reconciliation reports that are EMPTY at the approval. EMPTY = the report is <c>Complete</c> and has zero findings in the
/// <c>physical_track</c>, <c>stock_valuation</c> and <c>commercial_accounting</c> sections (<see cref="CommercialReconciliationReport.Clean"/>), evaluated by the SAME section definition as the report
/// (<see cref="CommercialReconciliationService.SectionsAsync"/>), on the transaction of the policy submit or approval itself (so the evidence is never older than the decision; nothing is cached or stored), company-scoped by that transaction's
/// connection, read statements only (no write, no audit row; the service owns the transaction). FAIL CLOSED, D-327 caution (1c): when the registry declares no executing, non-purchase type (production today) the
/// <c>commercial_accounting</c> section is VACUOUSLY empty and is NOT accepted as evidence of a working track: the provider refuses. Hardening (S4d-4, D-331 L1): it also refuses when ANY executing type has no line in the effective approved mapping (<see cref="MappingNotEvidenced"/>). The check is company-wide (stricter than the flow it is asked for). The as-of date of the
/// valuation section is open-ended (every existing posting and journal counts, whatever its date). The refusal texts here are internal; the client sees only <c>both_modes_requires_reconciliation_evidence</c>.
/// </summary>
public sealed class ReconciliationFlowModeEvidence(ICommercialPhysicalEffectRegistry effects, ICommercialDocumentTypeRegistry types) : IFlowModeEvidence
{
    public const string VacuousCommercialTrack = "commercial_accounting_track_not_evidenced";
    public const string IncompleteReport = "reconciliation_incomplete";
    /// <summary>D-331 L1 hardening (S4d-4): an executing type has no line in the effective approved commercial accounting mapping, so a clean section proves nothing about it.</summary>
    public const string MappingNotEvidenced = "commercial_accounting_mapping_not_evidenced";

    public async Task<string?> RefusalAsync(CompanyAuditedWork work, string flow, CancellationToken ct)
    {
        if (!CommercialAccountingPending.HasExecutingTypes(types)) return VacuousCommercialTrack;
        // D-331 L1 (S4d-4): every executing type must have a line in the effective approved mapping (else its documents are unjudgeable and an empty section would be vacuous for them)
        if ((await CommercialAccountingPending.TypesWithoutEffectiveLineAsync(work.Connection, work.Transaction!, types, ct)).Count > 0) return MappingNotEvidenced;
        var asOf = DateOnly.MaxValue;   // open-ended: every posting and journal that exists counts, whatever its date (review M1 of PR 376)
        var report = new CommercialReconciliationReport(asOf, await CommercialReconciliationService.SectionsAsync(work.CompanyId, asOf, work.Connection, work.Transaction, effects, types, ct));
        if (report.Clean) return null;
        if (!report.Complete) return IncompleteReport;
        return "reconciliation_not_empty:" + string.Join(",", report.Sections.Where(s => !s.IsEmpty).Select(s => s.Name));
    }
}
