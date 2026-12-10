using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Npgsql;
using NpgsqlTypes;
using A = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Account;
using Audit_ = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BusinessAudit;
using D = Hasm.Infrastructure.CompanyDatabase.CompanySchema.PurchaseAccountingDraft;
using DT = Hasm.Infrastructure.CompanyDatabase.CompanySchema.PurchaseAccountingDraftTax;
using Rule = Hasm.Infrastructure.CompanyDatabase.CompanySchema.PurchaseAccountingRule;
using Tax = Hasm.Infrastructure.CompanyDatabase.CompanySchema.TaxDefinition;
using V = Hasm.Infrastructure.CompanyDatabase.CompanySchema.PurchaseAccountingVersion;
using VT = Hasm.Infrastructure.CompanyDatabase.CompanySchema.PurchaseAccountingVersionTax;

namespace Hasm.Infrastructure.PurchaseAccounting;

/// <summary>
/// The purchase accounting mapping (Phase 3.15 slice S4a, docs/PHASE-3.15-S4A-PLAN.md, owner decision D-313 Q-P1 A, D-202 pattern). <b>No authorization here by design:</b> <see cref="PurchaseAccountingManagementService"/> wraps it.
/// Every write is ONE company transaction (the change and its audit event commit or roll back together). A mapping is drafted, edited while a draft, submitted and approved or rejected by someone who is not its creator, last editor or
/// submitter (D-206); approval appends the immutable, versioned mapping. <b>INERT: nothing here posts anything, no route exposes it and nothing reads these tables for a journal, a stock movement or a document approval.</b> The service
/// validates every submit and approval against the live chart and the closed sets; the account rules are the ONE PostgreSQL function of migration 0066, which the service calls (so the rule has a single definition) and which PostgreSQL
/// applies again, independently, when the version rows are written.
/// </summary>
public sealed class PurchaseAccountingService(CompanyDatabaseResolver resolver, CompanyAuditedTransactions transactions, TimeProvider clock)
{
    public const int MaxTaxes = 200;

    private sealed class Abort(ConfigStatus status, string code, IReadOnlyList<FieldError>? fields = null, long? currentRevision = null) : Exception(code)
    {
        public ConfigResult<T> To<T>() => status == ConfigStatus.Invalid && fields is not null ? ConfigResult<T>.Invalid(fields) : ConfigResult<T>.Fail(status, code, currentRevision);
    }

    private DateTime Now => clock.GetUtcNow().UtcDateTime;
    private static DateTimeOffset Utc(DateTime t) => new(DateTime.SpecifyKind(t, DateTimeKind.Utc));
    private static DateTimeOffset? Utc(NpgsqlDataReader r, int i) => r.IsDBNull(i) ? null : Utc(r.GetDateTime(i));
    private static Guid? G(NpgsqlDataReader r, int i) => r.IsDBNull(i) ? null : r.GetGuid(i);
    private static string? S(NpgsqlDataReader r, int i) => r.IsDBNull(i) ? null : r.GetString(i);

    /// <summary>The stable code of a refusal raised by the guards of migration 0066 (the message is the code), or of a lost race for the next version number.</summary>
    internal static string? Refusal(PostgresException ex) => ex.SqlState switch
    {
        PostgresErrorCodes.UniqueViolation when ex.ConstraintName == V.UqVersion => "version_conflict",
        PostgresErrorCodes.RaiseException => ex.MessageText switch
        {
            // the database backstops of rules the service judges first: a race or a bypass answers with the same stable code, never a 500
            "the approver of a purchase mapping differs from its creator, last editor and submitter" => "approver_not_independent",
            "only a draft purchase mapping is edited" or "the tax rows of a purchase mapping draft change only while it is a draft" or "a purchase mapping draft moves draft -> submitted -> approved or rejected, or is cancelled" => "mapping_draft_not_editable",
            "version_conflict" => "version_conflict",
            "account_not_found" or "account_not_postable" or "account_inactive" or "account_currency_not_base" or "account_is_inventory" or "account_is_cash_bank" or "account_is_party_control" or "accounts_must_differ" or "tax_not_active" => ex.MessageText,
            _ => null,
        },
        _ => null,
    };

    private async Task<ConfigResult<T>> Mutate<T>(Guid companyId, Func<CompanyAuditedWork, Task<T>> work, CancellationToken ct)
    {
        try { return ConfigResult<T>.Ok(await transactions.ExecuteAsync(companyId, work, ct)); }
        catch (Abort a) { return a.To<T>(); }
        catch (PostgresException ex) when (Refusal(ex) is { } code) { return ConfigResult<T>.Fail(ConfigStatus.Conflict, code); }
    }

    private static string? NormalizeNote(string? note) => string.IsNullOrWhiteSpace(note) ? null : note.Trim();

    // ---- validation -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------

