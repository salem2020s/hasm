using System.Globalization;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Npgsql;
using NpgsqlTypes;
using CD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument;
using CL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentLine;
using DL = Hasm.Infrastructure.CompanyDatabase.CompanySchema.DocumentLink;
using LS = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialLineSource;
using SC = Hasm.Infrastructure.CompanyDatabase.CompanySchema.DocumentShortClose;
using Role = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocumentRole;

namespace Hasm.Infrastructure.Commercial;

/// <summary>
/// Phase 3.13 S3h sub-slice 1 (D-272 6.2, D-303): the <c>sources</c> of a draft line, the pre-approval relationship held in <c>CommercialLineSource</c> (company migration 0045). They are written and replaced with the draft, validated here with stable
/// refusal codes (ADVISORY: no lock, nothing reserved, D-200/D-257; the PostgreSQL link guards G0 to G4 remain the authority when the approval slice turns them into links) and are part of the submit fingerprint. Production registers no link pair,
/// so every source is refused <c>link_not_allowed</c> there: the API is inert until a type is registered.
/// </summary>
public sealed partial class CommercialDocumentService
{
    private const int MaxSourcesPerLine = 100;
    /// <summary>Document-level cap (PR 332 review L-3, D-308 configurable default): 100 per line times 5000 lines would be 500000 sources, each with up to five sum queries in one transaction.</summary>
    internal const int MaxSourcesPerDocument = 1000;

    private sealed record SourceDoc(Guid Id, string DocType, CommercialStatus Status, Guid PartyId, string Currency, Guid BranchId, PhysicalRole Role, CommercialMode Mode);
    private sealed record SourceLine(Guid Id, Guid DocumentId, int LineNo, Guid ItemId, Guid UnitId, decimal Quantity);

    /// <summary>The target line facts the source rules compare against (the draft is not read back: the caller passes what it is about to store).</summary>
    internal sealed record SourceTargetLine(Guid ItemId, Guid UnitId, decimal Quantity, IReadOnlyList<LineSourceView> Sources);

    private static string SourceField(int line, int source, string name) => $"lines[{line}].sources[{source}].{name}";

    /// <summary>Shape checks of every line's sources (no database): required fields, ranges, at most 100 per line, no duplicate (document, line, kind) within a line.</summary>
    private static void CheckSourceShape(IReadOnlyList<CommercialLineInput> lines, List<FieldError> errors)
    {
        var total = 0;
        for (var n = 0; n < Math.Min(lines.Count, MaxLines); n++)
        {
            var sources = lines[n].Sources;
            if (sources is null || sources.Count == 0) continue;
            total += sources.Count;
            if (total > MaxSourcesPerDocument) { errors.Add(new FieldError($"lines[{n}].sources", "too_many_sources")); break; }
            if (sources.Count > MaxSourcesPerLine) { errors.Add(new FieldError($"lines[{n}].sources", "too_many_sources")); continue; }
            var seen = new HashSet<(Guid, int, int)>();
            for (var m = 0; m < sources.Count; m++)
            {
                var s = sources[m];
                if (s is null) { errors.Add(new FieldError($"lines[{n}].sources[{m}]", "required")); continue; }
                if (s.DocumentId is null || s.DocumentId == Guid.Empty) errors.Add(new FieldError(SourceField(n, m, "documentId"), "required"));
                if (s.LineNo is null or < 1 or > 5000) errors.Add(new FieldError(SourceField(n, m, "lineNo"), "out_of_range"));
                if (s.Kind is null or < 1 or > 3) errors.Add(new FieldError(SourceField(n, m, "kind"), "out_of_range"));
                if (s.Quantity is not { } q || q <= 0 || q >= 1_000_000_000m || decimal.Round(q, 10) != q) errors.Add(new FieldError(SourceField(n, m, "quantity"), "out_of_range"));
                else if (s.DocumentId is { } d && s.LineNo is { } ln && s.Kind is { } k && !seen.Add((d, ln, k))) errors.Add(new FieldError(SourceField(n, m, "documentId"), "duplicate_source"));
            }
        }
    }

