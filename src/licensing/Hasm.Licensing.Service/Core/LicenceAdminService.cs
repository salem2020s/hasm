using System.Text.Json;
using Hasm.Licensing.Contracts;
using Npgsql;

namespace Hasm.Licensing.Service.Core;

/// <summary>
/// Domain operations behind the future admin API (slice L7: roles, MFA and the HTTP surface are NOT here; every method takes the audited actor). Lock order everywhere: licence row first, audit append last.
/// Invalidating, replacing, releasing or marking lost NEVER touches an already issued entitlement.
/// </summary>
public sealed class LicenceAdminService(NpgsqlDataSource db, IPepperProvider pepper, TimeProvider clock)
{
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task<Guid> CreateLicenceAsync(LicenceTerms t, string actor)
    {
        var id = Guid.NewGuid();
        await using var c = await db.OpenConnectionAsync();
        await using var tx = await c.BeginTransactionAsync();
        await c.Exec(tx,
            "INSERT INTO licence (id, customer_id, product, model, deployment, max_activations, edition, features, max_companies, seat_mode, seats, client_activation, permanent_major, updates_until, support_until, paid_through, expiry_grace_days, verify_interval_days, offline_grace_days, renewal_notice_days, created_at) VALUES ($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11,$12,$13,$14,$15,$16,$17,$18,$19,$20,$21)",
            id, t.CustomerId, t.Product, t.Model, t.Deployment, t.MaxActivations, t.Edition, t.Features, t.MaxCompanies, t.SeatMode, t.Seats, t.ClientActivation, t.PermanentMajor,
            t.UpdatesUntil, t.SupportUntil, t.PaidThrough, t.ExpiryGraceDays, t.VerifyIntervalDays, t.OfflineGraceDays, t.RenewalNoticeDays, Now);
        await Audit.Append(c, tx, Now, actor, "licence.create", id.ToString());
        await tx.CommitAsync();
        return id;
    }

    /// <summary>Issues a code. The plaintext is returned ONCE; only its HMAC is stored.</summary>
    public async Task<(Guid CodeId, string Code)> IssueCodeAsync(Guid licenceId, string actor, int useLimit = 1)
    {
        var code = Codes.Generate();
        var id = await InsertCodeAsync(licenceId, actor, code, useLimit, "code.issue", null);
        return (id, code);
    }

    private async Task<Guid> InsertCodeAsync(Guid licenceId, string actor, string code, int useLimit, string action, Guid? replaces)
    {
        var id = Guid.NewGuid();
        var hash = Codes.Hash(pepper.GetPepper(), Codes.Normalize(code)!);
        await using var c = await db.OpenConnectionAsync();
        await using var tx = await c.BeginTransactionAsync();
        if (await LicenceRow.LoadAsync(c, tx, licenceId, forUpdate: true) is null) throw new LicensingException(ErrorCodes.NotFound, 404);
        await c.Exec(tx, "INSERT INTO activation_code (id, licence_id, code_hash, use_limit, created_at) VALUES ($1,$2,$3,$4,$5)", id, licenceId, hash, useLimit, Now);
        await Audit.Append(c, tx, Now, actor, action, id.ToString(), $"{{\"licence\":\"{licenceId}\"}}");
        await tx.CommitAsync();
        return id;
    }

    /// <summary>Compromised or withdrawn code: no new activation can use it; activations already made and their issued entitlements stay valid. Returns the activations made with it AT OR AFTER <paramref name="compromisedAt"/> for review.</summary>
    public async Task<IReadOnlyList<Guid>> InvalidateCodeAsync(Guid codeId, string actor, DateTime compromisedAt)
    {
        await using var c = await db.OpenConnectionAsync();
        await using var tx = await c.BeginTransactionAsync();
        var licId = await c.Scalar(tx, "SELECT licence_id FROM activation_code WHERE id = $1", codeId) as Guid? ?? throw new LicensingException(ErrorCodes.NotFound, 404);
        await LicenceRow.LoadAsync(c, tx, licId, forUpdate: true);
        await c.Exec(tx, "UPDATE activation_code SET state = 'invalidated', invalidated_at = $2 WHERE id = $1 AND state = 'active'", codeId, Now);
        var review = new List<Guid>();
        await using (var cmd = c.Cmd(tx, "SELECT id FROM activation WHERE code_id = $1 AND first_seen >= $2 ORDER BY first_seen", codeId, compromisedAt))
        await using (var rd = await cmd.ExecuteReaderAsync())
            while (await rd.ReadAsync()) review.Add(rd.GetGuid(0));
        await Audit.Append(c, tx, Now, actor, "code.invalidate", codeId.ToString(), $"{{\"review\":{review.Count}}}");
        await tx.CommitAsync();
        return review;
    }

    public async Task<(Guid CodeId, string Code)> ReplaceCodeAsync(Guid oldCodeId, string actor, DateTime compromisedAt, int useLimit = 1)
    {
        Guid licId;
        await using (var c0 = await db.OpenConnectionAsync())
            licId = await c0.Scalar(null, "SELECT licence_id FROM activation_code WHERE id = $1", oldCodeId) as Guid? ?? throw new LicensingException(ErrorCodes.NotFound, 404);
        await InvalidateCodeAsync(oldCodeId, actor, compromisedAt);
        var code = Codes.Generate();
        var id = await InsertCodeAsync(licId, actor, code, useLimit, "code.replace", oldCodeId);
        await using var c = await db.OpenConnectionAsync();
        await c.Exec(null, "UPDATE activation_code SET replaced_by = $2 WHERE id = $1", oldCodeId, id);
        return (id, code);
    }

