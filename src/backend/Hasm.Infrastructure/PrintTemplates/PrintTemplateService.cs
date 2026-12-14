using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Hasm.Infrastructure.Audit;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Npgsql;
using T = Hasm.Infrastructure.CompanyDatabase.CompanySchema.PrintTemplate;
using V = Hasm.Infrastructure.CompanyDatabase.CompanySchema.PrintTemplateVersion;
using S = Hasm.Infrastructure.CompanyDatabase.CompanySchema.PrintTemplateSeal;

namespace Hasm.Infrastructure.PrintTemplates;

public enum PaperSize : short { A4 = 1, A5 = 2, Thermal = 3 }

public sealed record PrintTemplateInput(string Code, string DocumentType, PaperSize Paper, string? NameAr, string? NameEn);
public sealed record PrintTemplateView(Guid Id, string Code, string DocumentType, PaperSize Paper, string? NameAr, string? NameEn, bool IsActive, long Revision, int LatestVersion);
public sealed record PrintTemplateVersionView(Guid TemplateId, int Version, string Body, string BodySha256, Guid CreatedBy, DateTimeOffset CreatedAtUtc);
public sealed record PrintTemplateSealView(string DocumentType, Guid DocumentId, Guid TemplateId, int Version, string BodySha256, Guid SealedBy, DateTimeOffset SealedAtUtc);

public static class PrintTemplateAuditEvents
{
    public const short TemplateCreated = 2720;
    public const short VersionAdded = 2721;
    public const short ActiveChanged = 2722;
    public const short DocumentSealed = 2723;
    /// <summary>LW-M12 intake (review M-2): one event per DELIVERED PDF (first print and every reprint), so exports of issued documents are traceable.</summary>
    public const short DocumentPrinted = 2724;
}

/// <summary>
/// Phase 3.26 slice (a): the print template DATA MODEL only (company migration of tools/schema/company-0075-print-templates.cjs; NOT AUTHORIZED, branch only). INERT: no rendering engine, no designer, no preset template or code; the body
/// is an opaque JSON object whose structure the rendering slice defines. <b>No authorization here by design</b> (the later management slice wraps it). Versions are immutable and their contiguous numbering and body hash are enforced by PostgreSQL; a document is sealed to ONE
/// version, once, so a historic document reproduces its original template.
/// </summary>
public sealed class PrintTemplateService(CompanyDatabaseResolver resolver, CompanyAuditedTransactions transactions, TimeProvider clock)
{
    public const int MaxBodyChars = 1048576;
    private sealed class Abort(ConfigStatus status, string code) : Exception(code) { public ConfigStatus Status { get; } = status; }
    private static ConfigResult<TV> Failed<TV>(Abort a) => ConfigResult<TV>.Fail(a.Status, a.Message);