    /// <summary>Structure and closed sets (no database): the required GRNI account, the pairwise different accounts, the recoverability declarations and the account coupling of each.</summary>
    internal static List<FieldError> CheckStructure(PurchaseMappingDraftInput input)
    {
        var errors = new List<FieldError>();
        if (input.Note is { } n && NormalizeNote(n) is { Length: > 500 } || input.Note?.Any(char.IsControl) == true) errors.Add(new("note", "invalid_text"));
        if (input.GrniAccountId is null) errors.Add(new("grniAccountId", "required"));
        var header = new[] { input.GrniAccountId, input.ReturnClearingAccountId, input.ChargeClearingAccountId }.Where(x => x is not null).ToList();
        if (header.Count != header.Distinct().Count()) errors.Add(new("grniAccountId", "accounts_must_differ"));
        var taxes = input.Taxes ?? [];
        if (taxes.Count > MaxTaxes) { errors.Add(new("taxes", "too_many_taxes")); return errors; }
        var seen = new HashSet<Guid>();
        for (var i = 0; i < taxes.Count; i++)
        {
            var t = taxes[i];
            string F(string name) => $"taxes[{i}].{name}";
            if (t.TaxId is null) errors.Add(new(F("taxId"), "required"));
            else if (!seen.Add(t.TaxId.Value)) errors.Add(new(F("taxId"), "duplicate_tax"));
            switch (t.Recoverability)
            {
                case TaxRecoverability.FullyRecoverable:
                    if (t.InputTaxAccountId is null) errors.Add(new(F("inputTaxAccountId"), "input_tax_account_required"));
                    break;
                case TaxRecoverability.ZeroRatedOrExempt:
                    if (t.InputTaxAccountId is not null) errors.Add(new(F("inputTaxAccountId"), "input_tax_account_not_allowed"));
                    break;
                case TaxRecoverability.NonRecoverable or TaxRecoverability.PartlyRecoverable:
                    errors.Add(new(F("recoverability"), "tax_recoverability_not_supported"));   // D-258 LQ-12, plan Q-P5: refused until a recoverability model is designed and reviewed; tax is never capitalized here
                    break;
                default:
                    errors.Add(new(F("recoverability"), "invalid_recoverability"));
                    break;
            }
            if (t.InputTaxAccountId is { } a && header.Contains(a)) errors.Add(new(F("inputTaxAccountId"), "accounts_must_differ"));
        }
        return errors;
    }

