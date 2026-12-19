using System.Text.RegularExpressions;
using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Npgsql;
using NpgsqlTypes;
using CDA = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentApproval;
using CD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument;
using CE = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentEvent;
using LP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.LocalParty;
using PR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.PartyRole;
using SH = Hasm.Infrastructure.CompanyDatabase.CompanySchema.SalesDocumentHeader;
using SR = Hasm.Infrastructure.CompanyDatabase.CompanySchema.SalesRepresentative;

namespace Hasm.Infrastructure.Sales;

/// <summary>
/// The audited company-side store of the sales foundation (Phase 3.16 slice S1): the reference, the customer's own reference and the representative of a sales document. <b>No authorization here by design:</b>
/// <see cref="SalesDocumentManagementService"/> wraps it. Every write is ONE company transaction: the document row is locked FOR UPDATE (so a concurrent submission or cancellation waits), the header revision is fenced, and the
/// change and its audit event commit together. Only a DRAFT document of a REGISTERED sales type is written (this slice registers none, so nothing is written in production), its party must be an active customer, a representative must
/// be active, and PostgreSQL repeats every rule. <b>No journal entry, stock effect, receivable, cash or commission effect is created, no cost is read, and no price, discount, tax or total is accepted from the client.</b>
/// </summary>
public sealed partial class SalesDocumentService(CompanyDatabaseResolver resolver, CompanyAuditedTransactions transactions, TimeProvider clock, ICommercialDocumentTypeRegistry types)
{
    private sealed class Abort(ConfigStatus status, string code, IReadOnlyList<FieldError>? fields = null, long? currentRevision = null) : Exception(code)
    {
        public ConfigResult<T> To<T>() => status == ConfigStatus.Invalid && fields is not null ? ConfigResult<T>.Invalid(fields) : ConfigResult<T>.Fail(status, code, currentRevision);
    }

    [GeneratedRegex(@"^[^\p{C}]{1,64}$")] private static partial Regex CustomerRefPattern();
    [GeneratedRegex(@"^[^\p{C}]{1,200}$")] private static partial Regex TextPattern();

    private DateTime Now => clock.GetUtcNow().UtcDateTime;
    private static NpgsqlParameter Text(string name, string? v) => new(name, NpgsqlDbType.Varchar) { Value = (object?)v ?? DBNull.Value };

