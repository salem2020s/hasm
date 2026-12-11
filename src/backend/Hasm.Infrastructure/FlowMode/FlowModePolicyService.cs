using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Npgsql;
using Audit_ = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BusinessAudit;
using D = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CompanyFlowModePolicyDraft;
using P = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CompanyFlowModePolicy;

namespace Hasm.Infrastructure.FlowMode;

/// <summary>
/// The company mode policy per business flow (Phase 3.13 G7, docs/PHASE-3.13-G7-DESIGN.md, D-273, D-313, D-314, D-317). <b>No authorization here by design:</b> <see cref="FlowModePolicyManagementService"/> wraps it. Every write is ONE
/// company transaction (the change and its audit event commit or roll back together). A policy is drafted, edited while a draft, submitted and then approved or rejected by someone who is not its creator, last editor or submitter (D-206);
/// approval appends the immutable, versioned policy row. <b>Nothing here activates anything:</b> no document type has a flow yet (the type-flow table is empty and the runtime role cannot write it), so no document is judged by the
/// policy and no document behaviour changes; recording a policy only prepares the activation gates of the design (section 7).
/// LOCK ORDER of the approval: the flow anchor <c>FOR UPDATE</c> FIRST (through <see cref="FlowAnchorLock"/>, which also sets the marker the guard G7a requires), then the draft row, then the audit append, then the policy insert.
/// </summary>
public sealed class FlowModePolicyService(CompanyDatabaseResolver resolver, CompanyAuditedTransactions transactions, TimeProvider clock, IFlowModeEvidence? evidence = null)
{
    /// <summary>
    /// FAIL CLOSED (independent review of PR 350, round 2, M2; D-314 (6), AG-5): a policy that allows BOTH modes needs the reconciliation evidence of the design (the S4 pending probe and the valuation probe empty at the approval), and no such
    /// mechanism exists on main. Without an <see cref="IFlowModeEvidence"/> every submit and every approval of a both-modes policy is refused, so no such row can ever be written (the policy table is append-only and the guard G7b reads the highest
    /// version without an evidence check, so a row written today could not be corrected later). Production registers none; a later slice supplies the provider with its evidence check and thereby lifts the refusal.
    /// </summary>
    private async Task RequireEvidenceAsync(CompanyAuditedWork work, string flow, bool direct, bool separate, CancellationToken ct)
    {
        if (!(direct && separate)) return;
        if (evidence is null || await evidence.RefusalAsync(work, flow, ct) is { } code) throw new Abort(ConfigStatus.Conflict, evidence is null ? BothModesRefusal : "both_modes_requires_reconciliation_evidence");
    }

    public const string BothModesRefusal = "both_modes_requires_reconciliation_evidence";

    private sealed class Abort(ConfigStatus status, string code, IReadOnlyList<FieldError>? fields = null, long? currentRevision = null) : Exception(code)
    {
        public ConfigResult<T> To<T>() => status == ConfigStatus.Invalid && fields is not null ? ConfigResult<T>.Invalid(fields) : ConfigResult<T>.Fail(status, code, currentRevision);
    }

    private DateTime Now => clock.GetUtcNow().UtcDateTime;
    private static DateTimeOffset Utc(DateTime t) => new(DateTime.SpecifyKind(t, DateTimeKind.Utc));
    private static DateTimeOffset? Utc(NpgsqlDataReader r, int i) => r.IsDBNull(i) ? null : Utc(r.GetDateTime(i));
    private static Guid? G(NpgsqlDataReader r, int i) => r.IsDBNull(i) ? null : r.GetGuid(i);
    private static string? S(NpgsqlDataReader r, int i) => r.IsDBNull(i) ? null : r.GetString(i);

    private static string DraftSelect => $"SELECT d.{D.Id}, d.{D.Flow}, d.{D.AllowDirect}, d.{D.AllowSeparate}, d.{D.Reason}, d.{D.AcknowledgementText}, d.{D.Status}, d.{D.Revision}, d.{D.CreatedBy}, d.{D.CreatedAtUtc}, " +
        $"d.{D.LastEditedBy}, d.{D.UpdatedAtUtc}, d.{D.SubmittedBy}, d.{D.SubmittedAtUtc}, d.{D.DecidedBy}, d.{D.DecidedAtUtc}, d.{D.DecisionReason} FROM {D.Table} d";

