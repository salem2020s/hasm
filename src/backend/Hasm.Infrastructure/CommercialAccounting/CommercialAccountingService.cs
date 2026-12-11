using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Npgsql;
using NpgsqlTypes;
using A = Hasm.Infrastructure.CompanyDatabase.CompanySchema.Account;
using Audit_ = Hasm.Infrastructure.CompanyDatabase.CompanySchema.BusinessAudit;
using CC = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CompanyCurrency;
using D = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialAccountingDraft;
using DL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialAccountingDraftLine;
using IV = Hasm.Infrastructure.CompanyDatabase.CompanySchema.InventoryAccountingVersion;
using V = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialAccountingVersion;
using VL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialAccountingVersionLine;

namespace Hasm.Infrastructure.CommercialAccounting;

/// <summary>
/// The commercial accounting mapping and recognition policies (Phase 3.13 S4a, docs/PHASE-3.13-S4-ACCOUNTING-DESIGN.md, owner decisions D-322). <b>No authorization here by design:</b> <see cref="CommercialAccountingManagementService"/> wraps it.
/// Every write is ONE company transaction (the change and its audit event commit or roll back together). A mapping is drafted, edited while a draft, submitted and approved or rejected by someone who is not its creator, last editor or
/// submitter (D-206); approval appends the immutable, versioned mapping. <b>Nothing here posts anything and nothing reads these tables for a journal yet</b>: the effect slices (S4d to S4f) will, after their own review. The service validates
/// every submit and approval against the live chart and the closed sets of the owner decisions; PostgreSQL judges the same rules independently when the version rows are written.
/// </summary>
public sealed class CommercialAccountingService(CompanyDatabaseResolver resolver, CompanyAuditedTransactions transactions, ICommercialDocumentTypeRegistry types, TimeProvider clock)
{
    public const int MaxLines = 100;

    private sealed class Abort(ConfigStatus status, string code, IReadOnlyList<FieldError>? fields = null, long? currentRevision = null) : Exception(code)
    {
        public ConfigResult<T> To<T>() => status == ConfigStatus.Invalid && fields is not null ? ConfigResult<T>.Invalid(fields) : ConfigResult<T>.Fail(status, code, currentRevision);
    }

    private DateTime Now => clock.GetUtcNow().UtcDateTime;
    private static DateTimeOffset Utc(DateTime t) => new(DateTime.SpecifyKind(t, DateTimeKind.Utc));
    private static DateTimeOffset? Utc(NpgsqlDataReader r, int i) => r.IsDBNull(i) ? null : Utc(r.GetDateTime(i));
    private static Guid? G(NpgsqlDataReader r, int i) => r.IsDBNull(i) ? null : r.GetGuid(i);
    private static string? S(NpgsqlDataReader r, int i) => r.IsDBNull(i) ? null : r.GetString(i);

