using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Npgsql;
using NpgsqlTypes;
using CD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument;
using CL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentLine;

namespace Hasm.Infrastructure.Commercial;

/// <summary>The DELIVERED quantity of a document line, derived from its kind-1 physical event lines (nothing stored; 0 when no event exists).</summary>
public sealed record LineDeliveredView(int LineNo, decimal Quantity, decimal Delivered);

/// <summary>A refusal of the in-transaction link entry point: the stable code (and fields) the approval turns into its own refusal. Nothing was written by the failing link, and the caller aborts the whole approval.</summary>
internal sealed class LinkRefusedException(ConfigStatus status, string code, IReadOnlyList<FieldError>? fields) : Exception(code)
{
    public ConfigStatus Status { get; } = status;
    public string Code { get; } = code;
    public IReadOnlyList<FieldError>? Fields { get; } = fields;
}

/// <summary>
/// Phase 3.13 S3h sub-slice 2 (D-304): the IN-TRANSACTION link entry point (design 6.2, shared with 3.15 S3, not exposed over HTTP). It runs inside the caller's company transaction AFTER the status update of the target document (the 0045 guards and
/// the checks below need the target approved), writes ONE link with exactly the checks and the audit event of the public route, and never commits. The caller has already taken the locks of the approval lock order (<see cref="CommercialDocumentService"/>:
/// advisory branch lock, the target document, the source documents FOR SHARE in id order, every line involved FOR NO KEY UPDATE in id order); the document and line locks are taken again here (re-entrant, same order), so the method is also correct on its own.
/// </summary>
public sealed partial class DocumentLinkService
{
    /// <summary>Deterministic idempotency key of the link a document's approval writes for source <paramref name="ordinal"/> (an approval happens once per document: a linked document never returns to draft, D-075).</summary>
    internal const string ApprovalKeyPrefix = "appr:";
    internal static string ApprovalKey(Guid documentId, int ordinal) => $"{ApprovalKeyPrefix}{documentId:N}:{ordinal}";

    /// <summary>
    /// Writes one link from line <paramref name="fromLineNo"/> of an approved source document to line <paramref name="toLineNo"/> of the document being approved, in the caller's transaction. Refusals are thrown as <see cref="LinkRefusedException"/>
    /// (the stable codes of <see cref="CreateAsync"/>); a database guard that refuses a racing or inconsistent link surfaces as the PostgreSQL error and aborts the transaction (the caller maps it as every other mutation does). Returns the link id.
    /// </summary>
    internal async Task<Guid> CreateInWorkAsync(CompanyAuditedWork work, Guid actor, Guid fromDocumentId, int fromLineNo, Guid toDocumentId, int toLineNo, CommercialLinkKind kind, decimal quantity, string key, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(work);
        await RequireReadCommittedAsync(work, ct);
        if (fromDocumentId == toDocumentId) throw new LinkRefusedException(ConfigStatus.Invalid, "same_document", [new FieldError("toDocumentId", "same_document")]);
        var hash = Canonical(new DocumentLinkInput(fromDocumentId, fromLineNo, toDocumentId, toLineNo, (int)kind, quantity, key), (int)kind, quantity);
        try
        {
            if (await FindByKeyAsync(work.Connection, work.Transaction, actor, key, ct) is { } e)
            {
                if (e.Hash == hash) return e.Id;
                throw new Abort(ConfigStatus.Conflict, "idempotency_key_reused");
            }
            var docs = await LockDocumentsAsync(work, fromDocumentId, toDocumentId, ct);
            var from = docs[fromDocumentId]; var to = docs[toDocumentId];
            if (from.BranchId != to.BranchId) throw NotFoundDocument("fromDocumentId");
            var fromLine = await FindLineAsync(work, from.Id, fromLineNo, ct) ?? throw Invalid("fromLineNo", "line_not_found");
            var toLine = await FindLineAsync(work, to.Id, toLineNo, ct) ?? throw Invalid("toLineNo", "line_not_found");
            await LockLinesAsync(work, [fromLine.Id, toLine.Id], ct);
            var id = Guid.NewGuid();
            await WriteLinkAsync(work, actor, from, to, fromLine, toLine, kind, quantity, key, hash, id, ct);
            return id;
        }
        catch (Abort a)
        {
            var r = a.To<Guid>();
            throw new LinkRefusedException(r.Status, r.Code ?? "link_refused", r.Fields);
        }
    }