    /// <summary>The chart and the tax definitions (database): every account passes the ONE account rule function of migration 0066 (exists, postable, active, base currency, not inventory, not cash or bank, not a party control account) and every tax is an active definition.</summary>
    private static async Task<List<FieldError>> CheckChart(CompanyAuditedWork work, PurchaseMappingDraftInput input, CancellationToken ct)
    {
        var errors = new List<FieldError>();
        var taxes = input.Taxes ?? [];
        var accounts = new List<(Guid Id, string Field)>();
        void Add(Guid? id, string field) { if (id is { } v) accounts.Add((v, field)); }
        Add(input.GrniAccountId, "grniAccountId"); Add(input.ReturnClearingAccountId, "returnClearingAccountId"); Add(input.ChargeClearingAccountId, "chargeClearingAccountId");
        for (var i = 0; i < taxes.Count; i++) Add(taxes[i].InputTaxAccountId, $"taxes[{i}].inputTaxAccountId");
        var ids = accounts.Select(a => a.Id).Distinct().ToArray();
        // lock the accounts (a concurrent deactivation waits for this transaction), then judge them
        await using (var lk = new NpgsqlCommand($"SELECT {A.Id} FROM {A.Table} WHERE {A.Id} = ANY(@ids) FOR SHARE", work.Connection, work.Transaction))
        {
            lk.Parameters.Add(new NpgsqlParameter("ids", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = ids });
            await using var r = await lk.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) { }
        }
        var codes = new Dictionary<Guid, string?>();
        foreach (var id in ids)
        {
            await using var q = new NpgsqlCommand($"SELECT {Rule.FnAccount}(@id)", work.Connection, work.Transaction);
            q.Parameters.AddWithValue("id", id);
            var v = await q.ExecuteScalarAsync(ct);
            codes[id] = v is string s ? s : null;
        }
        foreach (var (id, field) in accounts) if (codes[id] is { } code) errors.Add(new(field, code));
        var taxIds = taxes.Where(t => t.TaxId is not null).Select(t => t.TaxId!.Value).Distinct().ToArray();
        var active = new Dictionary<Guid, bool>();
        await using (var tq = new NpgsqlCommand($"SELECT {Tax.Id}, {Tax.IsActive} FROM {Tax.Table} WHERE {Tax.Id} = ANY(@ids) FOR SHARE", work.Connection, work.Transaction))
        {
            tq.Parameters.Add(new NpgsqlParameter("ids", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = taxIds });
            await using var r = await tq.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) active[r.GetGuid(0)] = r.GetBoolean(1);
        }
        for (var i = 0; i < taxes.Count; i++)
            if (taxes[i].TaxId is { } tid)
            {
                if (!active.TryGetValue(tid, out var on)) errors.Add(new($"taxes[{i}].taxId", "tax_not_found"));
                else if (!on) errors.Add(new($"taxes[{i}].taxId", "tax_not_active"));
            }
        return errors;
    }

    // ---- reads -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------

    private static string DraftSelect => $"SELECT d.{D.Id}, d.{D.Status}, d.{D.Revision}, d.{D.Note}, d.{D.GrniAccountId}, d.{D.ReturnClearingAccountId}, d.{D.ChargeClearingAccountId}, d.{D.CreatedBy}, d.{D.CreatedAtUtc}, d.{D.LastEditedBy}, d.{D.UpdatedAtUtc}, " +
        $"d.{D.SubmittedBy}, d.{D.SubmittedAtUtc}, d.{D.DecidedBy}, d.{D.DecidedAtUtc}, d.{D.DecisionReason} FROM {D.Table} d";

    private static async Task<List<PurchaseTaxDeclarationView>> LoadTaxes(NpgsqlConnection conn, NpgsqlTransaction? tx, string table, string parentCol, string taxCol, string recovCol, string accountCol, Guid id, CancellationToken ct)
    {
        await using var q = new NpgsqlCommand($"SELECT t.{taxCol}, t.{recovCol}, t.{accountCol} FROM {table} t WHERE t.{parentCol} = @id ORDER BY t.{taxCol}::text COLLATE \"C\"", conn, tx);
        q.Parameters.AddWithValue("id", id);
        await using var r = await q.ExecuteReaderAsync(ct);
        var rows = new List<PurchaseTaxDeclarationView>();
        while (await r.ReadAsync(ct)) rows.Add(new(r.GetGuid(0), r.GetInt16(1), G(r, 2)));
        return rows;
    }

    private static Task<List<PurchaseTaxDeclarationView>> LoadDraftTaxes(NpgsqlConnection conn, NpgsqlTransaction? tx, Guid id, CancellationToken ct) => LoadTaxes(conn, tx, DT.Table, DT.DraftId, DT.TaxId, DT.Recoverability, DT.InputTaxAccountId, id, ct);

    private static async Task<PurchaseMappingDraftView?> LoadDraft(NpgsqlConnection conn, NpgsqlTransaction? tx, Guid id, bool forUpdate, CancellationToken ct)
    {
        PurchaseMappingDraftView? head;
        await using (var q = new NpgsqlCommand($"{DraftSelect} WHERE d.{D.Id} = @id{(forUpdate ? " FOR UPDATE OF d" : "")}", conn, tx))
        {
            q.Parameters.AddWithValue("id", id);
            await using var r = await q.ExecuteReaderAsync(ct);
            head = await r.ReadAsync(ct)
                ? new PurchaseMappingDraftView(r.GetGuid(0), (PurchaseMappingDraftStatus)r.GetInt16(1), r.GetInt64(2), S(r, 3), r.GetGuid(4), G(r, 5), G(r, 6), r.GetGuid(7), Utc(r.GetDateTime(8)), r.GetGuid(9), Utc(r.GetDateTime(10)),
                    G(r, 11), Utc(r, 12), G(r, 13), Utc(r, 14), S(r, 15), [])
                : null;
        }
        return head is null ? null : head with { Taxes = await LoadDraftTaxes(conn, tx, id, ct) };
    }

    private static async Task InsertDraftTaxes(CompanyAuditedWork work, Guid draftId, IReadOnlyList<PurchaseTaxDeclarationInput> taxes, CancellationToken ct)
    {
        foreach (var t in taxes)
        {
            await using var ins = new NpgsqlCommand($"INSERT INTO {DT.Table} ({DT.DraftId}, {DT.TaxId}, {DT.Recoverability}, {DT.InputTaxAccountId}) VALUES (@d, @t, @r, @a)", work.Connection, work.Transaction);
            ins.Parameters.AddWithValue("d", draftId); ins.Parameters.AddWithValue("t", t.TaxId!.Value);
            ins.Parameters.Add(new NpgsqlParameter("r", NpgsqlDbType.Smallint) { Value = (short)t.Recoverability });
            ins.Parameters.AddWithValue("a", (object?)t.InputTaxAccountId ?? DBNull.Value);
            await ins.ExecuteNonQueryAsync(ct);
        }
    }

    private static PurchaseMappingDraftInput AsInput(PurchaseMappingDraftView d) =>
        new(d.Note, d.GrniAccountId, d.ReturnClearingAccountId, d.ChargeClearingAccountId, [.. d.Taxes.Select(t => new PurchaseTaxDeclarationInput(t.TaxId, t.Recoverability, t.InputTaxAccountId))]);

    // ---- lifecycle ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------

    public Task<ConfigResult<PurchaseMappingDraftView>> CreateDraftAsync(Guid actor, Guid companyId, PurchaseMappingDraftInput? input, CancellationToken ct = default)
    {
        if (input is null) return Task.FromResult(ConfigResult<PurchaseMappingDraftView>.Invalid([new FieldError("body", "required")]));
        var errors = CheckStructure(input);
        if (errors.Count > 0) return Task.FromResult(ConfigResult<PurchaseMappingDraftView>.Invalid(errors));
        var note = NormalizeNote(input.Note);
        return Mutate(companyId, async work =>
        {
            var chart = await CheckChart(work, input, ct);
            if (chart.Count > 0) throw new Abort(ConfigStatus.Invalid, "validation_failed", chart);
            var id = Guid.NewGuid();
            var now = Now;
            await using (var ins = new NpgsqlCommand($"INSERT INTO {D.Table} ({D.Id}, {D.Status}, {D.Revision}, {D.Note}, {D.GrniAccountId}, {D.ReturnClearingAccountId}, {D.ChargeClearingAccountId}, {D.CreatedBy}, {D.CreatedAtUtc}, {D.LastEditedBy}, {D.UpdatedAtUtc}) " +
                "VALUES (@id, 1, 1, @n, @g, @r, @c, @a, @now, @a, @now)", work.Connection, work.Transaction))
            {
                ins.Parameters.AddWithValue("id", id); ins.Parameters.AddWithValue("n", (object?)note ?? DBNull.Value);
                ins.Parameters.AddWithValue("g", input.GrniAccountId!.Value); ins.Parameters.AddWithValue("r", (object?)input.ReturnClearingAccountId ?? DBNull.Value); ins.Parameters.AddWithValue("c", (object?)input.ChargeClearingAccountId ?? DBNull.Value);
                ins.Parameters.AddWithValue("a", actor); ins.Parameters.AddWithValue("now", now);
                await ins.ExecuteNonQueryAsync(ct);
            }
            await InsertDraftTaxes(work, id, input.Taxes ?? [], ct);
            await work.AppendAuditAsync(new AuditEventData(PurchaseMappingAuditEvents.Drafted, ActorUserId: actor, SubjectId: id, Detail: $"purchase accounting mapping draft {id} taxes {(input.Taxes ?? []).Count} r1"), ct);
            return (await LoadDraft(work.Connection, work.Transaction, id, false, ct))!;
        }, ct);
    }

    /// <summary>Edits a draft (only while it is a draft): replaces the note, the accounts and ALL tax rows; the editor becomes its last editor, which excludes him from approving it (D-206).</summary>
    public Task<ConfigResult<PurchaseMappingDraftView>> UpdateDraftAsync(Guid actor, Guid companyId, Guid id, long? expectedRevision, PurchaseMappingDraftInput? input, CancellationToken ct = default)
    {
        if (expectedRevision is null) return Task.FromResult(ConfigResult<PurchaseMappingDraftView>.Fail(ConfigStatus.PreconditionRequired, "precondition_required"));
        if (input is null) return Task.FromResult(ConfigResult<PurchaseMappingDraftView>.Invalid([new FieldError("body", "required")]));
        var errors = CheckStructure(input);
        if (errors.Count > 0) return Task.FromResult(ConfigResult<PurchaseMappingDraftView>.Invalid(errors));
        var note = NormalizeNote(input.Note);
        return Mutate(companyId, async work =>
        {
            var cur = await LoadDraft(work.Connection, work.Transaction, id, true, ct) ?? throw new Abort(ConfigStatus.NotFound, "mapping_draft_not_found");
            if (cur.Revision != expectedRevision) throw new Abort(ConfigStatus.PreconditionFailed, "revision_conflict", null, cur.Revision);
            if (cur.Status != PurchaseMappingDraftStatus.Draft) throw new Abort(ConfigStatus.Conflict, "mapping_draft_not_editable");
            var chart = await CheckChart(work, input, ct);
            if (chart.Count > 0) throw new Abort(ConfigStatus.Invalid, "validation_failed", chart);
            // the draft row FIRST (revision and last editor), then the tax rows: the database refuses a tax row change in a transaction that did not write the draft row (migration 0066)
            await using (var upd = new NpgsqlCommand($"UPDATE {D.Table} SET {D.Note} = @n, {D.GrniAccountId} = @g, {D.ReturnClearingAccountId} = @r, {D.ChargeClearingAccountId} = @c, {D.LastEditedBy} = @a, {D.UpdatedAtUtc} = @now, {D.Revision} = {D.Revision} + 1 WHERE {D.Id} = @id", work.Connection, work.Transaction))
            {
                upd.Parameters.AddWithValue("id", id); upd.Parameters.AddWithValue("n", (object?)note ?? DBNull.Value);
                upd.Parameters.AddWithValue("g", input.GrniAccountId!.Value); upd.Parameters.AddWithValue("r", (object?)input.ReturnClearingAccountId ?? DBNull.Value); upd.Parameters.AddWithValue("c", (object?)input.ChargeClearingAccountId ?? DBNull.Value);
                upd.Parameters.AddWithValue("a", actor); upd.Parameters.AddWithValue("now", Now);
                await upd.ExecuteNonQueryAsync(ct);
            }
            await using (var del = new NpgsqlCommand($"DELETE FROM {DT.Table} WHERE {DT.DraftId} = @id", work.Connection, work.Transaction)) { del.Parameters.AddWithValue("id", id); await del.ExecuteNonQueryAsync(ct); }
            await InsertDraftTaxes(work, id, input.Taxes ?? [], ct);
            await work.AppendAuditAsync(new AuditEventData(PurchaseMappingAuditEvents.Edited, ActorUserId: actor, SubjectId: id, Detail: $"purchase accounting mapping draft {id} taxes {(input.Taxes ?? []).Count} r{cur.Revision + 1}"), ct);
            return (await LoadDraft(work.Connection, work.Transaction, id, false, ct))!;
        }, ct);
    }

    private Task<ConfigResult<PurchaseMappingDraftView>> Move(Guid actor, Guid companyId, Guid id, long? expectedRevision, PurchaseMappingDraftStatus from, PurchaseMappingDraftStatus to, short auditType, string verb, string? reason, bool validate, CancellationToken ct)
    {
        if (expectedRevision is null) return Task.FromResult(ConfigResult<PurchaseMappingDraftView>.Fail(ConfigStatus.PreconditionRequired, "precondition_required"));
        return Mutate(companyId, async work =>
        {
            var cur = await LoadDraft(work.Connection, work.Transaction, id, true, ct) ?? throw new Abort(ConfigStatus.NotFound, "mapping_draft_not_found");
            if (cur.Revision != expectedRevision) throw new Abort(ConfigStatus.PreconditionFailed, "revision_conflict", null, cur.Revision);
            if (cur.Status != from && !(to == PurchaseMappingDraftStatus.Cancelled && cur.Status is PurchaseMappingDraftStatus.Draft or PurchaseMappingDraftStatus.Submitted)) throw new Abort(ConfigStatus.Conflict, verb == "submit" ? "mapping_draft_not_editable" : "mapping_draft_not_submitted");
            if (validate) await Revalidate(work, cur, ct);
            var set = to switch
            {
                PurchaseMappingDraftStatus.Submitted => $"{D.SubmittedBy} = @a, {D.SubmittedAtUtc} = @now",
                PurchaseMappingDraftStatus.Rejected => $"{D.DecidedBy} = @a, {D.DecidedAtUtc} = @now, {D.DecisionReason} = @reason",
                _ => $"{D.DecidedBy} = NULL",
            };
            await using (var upd = new NpgsqlCommand($"UPDATE {D.Table} SET {D.Status} = @st, {set}, {D.UpdatedAtUtc} = @now, {D.Revision} = {D.Revision} + 1 WHERE {D.Id} = @id", work.Connection, work.Transaction))
            {
                upd.Parameters.AddWithValue("id", id); upd.Parameters.AddWithValue("st", (short)to); upd.Parameters.AddWithValue("a", actor); upd.Parameters.AddWithValue("now", Now);
                upd.Parameters.AddWithValue("reason", (object?)reason ?? DBNull.Value);
                await upd.ExecuteNonQueryAsync(ct);
            }
            await work.AppendAuditAsync(new AuditEventData(auditType, ActorUserId: actor, SubjectId: id, Detail: $"purchase accounting mapping draft {id} {verb} r{cur.Revision + 1}"), ct);
            return (await LoadDraft(work.Connection, work.Transaction, id, false, ct))!;
        }, ct);
    }

    /// <summary>The stored content is judged again at submit and at approval: the chart may have changed since it was saved.</summary>
    private static async Task Revalidate(CompanyAuditedWork work, PurchaseMappingDraftView cur, CancellationToken ct)
    {
        var input = AsInput(cur);
        var errors = CheckStructure(input);
        if (errors.Count == 0) errors = await CheckChart(work, input, ct);
        if (errors.Count > 0) throw new Abort(ConfigStatus.Invalid, "validation_failed", errors);
    }

    public Task<ConfigResult<PurchaseMappingDraftView>> SubmitAsync(Guid actor, Guid companyId, Guid id, long? expectedRevision, CancellationToken ct = default) =>
        Move(actor, companyId, id, expectedRevision, PurchaseMappingDraftStatus.Draft, PurchaseMappingDraftStatus.Submitted, PurchaseMappingAuditEvents.Submitted, "submit", null, true, ct);

    /// <summary>Cancels a draft or a submitted draft (nothing is deleted: the draft stays, cancelled).</summary>
    public Task<ConfigResult<PurchaseMappingDraftView>> CancelAsync(Guid actor, Guid companyId, Guid id, long? expectedRevision, CancellationToken ct = default) =>
        Move(actor, companyId, id, expectedRevision, PurchaseMappingDraftStatus.Draft, PurchaseMappingDraftStatus.Cancelled, PurchaseMappingAuditEvents.Cancelled, "cancel", null, false, ct);

    /// <summary>Rejects a submitted draft with a mandatory reason.</summary>
    public Task<ConfigResult<PurchaseMappingDraftView>> RejectAsync(Guid actor, Guid companyId, Guid id, long? expectedRevision, string? reason, CancellationToken ct = default)
    {
        var text = reason?.Trim() ?? "";
        if (text.Length is < 1 or > 500 || text.Any(char.IsControl)) return Task.FromResult(ConfigResult<PurchaseMappingDraftView>.Invalid([new FieldError("reason", "reason_required")]));
        return Move(actor, companyId, id, expectedRevision, PurchaseMappingDraftStatus.Submitted, PurchaseMappingDraftStatus.Rejected, PurchaseMappingAuditEvents.Rejected, "reject", text, false, ct);
    }

    /// <summary>
    /// Approves a submitted draft by an approver who is not its creator, last editor or submitter, and appends the next version with its tax rows. The content is validated again against the live chart; concurrent approvals race for the next
    /// version number and the loser is refused (<c>version_conflict</c>, unique key and guard). The content hash, the tax rows and the audit event are verified again by PostgreSQL at commit.
    /// </summary>
    public Task<ConfigResult<PurchaseMappingVersionView>> ApproveAsync(Guid actor, Guid companyId, Guid id, long? expectedRevision, CancellationToken ct = default)
    {
        if (expectedRevision is null) return Task.FromResult(ConfigResult<PurchaseMappingVersionView>.Fail(ConfigStatus.PreconditionRequired, "precondition_required"));
        return Mutate(companyId, async work =>
        {
            var cur = await LoadDraft(work.Connection, work.Transaction, id, true, ct) ?? throw new Abort(ConfigStatus.NotFound, "mapping_draft_not_found");
            if (cur.Revision != expectedRevision) throw new Abort(ConfigStatus.PreconditionFailed, "revision_conflict", null, cur.Revision);
            if (cur.Status != PurchaseMappingDraftStatus.Submitted) throw new Abort(ConfigStatus.Conflict, "mapping_draft_not_submitted");
            if (actor == cur.CreatedBy || actor == cur.LastEditedBy || actor == cur.SubmittedBy) throw new Abort(ConfigStatus.Conflict, "approver_not_independent");
            await Revalidate(work, cur, ct);
            int version;
            await using (var q = new NpgsqlCommand($"SELECT COALESCE(max(v.{V.Version}), 0) + 1 FROM {V.Table} v", work.Connection, work.Transaction)) version = Convert.ToInt32(await q.ExecuteScalarAsync(ct));
            var now = Now;
            await using (var upd = new NpgsqlCommand($"UPDATE {D.Table} SET {D.Status} = 3, {D.DecidedBy} = @a, {D.DecidedAtUtc} = @now, {D.UpdatedAtUtc} = @now, {D.Revision} = {D.Revision} + 1 WHERE {D.Id} = @id", work.Connection, work.Transaction))
            {
                upd.Parameters.AddWithValue("id", id); upd.Parameters.AddWithValue("a", actor); upd.Parameters.AddWithValue("now", now);
                await upd.ExecuteNonQueryAsync(ct);
            }
            var versionId = Guid.NewGuid();
            var receipt = await work.AppendAuditAsync(new AuditEventData(PurchaseMappingAuditEvents.Approved, ActorUserId: actor, SubjectId: versionId, Detail: $"purchase accounting mapping v{version} taxes {cur.Taxes.Count} approved from draft {id}"), ct);
            Guid eventId;
            await using (var q = new NpgsqlCommand($"SELECT a.{Audit_.EventId} FROM {Audit_.Table} a WHERE a.{Audit_.StreamKey} = @s AND a.{Audit_.Seq} = @q", work.Connection, work.Transaction))
            {
                q.Parameters.AddWithValue("s", receipt.StreamKey); q.Parameters.AddWithValue("q", receipt.Seq);
                eventId = (Guid)(await q.ExecuteScalarAsync(ct) ?? throw new InvalidOperationException("the approval audit event was not found after the append"));
            }
            var hash = PurchaseAccountingHash.Compute(version, cur.Note, cur.GrniAccountId, cur.ReturnClearingAccountId, cur.ChargeClearingAccountId, cur.Taxes);
            await using (var ins = new NpgsqlCommand($"INSERT INTO {V.Table} ({V.Id}, {V.Version}, {V.DraftId}, {V.Note}, {V.GrniAccountId}, {V.ReturnClearingAccountId}, {V.ChargeClearingAccountId}, {V.CreatedBy}, {V.LastEditedBy}, {V.SubmittedBy}, {V.SubmittedAtUtc}, {V.ApprovedBy}, {V.ApprovedAtUtc}, {V.TaxCount}, {V.ContentHash}, {V.AuditEventId}) " +
                "VALUES (@id, @v, @d, @n, @g, @r, @c, @cb, @le, @sb, @sat, @ab, @aat, @tc, @h, @e)", work.Connection, work.Transaction))
            {
                ins.Parameters.AddWithValue("id", versionId); ins.Parameters.AddWithValue("v", version); ins.Parameters.AddWithValue("d", id); ins.Parameters.AddWithValue("n", (object?)cur.Note ?? DBNull.Value);
                ins.Parameters.AddWithValue("g", cur.GrniAccountId); ins.Parameters.AddWithValue("r", (object?)cur.ReturnClearingAccountId ?? DBNull.Value); ins.Parameters.AddWithValue("c", (object?)cur.ChargeClearingAccountId ?? DBNull.Value);
                ins.Parameters.AddWithValue("cb", cur.CreatedBy); ins.Parameters.AddWithValue("le", cur.LastEditedBy); ins.Parameters.AddWithValue("sb", cur.SubmittedBy!.Value); ins.Parameters.AddWithValue("sat", cur.SubmittedAtUtc!.Value.UtcDateTime);
                ins.Parameters.AddWithValue("ab", actor); ins.Parameters.AddWithValue("aat", now); ins.Parameters.AddWithValue("tc", cur.Taxes.Count); ins.Parameters.AddWithValue("h", hash); ins.Parameters.AddWithValue("e", eventId);
                await ins.ExecuteNonQueryAsync(ct);
            }
            foreach (var t in cur.Taxes)
            {
                await using var li = new NpgsqlCommand($"INSERT INTO {VT.Table} ({VT.VersionId}, {VT.TaxId}, {VT.Recoverability}, {VT.InputTaxAccountId}) VALUES (@v, @t, @r, @a)", work.Connection, work.Transaction);
                li.Parameters.AddWithValue("v", versionId); li.Parameters.AddWithValue("t", t.TaxId);
                li.Parameters.Add(new NpgsqlParameter("r", NpgsqlDbType.Smallint) { Value = (short)t.Recoverability });
                li.Parameters.AddWithValue("a", (object?)t.InputTaxAccountId ?? DBNull.Value);
                await li.ExecuteNonQueryAsync(ct);
            }
            return new PurchaseMappingVersionView(versionId, version, id, cur.Note, cur.GrniAccountId, cur.ReturnClearingAccountId, cur.ChargeClearingAccountId, cur.CreatedBy, cur.LastEditedBy, cur.SubmittedBy.Value, cur.SubmittedAtUtc.Value, actor,
                new DateTimeOffset(DateTime.SpecifyKind(now, DateTimeKind.Utc)), hash, cur.Taxes);
        }, ct);
    }

    // ---- reads -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------

    public async Task<PurchaseMappingDraftView?> GetDraftAsync(Guid companyId, Guid id, CancellationToken ct = default)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        return await LoadDraft(conn, null, id, false, ct);
    }

    public async Task<IReadOnlyList<PurchaseMappingDraftView>> ListDraftsAsync(Guid companyId, PurchaseMappingDraftStatus? status, CancellationToken ct = default)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        var ids = new List<Guid>();
        await using (var q = new NpgsqlCommand($"SELECT d.{D.Id} FROM {D.Table} d WHERE (@s::smallint IS NULL OR d.{D.Status} = @s) ORDER BY d.{D.CreatedAtUtc} DESC, d.{D.Id} LIMIT 100", conn))
        {
            q.Parameters.Add(new NpgsqlParameter("s", NpgsqlDbType.Smallint) { Value = status is { } s ? (short)s : DBNull.Value });
            await using var r = await q.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) ids.Add(r.GetGuid(0));
        }
        var rows = new List<PurchaseMappingDraftView>();
        foreach (var i in ids) if (await LoadDraft(conn, null, i, false, ct) is { } d) rows.Add(d);
        return rows;
    }

    /// <summary>The approved versions, newest first (the first is the effective one; none means: not configured, nothing is guessed and no purchase posting can use a mapping).</summary>
    public async Task<IReadOnlyList<PurchaseMappingVersionView>> ListVersionsAsync(Guid companyId, CancellationToken ct = default)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        var heads = new List<PurchaseMappingVersionView>();
        await using (var q = new NpgsqlCommand($"SELECT v.{V.Id}, v.{V.Version}, v.{V.DraftId}, v.{V.Note}, v.{V.GrniAccountId}, v.{V.ReturnClearingAccountId}, v.{V.ChargeClearingAccountId}, v.{V.CreatedBy}, v.{V.LastEditedBy}, v.{V.SubmittedBy}, v.{V.SubmittedAtUtc}, " +
            $"v.{V.ApprovedBy}, v.{V.ApprovedAtUtc}, v.{V.ContentHash} FROM {V.Table} v ORDER BY v.{V.Version} DESC LIMIT 50", conn))
        {
            await using var r = await q.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) heads.Add(new PurchaseMappingVersionView(r.GetGuid(0), r.GetInt32(1), r.GetGuid(2), S(r, 3), r.GetGuid(4), G(r, 5), G(r, 6), r.GetGuid(7), r.GetGuid(8), r.GetGuid(9), Utc(r.GetDateTime(10)), r.GetGuid(11), Utc(r.GetDateTime(12)), r.GetString(13), []));
        }
        var rows = new List<PurchaseMappingVersionView>();
        foreach (var h in heads) rows.Add(h with { Taxes = await LoadTaxes(conn, null, VT.Table, VT.VersionId, VT.TaxId, VT.Recoverability, VT.InputTaxAccountId, h.Id, ct) });
        return rows;
    }
}