    /// <summary>The stable code of a refusal raised by the guards of migration 0049 (the message is the code), or of a lost race for the next version number.</summary>
    internal static string? Refusal(PostgresException ex) => ex.SqlState switch
    {
        PostgresErrorCodes.UniqueViolation when ex.ConstraintName == V.UqVersion => "version_conflict",
        PostgresErrorCodes.RaiseException => ex.MessageText switch
        {
            // the database backstops of rules the service judges first: a race or a bypass answers with the same stable code, never a 500
            "the approver of a mapping differs from its creator, last editor and submitter" => "approver_not_independent",
            "only a draft mapping is edited" or "the lines of a mapping draft change only while it is a draft" or "a mapping draft moves draft -> submitted -> approved or rejected, or is cancelled" => "mapping_draft_not_editable",
            "version_conflict" => "version_conflict",
            "tax_scenario_unsupported" => "tax_scenario_unsupported",
            "account_class_mismatch" => "account_class_mismatch",
            "cogs_issue_counter_unknown" => "cogs_issue_counter_unknown",
            "cogs_clearing_not_supported" => "cogs_clearing_not_supported",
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

    /// <summary>Structure and closed sets (no database): the document types, the trigger values, the account coupling of each trigger and the fail-closed tax scenario.</summary>
    private List<FieldError> CheckStructure(MappingDraftInput input)
    {
        var errors = new List<FieldError>();
        if (input.Note is { } n && NormalizeNote(n) is { Length: > 500 } || input.Note?.Any(char.IsControl) == true) errors.Add(new("note", "invalid_text"));
        var lines = input.Lines ?? [];
        if (lines.Count == 0) { errors.Add(new("lines", "lines_required")); return errors; }
        if (lines.Count > MaxLines) { errors.Add(new("lines", "too_many_lines")); return errors; }
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < lines.Count; i++)
        {
            var l = lines[i];
            string F(string name) => $"lines[{i}].{name}";
            if (string.IsNullOrEmpty(l.DocType)) errors.Add(new(F("docType"), "required"));
            else if (!types.IsRegistered(l.DocType)) errors.Add(new(F("docType"), "unknown_document_type"));
            else if (!seen.Add(l.DocType)) errors.Add(new(F("docType"), "duplicate_document_type"));
            if (l.RevenueTrigger is not (RecognitionTriggers.InvoiceApproval or RecognitionTriggers.DeliveryApproval)) errors.Add(new(F("revenueTrigger"), "invalid_trigger"));
            if (l.TaxTrigger is not (0 or 1 or 2)) errors.Add(new(F("taxTrigger"), "invalid_trigger"));
            else if (l.TaxTrigger > 0) errors.Add(new(F("taxTrigger"), "tax_scenario_unsupported"));   // S4a refuses EVERY declared tax recognition policy (fail closed): the supported-scenario matrix exists only after slice S4d0 (D-322, design section 3); only 0, no policy declared, is accepted
            if (l.DiscountPresentation is not (RecognitionTriggers.GrossWithDiscountAccount or RecognitionTriggers.Net)) errors.Add(new(F("discountPresentation"), "invalid_presentation"));
            if (l.RevenueAccountId is null) errors.Add(new(F("revenueAccountId"), "required"));
            if (l.ReceivableAccountId is null) errors.Add(new(F("receivableAccountId"), "required"));
            if (l.RevenueTrigger == RecognitionTriggers.DeliveryApproval && l.UnbilledReceivableAccountId is null) errors.Add(new(F("unbilledReceivableAccountId"), "unbilled_account_required"));
            if (l.RevenueTrigger == RecognitionTriggers.InvoiceApproval && l.UnbilledReceivableAccountId is not null) errors.Add(new(F("unbilledReceivableAccountId"), "unbilled_account_not_allowed"));
            if (l.DiscountPresentation == RecognitionTriggers.GrossWithDiscountAccount && l.DiscountAccountId is null) errors.Add(new(F("discountAccountId"), "discount_account_required"));
            if (l.DiscountPresentation == RecognitionTriggers.Net && l.DiscountAccountId is not null) errors.Add(new(F("discountAccountId"), "discount_account_not_allowed"));
            if (l.TaxTrigger > 0 && l.TaxOutputAccountId is null) errors.Add(new(F("taxOutputAccountId"), "tax_account_required"));
            if (l.TaxTrigger == 0 && l.TaxOutputAccountId is not null) errors.Add(new(F("taxOutputAccountId"), "tax_account_not_allowed"));
            var ids = new[] { l.RevenueAccountId, l.ReceivableAccountId, l.UnbilledReceivableAccountId, l.DiscountAccountId, l.TaxOutputAccountId, l.CogsAccountId }.Where(x => x is not null).ToList();
            if (ids.Count != ids.Distinct().Count()) errors.Add(new(F("revenueAccountId"), "accounts_must_differ"));
        }
        return errors;
    }

    private sealed record AccountRow(short Type, bool IsGroup, bool IsActive, short Policy, string? Currency);

    /// <summary>The chart and the inventory accounting rules (database): the account classes, postable and active accounts, the base currency, and the COGS account equal to the issue counter account (fail closed otherwise).</summary>
    private static async Task<List<FieldError>> CheckAccounts(CompanyAuditedWork work, IReadOnlyList<MappingLineInput> lines, CancellationToken ct)
    {
        var errors = new List<FieldError>();
        var ids = lines.SelectMany(l => new[] { l.RevenueAccountId, l.ReceivableAccountId, l.UnbilledReceivableAccountId, l.DiscountAccountId, l.TaxOutputAccountId, l.CogsAccountId }).Where(x => x is not null).Select(x => x!.Value).Distinct().ToArray();
        var rows = new Dictionary<Guid, AccountRow>();
        await using (var q = new NpgsqlCommand($"SELECT {A.Id}, {A.Type}, {A.IsGroup}, {A.IsActive}, {A.CurrencyPolicy}, {A.CurrencyCode} FROM {A.Table} WHERE {A.Id} = ANY(@ids) FOR SHARE", work.Connection, work.Transaction))
        {
            q.Parameters.Add(new NpgsqlParameter("ids", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = ids });
            await using var r = await q.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) rows[r.GetGuid(0)] = new AccountRow(r.GetInt16(1), r.GetBoolean(2), r.GetBoolean(3), r.GetInt16(4), r.IsDBNull(5) ? null : r.GetString(5).Trim());
        }
        string? baseCurrency;
        await using (var bq = new NpgsqlCommand($"SELECT {CC.Code} FROM {CC.Table} WHERE {CC.IsBase}", work.Connection, work.Transaction)) baseCurrency = (await bq.ExecuteScalarAsync(ct))?.ToString()?.Trim();
        Guid? issueCounter = null; var issueKnown = false;
        if (lines.Any(l => l.CogsAccountId is not null))
        {
            await using var iq = new NpgsqlCommand($"SELECT i.{IV.IssueCounterAccountId} FROM {IV.Table} i ORDER BY i.{IV.VersionNo} DESC LIMIT 1", work.Connection, work.Transaction);
            await using var ir = await iq.ExecuteReaderAsync(ct);
            if (await ir.ReadAsync(ct)) { issueKnown = true; issueCounter = ir.IsDBNull(0) ? null : ir.GetGuid(0); }
        }
        for (var i = 0; i < lines.Count; i++)
        {
            var l = lines[i];
            void Check(Guid? id, string field, AccountType cls)
            {
                if (id is not { } v) return;
                var f = $"lines[{i}].{field}";
                if (!rows.TryGetValue(v, out var a)) errors.Add(new(f, "account_not_found"));
                else if (a.IsGroup) errors.Add(new(f, "account_not_postable"));
                else if (!a.IsActive) errors.Add(new(f, "account_inactive"));
                else if (a.Type != (short)cls) errors.Add(new(f, "account_class_mismatch"));
                else if (a.Policy == (short)AccountCurrencyPolicy.Specific && !string.Equals(a.Currency, baseCurrency, StringComparison.Ordinal)) errors.Add(new(f, "account_currency_not_base"));
            }
            Check(l.RevenueAccountId, "revenueAccountId", AccountType.Revenue);
            Check(l.ReceivableAccountId, "receivableAccountId", AccountType.Asset);
            Check(l.UnbilledReceivableAccountId, "unbilledReceivableAccountId", AccountType.Asset);
            Check(l.DiscountAccountId, "discountAccountId", AccountType.Revenue);
            Check(l.TaxOutputAccountId, "taxOutputAccountId", AccountType.Liability);
            Check(l.CogsAccountId, "cogsAccountId", AccountType.Expense);
            if (l.CogsAccountId is { } c)
            {
                // the ONE definition of the equality (shared with the effect-time judge, which re-judges it at effect time); a differing COGS account needs the clearing mechanism of slice S4d3 (design and review first, D-322)
                if (CommercialEffectJudge.JudgeCogsEquality(c, issueKnown, issueCounter) is { } cogsCode) errors.Add(new($"lines[{i}].cogsAccountId", cogsCode));
            }
        }
        return errors;
    }