    /// <summary>Converts validated input lines to the neutral shape of the source check.</summary>
    private static List<SourceTargetLine> ToTargets(IReadOnlyList<CommercialLineInput> lines) =>
        [.. lines.Select(l => new SourceTargetLine(l.ItemId!.Value, l.UnitId!.Value, l.Quantity!.Value, [.. (l.Sources ?? []).Select(s => new LineSourceView(s.DocumentId!.Value, s.LineNo!.Value, (CommercialLinkKind)s.Kind!.Value, s.Quantity!.Value))]))];

    private static List<SourceTargetLine> ToTargets(IReadOnlyList<CommercialLineView> lines) =>
        [.. lines.Select(l => new SourceTargetLine(l.ItemId, l.UnitId, l.Quantity, l.Sources ?? []))];

    /// <summary>
    /// Validates every source of the draft against the approved source documents (stable codes, field = <c>lines[n].sources[m].&lt;field&gt;</c>) and returns the rows to store. Order of the checks per source: document found in the SAME branch
    /// (<c>source_not_found</c>, another branch looks the same), <c>link_not_allowed</c> (the (source type, target type, kind) pair is not registered; first, so that nothing else about a source that may never be linked is answered), <c>source_line_not_found</c>, <c>source_not_approved</c>, <c>source_party_mismatch</c>, <c>source_currency_mismatch</c>,
    /// <c>link_item_mismatch</c>, <c>link_unit_mismatch</c> (H-1), <c>exceeds_line_quantity</c>, then, when at least one of the two documents has a role other than 0 (the same inertness as the database guards): <c>link_between_executing_documents</c>
    /// (M1), <c>invoice_source_must_be_executing</c> (M-2), <c>return_source_not_executing</c> (H-2), and the advisory sums <c>quantity_already_executed</c> (G3 for an order line, G4 for an executing line, including the other sources of this
    /// same draft). All reads are plain (no lock, no reservation).
    /// </summary>
    private async Task<List<(int TargetLine, Guid SourceLineId, short Kind, decimal Quantity)>> ValidateSourcesAsync(CompanyAuditedWork work, string docType, PhysicalRole targetRole, Guid branchId, Guid partyId, string currency, CommercialMode mode,
        IReadOnlyList<SourceTargetLine> targets, CancellationToken ct)
    {
        var rows = new List<(int, Guid, short, decimal)>();
        var wanted = targets.SelectMany(t => t.Sources).Select(s => s.DocumentId).Distinct().Order().ToArray();
        if (wanted.Length == 0) return rows;
        var docs = new Dictionary<Guid, SourceDoc>();
        await using (var q = new NpgsqlCommand($"SELECT {CD.Id}, {CD.DocType}, {CD.Status}, {CD.PartyId}, {CD.Currency}, {CD.BranchId}, {Role.PhysicalRole}, {CD.Mode} FROM {CD.Table} WHERE {CD.Id} = ANY(@ids)", work.Connection, work.Transaction))
        {
            q.Parameters.Add(new NpgsqlParameter("ids", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = wanted });
            await using var r = await q.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) docs[r.GetGuid(0)] = new SourceDoc(r.GetGuid(0), r.GetString(1), (CommercialStatus)r.GetInt16(2), r.GetGuid(3), r.GetString(4).Trim(), r.GetGuid(5), (PhysicalRole)r.GetInt16(6), (CommercialMode)r.GetInt16(7));
        }
        var lines = new Dictionary<(Guid, int), SourceLine>();
        await using (var q = new NpgsqlCommand($"SELECT {CL.Id}, {CL.DocumentId}, {CL.LineNo}, {CL.ItemId}, {CL.UnitId}, {CL.Quantity} FROM {CL.Table} WHERE {CL.DocumentId} = ANY(@ids)", work.Connection, work.Transaction))
        {
            q.Parameters.Add(new NpgsqlParameter("ids", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = wanted });
            await using var r = await q.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) lines[(r.GetGuid(1), r.GetInt32(2))] = new SourceLine(r.GetGuid(0), r.GetGuid(1), r.GetInt32(2), r.GetGuid(3), r.GetGuid(4), r.GetDecimal(5));
        }
        var errors = new List<FieldError>();
        var targetExecuting = PhysicalRoles.IsExecuting(targetRole, mode);
        var executionTaken = new Dictionary<Guid, decimal>();   // kinds 1 and 2 of THIS draft per source line (G3)
        var invoicedTaken = new Dictionary<Guid, decimal>();    // kind 2 of THIS draft per executing source line (G4)
        for (var n = 0; n < targets.Count; n++)
        {
            var target = targets[n];
            var perKind = new Dictionary<short, decimal>();
            for (var m = 0; m < target.Sources.Count; m++)
            {
                var s = target.Sources[m];
                var kind = (short)s.Kind;
                if (!docs.TryGetValue(s.DocumentId, out var src) || src.BranchId != branchId) { errors.Add(new FieldError(SourceField(n, m, "documentId"), "source_not_found")); continue; }
                // the pair is judged FIRST (PR 340 review L-3): a draft naming a source of a type that may never be linked to it (a purchase document named by a non-purchase draft) learns nothing of the source's line, status, party or currency
                if (!types.IsLinkAllowed(src.DocType, docType, s.Kind)) { errors.Add(new FieldError(SourceField(n, m, "kind"), "link_not_allowed")); continue; }
                if (!lines.TryGetValue((src.Id, s.LineNo), out var line)) { errors.Add(new FieldError(SourceField(n, m, "lineNo"), "source_line_not_found")); continue; }
                if (src.Status != CommercialStatus.Approved) { errors.Add(new FieldError(SourceField(n, m, "documentId"), "source_not_approved")); continue; }
                if (src.PartyId != partyId) { errors.Add(new FieldError(SourceField(n, m, "documentId"), "source_party_mismatch")); continue; }
                if (!string.Equals(src.Currency, currency, StringComparison.OrdinalIgnoreCase)) { errors.Add(new FieldError(SourceField(n, m, "documentId"), "source_currency_mismatch")); continue; }
                if (line.ItemId != target.ItemId) { errors.Add(new FieldError(SourceField(n, m, "lineNo"), "link_item_mismatch")); continue; }
                if (line.UnitId != target.UnitId) { errors.Add(new FieldError(SourceField(n, m, "lineNo"), "link_unit_mismatch")); continue; }
                perKind[kind] = perKind.GetValueOrDefault(kind) + s.Quantity;
                if (s.Quantity > line.Quantity || perKind[kind] > target.Quantity) { errors.Add(new FieldError(SourceField(n, m, "quantity"), "exceeds_line_quantity")); continue; }
                if (src.Role != PhysicalRole.None || targetRole != PhysicalRole.None)
                {
                    var sourceExecuting = PhysicalRoles.IsExecuting(src.Role, src.Mode);
                    if (kind is 1 or 2 && sourceExecuting && targetExecuting) { errors.Add(new FieldError(SourceField(n, m, "documentId"), "link_between_executing_documents")); continue; }
                    if (kind == 2 && targetRole == PhysicalRole.ExecutesInDirectMode && mode == CommercialMode.Separate && !sourceExecuting) { errors.Add(new FieldError(SourceField(n, m, "documentId"), "invoice_source_must_be_executing")); continue; }
                    if (kind == 3 && (!sourceExecuting || targetRole != PhysicalRole.Return)) { errors.Add(new FieldError(SourceField(n, m, "documentId"), "return_source_not_executing")); continue; }
                    if (kind is 1 or 2 && !sourceExecuting && targetExecuting)
                    {
                        // G3: the executions of an order line never exceed its quantity minus what was closed short (this draft's other sources count too)
                        var used = await ScalarAsync<decimal>(work, $"SELECT COALESCE(sum(k.{DL.Quantity}), 0) FROM {DL.Table} k JOIN {CD.Table} d ON d.{CD.Id} = k.{DL.ToDocumentId} WHERE k.{DL.FromLineId} = @a AND k.{DL.Kind} IN (1, 2) AND (d.{Role.PhysicalRole} = 2 OR (d.{Role.PhysicalRole} = 1 AND d.{CD.Mode} = 1))", ("a", line.Id), ct);
                        var closed = await ScalarAsync<decimal>(work, $"SELECT COALESCE(sum({SC.Quantity}), 0) FROM {SC.Table} WHERE {SC.LineId} = @a", ("a", line.Id), ct);
                        var mine = executionTaken.GetValueOrDefault(line.Id) + s.Quantity;
                        if (used + mine > line.Quantity - closed) { errors.Add(new FieldError(SourceField(n, m, "quantity"), "quantity_already_executed")); continue; }
                        executionTaken[line.Id] = mine;
                    }
                    if (kind == 2 && sourceExecuting)
                    {
                        // G4: invoiced + new + returned never exceeds the executed quantity of the executing line
                        var executed = await PhysicalEventReader.ExecutedQuantityAsync(work, line.Id, ct);
                        var invoiced = await ScalarAsync<decimal>(work, $"SELECT COALESCE(sum({DL.Quantity}), 0) FROM {DL.Table} WHERE {DL.FromLineId} = @a AND {DL.Kind} = 2", ("a", line.Id), ct);
                        var returned = await ScalarAsync<decimal>(work, $"SELECT COALESCE(sum({DL.Quantity}), 0) FROM {DL.Table} WHERE {DL.FromLineId} = @a AND {DL.Kind} = 3", ("a", line.Id), ct);
                        var mine = invoicedTaken.GetValueOrDefault(line.Id) + s.Quantity;
                        if (invoiced + returned + mine > executed) { errors.Add(new FieldError(SourceField(n, m, "quantity"), "quantity_already_executed")); continue; }
                        invoicedTaken[line.Id] = mine;
                    }
                }
                rows.Add((n + 1, line.Id, kind, s.Quantity));
            }
        }
        if (errors.Count > 0) throw new Abort(ConfigStatus.Invalid, errors[0].Code, errors);
        return rows;
    }

    /// <summary>The role STORED on an existing document (the 0045 trigger fixes it at creation and refuses any change): the judge of every later rule, so a registry change never re-judges an old document (L-2). A database below 0045 has none: role 0.</summary>
    internal static async Task<PhysicalRole> StoredRoleAsync(CompanyAuditedWork work, Guid documentId, CancellationToken ct)
    {
        if (!await PhysicalEventReader.ColumnExistsAsync(work.Connection, work.Transaction, CD.Table, Role.PhysicalRole, ct)) return PhysicalRole.None;
        await using var q = new NpgsqlCommand($"SELECT {Role.PhysicalRole} FROM {CD.Table} WHERE {CD.Id} = @d", work.Connection, work.Transaction);
        q.Parameters.AddWithValue("d", documentId);
        return await q.ExecuteScalarAsync(ct) is short r ? (PhysicalRole)r : PhysicalRole.None;
    }

    private static async Task<T> ScalarAsync<T>(CompanyAuditedWork work, string sql, (string Name, object Value) p, CancellationToken ct)
    {
        await using var q = new NpgsqlCommand(sql, work.Connection, work.Transaction);
        q.Parameters.AddWithValue(p.Name, p.Value);
        return (T)(await q.ExecuteScalarAsync(ct))!;
    }

    /// <summary>Validates and stores the sources of a draft (the caller has just written the lines). A draft without sources writes nothing and reads only the line list.</summary>
    private async Task StoreSourcesAsync(CompanyAuditedWork work, Guid documentId, string docType, PhysicalRole targetRole, Guid branchId, Guid partyId, string currency, CommercialMode mode, IReadOnlyList<SourceTargetLine> targets, Guid actor, CancellationToken ct)
    {
        var rows = await ValidateSourcesAsync(work, docType, targetRole, branchId, partyId, currency, mode, targets, ct);
        foreach (var (line, sourceLine, kind, quantity) in rows)
        {
            await using var ins = new NpgsqlCommand($"INSERT INTO {LS.Table} ({LS.Id}, {LS.TargetDocumentId}, {LS.TargetLineNo}, {LS.SourceLineId}, {LS.Kind}, {LS.Quantity}, {LS.CreatedBy}, {LS.CreatedAtUtc}) VALUES (@id, @d, @n, @s, @k, @q, @by, @now)", work.Connection, work.Transaction);
            ins.Parameters.AddWithValue("id", Guid.NewGuid()); ins.Parameters.AddWithValue("d", documentId); ins.Parameters.AddWithValue("n", line); ins.Parameters.AddWithValue("s", sourceLine);
            ins.Parameters.AddWithValue("k", kind); ins.Parameters.Add(new NpgsqlParameter("q", NpgsqlDbType.Numeric) { Value = quantity }); ins.Parameters.AddWithValue("by", actor); ins.Parameters.AddWithValue("now", Now);
            try { await ins.ExecuteNonQueryAsync(ct); }
            // L-B (PR 332 review): the source line vanished between the advisory read and this insert (a material edit of the source document committed): a code about THIS draft's source, not about another document
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.ForeignKeyViolation && ex.ConstraintName == LS.FkSourceLine) { throw new Abort(ConfigStatus.Conflict, "source_changed_concurrently"); }
        }
    }

    /// <summary>True when a line of the document is named as a source by a stored draft source (D-303, review M-1): a material edit would delete the line, so it is refused with a stable code instead of the FK failing.</summary>
    internal static async Task<bool> IsReferencedBySourcesAsync(NpgsqlConnection conn, NpgsqlTransaction? tx, Guid documentId, CancellationToken ct)
    {
        await using var q = new NpgsqlCommand($"SELECT EXISTS (SELECT 1 FROM {LS.Table} s JOIN {CL.Table} sl ON sl.{CL.Id} = s.{LS.SourceLineId} WHERE sl.{CL.DocumentId} = @d)", conn, tx);
        q.Parameters.AddWithValue("d", documentId);
        return (bool)(await q.ExecuteScalarAsync(ct))!;
    }

    /// <summary>Removes the stored sources of a draft (the replacement of its lines). The PostgreSQL guard allows it only while the target is a draft.</summary>
    private static async Task DeleteSourcesAsync(CompanyAuditedWork work, Guid documentId, CancellationToken ct)
    {
        await using var del = new NpgsqlCommand($"DELETE FROM {LS.Table} WHERE {LS.TargetDocumentId} = @d", work.Connection, work.Transaction);
        del.Parameters.AddWithValue("d", documentId);
        await del.ExecuteNonQueryAsync(ct);
    }

    /// <summary>The canonical text of a document's sources (empty when none, so a document without sources keeps every hash and fingerprint it had before this slice).</summary>
    internal static string SourcesCanonical(IReadOnlyList<SourceTargetLine> targets)
    {
        var parts = new List<string>();
        for (var n = 0; n < targets.Count; n++)
            foreach (var s in targets[n].Sources.OrderBy(s => s.DocumentId).ThenBy(s => s.LineNo).ThenBy(s => (short)s.Kind))
                parts.Add($"{n + 1}:{s.DocumentId}:{s.LineNo}:{(short)s.Kind}:{s.Quantity.ToString("0.##########", CultureInfo.InvariantCulture)}");
        return parts.Count == 0 ? "" : "|src|" + string.Join(";", parts);
    }

    private static bool SameSources(IReadOnlyList<CommercialLineView> current, IReadOnlyList<CommercialLineInput> input) =>
        SourcesCanonical(ToTargets(current)) == SourcesCanonical(ToTargets(input));

    /// <summary>The sources of a stored document, per target line number (read side of <c>LoadAsync</c>).</summary>
    private static async Task<Dictionary<int, List<LineSourceView>>> LoadSourcesAsync(NpgsqlConnection conn, NpgsqlTransaction? tx, Guid documentId, CancellationToken ct)
    {
        var map = new Dictionary<int, List<LineSourceView>>();
        await using var q = new NpgsqlCommand($"SELECT s.{LS.TargetLineNo}, sl.{CL.DocumentId}, sl.{CL.LineNo}, s.{LS.Kind}, s.{LS.Quantity} FROM {LS.Table} s JOIN {CL.Table} sl ON sl.{CL.Id} = s.{LS.SourceLineId} WHERE s.{LS.TargetDocumentId} = @d ORDER BY s.{LS.TargetLineNo}, sl.{CL.DocumentId}, sl.{CL.LineNo}, s.{LS.Kind}", conn, tx);
        q.Parameters.AddWithValue("d", documentId);
        await using var r = await q.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            var n = r.GetInt32(0);
            if (!map.TryGetValue(n, out var list)) map[n] = list = [];
            list.Add(new LineSourceView(r.GetGuid(1), r.GetInt32(2), (CommercialLinkKind)r.GetInt16(3), r.GetDecimal(4)));
        }
        return map;
    }
}