    private static FlowModeDraftView ReadDraft(NpgsqlDataReader r) => new(r.GetGuid(0), r.GetString(1), r.GetBoolean(2), r.GetBoolean(3), r.GetString(4), S(r, 5), (FlowModeDraftStatus)r.GetInt16(6), r.GetInt64(7),
        r.GetGuid(8), Utc(r.GetDateTime(9)), r.GetGuid(10), Utc(r.GetDateTime(11)), G(r, 12), Utc(r, 13), G(r, 14), Utc(r, 15), S(r, 16));

    private static string PolicySelect => $"SELECT p.{P.Id}, p.{P.Flow}, p.{P.Version}, p.{P.AllowDirect}, p.{P.AllowSeparate}, p.{P.Reason}, p.{P.AcknowledgementText}, p.{P.CreatedBy}, p.{P.LastEditedBy}, p.{P.SubmittedBy}, " +
        $"p.{P.SubmittedAtUtc}, p.{P.ApprovedBy}, p.{P.ApprovedAtUtc}, p.{P.DraftId}, p.{P.ContentHash} FROM {P.Table} p";

    private static FlowModePolicyView ReadPolicy(NpgsqlDataReader r) => new(r.GetGuid(0), r.GetString(1), r.GetInt32(2), r.GetBoolean(3), r.GetBoolean(4), r.GetString(5), S(r, 6), r.GetGuid(7), r.GetGuid(8), r.GetGuid(9),
        Utc(r.GetDateTime(10)), r.GetGuid(11), Utc(r.GetDateTime(12)), r.GetGuid(13), r.GetString(14));

    private static async Task<FlowModeDraftView?> LoadDraft(NpgsqlConnection conn, NpgsqlTransaction? tx, Guid id, bool forUpdate, CancellationToken ct)
    {
        await using var q = new NpgsqlCommand($"{DraftSelect} WHERE d.{D.Id} = @id{(forUpdate ? " FOR UPDATE OF d" : "")}", conn, tx);
        q.Parameters.AddWithValue("id", id);
        await using var r = await q.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? ReadDraft(r) : null;
    }

    private async Task<ConfigResult<T>> Mutate<T>(Guid companyId, Func<CompanyAuditedWork, Task<T>> work, CancellationToken ct)
    {
        try { return ConfigResult<T>.Ok(await transactions.ExecuteAsync(companyId, work, ct)); }
        catch (Abort a) { return a.To<T>(); }
        catch (FlowAnchorLockException ex) { return ConfigResult<T>.Fail(ConfigStatus.Conflict, ex.Code); }
        catch (PostgresException ex) when (Refusal(ex) is { } code) { return ConfigResult<T>.Fail(ConfigStatus.Conflict, code); }
    }

    /// <summary>The stable code of a refusal raised by the guards of migration 0048 (the message is the code for the marker and the change rule).</summary>
    internal static string? Refusal(PostgresException ex) => ex.SqlState != PostgresErrorCodes.RaiseException ? null : ex.MessageText switch
    {
        "flow_anchor_not_locked" => "flow_anchor_not_locked",
        "flow_mode_policy_missing" => "flow_mode_policy_missing",
        "mode_not_allowed_by_company_policy" => "mode_not_allowed_by_company_policy",
        "a mode is removed only when no open document of the flow needs it" => "flow_mode_change_refused_open_documents",
        "policy versions of a flow are contiguous" => "version_conflict",
        _ => null,
    };

    private static Abort Invalid(IReadOnlyList<FieldError> fields) => new(ConfigStatus.Invalid, "validation_failed", fields);
    private static string Modes(bool direct, bool separate) => direct && separate ? "both" : direct ? "direct" : "separate";

    private static void Normalize(FlowModeDraftInput input, out string reason, out string? ack)
    {
        reason = input.Reason!.Trim();
        ack = string.IsNullOrWhiteSpace(input.AcknowledgementText) ? null : input.AcknowledgementText.Trim();
    }