    // ---- reads -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------

    private static string DraftSelect => $"SELECT d.{D.Id}, d.{D.Status}, d.{D.Revision}, d.{D.Note}, d.{D.CreatedBy}, d.{D.CreatedAtUtc}, d.{D.LastEditedBy}, d.{D.UpdatedAtUtc}, d.{D.SubmittedBy}, d.{D.SubmittedAtUtc}, d.{D.DecidedBy}, d.{D.DecidedAtUtc}, d.{D.DecisionReason} FROM {D.Table} d";

    private static MappingLineView ReadLine(NpgsqlDataReader r) => new(r.GetString(0), r.GetInt16(1), r.GetInt16(2), r.GetInt16(3), r.GetGuid(4), r.GetGuid(5), G(r, 6), G(r, 7), G(r, 8), G(r, 9));

    private static async Task<List<MappingLineView>> LoadDraftLines(NpgsqlConnection conn, NpgsqlTransaction? tx, Guid id, CancellationToken ct)
    {
        await using var q = new NpgsqlCommand($"SELECT l.{DL.DocType}, l.{DL.RevenueTrigger}, l.{DL.TaxTrigger}, l.{DL.DiscountPresentation}, l.{DL.RevenueAccountId}, l.{DL.ReceivableAccountId}, l.{DL.UnbilledReceivableAccountId}, l.{DL.DiscountAccountId}, " +
            $"l.{DL.TaxOutputAccountId}, l.{DL.CogsAccountId} FROM {DL.Table} l WHERE l.{DL.DraftId} = @id ORDER BY l.{DL.DocType} COLLATE \"C\"", conn, tx);
        q.Parameters.AddWithValue("id", id);
        await using var r = await q.ExecuteReaderAsync(ct);
        var rows = new List<MappingLineView>();
        while (await r.ReadAsync(ct)) rows.Add(ReadLine(r));
        return rows;
    }

    private static async Task<MappingDraftView?> LoadDraft(NpgsqlConnection conn, NpgsqlTransaction? tx, Guid id, bool forUpdate, CancellationToken ct)
    {
        MappingDraftView? head;
        await using (var q = new NpgsqlCommand($"{DraftSelect} WHERE d.{D.Id} = @id{(forUpdate ? " FOR UPDATE OF d" : "")}", conn, tx))
        {
            q.Parameters.AddWithValue("id", id);
            await using var r = await q.ExecuteReaderAsync(ct);
            head = await r.ReadAsync(ct) ? new MappingDraftView(r.GetGuid(0), (MappingDraftStatus)r.GetInt16(1), r.GetInt64(2), S(r, 3), r.GetGuid(4), Utc(r.GetDateTime(5)), r.GetGuid(6), Utc(r.GetDateTime(7)), G(r, 8), Utc(r, 9), G(r, 10), Utc(r, 11), S(r, 12), []) : null;
        }
        return head is null ? null : head with { Lines = await LoadDraftLines(conn, tx, id, ct) };
    }

    private static async Task InsertDraftLines(CompanyAuditedWork work, Guid draftId, IReadOnlyList<MappingLineInput> lines, CancellationToken ct)
    {
        foreach (var l in lines)
        {
            await using var ins = new NpgsqlCommand($"INSERT INTO {DL.Table} ({DL.DraftId}, {DL.DocType}, {DL.RevenueTrigger}, {DL.TaxTrigger}, {DL.DiscountPresentation}, {DL.RevenueAccountId}, {DL.ReceivableAccountId}, {DL.UnbilledReceivableAccountId}, {DL.DiscountAccountId}, {DL.TaxOutputAccountId}, {DL.CogsAccountId}) " +
                "VALUES (@d, @t, @rt, @tt, @dp, @rev, @rec, @unb, @dis, @tax, @cogs)", work.Connection, work.Transaction);
            ins.Parameters.AddWithValue("d", draftId); ins.Parameters.AddWithValue("t", l.DocType!);
            ins.Parameters.Add(new NpgsqlParameter("rt", NpgsqlDbType.Smallint) { Value = (short)l.RevenueTrigger }); ins.Parameters.Add(new NpgsqlParameter("tt", NpgsqlDbType.Smallint) { Value = (short)l.TaxTrigger }); ins.Parameters.Add(new NpgsqlParameter("dp", NpgsqlDbType.Smallint) { Value = (short)l.DiscountPresentation });
            ins.Parameters.AddWithValue("rev", l.RevenueAccountId!.Value); ins.Parameters.AddWithValue("rec", l.ReceivableAccountId!.Value);
            ins.Parameters.AddWithValue("unb", (object?)l.UnbilledReceivableAccountId ?? DBNull.Value); ins.Parameters.AddWithValue("dis", (object?)l.DiscountAccountId ?? DBNull.Value);
            ins.Parameters.AddWithValue("tax", (object?)l.TaxOutputAccountId ?? DBNull.Value); ins.Parameters.AddWithValue("cogs", (object?)l.CogsAccountId ?? DBNull.Value);
            await ins.ExecuteNonQueryAsync(ct);
        }
    }

    private static MappingLineInput AsInput(MappingLineView l) => new(l.DocType, l.RevenueTrigger, l.TaxTrigger, l.DiscountPresentation, l.RevenueAccountId, l.ReceivableAccountId, l.UnbilledReceivableAccountId, l.DiscountAccountId, l.TaxOutputAccountId, l.CogsAccountId);

    // ---- lifecycle ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------

