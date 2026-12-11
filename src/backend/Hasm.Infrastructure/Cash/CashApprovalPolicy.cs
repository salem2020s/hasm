using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Ledger;
using Npgsql;
using AP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ApprovalPolicy;
using AC = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ApprovalPolicyConditions;
using AS = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ApprovalPolicyStage;
using CL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ClosingLogic;

namespace Hasm.Infrastructure.Cash;

/// <summary>
/// Phase 3.14 follow-up (c), owner decision PA-5 (D-545, D-212): the configurable approval-policy engine decides WHO may perform the SINGLE approval step of a cash voucher or a cash transfer. No multi-step flow exists and no table is added:
/// the policies are the existing generic rows keyed by document type (<c>cash_voucher</c>, <c>cash_transfer</c>); they are only READ here, inside the approval transaction.
/// <b>Rule (review H1 of PR 736): no matching restriction is ever lost.</b> Every ACTIVE policy of the document type that matches the document (source Manual or Any, branch of the document or every branch, minimum amount not above the document's
/// base-currency amount, none of the journal-only conditions including the closing kind) applies at the same time. The approver must satisfy ALL of them: for every matching policy whose single stage is bound to a role, the approver holds that role
/// company-wide or for the document's branch; a matching policy without a role adds no restriction. A newer, stricter or more specific policy can therefore never be bypassed by an older one, and the order of creation does not matter.
/// A matching policy that is not a single step (more than one stage or more than one approval) is refused (fail closed: the multi-step flow is not built). No matching policy means no extra restriction: the independent-approver rule (creator, last editor,
/// submitter excluded; in the service AND in PostgreSQL) stays the floor in every case. The refusal comes before the period gate, the funds rule, the number and the journal entry, so nothing is written.
/// </summary>
internal static class CashApprovalPolicy
{
    /// <summary>A matching policy as read: its id and its stages (stage number, approvals, optional role); a classic policy is one stage of its approvals.</summary>
    internal sealed record Candidate(Guid Id, IReadOnlyList<(int No, int Required, Guid? Role)> Stages);

    /// <summary>The refusal code of the approval, or null when it may proceed.</summary>
    public static Task<string?> CheckAsync(CompanyAuditedWork work, string docType, Guid branchId, decimal baseAmount, IReadOnlyList<GrantedRole>? approverGrants, CancellationToken ct) =>
        CheckAsync(work.Connection, work.Transaction, docType, branchId, baseAmount, approverGrants, ct);

    /// <summary>The same check on any connection (the approval inbox reads it without a transaction, D-576; the approval itself runs it inside its own transaction as before).</summary>
    public static async Task<string?> CheckAsync(NpgsqlConnection conn, NpgsqlTransaction? tx, string docType, Guid branchId, decimal baseAmount, IReadOnlyList<GrantedRole>? approverGrants, CancellationToken ct)
    {
        // the candidates with their stages of the CURRENT revision (a classic policy has no stage row: one stage of RequiredApprovals)
        var cands = new Dictionary<Guid, List<(int No, int Required, Guid? Role)>>();
        await using (var q = new NpgsqlCommand(
            $"SELECT p.{AP.Id}, p.{AP.RequiredApprovals}, st.{AS.StageNo}, st.{AS.Required}, st.{AS.RoleId} FROM {AP.Table} p " +
            $"LEFT JOIN {AS.Table} st ON st.{AS.PolicyId} = p.{AP.Id} AND st.{AS.PolicyRevision} = p.{AP.Revision} " +
            $"WHERE p.{AP.IsActive} AND p.{AP.DocType} = @d AND p.{AP.Source} IN (1, 3) AND (p.{AP.BranchId} IS NULL OR p.{AP.BranchId} = @b) AND p.{AP.MinAmount} <= @a " +
            $"AND p.{AC.JournalType} IS NULL AND p.{AC.RateOverride} IS NULL AND p.{AC.SoftClosed} IS NULL AND p.{CL.PolicyClosingKind} IS NULL ORDER BY p.{AP.Id}, st.{AS.StageNo}", conn, tx))
        {
            q.Parameters.AddWithValue("d", docType); q.Parameters.AddWithValue("b", branchId); q.Parameters.AddWithValue("a", baseAmount);
            await using var r = await q.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                var id = r.GetGuid(0);
                if (!cands.TryGetValue(id, out var stages)) cands[id] = stages = [];
                if (r.IsDBNull(2)) stages.Add((1, r.GetInt16(1), null)); else stages.Add((r.GetInt16(2), r.GetInt16(3), r.IsDBNull(4) ? null : r.GetGuid(4)));
            }
        }
        return Evaluate([.. cands.Select(c => new Candidate(c.Key, c.Value))], branchId, approverGrants);
    }

    /// <summary>The rule itself, without the database (unit-tested): all matching policies apply, every role-bound one needs its role.</summary>
    internal static string? Evaluate(IReadOnlyList<Candidate> matching, Guid branchId, IReadOnlyList<GrantedRole>? approverGrants)
    {
        if (matching.Any(c => c.Stages.Count != 1 || c.Stages[0].Required != 1)) return "approval_policy_not_single_step";
        foreach (var c in matching)
            if (c.Stages[0].Role is { } role && !Holds(approverGrants, role, branchId)) return "approval_policy_role_required";
        return null;
    }

    /// <summary>The approver holds the role through a company-wide assignment or one scoped to the document's own branch; an assignment for another branch, a warehouse or a cost center gives nothing.</summary>
    internal static bool Holds(IReadOnlyList<GrantedRole>? grants, Guid role, Guid branchId) =>
        grants?.Any(g => g.RoleId == role && (g.Scope == ScopeKind.Company || (g.Scope == ScopeKind.Branch && g.ScopeId == branchId))) ?? false;
}