    /// <summary>
    /// The entry point is correct only at READ COMMITTED (docs/PHASE-3.15.md section 7.1; the 0039 link cap refuses every other level in the database, 3.13 review of PR 244 M1): the sums of the guards are read after the row locks were granted.
    /// This is the service-side refusal of the same rule, BEFORE anything is read or written, so a caller on another level fails closed instead of relying on the guard alone. The refusal is a <see cref="LinkRefusedException"/> with the code
    /// <c>invariant_violation</c> (409), the same answer the database guard gave before, so an approval on a server whose <c>default_transaction_isolation</c> is not READ COMMITTED (<see cref="CompanyAuditedTransactions"/> begins with the
    /// server default, it does not name the level) still answers 409 and writes nothing (docs/PHASE-3.15.md section 7.1, point 3).
    /// </summary>
    private static async Task RequireReadCommittedAsync(CompanyAuditedWork work, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand("SELECT current_setting('transaction_isolation')", work.Connection, work.Transaction);
        var level = (string?)await cmd.ExecuteScalarAsync(ct);
        if (!string.Equals(level, "read committed", StringComparison.Ordinal))
            throw new LinkRefusedException(ConfigStatus.Conflict, "invariant_violation", null);   // READ COMMITTED only (7.1 point 3)
    }

    /// <summary>Locks the given commercial lines <c>FOR NO KEY UPDATE</c> in id order (before any sum is read; the order of every link writer and of the 0045 guards).</summary>
    internal static async Task LockLinesAsync(CompanyAuditedWork work, IReadOnlyCollection<Guid> lineIds, CancellationToken ct)
    {
        await using var lk = new NpgsqlCommand($"SELECT {CL.Id} FROM {CL.Table} WHERE {CL.Id} = ANY(@ids) ORDER BY {CL.Id} FOR NO KEY UPDATE", work.Connection, work.Transaction);
        lk.Parameters.Add(new NpgsqlParameter("ids", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = lineIds.Distinct().ToArray() });
        await using var rd = await lk.ExecuteReaderAsync(ct);
        while (await rd.ReadAsync(ct)) { }
    }

    /// <summary>Locks the source documents <c>FOR SHARE</c> in id order (step 3 of the approval lock order); a document that does not exist is simply not returned.</summary>
    internal static async Task LockDocumentsSharedAsync(CompanyAuditedWork work, IReadOnlyCollection<Guid> documentIds, CancellationToken ct)
    {
        await using var lk = new NpgsqlCommand($"SELECT {CD.Id} FROM {CD.Table} WHERE {CD.Id} = ANY(@ids) ORDER BY {CD.Id} FOR SHARE", work.Connection, work.Transaction);
        lk.Parameters.Add(new NpgsqlParameter("ids", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = documentIds.Distinct().ToArray() });
        await using var rd = await lk.ExecuteReaderAsync(ct);
        while (await rd.ReadAsync(ct)) { }
    }

    /// <summary>The DERIVED delivered (executed) quantity of every line of the document: the sum of its kind-1 physical event lines (D-272 6.2; the production query of the delivered quantity). Nothing is stored; a document without events reports 0 per line.</summary>
    public async Task<IReadOnlyList<LineDeliveredView>> DeliveredQuantitiesAsync(Guid companyId, Guid documentId, CancellationToken ct = default)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        return [.. (await PhysicalEventReader.DeliveredByLineAsync(conn, documentId, ct)).Select(l => new LineDeliveredView(l.LineNo, l.Quantity, l.Delivered))];
    }
}