    public Task<ConfigResult<MappingDraftView>> CreateDraftAsync(Guid actor, Guid companyId, MappingDraftInput? input, CancellationToken ct = default)
    {
        if (input is null) return Task.FromResult(ConfigResult<MappingDraftView>.Invalid([new FieldError("body", "required")]));
        var errors = CheckStructure(input);
        if (errors.Count > 0) return Task.FromResult(ConfigResult<MappingDraftView>.Invalid(errors));
        var note = NormalizeNote(input.Note);
        return Mutate(companyId, async work =>
        {
            var chart = await CheckAccounts(work, input.Lines!, ct);
            if (chart.Count > 0) throw new Abort(ConfigStatus.Invalid, "validation_failed", chart);
            var id = Guid.NewGuid();
            var now = Now;
            await using (var ins = new NpgsqlCommand($"INSERT INTO {D.Table} ({D.Id}, {D.Status}, {D.Revision}, {D.Note}, {D.CreatedBy}, {D.CreatedAtUtc}, {D.LastEditedBy}, {D.UpdatedAtUtc}) VALUES (@id, 1, 1, @n, @a, @now, @a, @now)", work.Connection, work.Transaction))
            {
                ins.Parameters.AddWithValue("id", id); ins.Parameters.AddWithValue("n", (object?)note ?? DBNull.Value); ins.Parameters.AddWithValue("a", actor); ins.Parameters.AddWithValue("now", now);
                await ins.ExecuteNonQueryAsync(ct);
            }
            await InsertDraftLines(work, id, input.Lines!, ct);
            await work.AppendAuditAsync(new AuditEventData(CommercialAccountingAuditEvents.Drafted, ActorUserId: actor, SubjectId: id, Detail: $"commercial accounting mapping draft {id} lines {input.Lines!.Count} r1"), ct);
            return (await LoadDraft(work.Connection, work.Transaction, id, false, ct))!;
        }, ct);
    }

    /// <summary>Edits a draft (only while it is a draft): replaces the note and ALL lines; the editor becomes its last editor, which excludes him from approving it (D-206).</summary>
    public Task<ConfigResult<MappingDraftView>> UpdateDraftAsync(Guid actor, Guid companyId, Guid id, long? expectedRevision, MappingDraftInput? input, CancellationToken ct = default)
    {
        if (expectedRevision is null) return Task.FromResult(ConfigResult<MappingDraftView>.Fail(ConfigStatus.PreconditionRequired, "precondition_required"));
        if (input is null) return Task.FromResult(ConfigResult<MappingDraftView>.Invalid([new FieldError("body", "required")]));
        var errors = CheckStructure(input);
        if (errors.Count > 0) return Task.FromResult(ConfigResult<MappingDraftView>.Invalid(errors));
        var note = NormalizeNote(input.Note);
        return Mutate(companyId, async work =>
        {
            var cur = await LoadDraft(work.Connection, work.Transaction, id, true, ct) ?? throw new Abort(ConfigStatus.NotFound, "mapping_draft_not_found");
            if (cur.Revision != expectedRevision) throw new Abort(ConfigStatus.PreconditionFailed, "revision_conflict", null, cur.Revision);
            if (cur.Status != MappingDraftStatus.Draft) throw new Abort(ConfigStatus.Conflict, "mapping_draft_not_editable");
            var chart = await CheckAccounts(work, input.Lines!, ct);
            if (chart.Count > 0) throw new Abort(ConfigStatus.Invalid, "validation_failed", chart);
            // the draft row FIRST (revision and last editor), then the lines: the database refuses a line change in a transaction that did not write the draft row (migration 0049)
            await using (var upd = new NpgsqlCommand($"UPDATE {D.Table} SET {D.Note} = @n, {D.LastEditedBy} = @a, {D.UpdatedAtUtc} = @now, {D.Revision} = {D.Revision} + 1 WHERE {D.Id} = @id", work.Connection, work.Transaction))
            {
                upd.Parameters.AddWithValue("id", id); upd.Parameters.AddWithValue("n", (object?)note ?? DBNull.Value); upd.Parameters.AddWithValue("a", actor); upd.Parameters.AddWithValue("now", Now);
                await upd.ExecuteNonQueryAsync(ct);
            }
            await using (var del = new NpgsqlCommand($"DELETE FROM {DL.Table} WHERE {DL.DraftId} = @id", work.Connection, work.Transaction)) { del.Parameters.AddWithValue("id", id); await del.ExecuteNonQueryAsync(ct); }
            await InsertDraftLines(work, id, input.Lines!, ct);
            await work.AppendAuditAsync(new AuditEventData(CommercialAccountingAuditEvents.Edited, ActorUserId: actor, SubjectId: id, Detail: $"commercial accounting mapping draft {id} lines {input.Lines!.Count} r{cur.Revision + 1}"), ct);
            return (await LoadDraft(work.Connection, work.Transaction, id, false, ct))!;
        }, ct);
    }