    /// <summary>Creates a draft of the next policy version of a flow. A draft of the only-one-mode kind carries no acknowledgement; the acknowledgement of "both" may be added before the submit.</summary>
    public Task<ConfigResult<FlowModeDraftView>> CreateDraftAsync(Guid actor, Guid companyId, FlowModeDraftInput? input, CancellationToken ct = default)
    {
        if (input is null) return Task.FromResult(ConfigResult<FlowModeDraftView>.Invalid([new FieldError("body", "required")]));
        var errors = FlowModeValidation.Check(input, forSubmit: false);
        if (errors.Count > 0) return Task.FromResult(ConfigResult<FlowModeDraftView>.Invalid(errors));
        Normalize(input, out var reason, out var ack);
        return Mutate(companyId, async work =>
        {
            var id = Guid.NewGuid();
            await using (var ins = new NpgsqlCommand(
                $"INSERT INTO {D.Table} ({D.Id}, {D.Flow}, {D.AllowDirect}, {D.AllowSeparate}, {D.Reason}, {D.AcknowledgementText}, {D.Status}, {D.Revision}, {D.CreatedBy}, {D.CreatedAtUtc}, {D.LastEditedBy}, {D.UpdatedAtUtc}) " +
                "VALUES (@id, @f, @ad, @as, @r, @ack, 1, 1, @a, @now, @a, @now)", work.Connection, work.Transaction))
            {
                ins.Parameters.AddWithValue("id", id); ins.Parameters.AddWithValue("f", input.Flow!); ins.Parameters.AddWithValue("ad", input.AllowDirect); ins.Parameters.AddWithValue("as", input.AllowSeparate);
                ins.Parameters.AddWithValue("r", reason); ins.Parameters.AddWithValue("ack", (object?)ack ?? DBNull.Value); ins.Parameters.AddWithValue("a", actor); ins.Parameters.AddWithValue("now", Now);
                await ins.ExecuteNonQueryAsync(ct);
            }
            await work.AppendAuditAsync(new AuditEventData(FlowModeAuditEvents.Drafted, ActorUserId: actor, SubjectId: id, Detail: $"flow mode policy draft {id} flow {input.Flow} modes {Modes(input.AllowDirect, input.AllowSeparate)} r1"), ct);
            return (await LoadDraft(work.Connection, work.Transaction, id, false, ct))!;
        }, ct);
    }

    /// <summary>Edits a draft (only while it is a draft); the editor becomes its last editor, which excludes him from approving it (D-206). The flow of a draft never changes.</summary>
    public Task<ConfigResult<FlowModeDraftView>> UpdateDraftAsync(Guid actor, Guid companyId, Guid id, long? expectedRevision, FlowModeDraftInput? input, CancellationToken ct = default)
    {
        if (expectedRevision is null) return Task.FromResult(ConfigResult<FlowModeDraftView>.Fail(ConfigStatus.PreconditionRequired, "precondition_required"));
        if (input is null) return Task.FromResult(ConfigResult<FlowModeDraftView>.Invalid([new FieldError("body", "required")]));
        var errors = FlowModeValidation.Check(input, forSubmit: false);
        if (errors.Count > 0) return Task.FromResult(ConfigResult<FlowModeDraftView>.Invalid(errors));
        Normalize(input, out var reason, out var ack);
        return Mutate(companyId, async work =>
        {
            var cur = await LoadDraft(work.Connection, work.Transaction, id, true, ct) ?? throw new Abort(ConfigStatus.NotFound, "flow_mode_draft_not_found");
            if (cur.Revision != expectedRevision) throw new Abort(ConfigStatus.PreconditionFailed, "revision_conflict", null, cur.Revision);
            if (cur.Status != FlowModeDraftStatus.Draft) throw new Abort(ConfigStatus.Conflict, "flow_mode_draft_not_editable");
            if (input.Flow != cur.Flow) throw Invalid([new FieldError("flow", "flow_cannot_change")]);
            await using (var upd = new NpgsqlCommand(
                $"UPDATE {D.Table} SET {D.AllowDirect} = @ad, {D.AllowSeparate} = @as, {D.Reason} = @r, {D.AcknowledgementText} = @ack, {D.LastEditedBy} = @a, {D.UpdatedAtUtc} = @now, {D.Revision} = {D.Revision} + 1 WHERE {D.Id} = @id", work.Connection, work.Transaction))
            {
                upd.Parameters.AddWithValue("id", id); upd.Parameters.AddWithValue("ad", input.AllowDirect); upd.Parameters.AddWithValue("as", input.AllowSeparate); upd.Parameters.AddWithValue("r", reason);
                upd.Parameters.AddWithValue("ack", (object?)ack ?? DBNull.Value); upd.Parameters.AddWithValue("a", actor); upd.Parameters.AddWithValue("now", Now);
                await upd.ExecuteNonQueryAsync(ct);
            }
            await work.AppendAuditAsync(new AuditEventData(FlowModeAuditEvents.Edited, ActorUserId: actor, SubjectId: id, Detail: $"flow mode policy draft {id} flow {cur.Flow} modes {Modes(input.AllowDirect, input.AllowSeparate)} r{cur.Revision + 1}"), ct);
            return (await LoadDraft(work.Connection, work.Transaction, id, false, ct))!;
        }, ct);
    }

