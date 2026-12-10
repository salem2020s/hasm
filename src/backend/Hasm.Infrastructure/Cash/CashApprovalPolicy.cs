using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Ledger;
using Npgsql;
using AP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ApprovalPolicy;
using AC = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ApprovalPolicyConditions;
using AS = Hasm.Infrastructure.CompanyDatabase.CompanySchema.ApprovalPolicyStage;

namespace Hasm.Infrastructure.Cash;

/// <summary>
/// Phase 3.14 follow-up (c), owner decision PA-5 (D-545, D-212): the configurable approval-policy engine decides WHO may perform the SINGLE approval step of a cash voucher or a cash transfer. No multi-step flow exists and no table is added:
/// the policies are the existing generic rows keyed by document type (<c>cash_voucher</c>, <c>cash_transfer</c>); they are only READ here, inside the approval transaction.
/// Selection (the order the commercial documents use, migration 0032): active, source Manual or Any, branch of the document or every branch, minimum amount not above the document's base-currency amount (cash accounts are base-currency only, D-211 Q2),
/// no journal-only condition; the strictest candidate wins (most required approvals, most stages, oldest, lowest id). No matching policy means no extra restriction: the independent-approver rule (creator, last editor, submitter excluded; in the service AND in PostgreSQL) stays the floor in every case.
/// A matched policy that is not a single step (more than one stage or more than one approval) is refused (fail closed: the multi-step flow is not built). A matched policy whose single stage is bound to a role needs an approver who holds that role
/// company-wide or for the document's branch. The refusal comes before the period gate, the funds rule, the number and the journal entry, so nothing is written.
/// </summary>
internal static class CashApprovalPolicy
{
    public const string NotSingleStep = "approval_policy_not_single_step";
    public const string RoleRequired = "approval_policy_role_required";

    /// <summary>The refusal code of the approval, or null when it may proceed.</summary>
    public static async Task<string?> CheckAsync(CompanyAuditedWork work, string docType, Guid branchId, decimal baseAmount, IReadOnlyList<GrantedRole>? approverGrants, CancellationToken ct)
    {
        // the candidates with their stages of the CURRENT revision (a classic policy has no stage row: one stage of RequiredApprovals)
        var cands = new Dictionary<Guid, (DateTime Created, long Revision, List<(int No, int Required, Guid? Role)> Stages)>();
        await using (var q = new NpgsqlCommand(
            $"SELECT p.{AP.Id}, p.{AP.CreatedAtUtc}, p.{AP.Revision}, p.{AP.RequiredApprovals}, st.{AS.StageNo}, st.{AS.Required}, st.{AS.RoleId} FROM {AP.Table} p " +
            $"LEFT JOIN {AS.Table} st ON st.{AS.PolicyId} = p.{AP.Id} AND st.{AS.PolicyRevision} = p.{AP.Revision} " +
            $"WHERE p.{AP.IsActive} AND p.{AP.DocType} = @d AND p.{AP.Source} IN (1, 3) AND (p.{AP.BranchId} IS NULL OR p.{AP.BranchId} = @b) AND p.{AP.MinAmount} <= @a " +
            $"AND p.{AC.JournalType} IS NULL AND p.{AC.RateOverride} IS NULL AND p.{AC.SoftClosed} IS NULL ORDER BY p.{AP.Id}, st.{AS.StageNo}", work.Connection, work.Transaction))
        {
            q.Parameters.AddWithValue("d", docType); q.Parameters.AddWithValue("b", branchId); q.Parameters.AddWithValue("a", baseAmount);
            await using var r = await q.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                var id = r.GetGuid(0);
                if (!cands.TryGetValue(id, out var c)) cands[id] = c = (r.GetDateTime(1), r.GetInt64(2), []);
                if (r.IsDBNull(4)) c.Stages.Add((1, r.GetInt16(3), null)); else c.Stages.Add((r.GetInt16(4), r.GetInt16(5), r.IsDBNull(6) ? null : r.GetGuid(6)));
            }
        }
        if (cands.Count == 0) return null;   // no policy: the independent-approver rule alone, as before
        var winner = cands.OrderByDescending(c => c.Value.Stages.Sum(s => s.Required)).ThenByDescending(c => c.Value.Stages.Count).ThenBy(c => c.Value.Created).ThenBy(c => c.Key).First().Value;
        if (winner.Stages.Count != 1 || winner.Stages[0].Required != 1) return NotSingleStep;
        var role = winner.Stages[0].Role;
        if (role is null) return null;
        var held = approverGrants?.Any(g => g.RoleId == role && (g.Scope == ScopeKind.Company || (g.Scope == ScopeKind.Branch && g.ScopeId == branchId))) ?? false;
        return held ? null : RoleRequired;
    }
}