    private Task<ConfigResult<MappingDraftView>> Move(Guid actor, Guid companyId, Guid id, long? expectedRevision, MappingDraftStatus from, MappingDraftStatus to, short auditType, string verb, string? reason, bool validate, CancellationToken ct)
    {
        if (expectedRevision is null) return Task.FromResult(ConfigResult<MappingDraftView>.Fail(ConfigStatus.PreconditionRequired, "precondition_required"));
        return Mutate(companyId, async work =>
        {
            var cur = await LoadDraft(work.Connection, work.Transaction, id, true, ct) ?? throw new Abort(ConfigStatus.NotFound, "mapping_draft_not_found");
            if (cur.Revision != expectedRevision) throw new Abort(ConfigStatus.PreconditionFailed, "revision_conflict", null, cur.Revision);
            if (cur.Status != from && !(to == MappingDraftStatus.Cancelled && cur.Status is MappingDraftStatus.Draft or MappingDraftStatus.Submitted)) throw new Abort(ConfigStatus.Conflict, verb == "submit" ? "mapping_draft_not_editable" : "mapping_draft_not_submitted");
            if (validate) await Revalidate(work, cur, ct);
            var set = to switch
            {
                MappingDraftStatus.Submitted => $"{D.SubmittedBy} = @a, {D.SubmittedAtUtc} = @now",
                MappingDraftStatus.Rejected => $"{D.DecidedBy} = @a, {D.DecidedAtUtc} = @now, {D.DecisionReason} = @reason",
                _ => $"{D.DecidedBy} = NULL",
            };
            await using (var upd = new NpgsqlCommand($"UPDATE {D.Table} SET {D.Status} = @st, {set}, {D.UpdatedAtUtc} = @now, {D.Revision} = {D.Revision} + 1 WHERE {D.Id} = @id", work.Connection, work.Transaction))
            {
                upd.Parameters.AddWithValue("id", id); upd.Parameters.AddWithValue("st", (short)to); upd.Parameters.AddWithValue("a", actor); upd.Parameters.AddWithValue("now", Now);
                upd.Parameters.AddWithValue("reason", (object?)reason ?? DBNull.Value);
                await upd.ExecuteNonQueryAsync(ct);
            }
            await work.AppendAuditAsync(new AuditEventData(auditType, ActorUserId: actor, SubjectId: id, Detail: $"commercial accounting mapping draft {id} {verb} r{cur.Revision + 1}"), ct);
            return (await LoadDraft(work.Connection, work.Transaction, id, false, ct))!;
        }, ct);
    }

    /// <summary>The stored lines are judged again at submit and at approval: the chart may have changed since they were saved.</summary>
    private async Task Revalidate(CompanyAuditedWork work, MappingDraftView cur, CancellationToken ct)
    {
        var input = new MappingDraftInput(cur.Note, [.. cur.Lines.Select(AsInput)]);
        var errors = CheckStructure(input);
        if (errors.Count == 0) errors = await CheckAccounts(work, input.Lines!, ct);
        if (errors.Count > 0) throw new Abort(ConfigStatus.Invalid, "validation_failed", errors);
    }

    public Task<ConfigResult<MappingDraftView>> SubmitAsync(Guid actor, Guid companyId, Guid id, long? expectedRevision, CancellationToken ct = default) =>
        Move(actor, companyId, id, expectedRevision, MappingDraftStatus.Draft, MappingDraftStatus.Submitted, CommercialAccountingAuditEvents.Submitted, "submit", null, true, ct);

    /// <summary>Cancels a draft or a submitted draft (nothing is deleted: the draft stays, cancelled).</summary>
    public Task<ConfigResult<MappingDraftView>> CancelAsync(Guid actor, Guid companyId, Guid id, long? expectedRevision, CancellationToken ct = default) =>
        Move(actor, companyId, id, expectedRevision, MappingDraftStatus.Draft, MappingDraftStatus.Cancelled, CommercialAccountingAuditEvents.Cancelled, "cancel", null, false, ct);

    /// <summary>Rejects a submitted draft with a mandatory reason.</summary>
    public Task<ConfigResult<MappingDraftView>> RejectAsync(Guid actor, Guid companyId, Guid id, long? expectedRevision, string? reason, CancellationToken ct = default)
    {
        var text = reason?.Trim() ?? "";
        if (text.Length is < 1 or > 500 || text.Any(char.IsControl)) return Task.FromResult(ConfigResult<MappingDraftView>.Invalid([new FieldError("reason", "reason_required")]));
        return Move(actor, companyId, id, expectedRevision, MappingDraftStatus.Submitted, MappingDraftStatus.Rejected, CommercialAccountingAuditEvents.Rejected, "reject", text, false, ct);
    }

