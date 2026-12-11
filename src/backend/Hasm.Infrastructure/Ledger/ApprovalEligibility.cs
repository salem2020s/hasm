namespace Hasm.Infrastructure.Ledger;

/// <summary>
/// The decision rules of the approval sources as PURE predicates (Notification Center, D-576, FR-NC-1): every source's decide path and the approval inbox evaluate the SAME functions, so the inbox can never offer a
/// decision that the decide path would refuse on these rules, and a change of a rule changes both at once. The decide paths still re-check everything (authorization, revision, state, database guards) on the
/// decision itself; the inbox records nothing.
/// </summary>
public static class ApprovalEligibility
{
    /// <summary>The separation-of-duties rule of <see cref="DocumentApprovals.RecordAsync"/>: the creator and the submitter of a document never decide it.</summary>
    public static bool IsCreatorOrSubmitter(Guid approver, Guid creator, Guid? submitter) => approver == creator || (submitter is { } s && approver == s);

    /// <summary>The independence rule of the commercial documents, the cash vouchers and the cash transfers: the approver is neither the creator, nor the last editor, nor the submitter.</summary>
    public static bool IsNotIndependent(Guid approver, Guid creator, Guid? lastEditor, Guid? submitter) =>
        approver == creator || (lastEditor is { } e && approver == e) || (submitter is { } s && approver == s);

    /// <summary>The self-approval rule of the stock documents and stocktakes: the submitter never decides.</summary>
    public static bool IsSubmitter(Guid approver, Guid? submitter) => submitter is { } s && approver == s;

    /// <summary>The first stage of an ordered approval plan that is not complete (stages are strictly ordered); null when every stage is complete or the plan is empty.</summary>
    public static ApprovalStageProgress? OpenStage(IReadOnlyList<ApprovalStageProgress> plan) => plan.FirstOrDefault(p => p.Approved < p.Required);

    /// <summary>A stage bound to a role takes decisions only from holders of that role (the roles the caller holds right now for what the document touches; none supplied means none held).</summary>
    public static bool StageRoleMissing(ApprovalStageProgress? open, IReadOnlySet<Guid>? roles) => open?.RoleId is { } role && (roles is null || !roles.Contains(role));

    /// <summary>The one-decision-per-approver-per-revision rule of <see cref="DocumentApprovals.RecordAsync"/>, evaluated over the decisions already read.</summary>
    public static bool AlreadyDecided(IEnumerable<ApprovalDecisionView> decisions, Guid approver, long revision) => decisions.Any(d => d.Approver == approver && d.DocumentRevision == revision);
}