    /// <summary>Upgrade / renewal: changes the licence; issued entitlements are untouched, the next refresh serves the new rights.</summary>
    public async Task UpgradeAsync(Guid licenceId, LicenceUpgrade u, string actor)
    {
        await using var c = await db.OpenConnectionAsync();
        await using var tx = await c.BeginTransactionAsync();
        var l = await LicenceRow.LoadAsync(c, tx, licenceId, forUpdate: true) ?? throw new LicensingException(ErrorCodes.NotFound, 404);
        if (u.MaxActivations is { } m && m < l.ActiveCount) throw new LicensingException(ErrorCodes.LimitBelowActive);
        await c.Exec(tx,
            "UPDATE licence SET max_activations = COALESCE($2, max_activations), max_companies = COALESCE($3, max_companies), seats = COALESCE($4, seats), features = COALESCE($5, features), permanent_major = COALESCE($6, permanent_major), updates_until = COALESCE($7, updates_until), support_until = COALESCE($8, support_until), paid_through = COALESCE($9, paid_through), version = version + 1 WHERE id = $1",
            licenceId, u.MaxActivations, u.MaxCompanies, u.Seats, u.Features, u.PermanentMajor, u.UpdatesUntil, u.SupportUntil, u.PaidThrough);
        await Audit.Append(c, tx, Now, actor, "licence.upgrade", licenceId.ToString(), JsonSerializer.Serialize(new { u.MaxActivations, u.MaxCompanies, u.Seats, u.PermanentMajor }));
        await tx.CommitAsync();
    }

    public async Task SetStatusAsync(Guid licenceId, string status, string actor)
    {
        if (status is not ("active" or "suspended" or "cancelled")) throw new LicensingException(ErrorCodes.RequestInvalid);
        await using var c = await db.OpenConnectionAsync();
        await using var tx = await c.BeginTransactionAsync();
        await LicenceRow.LoadAsync(c, tx, licenceId, forUpdate: true);
        await c.Exec(tx, "UPDATE licence SET status = $2, version = version + 1 WHERE id = $1", licenceId, status);
        await Audit.Append(c, tx, Now, actor, "licence.status", licenceId.ToString(), $"{{\"status\":\"{status}\"}}");
        await tx.CommitAsync();
    }

    // ---- transfer cases (two-person rule is a table constraint) and lost / revoked activations
    public async Task<Guid> OpenTransferCaseAsync(Guid licenceId, string openedBy)
    {
        var id = Guid.NewGuid();
        await using var c = await db.OpenConnectionAsync();
        await using var tx = await c.BeginTransactionAsync();
        await LicenceRow.LoadAsync(c, tx, licenceId, forUpdate: true);
        await c.Exec(tx, "INSERT INTO transfer_case (id, licence_id, opened_by, created_at) VALUES ($1,$2,$3,$4)", id, licenceId, openedBy, Now);
        await Audit.Append(c, tx, Now, openedBy, "transfer.open", id.ToString(), $"{{\"licence\":\"{licenceId}\"}}");
        await tx.CommitAsync();
        return id;
    }

    public async Task ApproveTransferCaseAsync(Guid caseId, string approver)
    {
        await using var c = await db.OpenConnectionAsync();
        await using var tx = await c.BeginTransactionAsync();
        var opener = await c.Scalar(tx, "SELECT opened_by FROM transfer_case WHERE id = $1 AND state = 'open' FOR UPDATE", caseId) as string ?? throw new LicensingException(ErrorCodes.InvalidState);
        if (opener == approver) throw new LicensingException(ErrorCodes.TwoPersonRule);
        await c.Exec(tx, "UPDATE transfer_case SET state = 'approved', approved_by = $2 WHERE id = $1", caseId, approver);
        await Audit.Append(c, tx, Now, approver, "transfer.approve", caseId.ToString());
        await tx.CommitAsync();
    }

    /// <summary>Old installation unreachable: an approved case marks it lost (slot freed). Its already issued perpetual entitlement cannot be recalled (residual 8.1).</summary>
    public Task MarkLostAsync(Guid activationId, Guid caseId, string actor) => FreeAsync(activationId, caseId, actor, "lost", "activation.lost");

    /// <summary>Administrative revoke: stops refresh and status, frees the slot, never invalidates an issued offline perpetual entitlement.</summary>
    public Task RevokeAsync(Guid activationId, string actor) => FreeAsync(activationId, null, actor, "revoked", "activation.revoke");

    private async Task FreeAsync(Guid activationId, Guid? caseId, string actor, string state, string action)
    {
        await using var c = await db.OpenConnectionAsync();
        await using var tx = await c.BeginTransactionAsync();
        var licId = await c.Scalar(tx, "SELECT licence_id FROM activation WHERE id = $1", activationId) as Guid? ?? throw new LicensingException(ErrorCodes.NotFound, 404);
        await LicenceRow.LoadAsync(c, tx, licId, forUpdate: true);
        var act = await ActivationRow.LoadAsync(c, tx, activationId, forUpdate: true)!;
        if (caseId is { } cid && await c.Exec(tx, "UPDATE transfer_case SET state = 'completed', resolved_at = $3 WHERE id = $1 AND licence_id = $2 AND state = 'approved'", cid, licId, Now) != 1)
            throw new LicensingException(ErrorCodes.TransferCaseRequired);
        await ActivationService.FreeSlotAsync(c, tx, act!, state);
        await Audit.Append(c, tx, Now, actor, action, activationId.ToString());
        await tx.CommitAsync();
    }
}