    /// <summary>
    /// Approves a submitted draft by an approver who is not its creator, last editor or submitter, and appends the next version with its lines. The lines are validated again against the live chart; concurrent approvals race for the next
    /// version number and the loser is refused (<c>version_conflict</c>, unique key and guard). The content hash, the lines and the audit event are verified again by PostgreSQL at commit.
    /// </summary>
    public Task<ConfigResult<MappingVersionView>> ApproveAsync(Guid actor, Guid companyId, Guid id, long? expectedRevision, CancellationToken ct = default)
    {
        if (expectedRevision is null) return Task.FromResult(ConfigResult<MappingVersionView>.Fail(ConfigStatus.PreconditionRequired, "precondition_required"));
        return Mutate(companyId, async work =>
        {
            var cur = await LoadDraft(work.Connection, work.Transaction, id, true, ct) ?? throw new Abort(ConfigStatus.NotFound, "mapping_draft_not_found");
            if (cur.Revision != expectedRevision) throw new Abort(ConfigStatus.PreconditionFailed, "revision_conflict", null, cur.Revision);
            if (cur.Status != MappingDraftStatus.Submitted) throw new Abort(ConfigStatus.Conflict, "mapping_draft_not_submitted");
            if (Ledger.ApprovalEligibility.IsNotIndependent(actor, cur.CreatedBy, cur.LastEditedBy, cur.SubmittedBy)) throw new Abort(ConfigStatus.Conflict, "approver_not_independent");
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
            var receipt = await work.AppendAuditAsync(new AuditEventData(CommercialAccountingAuditEvents.Approved, ActorUserId: actor, SubjectId: versionId, Detail: $"commercial accounting mapping v{version} lines {cur.Lines.Count} approved from draft {id}"), ct);
            Guid eventId;
            await using (var q = new NpgsqlCommand($"SELECT a.{Audit_.EventId} FROM {Audit_.Table} a WHERE a.{Audit_.StreamKey} = @s AND a.{Audit_.Seq} = @q", work.Connection, work.Transaction))
            {
                q.Parameters.AddWithValue("s", receipt.StreamKey); q.Parameters.AddWithValue("q", receipt.Seq);
                eventId = (Guid)(await q.ExecuteScalarAsync(ct) ?? throw new InvalidOperationException("the approval audit event was not found after the append"));
            }
            var hash = CommercialAccountingHash.Compute(version, cur.Note, cur.Lines);
            await using (var ins = new NpgsqlCommand($"INSERT INTO {V.Table} ({V.Id}, {V.Version}, {V.DraftId}, {V.Note}, {V.CreatedBy}, {V.LastEditedBy}, {V.SubmittedBy}, {V.SubmittedAtUtc}, {V.ApprovedBy}, {V.ApprovedAtUtc}, {V.LineCount}, {V.ContentHash}, {V.AuditEventId}) " +
                "VALUES (@id, @v, @d, @n, @cb, @le, @sb, @sat, @ab, @aat, @lc, @h, @e)", work.Connection, work.Transaction))
            {
                ins.Parameters.AddWithValue("id", versionId); ins.Parameters.AddWithValue("v", version); ins.Parameters.AddWithValue("d", id); ins.Parameters.AddWithValue("n", (object?)cur.Note ?? DBNull.Value);
                ins.Parameters.AddWithValue("cb", cur.CreatedBy); ins.Parameters.AddWithValue("le", cur.LastEditedBy); ins.Parameters.AddWithValue("sb", cur.SubmittedBy!.Value); ins.Parameters.AddWithValue("sat", cur.SubmittedAtUtc!.Value.UtcDateTime);
                ins.Parameters.AddWithValue("ab", actor); ins.Parameters.AddWithValue("aat", now); ins.Parameters.AddWithValue("lc", cur.Lines.Count); ins.Parameters.AddWithValue("h", hash); ins.Parameters.AddWithValue("e", eventId);
                await ins.ExecuteNonQueryAsync(ct);
            }
            foreach (var l in cur.Lines)
            {
                await using var li = new NpgsqlCommand($"INSERT INTO {VL.Table} ({VL.VersionId}, {VL.DocType}, {VL.RevenueTrigger}, {VL.TaxTrigger}, {VL.DiscountPresentation}, {VL.RevenueAccountId}, {VL.ReceivableAccountId}, {VL.UnbilledReceivableAccountId}, {VL.DiscountAccountId}, {VL.TaxOutputAccountId}, {VL.CogsAccountId}) " +
                    "VALUES (@v, @t, @rt, @tt, @dp, @rev, @rec, @unb, @dis, @tax, @cogs)", work.Connection, work.Transaction);
                li.Parameters.AddWithValue("v", versionId); li.Parameters.AddWithValue("t", l.DocType);
                li.Parameters.Add(new NpgsqlParameter("rt", NpgsqlDbType.Smallint) { Value = (short)l.RevenueTrigger }); li.Parameters.Add(new NpgsqlParameter("tt", NpgsqlDbType.Smallint) { Value = (short)l.TaxTrigger }); li.Parameters.Add(new NpgsqlParameter("dp", NpgsqlDbType.Smallint) { Value = (short)l.DiscountPresentation });
                li.Parameters.AddWithValue("rev", l.RevenueAccountId); li.Parameters.AddWithValue("rec", l.ReceivableAccountId);
                li.Parameters.AddWithValue("unb", (object?)l.UnbilledReceivableAccountId ?? DBNull.Value); li.Parameters.AddWithValue("dis", (object?)l.DiscountAccountId ?? DBNull.Value);
                li.Parameters.AddWithValue("tax", (object?)l.TaxOutputAccountId ?? DBNull.Value); li.Parameters.AddWithValue("cogs", (object?)l.CogsAccountId ?? DBNull.Value);
                await li.ExecuteNonQueryAsync(ct);
            }
            return new MappingVersionView(versionId, version, id, cur.Note, cur.CreatedBy, cur.LastEditedBy, cur.SubmittedBy.Value, cur.SubmittedAtUtc.Value, actor, new DateTimeOffset(DateTime.SpecifyKind(now, DateTimeKind.Utc)), hash, cur.Lines);
        }, ct);
    }

    // ---- reads -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------

