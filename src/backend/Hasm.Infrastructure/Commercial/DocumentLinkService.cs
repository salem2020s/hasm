using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Npgsql;
using NpgsqlTypes;
using CD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument;
using CL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentLine;
using DL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.DocumentLink;
using JE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.JournalEntry;
using AER = Hasm.Infrastructure.CompanyDatabase.CompanySchema.AccountingEventRecord;
using RR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.RevenueRecognitionRecord;
using SC = Hasm.Infrastructure.CompanyDatabase.CompanySchema.DocumentShortClose;
using Role = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentRole;

namespace Hasm.Infrastructure.Commercial;

/// <summary>
/// The audited company-side store of links between commercial documents (Phase 3.13 slice S2, decisions D-074..D-077). <b>No authorization here by design:</b> <see cref="DocumentLinkManagementService"/> wraps it.
/// A link is written in ONE company transaction that mirrors the PostgreSQL guard in the same order: the two lines are locked (in id order), the two documents are share-locked, then every rule is checked with the stable code
/// a caller needs, and the link and its audit event commit together. PostgreSQL re-enforces every rule (a direct statement is refused the same way), so a race that slips past these checks still cannot over-fulfil.
/// Quantities are DERIVED from the link rows (<see cref="QuantitiesAsync"/>); nothing is stored per line. Links are append-only and idempotent per (creator, key). Both documents must be APPROVED, share party, currency and
/// branch, and the (source type, target type, kind) pair must be registered (production registers none until 3.15/3.16). Q3 default (owner decision pending): tolerance 0, no closing short.
/// </summary>
public sealed partial class DocumentLinkService(CompanyDatabaseResolver resolver, CompanyAuditedTransactions transactions, TimeProvider clock, ICommercialDocumentTypeRegistry types)
{
    private sealed class Abort(ConfigStatus status, string code, IReadOnlyList<FieldError>? fields = null) : Exception(code)
    {
        public ConfigResult<T> To<T>() => status == ConfigStatus.Invalid && fields is not null ? ConfigResult<T>.Invalid(fields) : ConfigResult<T>.Fail(status, code);
    }
    private sealed class Replay(Guid id) : Exception("replay") { public Guid Id { get; } = id; }
    private static Abort Invalid(string field, string code) => new(ConfigStatus.Invalid, code, [new FieldError(field, code)]);
    private static Abort NotFoundDocument(string field) => Invalid(field, "document_not_found");   // a missing document and one of another branch look the same (nothing is revealed)