/// <summary>
/// Authorized entry point. All permissions are company-scoped: view (<c>company.purchasemappings.view</c>), configure (create, edit, submit, cancel: <c>.configure</c>) and approve (approve, reject: <c>.approve</c>); in no preset role.
/// INERT: no HTTP route and no consumer exists in slice S4a.
/// </summary>
public sealed class PurchaseAccountingManagementService(AccessService access, PurchaseAccountingService service)
{
    private static ConfigResult<T> Denied<T>() => ConfigResult<T>.Fail(ConfigStatus.Forbidden, "forbidden");
    private Task<bool> Can(Guid user, Guid company, string code, CancellationToken ct) => access.IsAllowedAsync(user, company, code, ScopeTarget.Company, ct);

    public async Task<ConfigResult<IReadOnlyList<PurchaseMappingDraftView>>> ListDraftsAsync(Guid user, Guid company, string? status, CancellationToken ct = default)
    {
        if (!await Can(user, company, PermissionCatalog.Codes.PurchaseMappingsView, ct)) return Denied<IReadOnlyList<PurchaseMappingDraftView>>();
        PurchaseMappingDraftStatus? st = status switch { null => null, "draft" => PurchaseMappingDraftStatus.Draft, "submitted" => PurchaseMappingDraftStatus.Submitted, "approved" => PurchaseMappingDraftStatus.Approved, "rejected" => PurchaseMappingDraftStatus.Rejected, "cancelled" => PurchaseMappingDraftStatus.Cancelled, _ => (PurchaseMappingDraftStatus)0 };
        if (st is { } v && v == 0) return ConfigResult<IReadOnlyList<PurchaseMappingDraftView>>.Invalid([new FieldError("status", "invalid_request")]);
        return ConfigResult<IReadOnlyList<PurchaseMappingDraftView>>.Ok(await service.ListDraftsAsync(company, st, ct));
    }