    public async Task<MappingDraftView?> GetDraftAsync(Guid companyId, Guid id, CancellationToken ct = default)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        return await LoadDraft(conn, null, id, false, ct);
    }

    public async Task<IReadOnlyList<MappingDraftView>> ListDraftsAsync(Guid companyId, MappingDraftStatus? status, CancellationToken ct = default)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        var ids = new List<Guid>();
        await using (var q = new NpgsqlCommand($"SELECT d.{D.Id} FROM {D.Table} d WHERE (@s::smallint IS NULL OR d.{D.Status} = @s) ORDER BY d.{D.CreatedAtUtc} DESC, d.{D.Id} LIMIT 100", conn))
        {
            q.Parameters.Add(new NpgsqlParameter("s", NpgsqlDbType.Smallint) { Value = status is { } s ? (short)s : DBNull.Value });
            await using var r = await q.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) ids.Add(r.GetGuid(0));
        }
        var rows = new List<MappingDraftView>();
        foreach (var i in ids) if (await LoadDraft(conn, null, i, false, ct) is { } d) rows.Add(d);
        return rows;
    }

    /// <summary>
    /// The EFFECTIVE approved version as the effect-time judge reads it (S4d-4), inside the caller's own transaction: every version carrying the HIGHEST version number (one in practice; the judge refuses a tie, never guesses) with its lines. Read only.
    /// The same approved rows the S4b pending SQL reads (highest version number), so the seam and the derived pending state agree on which version is effective.
    /// </summary>
    internal static async Task<IReadOnlyList<MappingVersionView>> ReadEffectiveVersionsAsync(NpgsqlConnection connection, NpgsqlTransaction? transaction, CancellationToken ct)
    {
        var heads = new List<MappingVersionView>();
        await using (var q = new NpgsqlCommand($"SELECT v.{V.Id}, v.{V.Version}, v.{V.DraftId}, v.{V.Note}, v.{V.CreatedBy}, v.{V.LastEditedBy}, v.{V.SubmittedBy}, v.{V.SubmittedAtUtc}, v.{V.ApprovedBy}, v.{V.ApprovedAtUtc}, v.{V.ContentHash} FROM {V.Table} v WHERE v.{V.Version} = (SELECT max(m.{V.Version}) FROM {V.Table} m) ORDER BY v.{V.Id}", connection, transaction))
        {
            await using var r = await q.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) heads.Add(new MappingVersionView(r.GetGuid(0), r.GetInt32(1), r.GetGuid(2), S(r, 3), r.GetGuid(4), r.GetGuid(5), r.GetGuid(6), Utc(r.GetDateTime(7)), r.GetGuid(8), Utc(r.GetDateTime(9)), r.GetString(10), []));
        }
        var rows = new List<MappingVersionView>();
        foreach (var h in heads)
        {
            var lines = new List<MappingLineView>();
            await using var q = new NpgsqlCommand($"SELECT l.{VL.DocType}, l.{VL.RevenueTrigger}, l.{VL.TaxTrigger}, l.{VL.DiscountPresentation}, l.{VL.RevenueAccountId}, l.{VL.ReceivableAccountId}, l.{VL.UnbilledReceivableAccountId}, l.{VL.DiscountAccountId}, " +
                $"l.{VL.TaxOutputAccountId}, l.{VL.CogsAccountId} FROM {VL.Table} l WHERE l.{VL.VersionId} = @id ORDER BY l.{VL.DocType} COLLATE \"C\"", connection, transaction);
            q.Parameters.AddWithValue("id", h.Id);
            await using var r = await q.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) lines.Add(ReadLine(r));
            rows.Add(h with { Lines = lines });
        }
        return rows;
    }

    /// <summary>The latest inventory accounting version as the effect-time judge needs it (S4d-4): whether any version exists and its issue counter account. The same read as the S4a COGS equality check. Read only, inside the caller's transaction.</summary>
    internal static async Task<InventoryIssueCounterState> ReadIssueCounterAsync(NpgsqlConnection connection, NpgsqlTransaction? transaction, CancellationToken ct)
    {
        await using var iq = new NpgsqlCommand($"SELECT i.{IV.IssueCounterAccountId} FROM {IV.Table} i ORDER BY i.{IV.VersionNo} DESC LIMIT 1", connection, transaction);
        await using var ir = await iq.ExecuteReaderAsync(ct);
        return await ir.ReadAsync(ct) ? new InventoryIssueCounterState(true, ir.IsDBNull(0) ? null : ir.GetGuid(0)) : new InventoryIssueCounterState(false, null);
    }

    /// <summary>The approved versions, newest first (the first is the effective one; none means: not configured, nothing is guessed).</summary>
    public async Task<IReadOnlyList<MappingVersionView>> ListVersionsAsync(Guid companyId, CancellationToken ct = default)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        var heads = new List<MappingVersionView>();
        await using (var q = new NpgsqlCommand($"SELECT v.{V.Id}, v.{V.Version}, v.{V.DraftId}, v.{V.Note}, v.{V.CreatedBy}, v.{V.LastEditedBy}, v.{V.SubmittedBy}, v.{V.SubmittedAtUtc}, v.{V.ApprovedBy}, v.{V.ApprovedAtUtc}, v.{V.ContentHash} FROM {V.Table} v ORDER BY v.{V.Version} DESC LIMIT 50", conn))
        {
            await using var r = await q.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) heads.Add(new MappingVersionView(r.GetGuid(0), r.GetInt32(1), r.GetGuid(2), S(r, 3), r.GetGuid(4), r.GetGuid(5), r.GetGuid(6), Utc(r.GetDateTime(7)), r.GetGuid(8), Utc(r.GetDateTime(9)), r.GetString(10), []));
        }
        var rows = new List<MappingVersionView>();
        foreach (var h in heads)
        {
            var lines = new List<MappingLineView>();
            await using var q = new NpgsqlCommand($"SELECT l.{VL.DocType}, l.{VL.RevenueTrigger}, l.{VL.TaxTrigger}, l.{VL.DiscountPresentation}, l.{VL.RevenueAccountId}, l.{VL.ReceivableAccountId}, l.{VL.UnbilledReceivableAccountId}, l.{VL.DiscountAccountId}, " +
                $"l.{VL.TaxOutputAccountId}, l.{VL.CogsAccountId} FROM {VL.Table} l WHERE l.{VL.VersionId} = @id ORDER BY l.{VL.DocType} COLLATE \"C\"", conn);
            q.Parameters.AddWithValue("id", h.Id);
            await using var r = await q.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) lines.Add(ReadLine(r));
            rows.Add(h with { Lines = lines });
        }
        return rows;
    }
}

/// <summary>Authorized entry point. All permissions are company-scoped: view (<c>company.commercialaccounting.view</c>), configure (create, edit, submit, cancel: <c>.configure</c>) and approve (approve, reject: <c>.approve</c>); in no preset role.</summary>
public sealed class CommercialAccountingManagementService(AccessService access, CommercialAccountingService service)
{
    private static ConfigResult<T> Denied<T>() => ConfigResult<T>.Fail(ConfigStatus.Forbidden, "forbidden");
    private Task<bool> Can(Guid user, Guid company, string code, CancellationToken ct) => access.IsAllowedAsync(user, company, code, ScopeTarget.Company, ct);

