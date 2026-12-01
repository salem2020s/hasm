using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Npgsql;
using NpgsqlTypes;
using CD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument;
using CL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentLine;
using LS = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialLineSource;
using Role = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentRole;

namespace Hasm.Infrastructure.Commercial;

/// <summary>
/// Phase 3.13 S3h sub-slice 2 (D-304): the approval of a document that has a physical role or stored sources. Lock order (design 4.2): (1) the company branch advisory lock, (2) the approving document <c>FOR UPDATE</c>, (3) the referenced source documents
/// <c>FOR SHARE</c> in id order, (4) every line involved (the approving document's and every source line) <c>FOR NO KEY UPDATE</c> in id order BEFORE any sum is read, (5) the PRE-LOCK phase of the effect (items, settings, warehouses, branches, positions),
/// then the writes: status, the sources become links through <see cref="DocumentLinkService.CreateInWorkAsync"/>, the effect; the audit appends come after every row lock of steps 1 to 5. A refusal rolls everything back, the number included. A document
/// with no role, no sources and no effect keeps its previous order and takes none of this (production: purchase_order).
/// </summary>
public sealed partial class CommercialDocumentService
{
    private DocumentLinkService? linkService;
    private DocumentLinkService LinkService => linkService ??= new DocumentLinkService(resolver, transactions, clock, types);

    private sealed record ApprovalFacts(string? DocType, short Role, bool HasSources);

    /// <summary>Step 1 of the lock order, for every approval: reads the type, the stored role and whether stored sources exist (no lock; a document's type and role never change, and sources are immutable once submitted), and takes the branch advisory lock when the document has an effect, a role or sources.</summary>
    private async Task LockBranchFirstAsync(CompanyAuditedWork work, Guid id, CancellationToken ct)
    {
        var facts = await ReadFactsAsync(work, id, ct);
        if (facts.DocType is null) return;
        if (!(physical?.HasPhysicalEffect(facts.DocType) == true || facts.Role != 0 || facts.HasSources)) return;
        await using var lk = new NpgsqlCommand("SELECT pg_advisory_xact_lock(@a, @b)", work.Connection, work.Transaction);
        lk.Parameters.AddWithValue("a", CompanyBranchService.LockKey1);
        lk.Parameters.AddWithValue("b", CompanyBranchService.LockKey2);
        await lk.ExecuteNonQueryAsync(ct);
    }

    private static async Task<ApprovalFacts> ReadFactsAsync(CompanyAuditedWork work, Guid id, CancellationToken ct)
    {
        // a company database below migration 0045 has neither the role column nor the sources table (the old-schema compatibility tests approve there): such a document has role 0 and no sources
        if (!await PhysicalEventReader.ColumnExistsAsync(work.Connection, work.Transaction, CD.Table, Role.PhysicalRole, ct))
        {
            await using var t = new NpgsqlCommand($"SELECT {CD.DocType} FROM {CD.Table} WHERE {CD.Id} = @id", work.Connection, work.Transaction);
            t.Parameters.AddWithValue("id", id);
            return new ApprovalFacts(await t.ExecuteScalarAsync(ct) as string, 0, false);
        }
        await using var q = new NpgsqlCommand($"SELECT d.{CD.DocType}, d.{Role.PhysicalRole}, EXISTS (SELECT 1 FROM {LS.Table} s WHERE s.{LS.TargetDocumentId} = d.{CD.Id}) FROM {CD.Table} d WHERE d.{CD.Id} = @id", work.Connection, work.Transaction);
        q.Parameters.AddWithValue("id", id);
        await using var r = await q.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? new ApprovalFacts(r.GetString(0), r.GetInt16(1), r.GetBoolean(2)) : new ApprovalFacts(null, 0, false);
    }

