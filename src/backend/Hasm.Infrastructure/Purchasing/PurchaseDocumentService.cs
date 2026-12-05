using System.Text.RegularExpressions;
using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Hasm.Infrastructure.Pricing;
using Npgsql;
using NpgsqlTypes;
using CDA = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentApproval;
using CD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument;
using CE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentEvent;
using CL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentLine;
using LP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.LocalParty;
using PH = Hasm.Infrastructure.CompanyDatabase.CompanySchema.PurchaseDocumentHeader;
using PL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.PurchaseDocumentLine;
using PR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.PartyRole;

namespace Hasm.Infrastructure.Purchasing;

/// <summary>
/// The audited company-side store of the purchase foundation (Phase 3.15 slice S1): the supplier document number, date and reference of a purchase document, and the ENTERED prices of its lines sealed as
/// <c>purchase-pricing-snapshot-v1</c>. <b>No authorization here by design:</b> <see cref="PurchaseDocumentManagementService"/> wraps it. Every write is ONE company transaction: the document row is locked FOR UPDATE (so a
/// concurrent submission or cancellation waits), the header revision is fenced, and the change and its audit event commit together. Only a DRAFT document of a REGISTERED purchase type is written (production registers
/// none, so nothing is written there), its party must be an active supplier, and PostgreSQL repeats every rule. <b>This service creates no journal entry, no stock effect, no GRNI, no payable and no cash effect, reads no
/// cost, and accepts no net, total or cost from the client</b> (the server computes and seals them).
/// </summary>
public sealed partial class PurchaseDocumentService(CompanyDatabaseResolver resolver, CompanyAuditedTransactions transactions, TimeProvider clock, ICommercialDocumentTypeRegistry types, PricingConfigService pricing)
{
    private sealed class Abort(ConfigStatus status, string code, IReadOnlyList<FieldError>? fields = null, long? currentRevision = null) : Exception(code)
    {
        public ConfigResult<T> To<T>() => status == ConfigStatus.Invalid && fields is not null ? ConfigResult<T>.Invalid(fields) : ConfigResult<T>.Fail(status, code, currentRevision);
    }
    private static Abort Invalid(string field, string code) => new(ConfigStatus.Invalid, code, [new FieldError(field, code)]);

    [GeneratedRegex(@"^[^\p{C}]{1,64}$")] private static partial Regex NumberPattern();
    [GeneratedRegex(@"^[^\p{C}]{1,200}$")] private static partial Regex TextPattern();

    private DateTime Now => clock.GetUtcNow().UtcDateTime;
    private static NpgsqlParameter Text(string name, string? v) => new(name, NpgsqlDbType.Varchar) { Value = (object?)v ?? DBNull.Value };
    private static NpgsqlParameter Day(string name, DateOnly? v) => new(name, NpgsqlDbType.Date) { Value = v is { } d ? d : DBNull.Value };