    [GeneratedRegex("^[A-Za-z0-9._:-]{8,64}$")] private static partial Regex KeyPattern();
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    private async Task<ConfigResult<T>> Mutate<T>(Guid companyId, Func<CompanyAuditedWork, Task<T>> work, CancellationToken ct)
    {
        try { return ConfigResult<T>.Ok(await transactions.ExecuteAsync(companyId, work, ct)); }
        catch (Abort a) { return a.To<T>(); }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation && ex.ConstraintName == DL.UqIdempotency) { return ConfigResult<T>.Fail(ConfigStatus.Conflict, "idempotency_race"); }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation && ex.ConstraintName == DL.UqPair) { return ConfigResult<T>.Fail(ConfigStatus.Conflict, "link_exists"); }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation) { return ConfigResult<T>.Fail(ConfigStatus.Conflict, "concurrent_change"); }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.ForeignKeyViolation) { return ConfigResult<T>.Fail(ConfigStatus.Conflict, "concurrent_change"); }
        catch (PostgresException ex) when (ex.SqlState is PostgresErrorCodes.DeadlockDetected or PostgresErrorCodes.SerializationFailure) { return ConfigResult<T>.Fail(ConfigStatus.Conflict, "concurrent_change"); }   // safety net: a lock cycle or serialization failure is a retryable conflict, never a 500
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.RaiseException) { return ConfigResult<T>.Fail(ConfigStatus.Conflict, "invariant_violation"); }   // a database guard refused a racing or inconsistent link: nothing was written
    }

    private sealed record DocRow(Guid Id, string DocType, CommercialStatus Status, Guid PartyId, string Currency, Guid BranchId, PhysicalRole Role = PhysicalRole.None, CommercialMode Mode = CommercialMode.Direct);
    private sealed record LineRow(Guid Id, Guid DocumentId, int LineNo, decimal Quantity, Guid ItemId = default, Guid UnitId = default);

    private static string Canonical(DocumentLinkInput i, int kind, decimal quantity) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('|', i.FromDocumentId, i.FromLineNo, i.ToDocumentId, i.ToLineNo, kind, quantity.ToString("0.##########", CultureInfo.InvariantCulture))))).ToLowerInvariant();

    // ================================================================================================================ create

    /// <summary>
    /// Creates a link from a line of an approved document to a line of another approved document. Refusals: <c>document_not_found</c> (also another branch), <c>same_document</c>, <c>document_not_approved</c>, <c>party_mismatch</c>,
    /// <c>currency_mismatch</c>, <c>link_not_allowed</c> (the type pair is not registered), <c>exceeds_line_quantity</c>, <c>link_exists</c>, <c>over_fulfilment</c>, <c>idempotency_key_reused</c>. Idempotent: the same key with the same
    /// payload returns the original link (<c>Replayed</c>); concurrent requests for the last remaining quantity create exactly the allowed links (the lines are locked first).
    /// </summary>
    public async Task<ConfigResult<DocumentLinkView>> CreateAsync(Guid actor, Guid companyId, DocumentLinkInput? input, CancellationToken ct = default)
    {
        if (input is null) return ConfigResult<DocumentLinkView>.Invalid([new FieldError("input", "required")]);
        var errors = new List<FieldError>();
        if (input.FromDocumentId is null || input.FromDocumentId == Guid.Empty) errors.Add(new("fromDocumentId", "required"));
        if (input.ToDocumentId is null || input.ToDocumentId == Guid.Empty) errors.Add(new("toDocumentId", "required"));
        if (input.FromLineNo is null or < 1 or > 5000) errors.Add(new("fromLineNo", "out_of_range"));
        if (input.ToLineNo is null or < 1 or > 5000) errors.Add(new("toLineNo", "out_of_range"));
        if (input.Kind is null or < 1 or > 4) errors.Add(new("kind", "out_of_range"));
        if (input.Quantity is not { } q || q <= 0 || q >= 1_000_000_000m || decimal.Round(q, 10) != q) errors.Add(new("quantity", "out_of_range"));
        var key = input.IdempotencyKey?.Trim() ?? "";
        if (!KeyPattern().IsMatch(key)) errors.Add(new("idempotencyKey", "idempotency_key_invalid"));
        else if (key.StartsWith(ApprovalKeyPrefix, StringComparison.Ordinal)) errors.Add(new("idempotencyKey", "idempotency_key_reserved"));   // the prefix of the keys an approval writes (PR 336 review L-2): never accepted from a caller
        if (errors.Count > 0) return ConfigResult<DocumentLinkView>.Invalid(errors);
        var kind = (CommercialLinkKind)input.Kind!.Value;
        var quantity = input.Quantity!.Value;
        var hash = Canonical(input, input.Kind.Value, quantity);
        var id = Guid.NewGuid();
        ConfigResult<Guid> r;
        try
        {
            r = await Mutate(companyId, async work =>
            {
                if (await FindByKeyAsync(work.Connection, work.Transaction, actor, key, ct) is { } e) throw e.Hash == hash ? new Replay(e.Id) : new Abort(ConfigStatus.Conflict, "idempotency_key_reused");
                if (input.FromDocumentId == input.ToDocumentId) throw Invalid("toDocumentId", "same_document");
                // lock order = the document guard's order (documents first, then lines): the two documents are share-locked in id order, THEN the branch is compared (a source of another branch is "not found" before any line is looked at),
                // THEN the two lines are locked in id order, and only then is any sum read. A material edit holds the document row first and the lines second, so no cycle can form (F review M1).
                var docs = await LockDocumentsAsync(work, input.FromDocumentId!.Value, input.ToDocumentId!.Value, ct);
                var from = docs[input.FromDocumentId.Value]; var to = docs[input.ToDocumentId.Value];
                if (from.BranchId != to.BranchId) throw NotFoundDocument("fromDocumentId");
                var fromLine = await FindLineAsync(work, from.Id, input.FromLineNo!.Value, ct) ?? throw Invalid("fromLineNo", "line_not_found");
                var toLine = await FindLineAsync(work, to.Id, input.ToLineNo!.Value, ct) ?? throw Invalid("toLineNo", "line_not_found");
                await using (var lk = new NpgsqlCommand($"SELECT {CL.Id} FROM {CL.Table} WHERE {CL.Id} = ANY(@ids) ORDER BY {CL.Id} FOR NO KEY UPDATE", work.Connection, work.Transaction))
                {
                    lk.Parameters.Add(new NpgsqlParameter("ids", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = new[] { fromLine.Id, toLine.Id } });
                    await using var rd = await lk.ExecuteReaderAsync(ct);
                    while (await rd.ReadAsync(ct)) { }
                }
                // the idempotency key is checked AGAIN now that the lines are locked: a concurrent request with the same key may have committed while this one waited for the line locks, and the first check (before any lock) could not
                // see it. Without this the pair check below would answer link_exists for a same-payload replay (the documented answer is the original link, Replayed). Each statement sees the rows committed so far (read committed).
                if (await FindByKeyAsync(work.Connection, work.Transaction, actor, key, ct) is { } again) throw again.Hash == hash ? new Replay(again.Id) : new Abort(ConfigStatus.Conflict, "idempotency_key_reused");
                await WriteLinkAsync(work, actor, from, to, fromLine, toLine, kind, quantity, key, hash, id, ct);
                return id;
            }, ct);
        }
        catch (Replay replay) { return ConfigResult<DocumentLinkView>.Ok((await GetAsync(companyId, replay.Id, ct))! with { Replayed = true }); }
        if (r.IsOk) return ConfigResult<DocumentLinkView>.Ok((await GetAsync(companyId, r.Value, ct))!);
        if (r.Code == "idempotency_race") return await ResolveRaceAsync(companyId, actor, key, hash, ct) ?? ConfigResult<DocumentLinkView>.Fail(r.Status, r.Code!);
        return ConfigResult<DocumentLinkView>.Fail(r.Status, r.Code!) with { Fields = r.Fields };
    }

    /// <summary>
    /// The checks and the insert of ONE link, shared by the public route (<see cref="CreateAsync"/>) and the in-transaction entry point (<see cref="CreateInWorkAsync"/>). The caller has locked both documents and both lines (documents first, lines
    /// second, in id order) and read the idempotency key; every rule below is re-enforced by the PostgreSQL guards.
    /// </summary>
    private async Task WriteLinkAsync(CompanyAuditedWork work, Guid actor, DocRow from, DocRow to, LineRow fromLine, LineRow toLine, CommercialLinkKind kind, decimal quantity, string key, string hash, Guid id, CancellationToken ct)
    {
        // the pair is judged FIRST (PR 342 review L-1, as in ValidateSourcesAsync): a caller naming a source of a type that may never be linked learns nothing of its status, party or currency
        if (!types.IsLinkAllowed(from.DocType, to.DocType, kind)) throw Invalid("kind", "link_not_allowed");
        if (from.Status != CommercialStatus.Approved) throw new Abort(ConfigStatus.Conflict, "document_not_approved");
        if (to.Status != CommercialStatus.Approved) throw new Abort(ConfigStatus.Conflict, "document_not_approved");
        if (from.PartyId != to.PartyId) throw new Abort(ConfigStatus.Conflict, "party_mismatch");
        if (from.Currency != to.Currency) throw new Abort(ConfigStatus.Conflict, "currency_mismatch");
        if (quantity > fromLine.Quantity || quantity > toLine.Quantity) throw Invalid("quantity", "exceeds_line_quantity");
        // 3.13-S3h-3 (D-308, design 6.2 'public link route'): the refusals of the 0045 guards G0 and G2 with their stable codes, judged on the STORED roles and modes of the two documents (the same inertness: two role-0 documents are not judged).
        // PostgreSQL re-enforces every one of them (a refusal there is `invariant_violation`); here the caller gets the specific code and nothing is written.
        var judged = from.Role != PhysicalRole.None || to.Role != PhysicalRole.None;
        var fromExecuting = PhysicalRoles.IsExecuting(from.Role, from.Mode); var toExecuting = PhysicalRoles.IsExecuting(to.Role, to.Mode);
        if (judged)
        {
            if (kind is CommercialLinkKind.Fulfils or CommercialLinkKind.Invoices or CommercialLinkKind.Returns)
            {
                if (fromLine.ItemId != toLine.ItemId) throw Invalid("toLineNo", "link_item_mismatch");
                if (fromLine.UnitId != toLine.UnitId) throw Invalid("toLineNo", "link_unit_mismatch");
            }
            if (kind is CommercialLinkKind.Fulfils or CommercialLinkKind.Invoices && fromExecuting && toExecuting) throw Invalid("toDocumentId", "link_between_executing_documents");
            if (kind == CommercialLinkKind.Amends && (fromExecuting || toExecuting)) throw Invalid("kind", "link_not_allowed");
            if (kind == CommercialLinkKind.Invoices && to.Role == PhysicalRole.ExecutesInDirectMode && to.Mode == CommercialMode.Separate && !fromExecuting) throw Invalid("fromDocumentId", "invoice_source_must_be_executing");
            if (kind == CommercialLinkKind.Returns && (!fromExecuting || to.Role != PhysicalRole.Return)) throw Invalid("fromDocumentId", "return_source_not_executing");
        }
        // 3.13-S4d-6d (design 6d): the SERVICE mirror of the late-link guard of migration 0053 (the locks above are held, so the reads are stable): an Invoices link into an invoice whose unbilled reconciliation is already recorded or posted would add invoiced quantity that is never reconciled
        if (kind == CommercialLinkKind.Invoices && await ReconciliationRecordedAsync(work, to.Id, ct)) throw new Abort(ConfigStatus.Conflict, "document_already_reconciled");
        // 3.13-S4d3-5h (design C3, plan 5h): the SERVICE mirror of the late-link guard of migration 0052: only links written in the approval transaction are attributed to the cost of goods sold reclassification, so an Invoices link into an invoice that has a LIVE
        // accounting event record, or (a shape-2 invoice) a non-cancelled revenue journal under a separate flow mode, is refused with the stable code; PostgreSQL re-enforces it for every other writer (`invariant_violation`).
        if (kind == CommercialLinkKind.Invoices && await CogsReclassRecordedAsync(work, to.Id, to.Mode == CommercialMode.Separate, ct)) throw new Abort(ConfigStatus.Conflict, "invoice_link_after_accounting");
        if (await Scalar<bool>(work, $"SELECT EXISTS (SELECT 1 FROM {DL.Table} WHERE {DL.FromLineId} = @a AND {DL.ToLineId} = @b AND {DL.Kind} = @k)", ("a", fromLine.Id), ("b", toLine.Id), ("k", (short)kind))) throw new Abort(ConfigStatus.Conflict, "link_exists");
        // 3.13-S3d (D-272 (4), review M1 of PR 271): fail closed on a DOUBLE EXECUTION. An invoicing link (kind 2) from a delivery line that already has an outbound physical event to an invoice line that ALSO has its own
        // physical event would record the same goods as executed twice and, through the derived "invoiced" quantity, hide it. Both documents are approved and share-locked here and an event is written inside its document's approval
        // transaction, so these reads see every committed event (READ COMMITTED, after the locks above; no new lock). With no physical events (production registers none) both reads find nothing and the link is unchanged.
        if (kind == CommercialLinkKind.Invoices && await PhysicalEventReader.HasOutboundEventAsync(work, fromLine.Id, ct) && await PhysicalEventReader.HasOutboundEventAsync(work, toLine.Id, ct))
            throw new Abort(ConfigStatus.Conflict, "quantity_already_executed");
        if (kind != CommercialLinkKind.Amends)
        {
            var used = await Scalar<decimal>(work, $"SELECT COALESCE(sum({DL.Quantity}), 0) FROM {DL.Table} WHERE {DL.FromLineId} = @a AND {DL.Kind} = @k", ("a", fromLine.Id), ("k", (short)kind));
            // D-201: what was closed short on the source line can no longer be fulfilled or invoiced (tolerance 0 stays; the lines are locked, so the sum is stable; PostgreSQL enforces the same cap)
            var closed = kind is CommercialLinkKind.Fulfils or CommercialLinkKind.Invoices ? await Scalar<decimal>(work, $"SELECT COALESCE(sum({SC.Quantity}), 0) FROM {SC.Table} WHERE {SC.LineId} = @a", ("a", fromLine.Id)) : 0m;
            if (used + quantity > fromLine.Quantity - closed) throw new Abort(ConfigStatus.Conflict, "over_fulfilment");
            var usedTarget = await Scalar<decimal>(work, $"SELECT COALESCE(sum({DL.Quantity}), 0) FROM {DL.Table} WHERE {DL.ToLineId} = @a AND {DL.Kind} = @k", ("a", toLine.Id), ("k", (short)kind));
            if (usedTarget + quantity > toLine.Quantity) throw new Abort(ConfigStatus.Conflict, "over_fulfilment");
        }
        if (judged)
        {
            // G3 (design 6.1): the executions of a non-executing source line never exceed its quantity minus what was closed short, across kinds 1 and 2 (an order line fulfilled AND invoiced directly). The source line is locked, so the sum is stable.
            if (kind is CommercialLinkKind.Fulfils or CommercialLinkKind.Invoices && !fromExecuting && toExecuting)
            {
                var used = await Scalar<decimal>(work, $"SELECT COALESCE(sum(k.{DL.Quantity}), 0) FROM {DL.Table} k JOIN {CD.Table} d ON d.{CD.Id} = k.{DL.ToDocumentId} WHERE k.{DL.FromLineId} = @a AND k.{DL.Kind} IN (1, 2) AND (d.{Role.PhysicalRole} = 2 OR (d.{Role.PhysicalRole} = 1 AND d.{CD.Mode} = 1))", ("a", fromLine.Id));
                var closedShort = await Scalar<decimal>(work, $"SELECT COALESCE(sum({SC.Quantity}), 0) FROM {SC.Table} WHERE {SC.LineId} = @a", ("a", fromLine.Id));
                if (used + quantity > fromLine.Quantity - closedShort) throw new Abort(ConfigStatus.Conflict, "quantity_already_executed");
            }
            // G4 (design 2.2, I6): invoiced + new + returned never exceeds what the executing line executed (a return is not fired here, so a return of goods already invoiced stays allowed).
            if (kind == CommercialLinkKind.Invoices && fromExecuting)
            {
                var executed = await PhysicalEventReader.ExecutedQuantityAsync(work, fromLine.Id, ct);
                var invoiced = await Scalar<decimal>(work, $"SELECT COALESCE(sum({DL.Quantity}), 0) FROM {DL.Table} WHERE {DL.FromLineId} = @a AND {DL.Kind} = 2", ("a", fromLine.Id));
                var returned = await Scalar<decimal>(work, $"SELECT COALESCE(sum({DL.Quantity}), 0) FROM {DL.Table} WHERE {DL.FromLineId} = @a AND {DL.Kind} = 3", ("a", fromLine.Id));
                if (invoiced + quantity + returned > executed) throw new Abort(ConfigStatus.Conflict, "quantity_already_executed");
            }
        }
        await using (var ins = new NpgsqlCommand($"INSERT INTO {DL.Table} ({DL.Id}, {DL.FromDocumentId}, {DL.FromLineId}, {DL.ToDocumentId}, {DL.ToLineId}, {DL.Kind}, {DL.Quantity}, {DL.IdempotencyKey}, {DL.PayloadHash}, {DL.CreatedBy}, {DL.CreatedAtUtc}) " +
            "VALUES (@id, @fd, @fl, @td, @tl, @k, @q, @key, @h, @by, @now)", work.Connection, work.Transaction))
        {
            ins.Parameters.AddWithValue("id", id); ins.Parameters.AddWithValue("fd", from.Id); ins.Parameters.AddWithValue("fl", fromLine.Id); ins.Parameters.AddWithValue("td", to.Id); ins.Parameters.AddWithValue("tl", toLine.Id);
            ins.Parameters.AddWithValue("k", (short)kind); ins.Parameters.Add(new NpgsqlParameter("q", NpgsqlDbType.Numeric) { Value = quantity }); ins.Parameters.AddWithValue("key", key); ins.Parameters.AddWithValue("h", hash);
            ins.Parameters.AddWithValue("by", actor); ins.Parameters.AddWithValue("now", Now);
            await ins.ExecuteNonQueryAsync(ct);
        }
        await work.AppendAuditAsync(new AuditEventData(CommercialAuditEvents.LinkCreated, ActorUserId: actor, SubjectId: to.Id, Detail: $"document link created kind={(short)kind} from={from.Id}#{fromLine.LineNo} to={to.Id}#{toLine.LineNo} quantity={quantity.ToString("0.##########", CultureInfo.InvariantCulture)}"), ct);
    }

    /// <summary>Whether the document has a journal under its reconciliation key that is not Cancelled, or a LIVE kind 2 record header of either outcome (the facts the 0053 late-link guard refuses on). A database below migration 0053 has no record table: then only the journal fact exists.</summary>
    private static async Task<bool> ReconciliationRecordedAsync(CompanyAuditedWork work, Guid documentId, CancellationToken ct)
    {
        var records = await PhysicalEventReader.ColumnExistsAsync(work.Connection, work.Transaction, RR.Table, RR.DocumentId, ct);
        await using var q = new NpgsqlCommand($"SELECT EXISTS (SELECT 1 FROM {JE.Table} WHERE {JE.SourceKey} = @k AND {JE.Status} <> 6)" + (records ?
            $" OR EXISTS (SELECT 1 FROM {RR.Table} h LEFT JOIN {JE.Table} j ON j.{JE.Id} = h.{RR.JournalEntryId} WHERE h.{RR.DocumentId} = @d AND h.{RR.EventKind} = 2 AND (h.{RR.Outcome} = 2 OR j.{JE.Status} <> 6))" : ""), work.Connection, work.Transaction);
        q.Parameters.AddWithValue("k", Hasm.Infrastructure.CommercialAccounting.CommercialAccountingEventKey.Of(documentId, Hasm.Infrastructure.CommercialAccounting.CommercialAccountingEventKey.Reconciliation));
        if (records) q.Parameters.AddWithValue("d", documentId);
        return (bool)(await q.ExecuteScalarAsync(ct))!;
    }

    /// <summary>The facts the 0052 late-link guard refuses on: clause 1, a LIVE accounting event record (its journal is not Cancelled); clause 2, a non-Cancelled journal under the revenue key while the stored flow mode is separate. A database below migration 0052 has no record table: then only clause 2 exists.</summary>
    private static async Task<bool> CogsReclassRecordedAsync(CompanyAuditedWork work, Guid documentId, bool separateMode, CancellationToken ct)
    {
        var records = await PhysicalEventReader.ColumnExistsAsync(work.Connection, work.Transaction, AER.Table, AER.DocumentId, ct);
        var sql = separateMode ? $"SELECT EXISTS (SELECT 1 FROM {JE.Table} WHERE {JE.SourceKey} = @r AND {JE.Status} <> 6)" : "SELECT false";
        if (records) sql += $" OR EXISTS (SELECT 1 FROM {AER.Table} h JOIN {JE.Table} j ON j.{JE.Id} = h.{AER.JournalEntryId} WHERE h.{AER.DocumentId} = @d AND j.{JE.Status} <> 6)";
        await using var q = new NpgsqlCommand(sql, work.Connection, work.Transaction);
        if (separateMode) q.Parameters.AddWithValue("r", Hasm.Infrastructure.CommercialAccounting.CommercialAccountingEventKey.Of(documentId, Hasm.Infrastructure.CommercialAccounting.CommercialAccountingEventKey.Revenue));
        if (records) q.Parameters.AddWithValue("d", documentId);
        return (bool)(await q.ExecuteScalarAsync(ct))!;
    }

    private static async Task<(Guid Id, string Hash)?> FindByKeyAsync(NpgsqlConnection conn, NpgsqlTransaction? tx, Guid actor, string key, CancellationToken ct)
    {
        await using var q = new NpgsqlCommand($"SELECT {DL.Id}, {DL.PayloadHash} FROM {DL.Table} WHERE {DL.CreatedBy} = @u AND {DL.IdempotencyKey} = @k", conn, tx);
        q.Parameters.AddWithValue("u", actor); q.Parameters.AddWithValue("k", key);
        await using var r = await q.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? (r.GetGuid(0), r.GetString(1).Trim()) : null;
    }

    private async Task<ConfigResult<DocumentLinkView>?> ResolveRaceAsync(Guid companyId, Guid actor, string key, string hash, CancellationToken ct)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        if (await FindByKeyAsync(conn, null, actor, key, ct) is not { } e) return null;
        if (e.Hash != hash) return ConfigResult<DocumentLinkView>.Fail(ConfigStatus.Conflict, "idempotency_key_reused");
        return ConfigResult<DocumentLinkView>.Ok((await LoadAsync(conn, e.Id, ct))! with { Replayed = true });
    }

    private static async Task<T> Scalar<T>(CompanyAuditedWork work, string sql, params (string Name, object Value)[] ps)
    {
        await using var q = new NpgsqlCommand(sql, work.Connection, work.Transaction);
        foreach (var (n, v) in ps) q.Parameters.AddWithValue(n, v);
        return (T)(await q.ExecuteScalarAsync())!;
    }

    private static async Task<LineRow?> FindLineAsync(CompanyAuditedWork work, Guid documentId, int lineNo, CancellationToken ct)
    {
        await using var q = new NpgsqlCommand($"SELECT {CL.Id}, {CL.DocumentId}, {CL.LineNo}, {CL.Quantity}, {CL.ItemId}, {CL.UnitId} FROM {CL.Table} WHERE {CL.DocumentId} = @d AND {CL.LineNo} = @n", work.Connection, work.Transaction);
        q.Parameters.AddWithValue("d", documentId); q.Parameters.AddWithValue("n", lineNo);
        await using var r = await q.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? new LineRow(r.GetGuid(0), r.GetGuid(1), r.GetInt32(2), r.GetDecimal(3), r.GetGuid(4), r.GetGuid(5)) : null;
    }

    private static async Task<Dictionary<Guid, DocRow>> LockDocumentsAsync(CompanyAuditedWork work, Guid a, Guid b, CancellationToken ct)
    {
        var map = new Dictionary<Guid, DocRow>();
        // a company database below migration 0045 has no role column: every document there has role 0 (the old-schema compatibility paths)
        var roleColumn = await PhysicalEventReader.ColumnExistsAsync(work.Connection, work.Transaction, CD.Table, Role.PhysicalRole, ct) ? Role.PhysicalRole : "0::smallint";
        await using var q = new NpgsqlCommand($"SELECT {CD.Id}, {CD.DocType}, {CD.Status}, {CD.PartyId}, {CD.Currency}, {CD.BranchId}, {roleColumn}, {CD.Mode} FROM {CD.Table} WHERE {CD.Id} = ANY(@ids) ORDER BY {CD.Id} FOR SHARE", work.Connection, work.Transaction);
        q.Parameters.Add(new NpgsqlParameter("ids", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = new[] { a, b } });
        await using var r = await q.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) map[r.GetGuid(0)] = new DocRow(r.GetGuid(0), r.GetString(1), (CommercialStatus)r.GetInt16(2), r.GetGuid(3), r.GetString(4).Trim(), r.GetGuid(5), (PhysicalRole)r.GetInt16(6), (CommercialMode)r.GetInt16(7));
        if (!map.ContainsKey(a)) throw NotFoundDocument("fromDocumentId");
        if (!map.ContainsKey(b)) throw NotFoundDocument("toDocumentId");
        return map;
    }

    // ================================================================================================================ reading

    private const string LinkSelect = $"SELECT k.{DL.Id}, k.{DL.FromDocumentId}, fl.{CL.LineNo}, k.{DL.ToDocumentId}, tl.{CL.LineNo}, k.{DL.Kind}, k.{DL.Quantity}, k.{DL.CreatedBy}, k.{DL.CreatedAtUtc} " +
        $"FROM {DL.Table} k JOIN {CL.Table} fl ON fl.{CL.Id} = k.{DL.FromLineId} JOIN {CL.Table} tl ON tl.{CL.Id} = k.{DL.ToLineId}";

    private static DocumentLinkView ReadLink(NpgsqlDataReader r) =>
        new(r.GetGuid(0), r.GetGuid(1), r.GetInt32(2), r.GetGuid(3), r.GetInt32(4), (CommercialLinkKind)r.GetInt16(5), r.GetDecimal(6), r.GetGuid(7), r.GetFieldValue<DateTimeOffset>(8));

    private static async Task<DocumentLinkView?> LoadAsync(NpgsqlConnection conn, Guid id, CancellationToken ct)
    {
        await using var q = new NpgsqlCommand($"{LinkSelect} WHERE k.{DL.Id} = @id", conn);
        q.Parameters.AddWithValue("id", id);
        await using var r = await q.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? ReadLink(r) : null;
    }

    public async Task<DocumentLinkView?> GetAsync(Guid companyId, Guid id, CancellationToken ct = default)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        return await LoadAsync(conn, id, ct);
    }

    /// <summary>Every link that touches the document, as source or as target, oldest first.</summary>
    public async Task<IReadOnlyList<DocumentLinkView>> ListAsync(Guid companyId, Guid documentId, CancellationToken ct = default)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        await using var q = new NpgsqlCommand($"{LinkSelect} WHERE k.{DL.FromDocumentId} = @d OR k.{DL.ToDocumentId} = @d ORDER BY k.{DL.CreatedAtUtc}, k.{DL.Id}", conn);
        q.Parameters.AddWithValue("d", documentId);
        var list = new List<DocumentLinkView>();
        await using var r = await q.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) list.Add(ReadLink(r));
        return list;
    }

    /// <summary>The DERIVED quantities of every line of the document: ordered (the line), fulfilled, invoiced and returned (sums of the links FROM the line). Nothing is stored.</summary>
    public async Task<IReadOnlyList<LineQuantityView>> QuantitiesAsync(Guid companyId, Guid documentId, CancellationToken ct = default)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        await using var q = new NpgsqlCommand($"SELECT l.{CL.LineNo}, l.{CL.Quantity}, " +
            $"COALESCE(sum(k.{DL.Quantity}) FILTER (WHERE k.{DL.Kind} = 1), 0), COALESCE(sum(k.{DL.Quantity}) FILTER (WHERE k.{DL.Kind} = 2), 0), COALESCE(sum(k.{DL.Quantity}) FILTER (WHERE k.{DL.Kind} = 3), 0), (SELECT COALESCE(sum(s.{SC.Quantity}), 0) FROM {SC.Table} s WHERE s.{SC.LineId} = l.{CL.Id}) " +
            $"FROM {CL.Table} l LEFT JOIN {DL.Table} k ON k.{DL.FromLineId} = l.{CL.Id} WHERE l.{CL.DocumentId} = @d GROUP BY l.{CL.Id}, l.{CL.LineNo}, l.{CL.Quantity} ORDER BY l.{CL.LineNo}", conn);
        q.Parameters.AddWithValue("d", documentId);
        var list = new List<LineQuantityView>();
        await using var r = await q.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) list.Add(new LineQuantityView(r.GetInt32(0), r.GetDecimal(1), r.GetDecimal(2), r.GetDecimal(3), r.GetDecimal(4), r.GetDecimal(5)));
        return list;
    }

    /// <summary>Whether any link touches the document (used by the document service: a linked document stays approved, D-075).</summary>
    public static async Task<bool> HasLinksAsync(NpgsqlConnection conn, NpgsqlTransaction? tx, Guid documentId, CancellationToken ct)
    {
        await using var q = new NpgsqlCommand($"SELECT EXISTS (SELECT 1 FROM {DL.Table} WHERE {DL.FromDocumentId} = @d OR {DL.ToDocumentId} = @d)", conn, tx);
        q.Parameters.AddWithValue("d", documentId);
        return (bool)(await q.ExecuteScalarAsync(ct))!;
    }
}