    public async Task<ConfigResult<PurchaseMappingDraftView>> GetDraftAsync(Guid user, Guid company, Guid id, CancellationToken ct = default)
    {
        if (!await Can(user, company, PermissionCatalog.Codes.PurchaseMappingsView, ct)) return Denied<PurchaseMappingDraftView>();
        return await service.GetDraftAsync(company, id, ct) is { } d ? ConfigResult<PurchaseMappingDraftView>.Ok(d) : ConfigResult<PurchaseMappingDraftView>.Fail(ConfigStatus.NotFound, "mapping_draft_not_found");
    }

    public async Task<ConfigResult<IReadOnlyList<PurchaseMappingVersionView>>> ListVersionsAsync(Guid user, Guid company, CancellationToken ct = default) =>
        await Can(user, company, PermissionCatalog.Codes.PurchaseMappingsView, ct) ? ConfigResult<IReadOnlyList<PurchaseMappingVersionView>>.Ok(await service.ListVersionsAsync(company, ct)) : Denied<IReadOnlyList<PurchaseMappingVersionView>>();

    public async Task<ConfigResult<PurchaseMappingVersionView>> EffectiveAsync(Guid user, Guid company, CancellationToken ct = default)
    {
        if (!await Can(user, company, PermissionCatalog.Codes.PurchaseMappingsView, ct)) return Denied<PurchaseMappingVersionView>();
        return (await service.ListVersionsAsync(company, ct)).FirstOrDefault() is { } v ? ConfigResult<PurchaseMappingVersionView>.Ok(v) : ConfigResult<PurchaseMappingVersionView>.Fail(ConfigStatus.NotFound, "purchase_mapping_not_configured");
    }