    private async Task<ConfigResult<T>> Mutate<T>(Guid companyId, Func<CompanyAuditedWork, Task<T>> work, CancellationToken ct)
    {
        try { return ConfigResult<T>.Ok(await transactions.ExecuteAsync(companyId, work, ct)); }
        catch (Abort a) { return a.To<T>(); }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation && ex.ConstraintName == PH.Pk) { return ConfigResult<T>.Fail(ConfigStatus.Conflict, "concurrent_change"); }   // a concurrent first save of the header won
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation) { return ConfigResult<T>.Fail(ConfigStatus.Conflict, "duplicate_supplier_invoice_number"); }   // the guard's duplicate check (the pre-check lost a race)
        catch (PostgresException ex) when (ex.SqlState is PostgresErrorCodes.DeadlockDetected or PostgresErrorCodes.SerializationFailure) { return ConfigResult<T>.Fail(ConfigStatus.Conflict, "concurrent_change"); }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.RaiseException) { return ConfigResult<T>.Fail(ConfigStatus.Conflict, "invariant_violation"); }   // a database guard refused a change the checks let through: nothing was written
    }

    // ================================================================================================================ reading

    /// <summary>The identity of a purchase document for authorization (branch first). Null when the document does not exist or its type is not a purchase type.</summary>
    public async Task<PurchaseDocumentRef?> GetRefAsync(Guid companyId, Guid documentId, CancellationToken ct = default)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        await using var q = new NpgsqlCommand($"SELECT {CD.DocType}, {CD.BranchId}, {CD.Status} FROM {CD.Table} WHERE {CD.Id} = @id", conn);
        q.Parameters.AddWithValue("id", documentId);
        await using var r = await q.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        var type = r.GetString(0);
        return PurchaseDocumentTypes.IsPurchaseType(type) ? new PurchaseDocumentRef(documentId, type, r.GetGuid(1), (CommercialStatus)r.GetInt16(2)) : null;
    }

    public async Task<PurchaseDetailsView?> GetAsync(Guid companyId, Guid documentId, CancellationToken ct = default)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        return await LoadAsync(conn, null, documentId, ct);
    }

    private static async Task<PurchaseDetailsView?> LoadAsync(NpgsqlConnection conn, NpgsqlTransaction? tx, Guid documentId, CancellationToken ct)
    {
        string type, currency; Guid branch, party; CommercialStatus status;
        await using (var q = new NpgsqlCommand($"SELECT {CD.DocType}, {CD.BranchId}, {CD.PartyId}, {CD.Currency}, {CD.Status} FROM {CD.Table} WHERE {CD.Id} = @id", conn, tx))
        {
            q.Parameters.AddWithValue("id", documentId);
            await using var r = await q.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct)) return null;
            type = r.GetString(0); branch = r.GetGuid(1); party = r.GetGuid(2); currency = r.GetString(3).Trim(); status = (CommercialStatus)r.GetInt16(4);
        }
        if (!PurchaseDocumentTypes.IsPurchaseType(type)) return null;
        PurchaseHeaderView? header = null;
        await using (var q = new NpgsqlCommand($"SELECT {PH.SupplierDocumentNumber}, {PH.SupplierDocumentDate}, {PH.Reference}, {PH.Revision}, {PH.CreatedBy}, {PH.CreatedAtUtc}, {PH.UpdatedBy}, {PH.UpdatedAtUtc} FROM {PH.Table} WHERE {PH.DocumentId} = @id", conn, tx))
        {
            q.Parameters.AddWithValue("id", documentId);
            await using var r = await q.ExecuteReaderAsync(ct);
            if (await r.ReadAsync(ct))
                header = new(r.IsDBNull(0) ? null : r.GetString(0), r.IsDBNull(1) ? null : r.GetFieldValue<DateOnly>(1), r.IsDBNull(2) ? null : r.GetString(2), r.GetInt64(3), r.GetGuid(4), r.GetFieldValue<DateTimeOffset>(5), r.GetGuid(6), r.GetFieldValue<DateTimeOffset>(7));
        }
        var lines = new List<PurchaseLineView>();
        await using (var q = new NpgsqlCommand(
            $"SELECT p.{PL.LineNo}, p.{PL.ItemId}, p.{PL.UnitId}, p.{PL.Quantity}, p.{PL.Currency}, p.{PL.UnitPrice}, p.{PL.DiscountPercent}, p.{PL.ExpectedDate}, p.{PL.NetUnitPrice}, p.{PL.LineNet}, p.{PL.PriceSource}, p.{PL.EvidenceReference}, " +
            $"p.{PL.SnapshotVersion}, p.{PL.Snapshot}, p.{PL.SnapshotHash}, p.{PL.SealedBy}, p.{PL.SealedAtUtc}, " +
            $"(l.{CL.ItemId} IS DISTINCT FROM p.{PL.ItemId} OR l.{CL.UnitId} IS DISTINCT FROM p.{PL.UnitId} OR l.{CL.Quantity} IS DISTINCT FROM p.{PL.Quantity} " +
            $"OR btrim(d.{CD.Currency}) IS DISTINCT FROM btrim(p.{PL.Currency}) OR d.{CD.PartyId} IS DISTINCT FROM p.{PL.PartyId}), p.{PL.PartyId} " +
            $"FROM {PL.Table} p JOIN {CD.Table} d ON d.{CD.Id} = p.{PL.DocumentId} LEFT JOIN {CL.Table} l ON l.{CL.DocumentId} = p.{PL.DocumentId} AND l.{CL.LineNo} = p.{PL.LineNo} WHERE p.{PL.DocumentId} = @id ORDER BY p.{PL.LineNo}", conn, tx))
        {
            q.Parameters.AddWithValue("id", documentId);
            await using var r = await q.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                var stored = new PurchasePricingSnapshots.Stored(documentId, r.GetInt32(0), r.GetGuid(18), r.GetGuid(1), r.GetGuid(2), r.GetDecimal(3), r.GetString(4).Trim(), r.GetDecimal(5), r.GetDecimal(6), r.IsDBNull(7) ? null : r.GetFieldValue<DateOnly>(7),
                    r.GetDecimal(8), r.GetDecimal(9), r.GetInt16(10), r.GetString(11), r.GetString(12), r.GetString(13), r.GetString(14), r.GetGuid(15));
                lines.Add(new(stored.LineNo, stored.ItemId, stored.UnitId, stored.Quantity, stored.Currency, stored.UnitPrice, stored.DiscountPercent, stored.ExpectedDate, stored.NetUnitPrice, stored.LineNet, stored.PriceSource, stored.Evidence,
                    stored.SnapshotVersion, stored.SnapshotHash, stored.SealedBy, r.GetFieldValue<DateTimeOffset>(16), PurchasePricingSnapshots.Verify(stored), r.GetBoolean(17)));
            }
        }
        return new(documentId, type, branch, party, currency, status, header, lines);
    }

    // ================================================================================================================ the common gate of a write

    private sealed record DocState(string DocType, Guid PartyId, string Currency, DateOnly Date, CommercialStatus Status);

    /// <summary>Locks the document row FOR UPDATE and enforces the gate common to every write: the document exists and is of a registered purchase type, it is a draft, and its party is an active supplier.</summary>
    private async Task<DocState> GateAsync(CompanyAuditedWork work, Guid documentId, CancellationToken ct)
    {
        DocState doc;
        await using (var q = new NpgsqlCommand($"SELECT {CD.DocType}, {CD.PartyId}, {CD.Currency}, {CD.DocumentDate}, {CD.Status} FROM {CD.Table} WHERE {CD.Id} = @id FOR UPDATE", work.Connection, work.Transaction))
        {
            q.Parameters.AddWithValue("id", documentId);
            await using var r = await q.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct)) throw new Abort(ConfigStatus.NotFound, "purchase_document_not_found");
            doc = new(r.GetString(0), r.GetGuid(1), r.GetString(2).Trim(), r.GetFieldValue<DateOnly>(3), (CommercialStatus)r.GetInt16(4));
        }
        if (!PurchaseDocumentTypes.IsPurchaseType(doc.DocType)) throw new Abort(ConfigStatus.NotFound, "purchase_document_not_found");
        if (!types.IsRegistered(doc.DocType)) throw new Abort(ConfigStatus.Conflict, "purchase_type_not_registered");   // fail closed: production registers no purchase type
        if (doc.Status != CommercialStatus.Draft) throw new Abort(ConfigStatus.Conflict, "document_not_draft");
        await using (var q = new NpgsqlCommand(
            $"SELECT 1 FROM {LP.Table} p JOIN {PR.Table} r ON r.{PR.PartyId} = p.{LP.Id} WHERE p.{LP.Id} = @p AND p.{LP.IsActive} AND r.{PR.Role} = 2 AND r.{PR.IsActive} FOR NO KEY UPDATE OF p FOR KEY SHARE OF r", work.Connection, work.Transaction))
        {
            q.Parameters.AddWithValue("p", doc.PartyId);
            if (await q.ExecuteScalarAsync(ct) is null) throw new Abort(ConfigStatus.Conflict, "supplier_required");   // an active party holding an active Supplier role
        }
        return doc;
    }

    /// <summary>
    /// F-371 (D-441): a purchase header or price change is an edit of the commercial document, so the actor becomes its last editor (the column the approver-independence check and the 0029 guard read). The 0029 guard
    /// requires every update of a commercial row to advance its revision by one and every revision to have its event, so the revision advances and an Updated event (draft to draft) records it.
    /// </summary>
    private static async Task MarkEditedAsync(CompanyAuditedWork work, Guid actor, Guid documentId, DateTime now, CancellationToken ct)
    {
        long revision;
        await using (var u = new NpgsqlCommand($"UPDATE {CD.Table} SET {CDA.LastEditedBy} = @by, {CD.Revision} = {CD.Revision} + 1, {CD.UpdatedAtUtc} = @now WHERE {CD.Id} = @id RETURNING {CD.Revision}", work.Connection, work.Transaction))
        {
            u.Parameters.AddWithValue("id", documentId); u.Parameters.AddWithValue("by", actor); u.Parameters.AddWithValue("now", now);
            revision = (long)(await u.ExecuteScalarAsync(ct))!;
        }
        await using var ins = new NpgsqlCommand($"INSERT INTO {CE.Table} ({CE.Id}, {CE.DocumentId}, {CE.Kind}, {CE.FromStatus}, {CE.ToStatus}, {CE.Revision}, {CE.ActorUserId}, {CE.AtUtc}) VALUES (@id, @d, @k, @s, @s, @r, @a, @now)", work.Connection, work.Transaction);
        ins.Parameters.AddWithValue("id", Guid.NewGuid()); ins.Parameters.AddWithValue("d", documentId); ins.Parameters.AddWithValue("k", (short)CommercialEventKind.Updated);
        ins.Parameters.AddWithValue("s", (short)CommercialStatus.Draft); ins.Parameters.AddWithValue("r", revision); ins.Parameters.AddWithValue("a", actor); ins.Parameters.AddWithValue("now", now);
        await ins.ExecuteNonQueryAsync(ct);
    }

    private static async Task<long?> HeaderRevisionAsync(CompanyAuditedWork work, Guid documentId, CancellationToken ct)
    {
        await using var q = new NpgsqlCommand($"SELECT {PH.Revision} FROM {PH.Table} WHERE {PH.DocumentId} = @id FOR UPDATE", work.Connection, work.Transaction);
        q.Parameters.AddWithValue("id", documentId);
        return await q.ExecuteScalarAsync(ct) is long v ? v : null;
    }

    private async Task<ConfigResult<PurchaseDetailsView>> Reload(Guid companyId, Guid documentId, ConfigResult<bool> r, CancellationToken ct) =>
        r.IsOk ? ConfigResult<PurchaseDetailsView>.Ok((await GetAsync(companyId, documentId, ct))!) : ConfigResult<PurchaseDetailsView>.Fail(r.Status, r.Code!, r.CurrentRevision) with { Fields = r.Fields };

    // ================================================================================================================ header

    /// <summary>
    /// Creates (expected revision 0) or changes (the current revision) the purchase header of a draft. The supplier document number is trimmed; for a supplier invoice a number already used by a non-cancelled invoice of the same
    /// supplier is refused (<c>duplicate_supplier_invoice_number</c>, Q-P6; PostgreSQL repeats it under a lock). The document's own revision advances by one and its last editor becomes the actor (F-371, D-441).
    /// </summary>
    public async Task<ConfigResult<PurchaseDetailsView>> SaveHeaderAsync(Guid actor, Guid companyId, Guid documentId, long? expectedRevision, PurchaseHeaderInput? input, CancellationToken ct = default)
    {
        if (input is null) return ConfigResult<PurchaseDetailsView>.Invalid([new FieldError("input", "required")]);
        if (expectedRevision is null) return ConfigResult<PurchaseDetailsView>.Fail(ConfigStatus.PreconditionRequired, "precondition_required");
        var errors = new List<FieldError>();
        var number = string.IsNullOrWhiteSpace(input.SupplierDocumentNumber) ? null : input.SupplierDocumentNumber.Trim();
        var reference = string.IsNullOrWhiteSpace(input.Reference) ? null : input.Reference.Trim();
        if (number is not null && !NumberPattern().IsMatch(number)) errors.Add(new("supplierDocumentNumber", "supplier_document_number_invalid"));
        if (reference is not null && !TextPattern().IsMatch(reference)) errors.Add(new("reference", "reference_invalid"));
        if (input.SupplierDocumentDate is { } sd && (sd.Year < 2000 || sd.Year > 2100)) errors.Add(new("supplierDocumentDate", "supplier_document_date_invalid"));
        if (errors.Count > 0) return ConfigResult<PurchaseDetailsView>.Invalid(errors);
        var r = await Mutate(companyId, async work =>
        {
            var doc = await GateAsync(work, documentId, ct);
            var current = await HeaderRevisionAsync(work, documentId, ct);
            if ((current ?? 0L) != expectedRevision) throw new Abort(ConfigStatus.PreconditionFailed, "revision_conflict", null, current ?? 0L);
            if (number is not null && doc.DocType == PurchaseDocumentTypes.SupplierInvoice)
            {
                await using var dup = new NpgsqlCommand(
                    $"SELECT 1 FROM {PH.Table} h JOIN {CD.Table} d ON d.{CD.Id} = h.{PH.DocumentId} WHERE d.{CD.PartyId} = @party AND d.{CD.DocType} = @type AND d.{CD.Status} <> 5 AND h.{PH.SupplierDocumentKey} = upper(@n) AND h.{PH.DocumentId} <> @id", work.Connection, work.Transaction);
                dup.Parameters.AddWithValue("party", doc.PartyId); dup.Parameters.AddWithValue("type", PurchaseDocumentTypes.SupplierInvoice); dup.Parameters.AddWithValue("id", documentId); dup.Parameters.Add(Text("n", number));
                if (await dup.ExecuteScalarAsync(ct) is not null) throw new Abort(ConfigStatus.Conflict, "duplicate_supplier_invoice_number");
            }
            var now = Now;
            long revision;
            if (current is null)
            {
                await using var ins = new NpgsqlCommand(
                    $"INSERT INTO {PH.Table} ({PH.DocumentId}, {PH.SupplierDocumentNumber}, {PH.SupplierDocumentKey}, {PH.SupplierDocumentDate}, {PH.Reference}, {PH.Revision}, {PH.CreatedBy}, {PH.CreatedAtUtc}, {PH.UpdatedBy}, {PH.UpdatedAtUtc}) " +
                    "VALUES (@id, @n, upper(@n), @d, @ref, 1, @by, @now, @by, @now)", work.Connection, work.Transaction);
                ins.Parameters.AddWithValue("id", documentId); ins.Parameters.Add(Text("n", number)); ins.Parameters.Add(Day("d", input.SupplierDocumentDate)); ins.Parameters.Add(Text("ref", reference));
                ins.Parameters.AddWithValue("by", actor); ins.Parameters.AddWithValue("now", now);
                await ins.ExecuteNonQueryAsync(ct);
                revision = 1;
            }
            else
            {
                await using var upd = new NpgsqlCommand(
                    $"UPDATE {PH.Table} SET {PH.SupplierDocumentNumber} = @n, {PH.SupplierDocumentKey} = upper(@n), {PH.SupplierDocumentDate} = @d, {PH.Reference} = @ref, {PH.Revision} = {PH.Revision} + 1, {PH.UpdatedBy} = @by, {PH.UpdatedAtUtc} = @now " +
                    $"WHERE {PH.DocumentId} = @id AND {PH.Revision} = @rev", work.Connection, work.Transaction);
                upd.Parameters.AddWithValue("id", documentId); upd.Parameters.AddWithValue("rev", current.Value); upd.Parameters.Add(Text("n", number)); upd.Parameters.Add(Day("d", input.SupplierDocumentDate)); upd.Parameters.Add(Text("ref", reference));
                upd.Parameters.AddWithValue("by", actor); upd.Parameters.AddWithValue("now", now);
                if (await upd.ExecuteNonQueryAsync(ct) != 1) throw new Abort(ConfigStatus.PreconditionFailed, "revision_conflict", null, current.Value);
                revision = current.Value + 1;
            }
            await MarkEditedAsync(work, actor, documentId, now, ct);
            await work.AppendAuditAsync(new AuditEventData(PurchaseAuditEvents.HeaderSaved, ActorUserId: actor, SubjectId: documentId, Detail: $"purchase header saved revision={revision} number={(number is null ? "none" : "set")}"), ct);
            return true;
        }, ct);
        return await Reload(companyId, documentId, r, ct);
    }

    // ================================================================================================================ prices

    /// <summary>
    /// Replaces the whole price set of a draft: every line of the document is priced exactly once (the draft's line numbers), each price is an ENTERED unit price in the document currency with an optional discount percent
    /// and a mandatory evidence reference; the expected date is allowed on a purchase order only. The server takes the item, unit and quantity from the document line, computes the net unit price and the line net with the
    /// pricing arithmetic, seals <c>purchase-pricing-snapshot-v1</c> and stores everything with the actor. The purchase header must exist (revision fence: the header revision rises by one).
    /// </summary>
    public async Task<ConfigResult<PurchaseDetailsView>> SetPricesAsync(Guid actor, Guid companyId, Guid documentId, long? expectedRevision, PurchasePricesInput? input, CancellationToken ct = default)
    {
        if (input?.Lines is null || input.Lines.Count == 0) return ConfigResult<PurchaseDetailsView>.Invalid([new FieldError("lines", "required")]);
        if (expectedRevision is null) return ConfigResult<PurchaseDetailsView>.Fail(ConfigStatus.PreconditionRequired, "precondition_required");
        var errors = new List<FieldError>();
        var seen = new HashSet<int>();
        for (var i = 0; i < input.Lines.Count; i++)
        {
            var l = input.Lines[i];
            if (l is null) { errors.Add(new($"lines[{i}]", "required")); continue; }
            if (l.LineNo is null or < 1) errors.Add(new($"lines[{i}].lineNo", "required")); else if (!seen.Add(l.LineNo.Value)) errors.Add(new($"lines[{i}].lineNo", "duplicate_line"));
            if (l.UnitPrice is null) errors.Add(new($"lines[{i}].unitPrice", "required"));
            if (string.IsNullOrWhiteSpace(l.EvidenceReference)) errors.Add(new($"lines[{i}].evidenceReference", "required"));
            else if (!TextPattern().IsMatch(l.EvidenceReference.Trim())) errors.Add(new($"lines[{i}].evidenceReference", "evidence_reference_invalid"));
        }
        if (errors.Count > 0) return ConfigResult<PurchaseDetailsView>.Invalid(errors);
        var policy = (await pricing.GetPolicyAsync(companyId, ct)).Policy;   // the company's pricing decimals (sealed into each snapshot)
        var r = await Mutate(companyId, async work =>
        {
            var doc = await GateAsync(work, documentId, ct);
            var current = await HeaderRevisionAsync(work, documentId, ct) ?? throw new Abort(ConfigStatus.Conflict, "purchase_header_required");
            if (current != expectedRevision) throw new Abort(ConfigStatus.PreconditionFailed, "revision_conflict", null, current);
            var docLines = new List<(int LineNo, Guid Item, Guid Unit, decimal Qty)>();
            await using (var q = new NpgsqlCommand($"SELECT {CL.LineNo}, {CL.ItemId}, {CL.UnitId}, {CL.Quantity} FROM {CL.Table} WHERE {CL.DocumentId} = @id ORDER BY {CL.LineNo}", work.Connection, work.Transaction))
            {
                q.Parameters.AddWithValue("id", documentId);
                await using var rd = await q.ExecuteReaderAsync(ct);
                while (await rd.ReadAsync(ct)) docLines.Add((rd.GetInt32(0), rd.GetGuid(1), rd.GetGuid(2), rd.GetDecimal(3)));
            }
            if (!docLines.Select(x => x.LineNo).Order().SequenceEqual(input.Lines.Select(x => x.LineNo!.Value).Order())) throw Invalid("lines", "lines_mismatch");   // every line of the document, once
            var sealedLines = new List<(PurchasePricingSnapshots.Entry Entry, PurchasePricingSnapshots.Sealed Seal)>();
            var fieldErrors = new List<FieldError>();
            for (var i = 0; i < input.Lines.Count; i++)
            {
                var l = input.Lines[i];
                var d = docLines.Single(x => x.LineNo == l.LineNo!.Value);
                if (l.ExpectedDate is not null && doc.DocType != PurchaseDocumentTypes.PurchaseOrder) { fieldErrors.Add(new($"lines[{i}].expectedDate", "expected_date_not_allowed")); continue; }
                try
                {
                    var entry = new PurchasePricingSnapshots.Entry(documentId, d.LineNo, doc.PartyId, d.Item, d.Unit, d.Qty, doc.Currency, doc.Date, l.UnitPrice!.Value, l.DiscountPercent ?? 0m, l.ExpectedDate, l.EvidenceReference!.Trim(), actor);
                    sealedLines.Add((entry, PurchasePricingSnapshots.Seal(entry, policy.PriceDecimals, policy.MoneyDecimals)));
                }
                catch (PricingException ex) { fieldErrors.Add(new($"lines[{i}]", ex.Message)); }
            }
            if (fieldErrors.Count > 0) throw new Abort(ConfigStatus.Invalid, "validation_failed", fieldErrors);
            var now = Now;
            await using (var upd = new NpgsqlCommand($"UPDATE {PH.Table} SET {PH.Revision} = {PH.Revision} + 1, {PH.UpdatedBy} = @by, {PH.UpdatedAtUtc} = @now WHERE {PH.DocumentId} = @id AND {PH.Revision} = @rev", work.Connection, work.Transaction))
            {
                upd.Parameters.AddWithValue("id", documentId); upd.Parameters.AddWithValue("rev", current); upd.Parameters.AddWithValue("by", actor); upd.Parameters.AddWithValue("now", now);
                if (await upd.ExecuteNonQueryAsync(ct) != 1) throw new Abort(ConfigStatus.PreconditionFailed, "revision_conflict", null, current);
            }
            await using (var del = new NpgsqlCommand($"DELETE FROM {PL.Table} WHERE {PL.DocumentId} = @id", work.Connection, work.Transaction)) { del.Parameters.AddWithValue("id", documentId); await del.ExecuteNonQueryAsync(ct); }
            foreach (var (e, s) in sealedLines.OrderBy(x => x.Entry.LineNo))
            {
                await using var ins = new NpgsqlCommand(
                    $"INSERT INTO {PL.Table} ({PL.DocumentId}, {PL.LineNo}, {PL.ItemId}, {PL.UnitId}, {PL.PartyId}, {PL.Quantity}, {PL.Currency}, {PL.UnitPrice}, {PL.DiscountPercent}, {PL.ExpectedDate}, {PL.NetUnitPrice}, {PL.LineNet}, {PL.PriceSource}, {PL.EvidenceReference}, " +
                    $"{PL.SnapshotVersion}, {PL.Snapshot}, {PL.SnapshotHash}, {PL.SealedBy}, {PL.SealedAtUtc}) VALUES (@id, @ln, @item, @unit, @party, @qty, @cur, @price, @disc, @exp, @net, @lnet, @src, @ev, @ver, @snap, @hash, @by, @now)", work.Connection, work.Transaction);
                ins.Parameters.AddWithValue("id", documentId); ins.Parameters.AddWithValue("ln", e.LineNo); ins.Parameters.AddWithValue("item", e.ItemId); ins.Parameters.AddWithValue("unit", e.UnitId); ins.Parameters.AddWithValue("party", e.SupplierId);
                ins.Parameters.Add(new NpgsqlParameter("qty", NpgsqlDbType.Numeric) { Value = e.Quantity }); ins.Parameters.Add(Text("cur", e.Currency));
                ins.Parameters.Add(new NpgsqlParameter("price", NpgsqlDbType.Numeric) { Value = e.UnitPrice }); ins.Parameters.Add(new NpgsqlParameter("disc", NpgsqlDbType.Numeric) { Value = e.DiscountPercent });
                ins.Parameters.Add(Day("exp", e.ExpectedDate)); ins.Parameters.Add(new NpgsqlParameter("net", NpgsqlDbType.Numeric) { Value = s.NetUnitPrice }); ins.Parameters.Add(new NpgsqlParameter("lnet", NpgsqlDbType.Numeric) { Value = s.LineNet });
                ins.Parameters.AddWithValue("src", PurchasePricingSnapshots.SourceEntered); ins.Parameters.Add(Text("ev", e.Evidence)); ins.Parameters.Add(Text("ver", PurchasePricingSnapshots.Version));
                ins.Parameters.Add(new NpgsqlParameter("snap", NpgsqlDbType.Text) { Value = s.Json }); ins.Parameters.Add(Text("hash", s.Hash)); ins.Parameters.AddWithValue("by", actor); ins.Parameters.AddWithValue("now", now);
                await ins.ExecuteNonQueryAsync(ct);
            }
            await MarkEditedAsync(work, actor, documentId, now, ct);
            var total = sealedLines.Sum(x => x.Seal.LineNet);
            await work.AppendAuditAsync(new AuditEventData(PurchaseAuditEvents.PricesSet, ActorUserId: actor, SubjectId: documentId,
                Detail: $"purchase prices set revision={current + 1} lines={sealedLines.Count} total={total.ToString(System.Globalization.CultureInfo.InvariantCulture)} currency={doc.Currency}"), ct);
            return true;
        }, ct);
        return await Reload(companyId, documentId, r, ct);
    }
}