    private Task<ConfigResult<FlowModeDraftView>> Move(Guid actor, Guid companyId, Guid id, long? expectedRevision, FlowModeDraftStatus from, FlowModeDraftStatus to, short auditType, string verb, string? reason, bool needsAck, CancellationToken ct)
    {
        if (expectedRevision is null) return Task.FromResult(ConfigResult<FlowModeDraftView>.Fail(ConfigStatus.PreconditionRequired, "precondition_required"));
        return Mutate(companyId, async work =>
        {
            var cur = await LoadDraft(work.Connection, work.Transaction, id, true, ct) ?? throw new Abort(ConfigStatus.NotFound, "flow_mode_draft_not_found");
            if (cur.Revision != expectedRevision) throw new Abort(ConfigStatus.PreconditionFailed, "revision_conflict", null, cur.Revision);
            if (cur.Status != from && !(to == FlowModeDraftStatus.Cancelled && cur.Status is FlowModeDraftStatus.Draft or FlowModeDraftStatus.Submitted)) throw new Abort(ConfigStatus.Conflict, verb == "submit" ? "flow_mode_draft_not_editable" : "flow_mode_draft_not_submitted");
            if (needsAck) await RequireEvidenceAsync(work, cur.Flow, cur.AllowDirect, cur.AllowSeparate, ct);
            if (needsAck)
            {
                var errors = FlowModeValidation.Check(new FlowModeDraftInput(cur.Flow, cur.AllowDirect, cur.AllowSeparate, cur.Reason, cur.AcknowledgementText), forSubmit: true);
                if (errors.Count > 0) throw Invalid(errors);
            }
            var sql = to switch
            {
                FlowModeDraftStatus.Submitted => $"{D.SubmittedBy} = @a, {D.SubmittedAtUtc} = @now",
                FlowModeDraftStatus.Rejected => $"{D.DecidedBy} = @a, {D.DecidedAtUtc} = @now, {D.DecisionReason} = @reason",
                _ => $"{D.DecidedBy} = NULL",
            };
            await using (var upd = new NpgsqlCommand($"UPDATE {D.Table} SET {D.Status} = @st, {sql}, {D.UpdatedAtUtc} = @now, {D.Revision} = {D.Revision} + 1 WHERE {D.Id} = @id", work.Connection, work.Transaction))
            {
                upd.Parameters.AddWithValue("id", id); upd.Parameters.AddWithValue("st", (short)to); upd.Parameters.AddWithValue("a", actor); upd.Parameters.AddWithValue("now", Now);
                upd.Parameters.AddWithValue("reason", (object?)reason ?? DBNull.Value);
                await upd.ExecuteNonQueryAsync(ct);
            }
            await work.AppendAuditAsync(new AuditEventData(auditType, ActorUserId: actor, SubjectId: id, Detail: $"flow mode policy draft {id} flow {cur.Flow} {verb} r{cur.Revision + 1}"), ct);
            return (await LoadDraft(work.Connection, work.Transaction, id, false, ct))!;
        }, ct);
    }

    /// <summary>Submits a draft for approval (the acknowledgement is required when both modes are allowed). The submitter cannot approve it.</summary>
    public Task<ConfigResult<FlowModeDraftView>> SubmitAsync(Guid actor, Guid companyId, Guid id, long? expectedRevision, CancellationToken ct = default) =>
        Move(actor, companyId, id, expectedRevision, FlowModeDraftStatus.Draft, FlowModeDraftStatus.Submitted, FlowModeAuditEvents.Submitted, "submit", null, true, ct);

    /// <summary>Cancels a draft or a submitted draft (nothing is deleted: the draft stays, cancelled).</summary>
    public Task<ConfigResult<FlowModeDraftView>> CancelAsync(Guid actor, Guid companyId, Guid id, long? expectedRevision, CancellationToken ct = default) =>
        Move(actor, companyId, id, expectedRevision, FlowModeDraftStatus.Draft, FlowModeDraftStatus.Cancelled, FlowModeAuditEvents.Cancelled, "cancel", null, false, ct);