    private async Task<ConfigResult<T>> Mutate<T>(Guid companyId, Func<CompanyAuditedWork, Task<T>> work, CancellationToken ct)
    {
        try { return ConfigResult<T>.Ok(await transactions.ExecuteAsync(companyId, work, ct)); }
        catch (Abort a) { return a.To<T>(); }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation && ex.ConstraintName == SH.Pk) { return ConfigResult<T>.Fail(ConfigStatus.Conflict, "concurrent_change"); }   // a concurrent first save of the header won
        catch (PostgresException ex) when (ex.SqlState is PostgresErrorCodes.DeadlockDetected or PostgresErrorCodes.SerializationFailure) { return ConfigResult<T>.Fail(ConfigStatus.Conflict, "concurrent_change"); }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.RaiseException) { return ConfigResult<T>.Fail(ConfigStatus.Conflict, "invariant_violation"); }   // a database guard refused a change the checks let through: nothing was written
    }

    /// <summary>The identity of a sales document for authorization (branch first). Null when the document does not exist or its type is not a sales type.</summary>
    public async Task<SalesDocumentRef?> GetRefAsync(Guid companyId, Guid documentId, CancellationToken ct = default)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        await using var q = new NpgsqlCommand($"SELECT {CD.DocType}, {CD.BranchId}, {CD.Status} FROM {CD.Table} WHERE {CD.Id} = @id", conn);
        q.Parameters.AddWithValue("id", documentId);
        await using var r = await q.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        var type = r.GetString(0);
        return SalesDocumentTypes.IsSalesType(type) ? new SalesDocumentRef(documentId, type, r.GetGuid(1), (CommercialStatus)r.GetInt16(2)) : null;
    }

    public async Task<SalesDetailsView?> GetAsync(Guid companyId, Guid documentId, CancellationToken ct = default)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        return await LoadAsync(conn, null, documentId, ct);
    }

    private static async Task<SalesDetailsView?> LoadAsync(NpgsqlConnection conn, NpgsqlTransaction? tx, Guid documentId, CancellationToken ct)
    {
        string type, currency; Guid branch, party; CommercialStatus status;
        await using (var q = new NpgsqlCommand($"SELECT {CD.DocType}, {CD.BranchId}, {CD.PartyId}, {CD.Currency}, {CD.Status} FROM {CD.Table} WHERE {CD.Id} = @id", conn, tx))
        {
            q.Parameters.AddWithValue("id", documentId);
            await using var r = await q.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct)) return null;
            type = r.GetString(0); branch = r.GetGuid(1); party = r.GetGuid(2); currency = r.GetString(3).Trim(); status = (CommercialStatus)r.GetInt16(4);
        }
        if (!SalesDocumentTypes.IsSalesType(type)) return null;
        SalesHeaderView? header = null;
        await using (var q = new NpgsqlCommand($"SELECT {SH.Reference}, {SH.CustomerReference}, {SH.RepresentativeId}, {SH.Revision}, {SH.CreatedBy}, {SH.CreatedAtUtc}, {SH.UpdatedBy}, {SH.UpdatedAtUtc} FROM {SH.Table} WHERE {SH.DocumentId} = @id", conn, tx))
        {
            q.Parameters.AddWithValue("id", documentId);
            await using var r = await q.ExecuteReaderAsync(ct);
            if (await r.ReadAsync(ct))
                header = new(r.IsDBNull(0) ? null : r.GetString(0), r.IsDBNull(1) ? null : r.GetString(1), r.IsDBNull(2) ? null : r.GetGuid(2), r.GetInt64(3), r.GetGuid(4), r.GetFieldValue<DateTimeOffset>(5), r.GetGuid(6), r.GetFieldValue<DateTimeOffset>(7));
        }
        return new(documentId, type, branch, party, currency, status, header);
    }

    /// <summary>Locks the document row FOR UPDATE and enforces the gate common to every write: the document exists and is of a registered sales type, it is a draft, and its party is an active customer (active Customer role).</summary>
    private async Task<CommercialStatus> GateAsync(CompanyAuditedWork work, Guid documentId, CancellationToken ct)
    {
        string docType; Guid party; CommercialStatus status;
        await using (var q = new NpgsqlCommand($"SELECT {CD.DocType}, {CD.PartyId}, {CD.Status} FROM {CD.Table} WHERE {CD.Id} = @id FOR UPDATE", work.Connection, work.Transaction))
        {
            q.Parameters.AddWithValue("id", documentId);
            await using var r = await q.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct)) throw new Abort(ConfigStatus.NotFound, "sales_document_not_found");
            docType = r.GetString(0); party = r.GetGuid(1); status = (CommercialStatus)r.GetInt16(2);
        }
        if (!SalesDocumentTypes.IsSalesType(docType)) throw new Abort(ConfigStatus.NotFound, "sales_document_not_found");
        if (!types.IsRegistered(docType)) throw new Abort(ConfigStatus.Conflict, "sales_type_not_registered");   // fail closed: a sales type is registered only by its own activation step
        if (status != CommercialStatus.Draft) throw new Abort(ConfigStatus.Conflict, "document_not_draft");
        await using var c = new NpgsqlCommand(
            $"SELECT 1 FROM {LP.Table} p JOIN {PR.Table} r ON r.{PR.PartyId} = p.{LP.Id} WHERE p.{LP.Id} = @p AND p.{LP.IsActive} AND r.{PR.Role} = 1 AND r.{PR.IsActive} FOR NO KEY UPDATE OF p FOR KEY SHARE OF r", work.Connection, work.Transaction);
        c.Parameters.AddWithValue("p", party);
        if (await c.ExecuteScalarAsync(ct) is null) throw new Abort(ConfigStatus.Conflict, "customer_required");   // an active party holding an active Customer role
        return status;
    }

    /// <summary>A header change is an edit of the commercial document: the actor becomes its last editor (the column the approver-independence check reads); the document revision advances by one with its Updated event (the 0029 guard).</summary>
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

    /// <summary>Creates (expected revision 0) or changes (the current revision) the sales header of a draft. Texts are trimmed; a representative must be an active sales representative (<c>representative_inactive_or_unknown</c>).</summary>
    public async Task<ConfigResult<SalesDetailsView>> SaveHeaderAsync(Guid actor, Guid companyId, Guid documentId, long? expectedRevision, SalesHeaderInput? input, CancellationToken ct = default)
    {
        if (input is null) return ConfigResult<SalesDetailsView>.Invalid([new FieldError("input", "required")]);
        if (expectedRevision is null) return ConfigResult<SalesDetailsView>.Fail(ConfigStatus.PreconditionRequired, "precondition_required");
        var errors = new List<FieldError>();
        var reference = string.IsNullOrWhiteSpace(input.Reference) ? null : input.Reference.Trim();
        var customerRef = string.IsNullOrWhiteSpace(input.CustomerReference) ? null : input.CustomerReference.Trim();
        if (reference is not null && !TextPattern().IsMatch(reference)) errors.Add(new("reference", "reference_invalid"));
        if (customerRef is not null && !CustomerRefPattern().IsMatch(customerRef)) errors.Add(new("customerReference", "customer_reference_invalid"));
        if (input.RepresentativeId == Guid.Empty) errors.Add(new("representativeId", "representative_invalid"));
        if (errors.Count > 0) return ConfigResult<SalesDetailsView>.Invalid(errors);
        var r = await Mutate(companyId, async work =>
        {
            var docStatus = await GateAsync(work, documentId, ct);
            long? current; Guid? currentRep = null;
            await using (var q = new NpgsqlCommand($"SELECT {SH.Revision}, {SH.RepresentativeId} FROM {SH.Table} WHERE {SH.DocumentId} = @id FOR UPDATE", work.Connection, work.Transaction))
            {
                q.Parameters.AddWithValue("id", documentId);
                await using var cr = await q.ExecuteReaderAsync(ct);
                if (await cr.ReadAsync(ct)) { current = cr.GetInt64(0); currentRep = cr.IsDBNull(1) ? null : cr.GetGuid(1); } else current = null;
            }
            if ((current ?? 0L) != expectedRevision) throw new Abort(ConfigStatus.PreconditionFailed, "revision_conflict", null, current ?? 0L);
            // B2-SAL-5 (Q-S6): the representative is sealed once the document leaves Draft. GateAsync already refuses a non-draft; this is the same rule through the shared seal, so the two can never diverge.
            if (SalesRepresentativeSeal.Check(new SalesRepresentativeChange(docStatus, currentRep, input.RepresentativeId)) is { } sealedCode) throw new Abort(ConfigStatus.Conflict, sealedCode);
            if (input.RepresentativeId is { } rep)
            {
                await using var rq = new NpgsqlCommand($"SELECT 1 FROM {SR.Table} WHERE {SR.Id} = @r AND {SR.IsActive} FOR SHARE", work.Connection, work.Transaction);
                rq.Parameters.AddWithValue("r", rep);
                if (await rq.ExecuteScalarAsync(ct) is null) throw new Abort(ConfigStatus.Conflict, "representative_inactive_or_unknown");
            }
            var now = Now;
            long revision;
            if (current is null)
            {
                await using var ins = new NpgsqlCommand(
                    $"INSERT INTO {SH.Table} ({SH.DocumentId}, {SH.Reference}, {SH.CustomerReference}, {SH.RepresentativeId}, {SH.Revision}, {SH.CreatedBy}, {SH.CreatedAtUtc}, {SH.UpdatedBy}, {SH.UpdatedAtUtc}) VALUES (@id, @ref, @cref, @rep, 1, @by, @now, @by, @now)", work.Connection, work.Transaction);
                ins.Parameters.AddWithValue("id", documentId); ins.Parameters.Add(Text("ref", reference)); ins.Parameters.Add(Text("cref", customerRef));
                ins.Parameters.Add(new NpgsqlParameter("rep", NpgsqlDbType.Uuid) { Value = input.RepresentativeId is { } g ? g : DBNull.Value });
                ins.Parameters.AddWithValue("by", actor); ins.Parameters.AddWithValue("now", now);
                await ins.ExecuteNonQueryAsync(ct);
                revision = 1;
            }
            else
            {
                await using var upd = new NpgsqlCommand(
                    $"UPDATE {SH.Table} SET {SH.Reference} = @ref, {SH.CustomerReference} = @cref, {SH.RepresentativeId} = @rep, {SH.Revision} = {SH.Revision} + 1, {SH.UpdatedBy} = @by, {SH.UpdatedAtUtc} = @now WHERE {SH.DocumentId} = @id AND {SH.Revision} = @rev", work.Connection, work.Transaction);
                upd.Parameters.AddWithValue("id", documentId); upd.Parameters.AddWithValue("rev", current.Value); upd.Parameters.Add(Text("ref", reference)); upd.Parameters.Add(Text("cref", customerRef));
                upd.Parameters.Add(new NpgsqlParameter("rep", NpgsqlDbType.Uuid) { Value = input.RepresentativeId is { } g ? g : DBNull.Value });
                upd.Parameters.AddWithValue("by", actor); upd.Parameters.AddWithValue("now", now);
                if (await upd.ExecuteNonQueryAsync(ct) != 1) throw new Abort(ConfigStatus.PreconditionFailed, "revision_conflict", null, current.Value);
                revision = current.Value + 1;
            }
            await MarkEditedAsync(work, actor, documentId, now, ct);
            await work.AppendAuditAsync(new AuditEventData(SalesAuditEvents.HeaderSaved, ActorUserId: actor, SubjectId: documentId, Detail: $"sales header saved revision={revision} representative={(input.RepresentativeId is null ? "none" : "set")}"), ct);
            return true;
        }, ct);
        return r.IsOk ? ConfigResult<SalesDetailsView>.Ok((await GetAsync(companyId, documentId, ct))!) : ConfigResult<SalesDetailsView>.Fail(r.Status, r.Code!, r.CurrentRevision) with { Fields = r.Fields };
    }
}