    public async Task<ConfigResult<IReadOnlyList<MappingDraftView>>> ListDraftsAsync(Guid user, Guid company, string? status, CancellationToken ct = default)
    {
        if (!await Can(user, company, PermissionCatalog.Codes.CommercialAccountingView, ct)) return Denied<IReadOnlyList<MappingDraftView>>();
        MappingDraftStatus? st = status switch { null => null, "draft" => MappingDraftStatus.Draft, "submitted" => MappingDraftStatus.Submitted, "approved" => MappingDraftStatus.Approved, "rejected" => MappingDraftStatus.Rejected, "cancelled" => MappingDraftStatus.Cancelled, _ => (MappingDraftStatus)0 };
        if (st is { } v && v == 0) return ConfigResult<IReadOnlyList<MappingDraftView>>.Invalid([new FieldError("status", "invalid_request")]);
        return ConfigResult<IReadOnlyList<MappingDraftView>>.Ok(await service.ListDraftsAsync(company, st, ct));
    }

    public async Task<ConfigResult<MappingDraftView>> GetDraftAsync(Guid user, Guid company, Guid id, CancellationToken ct = default)
    {
        if (!await Can(user, company, PermissionCatalog.Codes.CommercialAccountingView, ct)) return Denied<MappingDraftView>();
        return await service.GetDraftAsync(company, id, ct) is { } d ? ConfigResult<MappingDraftView>.Ok(d) : ConfigResult<MappingDraftView>.Fail(ConfigStatus.NotFound, "mapping_draft_not_found");
    }

    public async Task<ConfigResult<IReadOnlyList<MappingVersionView>>> ListVersionsAsync(Guid user, Guid company, CancellationToken ct = default) =>
        await Can(user, company, PermissionCatalog.Codes.CommercialAccountingView, ct) ? ConfigResult<IReadOnlyList<MappingVersionView>>.Ok(await service.ListVersionsAsync(company, ct)) : Denied<IReadOnlyList<MappingVersionView>>();

    public async Task<ConfigResult<MappingVersionView>> EffectiveAsync(Guid user, Guid company, CancellationToken ct = default)
    {
        if (!await Can(user, company, PermissionCatalog.Codes.CommercialAccountingView, ct)) return Denied<MappingVersionView>();
        return (await service.ListVersionsAsync(company, ct)).FirstOrDefault() is { } v ? ConfigResult<MappingVersionView>.Ok(v) : ConfigResult<MappingVersionView>.Fail(ConfigStatus.NotFound, "accounting_not_configured");
    }

    public async Task<ConfigResult<MappingDraftView>> CreateDraftAsync(Guid user, Guid company, MappingDraftInput? input, CancellationToken ct = default) =>
        await Can(user, company, PermissionCatalog.Codes.CommercialAccountingConfigure, ct) ? await service.CreateDraftAsync(user, company, input, ct) : Denied<MappingDraftView>();

    public async Task<ConfigResult<MappingDraftView>> UpdateDraftAsync(Guid user, Guid company, Guid id, long? revision, MappingDraftInput? input, CancellationToken ct = default) =>
        await Can(user, company, PermissionCatalog.Codes.CommercialAccountingConfigure, ct) ? await service.UpdateDraftAsync(user, company, id, revision, input, ct) : Denied<MappingDraftView>();

    public async Task<ConfigResult<MappingDraftView>> SubmitAsync(Guid user, Guid company, Guid id, long? revision, CancellationToken ct = default) =>
        await Can(user, company, PermissionCatalog.Codes.CommercialAccountingConfigure, ct) ? await service.SubmitAsync(user, company, id, revision, ct) : Denied<MappingDraftView>();

    public async Task<ConfigResult<MappingDraftView>> CancelAsync(Guid user, Guid company, Guid id, long? revision, CancellationToken ct = default) =>
        await Can(user, company, PermissionCatalog.Codes.CommercialAccountingConfigure, ct) ? await service.CancelAsync(user, company, id, revision, ct) : Denied<MappingDraftView>();

    public async Task<ConfigResult<MappingVersionView>> ApproveAsync(Guid user, Guid company, Guid id, long? revision, CancellationToken ct = default) =>
        await Can(user, company, PermissionCatalog.Codes.CommercialAccountingApprove, ct) ? await service.ApproveAsync(user, company, id, revision, ct) : Denied<MappingVersionView>();

    /// <summary>
    /// Approval inbox (D-576, FR-NC-1): would an approval by the caller pass <see cref="ApproveAsync"/>'s own checks right now? Null = yes; otherwise the refusal code. The same company-wide approve permission, the
    /// submitted state and the independence rule (<see cref="Ledger.ApprovalEligibility.IsNotIndependent"/>); the re-validation of the mapping runs at decision time as today. Reads only.
    /// </summary>
    internal async Task<string?> DecisionRefusalAsync(Guid user, Guid company, Guid id, CancellationToken ct = default)
    {
        if (!await Can(user, company, PermissionCatalog.Codes.CommercialAccountingApprove, ct)) return "forbidden";
        if (await service.GetDraftAsync(company, id, ct) is not { } d) return "mapping_draft_not_found";
        if (d.Status != MappingDraftStatus.Submitted) return "mapping_draft_not_submitted";
        return Ledger.ApprovalEligibility.IsNotIndependent(user, d.CreatedBy, d.LastEditedBy, d.SubmittedBy) ? "approver_not_independent" : null;
    }

    public async Task<ConfigResult<MappingDraftView>> RejectAsync(Guid user, Guid company, Guid id, long? revision, string? reason, CancellationToken ct = default) =>
        await Can(user, company, PermissionCatalog.Codes.CommercialAccountingApprove, ct) ? await service.RejectAsync(user, company, id, revision, reason, ct) : Denied<MappingDraftView>();
}