    /// <summary>Rejects a submitted draft with a mandatory reason.</summary>
    public Task<ConfigResult<FlowModeDraftView>> RejectAsync(Guid actor, Guid companyId, Guid id, long? expectedRevision, string? reason, CancellationToken ct = default)
    {
        var text = reason?.Trim() ?? "";
        if (text.Length is < 1 or > 500 || text.Any(char.IsControl)) return Task.FromResult(ConfigResult<FlowModeDraftView>.Invalid([new FieldError("reason", "reason_required")]));
        return Move(actor, companyId, id, expectedRevision, FlowModeDraftStatus.Submitted, FlowModeDraftStatus.Rejected, FlowModeAuditEvents.Rejected, "reject", text, false, ct);
    }

    /// <summary>
    /// Approves a submitted draft by an approver who is not its creator, last editor or submitter, and appends the next version of the flow's policy. The anchor of the flow is taken FIRST (before any read of the draft or the policy
    /// and before the audit append), which serialises concurrent approvals of one flow and every concurrent approval of a flow-bearing document; the change rule of the design (a mode is removed only when no open document needs it)
    /// is judged by PostgreSQL (G7a) under that lock and surfaces as <c>flow_mode_change_refused_open_documents</c>.
    /// </summary>
    public Task<ConfigResult<FlowModePolicyView>> ApproveAsync(Guid actor, Guid companyId, Guid id, long? expectedRevision, CancellationToken ct = default)
    {
        if (expectedRevision is null) return Task.FromResult(ConfigResult<FlowModePolicyView>.Fail(ConfigStatus.PreconditionRequired, "precondition_required"));
        return Mutate(companyId, async work =>
        {
            string flow;
            await using (var q = new NpgsqlCommand($"SELECT d.{D.Flow} FROM {D.Table} d WHERE d.{D.Id} = @id", work.Connection, work.Transaction))
            {
                q.Parameters.AddWithValue("id", id);
                flow = await q.ExecuteScalarAsync(ct) as string ?? throw new Abort(ConfigStatus.NotFound, "flow_mode_draft_not_found");   // the flow of a draft never changes, so this plain read decides only WHICH anchor to take
            }
            await FlowAnchorLock.LockAsync(work, flow, FlowAnchorMode.Update, ct);   // the anchor FIRST: before the draft row, the policy read and the audit append
            var cur = await LoadDraft(work.Connection, work.Transaction, id, true, ct) ?? throw new Abort(ConfigStatus.NotFound, "flow_mode_draft_not_found");
            if (cur.Revision != expectedRevision) throw new Abort(ConfigStatus.PreconditionFailed, "revision_conflict", null, cur.Revision);
            if (cur.Status != FlowModeDraftStatus.Submitted) throw new Abort(ConfigStatus.Conflict, "flow_mode_draft_not_submitted");
            if (Ledger.ApprovalEligibility.IsNotIndependent(actor, cur.CreatedBy, cur.LastEditedBy, cur.SubmittedBy)) throw new Abort(ConfigStatus.Conflict, "approver_not_independent");
            await RequireEvidenceAsync(work, flow, cur.AllowDirect, cur.AllowSeparate, ct);   // after the lock and the independence check, before any write
            int version;
            await using (var q = new NpgsqlCommand($"SELECT COALESCE(max(p.{P.Version}), 0) + 1 FROM {P.Table} p WHERE p.{P.Flow} = @f", work.Connection, work.Transaction))
            {
                q.Parameters.AddWithValue("f", flow);
                version = Convert.ToInt32(await q.ExecuteScalarAsync(ct));
            }
            var now = Now;
            await using (var upd = new NpgsqlCommand(
                $"UPDATE {D.Table} SET {D.Status} = 3, {D.DecidedBy} = @a, {D.DecidedAtUtc} = @now, {D.UpdatedAtUtc} = @now, {D.Revision} = {D.Revision} + 1 WHERE {D.Id} = @id", work.Connection, work.Transaction))
            {
                upd.Parameters.AddWithValue("id", id); upd.Parameters.AddWithValue("a", actor); upd.Parameters.AddWithValue("now", now);
                await upd.ExecuteNonQueryAsync(ct);
            }
            var policyId = Guid.NewGuid();
            var receipt = await work.AppendAuditAsync(new AuditEventData(FlowModeAuditEvents.Approved, ActorUserId: actor, SubjectId: policyId,
                Detail: $"flow mode policy {flow} v{version} modes {Modes(cur.AllowDirect, cur.AllowSeparate)} approved from draft {id}"), ct);
            Guid eventId;
            await using (var q = new NpgsqlCommand($"SELECT a.{Audit_.EventId} FROM {Audit_.Table} a WHERE a.{Audit_.StreamKey} = @s AND a.{Audit_.Seq} = @q", work.Connection, work.Transaction))
            {
                q.Parameters.AddWithValue("s", receipt.StreamKey); q.Parameters.AddWithValue("q", receipt.Seq);
                eventId = (Guid)(await q.ExecuteScalarAsync(ct) ?? throw new InvalidOperationException("the approval audit event was not found after the append"));
            }
            var hash = FlowModeContentHash.Compute(flow, version, cur.AllowDirect, cur.AllowSeparate, cur.Reason, cur.AcknowledgementText);
            await using (var ins = new NpgsqlCommand(
                $"INSERT INTO {P.Table} ({P.Id}, {P.Flow}, {P.Version}, {P.AllowDirect}, {P.AllowSeparate}, {P.Reason}, {P.AcknowledgementText}, {P.CreatedBy}, {P.LastEditedBy}, {P.SubmittedBy}, {P.SubmittedAtUtc}, {P.ApprovedBy}, {P.ApprovedAtUtc}, {P.DraftId}, {P.ContentHash}, {P.AuditEventId}) " +
                "VALUES (@id, @f, @v, @ad, @as, @r, @ack, @cb, @le, @sb, @sat, @ab, @aat, @d, @h, @e)", work.Connection, work.Transaction))
            {
                ins.Parameters.AddWithValue("id", policyId); ins.Parameters.AddWithValue("f", flow); ins.Parameters.AddWithValue("v", version); ins.Parameters.AddWithValue("ad", cur.AllowDirect); ins.Parameters.AddWithValue("as", cur.AllowSeparate);
                ins.Parameters.AddWithValue("r", cur.Reason); ins.Parameters.AddWithValue("ack", (object?)cur.AcknowledgementText ?? DBNull.Value); ins.Parameters.AddWithValue("cb", cur.CreatedBy); ins.Parameters.AddWithValue("le", cur.LastEditedBy);
                ins.Parameters.AddWithValue("sb", cur.SubmittedBy!.Value); ins.Parameters.AddWithValue("sat", cur.SubmittedAtUtc!.Value.UtcDateTime); ins.Parameters.AddWithValue("ab", actor); ins.Parameters.AddWithValue("aat", now);
                ins.Parameters.AddWithValue("d", id); ins.Parameters.AddWithValue("h", hash); ins.Parameters.AddWithValue("e", eventId);
                await ins.ExecuteNonQueryAsync(ct);
            }
            return (await LoadPolicy(work.Connection, work.Transaction, policyId, ct))!;
        }, ct);
    }