    public async Task<ConfigResult<PurchaseMappingDraftView>> CreateDraftAsync(Guid user, Guid company, PurchaseMappingDraftInput? input, CancellationToken ct = default) =>
        await Can(user, company, PermissionCatalog.Codes.PurchaseMappingsConfigure, ct) ? await service.CreateDraftAsync(user, company, input, ct) : Denied<PurchaseMappingDraftView>();

    public async Task<ConfigResult<PurchaseMappingDraftView>> UpdateDraftAsync(Guid user, Guid company, Guid id, long? revision, PurchaseMappingDraftInput? input, CancellationToken ct = default) =>
        await Can(user, company, PermissionCatalog.Codes.PurchaseMappingsConfigure, ct) ? await service.UpdateDraftAsync(user, company, id, revision, input, ct) : Denied<PurchaseMappingDraftView>();

    public async Task<ConfigResult<PurchaseMappingDraftView>> SubmitAsync(Guid user, Guid company, Guid id, long? revision, CancellationToken ct = default) =>
        await Can(user, company, PermissionCatalog.Codes.PurchaseMappingsConfigure, ct) ? await service.SubmitAsync(user, company, id, revision, ct) : Denied<PurchaseMappingDraftView>();

    public async Task<ConfigResult<PurchaseMappingDraftView>> CancelAsync(Guid user, Guid company, Guid id, long? revision, CancellationToken ct = default) =>
        await Can(user, company, PermissionCatalog.Codes.PurchaseMappingsConfigure, ct) ? await service.CancelAsync(user, company, id, revision, ct) : Denied<PurchaseMappingDraftView>();

    public async Task<ConfigResult<PurchaseMappingVersionView>> ApproveAsync(Guid user, Guid company, Guid id, long? revision, CancellationToken ct = default) =>
        await Can(user, company, PermissionCatalog.Codes.PurchaseMappingsApprove, ct) ? await service.ApproveAsync(user, company, id, revision, ct) : Denied<PurchaseMappingVersionView>();

    public async Task<ConfigResult<PurchaseMappingDraftView>> RejectAsync(Guid user, Guid company, Guid id, long? revision, string? reason, CancellationToken ct = default) =>
        await Can(user, company, PermissionCatalog.Codes.PurchaseMappingsApprove, ct) ? await service.RejectAsync(user, company, id, revision, reason, ct) : Denied<PurchaseMappingDraftView>();
}
