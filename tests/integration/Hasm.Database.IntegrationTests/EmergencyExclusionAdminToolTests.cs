using Hasm.Infrastructure.Approvals;
using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.Identity;
using Hasm.Infrastructure.Security;
using Npgsql;
using EF = Hasm.Infrastructure.SystemDatabase.SystemSchema.EmergencyFlag;
using U = Hasm.Infrastructure.SystemDatabase.SystemSchema.User;
using AB = Hasm.Infrastructure.SystemDatabase.SystemSchema.AdminBootstrap;

namespace Hasm.Database.IntegrationTests;

// Adopted from the independent review of the emergency-flag MAC (review L2): emergency exclusion of OperatorMfaProof and SecondAdministratorBootstrap (D-575)
public class EmergencyExclusionAdminToolTests : ApprovalToolTestBase
{
    private SecondAdministratorBootstrapService Service = null!;
    private MfaVerifier Verifier = null!;
    private int people;
    private string Owner => Options.BuildSystemConnectionString(admin: true);

    private async Task Setup()
    {
        await PrepareAsync();
        var trail = AuditTrail.FromOptions(Opts("k1"), Clock);
        Verifier = new MfaVerifier(FileMfa, new MfaAttemptLimiter(FileStore, Clock), Clock);
        Service = new SecondAdministratorBootstrapService(Owner, Clock, trail, TestIdentityKeys.Instance, Verifier);
    }
    public override async Task DisposeAsync() { if (Service is not null) await Service.DisposeAsync(); await base.DisposeAsync(); }

    private async Task<(UserRecord User, byte[] Secret)> EnrolledAdmin(string prefix)
    {
        var login = prefix + Interlocked.Increment(ref people);
        var user = await FileStore.CreateAdministratorUnapprovedAsync(login, "D " + login, Passwords.Hash(Pw));
        var secret = Totp.GenerateSecret();
        var id = await FileMfa.CreatePendingAsync(user.Id, secret, null);
        Assert.True(await FileMfa.ActivatePendingAsync(user.Id, id, Totp.StepFor(Clock.GetUtcNow()) - 10, null));
        return (user, secret);
    }
    private async Task<UserRecord> Plain(string prefix) { var l = prefix + Interlocked.Increment(ref people); return await FileStore.CreateUserAsync(l, "D " + l, Passwords.Hash(Pw), isAdministrator: false); }
    private string NextCode(byte[] s) { Clock.Advance(TimeSpan.FromSeconds(31)); return Code(s); }
    private string Code(byte[] s, long off = 0) => Totp.Compute(s, Totp.StepFor(Clock.GetUtcNow()) + off);

    private async Task<bool> SetFlagWithKey(Guid id, bool flag)
    {
        await using var conn = new NpgsqlConnection(Owner); await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        var ok = await UserRow.ChangeAsync(conn, tx, TestIdentityKeys.Instance, id, async () =>
        {
            await using var up = new NpgsqlCommand($"UPDATE {U.Table} SET {EF.IsEmergency} = @f WHERE {U.Id} = @id AND {EF.IsEmergency} <> @f", conn, tx);
            up.Parameters.AddWithValue("f", flag); up.Parameters.AddWithValue("id", id);
            return await up.ExecuteNonQueryAsync() == 1;
        }, bump: true, requireValid: true, default);
        await tx.CommitAsync(); return ok;
    }
    private async Task OwnerSetFlag(Guid id, bool flag)
    {
        await using var conn = new NpgsqlConnection(Owner); await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand($"UPDATE {U.Table} SET {EF.IsEmergency} = @f WHERE {U.Id} = @id", conn);
        cmd.Parameters.AddWithValue("f", flag); cmd.Parameters.AddWithValue("id", id);
        Assert.Equal(1, await cmd.ExecuteNonQueryAsync());
    }
    private async Task<bool> IsAdmin(Guid id) { await using var c = new NpgsqlConnection(Owner); await c.OpenAsync(); await using var cmd = new NpgsqlCommand($"SELECT {U.IsIdentityAdministrator} FROM {U.Table} WHERE {U.Id}=@u", c); cmd.Parameters.AddWithValue("u", id); return (bool)(await cmd.ExecuteScalarAsync())!; }
    private async Task<long> Markers() { await using var c = new NpgsqlConnection(Owner); await c.OpenAsync(); await using var cmd = new NpgsqlCommand($"SELECT count(*) FROM {AB.Table}", c); return (long)(await cmd.ExecuteScalarAsync())!; }

    [PostgresFact]
    public async Task Operator_mfa_proof_refuses_a_verified_emergency_administrator_and_a_tampered_flag()
    {
        await Setup();
        var proof = new OperatorMfaProof(Owner, TestIdentityKeys.Instance, Verifier, Clock);
        var (a, sa) = await EnrolledAdmin("opctl");
        var ok = await proof.ProveAsync(a.Login, Code(sa));
        Assert.Null(ok.Cause); Assert.Equal(a.Id, ok.Actor!.UserId);                                // control
        var (e, se) = await EnrolledAdmin("opem");
        Assert.True(await SetFlagWithKey(e.Id, true));
        var r = await proof.ProveAsync(e.Login, Code(se));
        Assert.Equal("operator_not_enrolled_administrator", r.Cause); Assert.Null(r.Actor);
        await OwnerSetFlag(e.Id, false);                                                            // cleared without the key: still refused
        Assert.Equal("operator_not_enrolled_administrator", (await proof.ProveAsync(e.Login, NextCode(se))).Cause);
        var (t, st) = await EnrolledAdmin("optamper");
        await OwnerSetFlag(t.Id, true);                                                             // set without the key
        Assert.Equal("operator_not_enrolled_administrator", (await proof.ProveAsync(t.Login, NextCode(st))).Cause);
    }

    [PostgresFact]
    public async Task Second_admin_bootstrap_refuses_an_emergency_operator()
    {
        await Setup();
        var (e, se) = await EnrolledAdmin("bsop");
        Assert.True(await SetFlagWithKey(e.Id, true));
        var target = await Plain("bstgt");
        var res = await Service.BootstrapAsync(e.Login, Code(se), target.Login, "admin-tool:rev@host");
        Assert.False(res.IsOk);
        Assert.Equal("operator_not_enrolled_administrator", res.Cause);
        Assert.False(await IsAdmin(target.Id)); Assert.Equal(0L, await Markers());
    }

    [PostgresFact]
    public async Task Second_admin_bootstrap_refuses_an_emergency_target_verified_or_tampered()
    {
        await Setup();
        var (a, sa) = await EnrolledAdmin("bsop2");
        var target = await Plain("bsem");
        Assert.True(await SetFlagWithKey(target.Id, true));
        var res = await Service.BootstrapAsync(a.Login, Code(sa), target.Login, "admin-tool:rev@host");
        Assert.Equal("target_not_found", res.Cause);
        Assert.False(await IsAdmin(target.Id)); Assert.Equal(0L, await Markers());
        var t2 = await Plain("bstamp");
        await OwnerSetFlag(target.Id, false);                                                       // free the unique index; target now tampered (cleared without key)
        Assert.Equal("target_not_found", (await Service.BootstrapAsync(a.Login, NextCode(sa), target.Login, "admin-tool:rev@host")).Cause);
        await OwnerSetFlag(t2.Id, true);                                                            // set without key
        Assert.Equal("target_not_found", (await Service.BootstrapAsync(a.Login, NextCode(sa), t2.Login, "admin-tool:rev@host")).Cause);
        Assert.False(await IsAdmin(t2.Id)); Assert.Equal(0L, await Markers());
    }
}