    private static async Task<FlowModePolicyView?> LoadPolicy(NpgsqlConnection conn, NpgsqlTransaction? tx, Guid id, CancellationToken ct)
    {
        await using var q = new NpgsqlCommand($"{PolicySelect} WHERE p.{P.Id} = @id", conn, tx);
        q.Parameters.AddWithValue("id", id);
        await using var r = await q.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? ReadPolicy(r) : null;
    }

    public async Task<FlowModeDraftView?> GetDraftAsync(Guid companyId, Guid id, CancellationToken ct = default)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        return await LoadDraft(conn, null, id, false, ct);
    }

    public async Task<IReadOnlyList<FlowModeDraftView>> ListDraftsAsync(Guid companyId, string? flow, FlowModeDraftStatus? status, CancellationToken ct = default)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        await using var q = new NpgsqlCommand($"{DraftSelect} WHERE (@f::text IS NULL OR d.{D.Flow} = @f) AND (@s::smallint IS NULL OR d.{D.Status} = @s) ORDER BY d.{D.CreatedAtUtc} DESC, d.{D.Id} LIMIT 200", conn);
        q.Parameters.AddWithValue("f", (object?)flow ?? DBNull.Value); q.Parameters.Add(new NpgsqlParameter("s", NpgsqlTypes.NpgsqlDbType.Smallint) { Value = status is { } s ? (short)s : DBNull.Value });
        await using var r = await q.ExecuteReaderAsync(ct);
        var rows = new List<FlowModeDraftView>();
        while (await r.ReadAsync(ct)) rows.Add(ReadDraft(r));
        return rows;
    }

    /// <summary>The approved versions of a flow (or of every flow), newest first.</summary>
    public async Task<IReadOnlyList<FlowModePolicyView>> ListPoliciesAsync(Guid companyId, string? flow, CancellationToken ct = default)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        await using var q = new NpgsqlCommand($"{PolicySelect} WHERE (@f::text IS NULL OR p.{P.Flow} = @f) ORDER BY p.{P.Flow}, p.{P.Version} DESC LIMIT 500", conn);
        q.Parameters.AddWithValue("f", (object?)flow ?? DBNull.Value);
        await using var r = await q.ExecuteReaderAsync(ct);
        var rows = new List<FlowModePolicyView>();
        while (await r.ReadAsync(ct)) rows.Add(ReadPolicy(r));
        return rows;
    }

    /// <summary>The effective policy of a flow (its highest approved version), or null when the flow is NOT ACTIVATED for the company (no policy: no default, D-313).</summary>
    public async Task<FlowModePolicyView?> EffectiveAsync(Guid companyId, string flow, CancellationToken ct = default) => (await ListPoliciesAsync(companyId, flow, ct)).FirstOrDefault();
}

