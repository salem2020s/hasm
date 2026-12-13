using Hasm.Infrastructure.Companies;
using Npgsql;
using A = Hasm.Infrastructure.SystemDatabase.SystemSchema.RoleAssignment;
using C = Hasm.Infrastructure.SystemDatabase.SystemSchema.Company;
using CCA = Hasm.Infrastructure.SystemDatabase.SystemSchema.CostCenterAssignment;
using M = Hasm.Infrastructure.SystemDatabase.SystemSchema.UserCompanyAccess;
using R = Hasm.Infrastructure.SystemDatabase.SystemSchema.Role;
using RP = Hasm.Infrastructure.SystemDatabase.SystemSchema.RolePermission;

namespace Hasm.Infrastructure.Access;

/// <summary>
/// D-596 M-2: which companies would hand a user a PRIVILEGED effective grant the moment the user is Active again. The assignments, memberships and roles all live in the central system database, so the answer is one read inside the
/// caller's transaction (no cross-database access). Deliberately conservative (fail closed): a grant counts when the membership is not revoked, the company is Ready, the assignment is not revoked and the role is active and privileged
/// (<see cref="PrivilegedAccess.IsPrivilegedRole"/>); the scope target liveness (branch, warehouse, cost center) is NOT evaluated, so a grant that might be inert still needs the approval. The user's own state is ignored on purpose.
/// </summary>
internal static class PrivilegedGrantScan
{
    /// <summary>The companies where the user has an unrevoked membership, sorted (the lock order of <see cref="AdministratorContinuity.LockCompanyAsync"/> callers that take several).</summary>
    public static async Task<IReadOnlyList<Guid>> MemberCompaniesAsync(NpgsqlConnection conn, NpgsqlTransaction tx, Guid userId, CancellationToken ct)
    {
        var list = new List<Guid>();
        await using var cmd = new NpgsqlCommand($"SELECT {M.CompanyId} FROM {M.Table} WHERE {M.UserId} = @u AND {M.RevokedAtUtc} IS NULL ORDER BY {M.CompanyId}", conn, tx);
        cmd.Parameters.AddWithValue("u", userId);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) list.Add(r.GetGuid(0));
        return list;
    }

    public static async Task<IReadOnlyList<Guid>> CompaniesAsync(NpgsqlConnection conn, NpgsqlTransaction tx, Guid userId, CancellationToken ct)
    {
        var privileged = new HashSet<Guid>();
        foreach (var (assignmentTable, company, role) in new[] { (A.Table, A.CompanyId, A.RoleId), (CCA.Table, CCA.CompanyId, CCA.RoleId) })
        {
            var revoked = assignmentTable == A.Table ? A.RevokedAtUtc : CCA.RevokedAtUtc;
            var user = assignmentTable == A.Table ? A.UserId : CCA.UserId;
            await using var cmd = new NpgsqlCommand(
                $"SELECT a.{company}, a.{role}, rp.{RP.Permission} FROM {assignmentTable} a " +
                $"JOIN {M.Table} m ON m.{M.UserId} = a.{user} AND m.{M.CompanyId} = a.{company} AND m.{M.RevokedAtUtc} IS NULL " +
                $"JOIN {C.Table} c ON c.{C.Id} = a.{company} AND c.{C.ProvisioningState} = {(short)ProvisioningState.Ready} " +
                $"JOIN {R.Table} r ON r.{R.Id} = a.{role} AND r.{R.IsActive} AND (r.{R.CompanyId} IS NULL OR r.{R.CompanyId} = a.{company}) " +
                $"LEFT JOIN {RP.Table} rp ON rp.{RP.RoleId} = r.{R.Id} WHERE a.{user} = @u AND a.{revoked} IS NULL ORDER BY a.{company}, a.{role}", conn, tx);
            cmd.Parameters.AddWithValue("u", userId);
            var perms = new Dictionary<(Guid Company, Guid Role), List<string>>();
            await using (var r = await cmd.ExecuteReaderAsync(ct))
                while (await r.ReadAsync(ct))
                {
                    var key = (r.GetGuid(0), r.GetGuid(1));
                    if (!perms.TryGetValue(key, out var list)) perms[key] = list = [];
                    if (!r.IsDBNull(2)) list.Add(r.GetString(2));
                }
            foreach (var ((companyId, roleId), codes) in perms)
                if (PrivilegedAccess.IsPrivilegedRole(roleId, codes)) privileged.Add(companyId);
        }
        return [.. privileged.Order()];
    }
}