    /// <summary>
    /// Steps 3 to 5 for a document with a role or sources (the caller holds the advisory lock and the document row). Source documents FOR SHARE, all lines involved FOR NO KEY UPDATE, the sources are RE-VALIDATED now that the locks are held (this, not the
    /// draft-time check, is authoritative: a source cancelled, short closed or consumed by another approval since the draft is refused with its stable code), then the effect's pre-lock phase. Returns whether the document carries sources.
    /// </summary>
    private async Task<bool> LockExecutionAsync(CompanyAuditedWork work, CommercialDocumentView cur, CancellationToken ct)
    {
        var facts = await ReadFactsAsync(work, cur.Id, ct);
        if (facts.Role == 0 && !facts.HasSources) return false;   // role 0 without sources keeps its previous order (the S3c/S3d test types are role 0)
        if (facts.HasSources)
        {
            var sourceDocs = new List<Guid>(); var lineIds = new List<Guid>();
            await using (var q = new NpgsqlCommand($"SELECT sl.{CL.DocumentId}, sl.{CL.Id} FROM {LS.Table} s JOIN {CL.Table} sl ON sl.{CL.Id} = s.{LS.SourceLineId} WHERE s.{LS.TargetDocumentId} = @d", work.Connection, work.Transaction))
            {
                q.Parameters.AddWithValue("d", cur.Id);
                await using var r = await q.ExecuteReaderAsync(ct);
                while (await r.ReadAsync(ct)) { sourceDocs.Add(r.GetGuid(0)); lineIds.Add(r.GetGuid(1)); }
            }
            await DocumentLinkService.LockDocumentsSharedAsync(work, sourceDocs.Where(d => d != cur.Id).ToList(), ct);   // step 3: the approving document is already held FOR UPDATE
            await using (var q = new NpgsqlCommand($"SELECT {CL.Id} FROM {CL.Table} WHERE {CL.DocumentId} = @d", work.Connection, work.Transaction))
            {
                q.Parameters.AddWithValue("d", cur.Id);
                await using var r = await q.ExecuteReaderAsync(ct);
                while (await r.ReadAsync(ct)) lineIds.Add(r.GetGuid(0));
            }
            await DocumentLinkService.LockLinesAsync(work, lineIds, ct);   // step 4
            await ValidateSourcesAsync(work, cur.DocType, (PhysicalRole)facts.Role, cur.BranchId, cur.PartyId, cur.Currency, cur.Mode, ToTargets(cur.Lines), ct);
        }
        if (physical?.EffectOf(cur.DocType) is { } effect) await effect.PreLockAsync(work, cur, ct);   // step 5
        // 3.13 G7 (D-317): a first-movement document (role 1 or 2) whose type has a FLOW takes the anchor of that flow FOR SHARE here, through the ONE lock function, after the pre-lock phase and BEFORE PlanAsync and the first audit append
        // (the anchor is never requested after the audit advisory lock: FlowAnchorLock refuses it). A type without a flow row (every production type today) takes nothing: behaviour unchanged. G7b judges the mode at commit.
        if (facts.Role is 1 or 2 && await FlowMode.FlowAnchorLock.FlowOfTypeAsync(work.Connection, work.Transaction, cur.DocType, ct) is { } flow)
            await FlowMode.FlowAnchorLock.LockAsync(work, flow, FlowMode.FlowAnchorMode.Share, ct);
        return facts.HasSources;
    }

    /// <summary>Turns the stored sources of the just-approved document into links through the in-transaction entry point (after the status update); a refusal aborts the whole approval with the link's stable code.</summary>
    private async Task CreateLinksFromSourcesAsync(CompanyAuditedWork work, CommercialDocumentView cur, Guid actor, CancellationToken ct)
    {
        var ordinal = 0;
        foreach (var line in cur.Lines.OrderBy(l => l.LineNo))
            foreach (var s in line.Sources ?? [])
            {
                ordinal++;
                try { await LinkService.CreateInWorkAsync(work, actor, s.DocumentId, s.LineNo, cur.Id, line.LineNo, s.Kind, s.Quantity, DocumentLinkService.ApprovalKey(cur.Id, ordinal), ct); }
                catch (LinkRefusedException refused) { throw new Abort(refused.Status, refused.Code, refused.Fields); }
            }
    }
}