/// <summary>Authorized entry point. All permissions are company-scoped: view (<c>company.flowmode.view</c>), configure (create, edit, submit, cancel: <c>company.flowmode.configure</c>) and approve (approve, reject: <c>company.flowmode.approve</c>); in no preset role.</summary>
public sealed class FlowModePolicyManagementService(AccessService access, FlowModePolicyService service)
{
    private static ConfigResult<T> Denied<T>() => ConfigResult<T>.Fail(ConfigStatus.Forbidden, "forbidden");
    private Task<bool> Can(Guid user, Guid company, string code, CancellationToken ct) => access.IsAllowedAsync(user, company, code, ScopeTarget.Company, ct);

    /// <summary>The permission is checked FIRST; the filters (a flow name, a status name) are validated afterwards, so an unauthorized caller learns nothing from the answer.</summary>
    public async Task<ConfigResult<IReadOnlyList<FlowModeDraftView>>> ListDraftsAsync(Guid user, Guid company, string? flow, string? status, CancellationToken ct = default)
    {
        if (!await Can(user, company, PermissionCatalog.Codes.FlowModeView, ct)) return Denied<IReadOnlyList<FlowModeDraftView>>();
        FlowModeDraftStatus? st = status switch { null => null, "draft" => FlowModeDraftStatus.Draft, "submitted" => FlowModeDraftStatus.Submitted, "approved" => FlowModeDraftStatus.Approved, "rejected" => FlowModeDraftStatus.Rejected, "cancelled" => FlowModeDraftStatus.Cancelled, _ => (FlowModeDraftStatus)0 };
        var errors = new List<FieldError>();
        if (flow is not null && !BusinessFlows.IsKnown(flow)) errors.Add(new("flow", "unknown_flow"));
        if (st is { } v && v == 0) errors.Add(new("status", "invalid_request"));
        return errors.Count > 0 ? ConfigResult<IReadOnlyList<FlowModeDraftView>>.Invalid(errors) : ConfigResult<IReadOnlyList<FlowModeDraftView>>.Ok(await service.ListDraftsAsync(company, flow, st, ct));
    }

    public async Task<ConfigResult<FlowModeDraftView>> GetDraftAsync(Guid user, Guid company, Guid id, CancellationToken ct = default)
    {
        if (!await Can(user, company, PermissionCatalog.Codes.FlowModeView, ct)) return Denied<FlowModeDraftView>();
        return await service.GetDraftAsync(company, id, ct) is { } d ? ConfigResult<FlowModeDraftView>.Ok(d) : ConfigResult<FlowModeDraftView>.Fail(ConfigStatus.NotFound, "flow_mode_draft_not_found");
    }

    public async Task<ConfigResult<IReadOnlyList<FlowModePolicyView>>> ListPoliciesAsync(Guid user, Guid company, string? flow, CancellationToken ct = default)
    {
        if (!await Can(user, company, PermissionCatalog.Codes.FlowModeView, ct)) return Denied<IReadOnlyList<FlowModePolicyView>>();
        if (flow is not null && !BusinessFlows.IsKnown(flow)) return ConfigResult<IReadOnlyList<FlowModePolicyView>>.Invalid([new FieldError("flow", "unknown_flow")]);
        return ConfigResult<IReadOnlyList<FlowModePolicyView>>.Ok(await service.ListPoliciesAsync(company, flow, ct));
    }

