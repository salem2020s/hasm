using Hasm.Infrastructure.Security;
using Hasm.Infrastructure.Identity;
using Npgsql;
using U = Hasm.Infrastructure.SystemDatabase.SystemSchema.User;

namespace Hasm.Infrastructure.Approvals;

/// <summary>
/// The named-administrator proof of the offline tool (D-099): the operator names an identity administrator and proves that person's SECOND FACTOR (a TOTP code through the one <see cref="MfaVerifier"/>: window, replay guard and throttle).
/// The answer is the <see cref="ApprovalActor"/> the framework acts for, with the proof taken NOW; the framework itself still decides eligibility (active, authentic, administrator, Enrolled, fresh). A wrong, missing, replayed or throttled
/// code, an unknown login, or a user who is not an enrolled administrator is refused with one stable cause and nothing else happens. The code is never logged or returned.
/// </summary>
public sealed class OperatorMfaProof(string connectionString, IdentityKeys identityKeys, MfaVerifier verifier, TimeProvider clock)
{
    public async Task<(ApprovalActor? Actor, string? Cause)> ProveAsync(string operatorLogin, string? code, CancellationToken ct = default)
    {
        if (!LoginName.TryNormalize(operatorLogin, out var login)) return (null, "operator_not_enrolled_administrator");
        UserRow? row;
        await using (var conn = new NpgsqlConnection(connectionString))
        {
            await conn.OpenAsync(ct);
            await using var cmd = new NpgsqlCommand($"SELECT {UserRow.Columns("u")} FROM {U.Table} u WHERE u.{U.Login} = @l", conn);
            cmd.Parameters.AddWithValue("l", login);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            row = await r.ReadAsync(ct) ? UserRow.Read(r) : null;
        }
        if (row is null || row.TrustedEmergency(identityKeys) != false || row.State != 0 || !row.IsAdministrator || row.MfaState != (short)MfaState.Enrolled) return (null, "operator_not_enrolled_administrator");
        var result = await verifier.VerifyAsync(row.Id, code, "admin-tool", ct);
        return result switch
        {
            MfaResult.Verified => (new ApprovalActor(row.Id, clock.GetUtcNow()), null),
            MfaResult.Throttled => (null, "operator_mfa_throttled"),
            MfaResult.Unavailable => (null, "operator_mfa_unavailable"),
            _ => (null, "operator_mfa_invalid"),
        };
    }
}