    public static string BodyHash(string body) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(body))).ToLowerInvariant();

    private static Abort Map(PostgresException ex)
    {
        if (ex.SqlState == PostgresErrorCodes.UniqueViolation) return new Abort(ConfigStatus.Conflict, ex.ConstraintName is { } cn && cn.StartsWith("k_") && ex.TableName == CompanySchema.PrintTemplateSeal.Table ? "document_already_sealed" : "print_template_code_in_use");
        if (ex.SqlState == PostgresErrorCodes.ForeignKeyViolation) return new Abort(ConfigStatus.NotFound, "print_template_version_not_found");
        var m = ex.MessageText;
        var code = m switch
        {
            _ when m.Contains("active print template only") => "print_template_inactive",
            _ when m.Contains("inactive print template") => "print_template_inactive",
            _ when m.Contains("numbered contiguously") => "print_template_version_conflict",
            _ when m.Contains("not a template of this document type") => "print_template_document_type_mismatch",
            _ when m.Contains("JSON object") => "print_template_body_invalid",
            _ => "print_template_refused",
        };
        return new Abort(ConfigStatus.Conflict, code);
    }

    private static string? ValidateName(string? n) => n is null || (n == n.Trim() && n.Length is >= 1 and <= 120) ? null : "name_invalid";

    public async Task<ConfigResult<PrintTemplateView>> CreateAsync(Guid actor, Guid companyId, PrintTemplateInput? input, CancellationToken ct = default)
    {
        if (actor == Guid.Empty || input is null || !Enum.IsDefined(input.Paper) || string.IsNullOrWhiteSpace(input.Code) || !System.Text.RegularExpressions.Regex.IsMatch(input.Code, "^[A-Z0-9][A-Z0-9._-]{0,29}$")
            || !System.Text.RegularExpressions.Regex.IsMatch(input.DocumentType ?? "", "^[a-z][a-z0-9_]{0,63}$") || (input.NameAr is null && input.NameEn is null) || ValidateName(input.NameAr) is not null || ValidateName(input.NameEn) is not null)
            return ConfigResult<PrintTemplateView>.Fail(ConfigStatus.Invalid, "print_template_invalid");
        try
        {
            var id = await transactions.ExecuteAsync(companyId, async work =>
            {
                var tid = Guid.NewGuid();
                var now = clock.GetUtcNow();
                try
                {
                    await using var c = new NpgsqlCommand($"INSERT INTO {T.Table} ({T.Id}, {T.Code}, {T.DocumentType}, {T.PaperSize}, {T.NameAr}, {T.NameEn}, {T.IsActive}, {T.Revision}, {T.CreatedBy}, {T.CreatedAtUtc}, {T.UpdatedAtUtc}) VALUES (@id, @code, @dt, @p, @ar, @en, true, 1, @by, @now, @now)", work.Connection, work.Transaction);
                    c.Parameters.AddWithValue("id", tid); c.Parameters.AddWithValue("code", input.Code); c.Parameters.AddWithValue("dt", input.DocumentType!); c.Parameters.AddWithValue("p", (short)input.Paper);
                    c.Parameters.AddWithValue("ar", (object?)input.NameAr ?? DBNull.Value); c.Parameters.AddWithValue("en", (object?)input.NameEn ?? DBNull.Value); c.Parameters.AddWithValue("by", actor); c.Parameters.AddWithValue("now", now);
                    await c.ExecuteNonQueryAsync(ct);
                }
                catch (PostgresException ex) { throw Map(ex); }
                await work.AppendAuditAsync(new AuditEventData(PrintTemplateAuditEvents.TemplateCreated, ActorUserId: actor, SubjectId: tid, Detail: $"print template created id={tid:N} code={input.Code} type={input.DocumentType} paper={input.Paper}"), ct);
                return tid;
            }, ct);
            return ConfigResult<PrintTemplateView>.Ok((await GetAsync(companyId, id, ct))!);
        }
        catch (Abort a) { return Failed<PrintTemplateView>(a); }
    }

    /// <summary>Adds the next immutable version (the number is computed under the template row lock and PostgreSQL re-checks it and the hash). The body must be a JSON object of at most 1,048,576 characters.</summary>
    public async Task<ConfigResult<PrintTemplateVersionView>> AddVersionAsync(Guid actor, Guid companyId, Guid templateId, string body, CancellationToken ct = default)
    {
        if (actor == Guid.Empty || templateId == Guid.Empty || string.IsNullOrEmpty(body) || body.Length > MaxBodyChars) return ConfigResult<PrintTemplateVersionView>.Fail(ConfigStatus.Invalid, "print_template_body_invalid");
        try { if (JsonNode.Parse(body) is not JsonObject) return ConfigResult<PrintTemplateVersionView>.Fail(ConfigStatus.Invalid, "print_template_body_invalid"); }
        catch (JsonException) { return ConfigResult<PrintTemplateVersionView>.Fail(ConfigStatus.Invalid, "print_template_body_invalid"); }
        try
        {
            var version = await transactions.ExecuteAsync(companyId, async work =>
            {
                try
                {
                    // the template row lock (NO KEY UPDATE, taken again by the guard) serialises concurrent versions of one template; the number is computed under it
                    await using var lk = new NpgsqlCommand($"SELECT {T.Id} FROM {T.Table} WHERE {T.Id} = @id FOR NO KEY UPDATE", work.Connection, work.Transaction);
                    lk.Parameters.AddWithValue("id", templateId);
                    if (await lk.ExecuteScalarAsync(ct) is null) throw new Abort(ConfigStatus.NotFound, "print_template_not_found");
                    await using var n = new NpgsqlCommand($"SELECT coalesce(max({V.Version}), 0) + 1 FROM {V.Table} WHERE {V.TemplateId} = @id", work.Connection, work.Transaction);
                    n.Parameters.AddWithValue("id", templateId);
                    var next = (int)(await n.ExecuteScalarAsync(ct))!;
                    await using var c = new NpgsqlCommand($"INSERT INTO {V.Table} ({V.TemplateId}, {V.Version}, {V.Body}, {V.BodySha256}, {V.CreatedBy}, {V.CreatedAtUtc}) VALUES (@id, @v, @b, @h, @by, @now)", work.Connection, work.Transaction);
                    c.Parameters.AddWithValue("id", templateId); c.Parameters.AddWithValue("v", next); c.Parameters.AddWithValue("b", body); c.Parameters.AddWithValue("h", BodyHash(body));
                    c.Parameters.AddWithValue("by", actor); c.Parameters.AddWithValue("now", clock.GetUtcNow());
                    await c.ExecuteNonQueryAsync(ct);
                    await work.AppendAuditAsync(new AuditEventData(PrintTemplateAuditEvents.VersionAdded, ActorUserId: actor, SubjectId: templateId, Detail: $"print template version added id={templateId:N} version={next} sha={BodyHash(body)[..16]}"), ct);
                    return next;
                }
                catch (PostgresException ex) { throw Map(ex); }
            }, ct);
            return ConfigResult<PrintTemplateVersionView>.Ok((await GetVersionAsync(companyId, templateId, version, ct))!);
        }
        catch (Abort a) { return Failed<PrintTemplateVersionView>(a); }
    }

    public Task<ConfigResult<PrintTemplateView>> DeactivateAsync(Guid actor, Guid companyId, Guid templateId, long expectedRevision, CancellationToken ct = default) => SetActiveAsync(actor, companyId, templateId, expectedRevision, false, ct);
    public Task<ConfigResult<PrintTemplateView>> ReactivateAsync(Guid actor, Guid companyId, Guid templateId, long expectedRevision, CancellationToken ct = default) => SetActiveAsync(actor, companyId, templateId, expectedRevision, true, ct);

    private async Task<ConfigResult<PrintTemplateView>> SetActiveAsync(Guid actor, Guid companyId, Guid templateId, long expectedRevision, bool active, CancellationToken ct)
    {
        if (actor == Guid.Empty || templateId == Guid.Empty) return ConfigResult<PrintTemplateView>.Fail(ConfigStatus.Invalid, "print_template_invalid");
        try
        {
            await transactions.ExecuteAsync(companyId, async work =>
            {
                try
                {
                    await using var c = new NpgsqlCommand($"UPDATE {T.Table} SET {T.IsActive} = @a, {T.Revision} = {T.Revision} + 1, {T.UpdatedAtUtc} = @now WHERE {T.Id} = @id AND {T.Revision} = @rev AND {T.IsActive} <> @a", work.Connection, work.Transaction);
                    c.Parameters.AddWithValue("id", templateId); c.Parameters.AddWithValue("rev", expectedRevision); c.Parameters.AddWithValue("a", active); c.Parameters.AddWithValue("now", clock.GetUtcNow());
                    if (await c.ExecuteNonQueryAsync(ct) == 0) throw new Abort(ConfigStatus.PreconditionFailed, "revision_mismatch_or_unchanged");
                }
                catch (PostgresException ex) { throw Map(ex); }
                await work.AppendAuditAsync(new AuditEventData(PrintTemplateAuditEvents.ActiveChanged, ActorUserId: actor, SubjectId: templateId, Detail: $"print template {(active ? "reactivated" : "deactivated")} id={templateId:N}"), ct);
                return true;
            }, ct);
            return ConfigResult<PrintTemplateView>.Ok((await GetAsync(companyId, templateId, ct))!);
        }
        catch (Abort a) { return Failed<PrintTemplateView>(a); }
    }

    /// <summary>Seals ONE version (the latest when <paramref name="version"/> is null) of an ACTIVE template of the document's type onto the document, once. A second seal of the same document is refused and the first stays.</summary>
    public async Task<ConfigResult<PrintTemplateSealView>> SealDocumentAsync(Guid actor, Guid companyId, string documentType, Guid documentId, Guid templateId, int? version, CancellationToken ct = default)
    {
        if (actor == Guid.Empty || documentId == Guid.Empty || templateId == Guid.Empty || !System.Text.RegularExpressions.Regex.IsMatch(documentType ?? "", "^[a-z][a-z0-9_]{0,63}$") || version is < 1)
            return ConfigResult<PrintTemplateSealView>.Fail(ConfigStatus.Invalid, "print_seal_invalid");
        try
        {
            await transactions.ExecuteAsync(companyId, async work =>
            {
                try
                {
                    await using var c = new NpgsqlCommand($"INSERT INTO {S.Table} ({S.DocumentType}, {S.DocumentId}, {S.TemplateId}, {S.Version}, {S.BodySha256}, {S.SealedBy}, {S.SealedAtUtc}) " +
                        $"SELECT @dt, @did, v.{V.TemplateId}, v.{V.Version}, v.{V.BodySha256}, @by, @now FROM {V.Table} v WHERE v.{V.TemplateId} = @tid AND v.{V.Version} = coalesce(@ver, (SELECT max(x.{V.Version}) FROM {V.Table} x WHERE x.{V.TemplateId} = @tid))", work.Connection, work.Transaction);
                    c.Parameters.AddWithValue("dt", documentType); c.Parameters.AddWithValue("did", documentId); c.Parameters.AddWithValue("tid", templateId);
                    c.Parameters.Add(new NpgsqlParameter("ver", NpgsqlTypes.NpgsqlDbType.Integer) { Value = (object?)version ?? DBNull.Value });
                    c.Parameters.AddWithValue("by", actor); c.Parameters.AddWithValue("now", clock.GetUtcNow());
                    if (await c.ExecuteNonQueryAsync(ct) == 0) throw new Abort(ConfigStatus.NotFound, "print_template_version_not_found");
                }
                catch (PostgresException ex) { throw Map(ex); }
                await work.AppendAuditAsync(new AuditEventData(PrintTemplateAuditEvents.DocumentSealed, ActorUserId: actor, SubjectId: documentId, Detail: $"print template sealed type={documentType} document={documentId:N} template={templateId:N} version={(version?.ToString() ?? "latest")}"), ct);
                return true;
            }, ct);
            return ConfigResult<PrintTemplateSealView>.Ok((await GetSealAsync(companyId, documentType, documentId, ct))!);
        }
        catch (Abort a) { return Failed<PrintTemplateSealView>(a); }
    }

    /// <summary>Appends the audit event of a delivered PDF (review M-2 of LW-M12). Audit only: no business row changes.</summary>
    public async Task AuditPrintAsync(Guid actor, Guid companyId, string documentType, Guid documentId, Guid templateId, int version, bool firstPrint, CancellationToken ct = default)
    {
        if (actor == Guid.Empty || documentId == Guid.Empty || templateId == Guid.Empty) throw new ArgumentException("print audit input invalid");
        await transactions.ExecuteAsync(companyId, async work =>
        {
            await work.AppendAuditAsync(new AuditEventData(PrintTemplateAuditEvents.DocumentPrinted, ActorUserId: actor, SubjectId: documentId, Detail: $"print template document printed type={documentType} document={documentId:N} template={templateId:N} version={version} first={(firstPrint ? "yes" : "no")}"), ct);
            return true;
        }, ct);
    }

    private static readonly string TemplateSelect = $"SELECT t.{T.Id}, t.{T.Code}, t.{T.DocumentType}, t.{T.PaperSize}, t.{T.NameAr}, t.{T.NameEn}, t.{T.IsActive}, t.{T.Revision}, coalesce((SELECT max(v.{V.Version}) FROM {V.Table} v WHERE v.{V.TemplateId} = t.{T.Id}), 0) FROM {T.Table} t";

    private static PrintTemplateView ReadTemplate(NpgsqlDataReader r) => new(r.GetGuid(0), r.GetString(1), r.GetString(2), (PaperSize)r.GetInt16(3), r.IsDBNull(4) ? null : r.GetString(4), r.IsDBNull(5) ? null : r.GetString(5), r.GetBoolean(6), r.GetInt64(7), r.GetInt32(8));

    public async Task<PrintTemplateView?> GetAsync(Guid companyId, Guid id, CancellationToken ct = default)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        await using var c = new NpgsqlCommand($"{TemplateSelect} WHERE t.{T.Id} = @id", conn);
        c.Parameters.AddWithValue("id", id);
        await using var r = await c.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? ReadTemplate(r) : null;
    }

    public async Task<IReadOnlyList<PrintTemplateView>> ListAsync(Guid companyId, string? documentType, CancellationToken ct = default)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        await using var c = new NpgsqlCommand($"{TemplateSelect} WHERE (@dt IS NULL OR t.{T.DocumentType} = @dt) ORDER BY t.{T.Code}", conn);
        c.Parameters.Add(new NpgsqlParameter("dt", NpgsqlTypes.NpgsqlDbType.Text) { Value = (object?)documentType ?? DBNull.Value });
        var list = new List<PrintTemplateView>();
        await using var r = await c.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) list.Add(ReadTemplate(r));
        return list;
    }

    public async Task<PrintTemplateVersionView?> GetVersionAsync(Guid companyId, Guid templateId, int version, CancellationToken ct = default)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        await using var c = new NpgsqlCommand($"SELECT {V.TemplateId}, {V.Version}, {V.Body}, {V.BodySha256}, {V.CreatedBy}, {V.CreatedAtUtc} FROM {V.Table} WHERE {V.TemplateId} = @t AND {V.Version} = @v", conn);
        c.Parameters.AddWithValue("t", templateId); c.Parameters.AddWithValue("v", version);
        await using var r = await c.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? new PrintTemplateVersionView(r.GetGuid(0), r.GetInt32(1), r.GetString(2), r.GetString(3), r.GetGuid(4), r.GetFieldValue<DateTimeOffset>(5)) : null;
    }

    public async Task<PrintTemplateSealView?> GetSealAsync(Guid companyId, string documentType, Guid documentId, CancellationToken ct = default)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        await using var c = new NpgsqlCommand($"SELECT {S.DocumentType}, {S.DocumentId}, {S.TemplateId}, {S.Version}, {S.BodySha256}, {S.SealedBy}, {S.SealedAtUtc} FROM {S.Table} WHERE {S.DocumentType} = @dt AND {S.DocumentId} = @id", conn);
        c.Parameters.AddWithValue("dt", documentType); c.Parameters.AddWithValue("id", documentId);
        await using var r = await c.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? new PrintTemplateSealView(r.GetString(0), r.GetGuid(1), r.GetGuid(2), r.GetInt32(3), r.GetString(4), r.GetGuid(5), r.GetFieldValue<DateTimeOffset>(6)) : null;
    }

    /// <summary>The version a historic document was sealed with, with its body exactly as stored (null when the document was never sealed): what a reprint reproduces.</summary>
    public async Task<PrintTemplateVersionView?> SealedVersionAsync(Guid companyId, string documentType, Guid documentId, CancellationToken ct = default) =>
        await GetSealAsync(companyId, documentType, documentId, ct) is { } s ? await GetVersionAsync(companyId, s.TemplateId, s.Version, ct) : null;
}