    public async Task<ConfigResult<FlowModePolicyView>> EffectiveAsync(Guid user, Guid company, string flow, CancellationToken ct = default)
    {
        if (!await Can(user, company, PermissionCatalog.Codes.FlowModeView, ct)) return Denied<FlowModePolicyView>();
        if (!BusinessFlows.IsKnown(flow)) return ConfigResult<FlowModePolicyView>.Invalid([new FieldError("flow", "unknown_flow")]);
        return await service.EffectiveAsync(company, flow, ct) is { } p ? ConfigResult<FlowModePolicyView>.Ok(p) : ConfigResult<FlowModePolicyView>.Fail(ConfigStatus.NotFound, "flow_not_activated");
    }

    public async Task<ConfigResult<FlowModeDraftView>> CreateDraftAsync(Guid user, Guid company, FlowModeDraftInput? input, CancellationToken ct = default) =>
        await Can(user, company, PermissionCatalog.Codes.FlowModeConfigure, ct) ? await service.CreateDraftAsync(user, company, input, ct) : Denied<FlowModeDraftView>();

    public async Task<ConfigResult<FlowModeDraftView>> UpdateDraftAsync(Guid user, Guid company, Guid id, long? revision, FlowModeDraftInput? input, CancellationToken ct = default) =>
        await Can(user, company, PermissionCatalog.Codes.FlowModeConfigure, ct) ? await service.UpdateDraftAsync(user, company, id, revision, input, ct) : Denied<FlowModeDraftView>();

    public async Task<ConfigResult<FlowModeDraftView>> SubmitAsync(Guid user, Guid company, Guid id, long? revision, CancellationToken ct = default) =>
        await Can(user, company, PermissionCatalog.Codes.FlowModeConfigure, ct) ? await service.SubmitAsync(user, company, id, revision, ct) : Denied<FlowModeDraftView>();

    public async Task<ConfigResult<FlowModeDraftView>> CancelAsync(Guid user, Guid company, Guid id, long? revision, CancellationToken ct = default) =>
        await Can(user, company, PermissionCatalog.Codes.FlowModeConfigure, ct) ? await service.CancelAsync(user, company, id, revision, ct) : Denied<FlowModeDraftView>();

    public async Task<ConfigResult<FlowModePolicyView>> ApproveAsync(Guid user, Guid company, Guid id, long? revision, CancellationToken ct = default) =>
        await Can(user, company, PermissionCatalog.Codes.FlowModeApprove, ct) ? await service.ApproveAsync(user, company, id, revision, ct) : Denied<FlowModePolicyView>();

    /// <summary>
    /// Approval inbox (D-576, FR-NC-1): would an approval by the caller pass <see cref="ApproveAsync"/>'s own checks right now? Null = yes; otherwise the refusal code. The same company-wide approve permission, the
    /// submitted state and the independence rule (<see cref="Ledger.ApprovalEligibility.IsNotIndependent"/>); the reconciliation-evidence check runs at decision time as today. Reads only.
    /// </summary>
    internal async Task<string?> DecisionRefusalAsync(Guid user, Guid company, Guid id, CancellationToken ct = default)
    {
        if (!await Can(user, company, PermissionCatalog.Codes.FlowModeApprove, ct)) return "forbidden";
        if (await service.GetDraftAsync(company, id, ct) is not { } d) return "flow_mode_draft_not_found";
        if (d.Status != FlowModeDraftStatus.Submitted) return "flow_mode_draft_not_submitted";
        return Ledger.ApprovalEligibility.IsNotIndependent(user, d.CreatedBy, d.LastEditedBy, d.SubmittedBy) ? "approver_not_independent" : null;
    }

    public async Task<ConfigResult<FlowModeDraftView>> RejectAsync(Guid user, Guid company, Guid id, long? revision, string? reason, CancellationToken ct = default) =>
        await Can(user, company, PermissionCatalog.Codes.FlowModeApprove, ct) ? await service.RejectAsync(user, company, id, revision, reason, ct) : Denied<FlowModeDraftView>();
}

/// <summary>
/// The evidence provider for a policy that allows both modes (design D-314 (6), AG-5). NONE exists on main: the production composition registers none, and the service then refuses every both-modes policy. A later slice implements it (the S4 pending probe and the
/// valuation probe, empty at the approval) and registers it; tests inject a stub where they exercise the both-modes machinery.
/// </summary>
public interface IFlowModeEvidence
{
    /// <summary>Null when the evidence holds for the flow in this transaction; otherwise a refusal text (the service answers <c>both_modes_requires_reconciliation_evidence</c>).</summary>
    Task<string?> RefusalAsync(CompanyAuditedWork work, string flow, CancellationToken ct);
}
