using Hasm.Infrastructure.CompanyConfiguration;

namespace Hasm.Infrastructure.PrintTemplates;

/// <summary>Permission codes of the print template management slice. Own class (not PermissionCatalog, no preset, no module): nothing can grant them before the activation slice registers them.</summary>
public static class PrintTemplatePermissions
{
    public const string Design = "company.printtemplates.design";
    public const string Publish = "company.printtemplates.publish";
    public const string Retire = "company.printtemplates.retire";
    public const string Print = "company.printtemplates.print";
}

public sealed record PrintTemplatePrincipal(Guid UserId, Guid CompanyId, IReadOnlySet<string> Permissions);

public interface IPrintTemplatePrincipalSource { PrintTemplatePrincipal? Current { get; } }

/// <summary>Default: nobody is authenticated, every operation is refused.</summary>
public sealed class NoPrintTemplatePrincipalSource : IPrintTemplatePrincipalSource { public PrintTemplatePrincipal? Current => null; }

/// <summary>The allow-listed data dictionary per document type. Production registers NONE (the default provider returns null for every type), so nothing can be published or rendered until a document type is registered by a later slice.</summary>
public interface IPrintDataDictionaryProvider { PrintDataDictionary? For(string documentType); }

public sealed class NoPrintDataDictionaryProvider : IPrintDataDictionaryProvider { public PrintDataDictionary? For(string documentType) => null; }

/// <summary>The part of <see cref="PrintTemplateService"/> the lifecycle uses. No update, edit or delete of a version exists on it.</summary>
public interface IPrintTemplatePort
{
    Task<PrintTemplateView?> GetAsync(Guid companyId, Guid templateId, CancellationToken ct);
    Task<ConfigResult<PrintTemplateVersionView>> AddVersionAsync(Guid actor, Guid companyId, Guid templateId, string body, CancellationToken ct);
    Task<ConfigResult<PrintTemplateView>> DeactivateAsync(Guid actor, Guid companyId, Guid templateId, long expectedRevision, CancellationToken ct);
    Task<ConfigResult<PrintTemplateView>> ReactivateAsync(Guid actor, Guid companyId, Guid templateId, long expectedRevision, CancellationToken ct);
    Task<ConfigResult<PrintTemplateSealView>> SealDocumentAsync(Guid actor, Guid companyId, string documentType, Guid documentId, Guid templateId, int? version, CancellationToken ct);
    Task<PrintTemplateSealView?> GetSealAsync(Guid companyId, string documentType, Guid documentId, CancellationToken ct);
    Task<PrintTemplateVersionView?> GetVersionAsync(Guid companyId, Guid templateId, int version, CancellationToken ct);
    Task AuditPrintAsync(Guid actor, Guid companyId, string documentType, Guid documentId, Guid templateId, int version, bool firstPrint, CancellationToken ct);
}

public sealed class PrintTemplateServicePort(PrintTemplateService s) : IPrintTemplatePort
{
    public Task<PrintTemplateView?> GetAsync(Guid companyId, Guid templateId, CancellationToken ct) => s.GetAsync(companyId, templateId, ct);
    public Task<ConfigResult<PrintTemplateVersionView>> AddVersionAsync(Guid actor, Guid companyId, Guid templateId, string body, CancellationToken ct) => s.AddVersionAsync(actor, companyId, templateId, body, ct);
    public Task<ConfigResult<PrintTemplateView>> DeactivateAsync(Guid actor, Guid companyId, Guid templateId, long expectedRevision, CancellationToken ct) => s.DeactivateAsync(actor, companyId, templateId, expectedRevision, ct);
    public Task<ConfigResult<PrintTemplateView>> ReactivateAsync(Guid actor, Guid companyId, Guid templateId, long expectedRevision, CancellationToken ct) => s.ReactivateAsync(actor, companyId, templateId, expectedRevision, ct);
    public Task<ConfigResult<PrintTemplateSealView>> SealDocumentAsync(Guid actor, Guid companyId, string documentType, Guid documentId, Guid templateId, int? version, CancellationToken ct) => s.SealDocumentAsync(actor, companyId, documentType, documentId, templateId, version, ct);
    public Task<PrintTemplateSealView?> GetSealAsync(Guid companyId, string documentType, Guid documentId, CancellationToken ct) => s.GetSealAsync(companyId, documentType, documentId, ct);
    public Task<PrintTemplateVersionView?> GetVersionAsync(Guid companyId, Guid templateId, int version, CancellationToken ct) => s.GetVersionAsync(companyId, templateId, version, ct);
    public Task AuditPrintAsync(Guid actor, Guid companyId, string documentType, Guid documentId, Guid templateId, int version, bool firstPrint, CancellationToken ct) => s.AuditPrintAsync(actor, companyId, documentType, documentId, templateId, version, firstPrint, ct);
}

/// <summary>
/// Phase 3.26 lifecycle over the 0075 data model. INERT and UNWIRED. Mapping of the requested lifecycle onto the authorized schema (which has no draft or status column): DRAFT = a body that exists only in memory (<see cref="Check"/>, <see cref="Preview"/>; nothing persisted);
/// PUBLISH = <see cref="PublishAsync"/> adds the next immutable version only after the body passes the validator against the allow-listed dictionary of the template's document type; RETIRE = deactivating the template (no new version, no new seal; documents already sealed keep reproducing their version);
/// a published version is never edited (there is no update method; PostgreSQL also refuses it). Reprint (<see cref="RenderSealedAsync"/>) re-verifies the stored body against the seal hash before rendering. The actor and company come from the authenticated principal only.
/// </summary>
public sealed class PrintTemplateLifecycle(IPrintTemplatePort port, IPrintTemplatePrincipalSource principals, IPrintDataDictionaryProvider dictionaries, PrintTemplateLimits? limits = null)
{
    private readonly PrintTemplateLimits _limits = limits ?? new PrintTemplateLimits();

    private PrintTemplatePrincipal? Authorize(string permission, out string? refusal)
    {
        var p = principals.Current;
        refusal = null;
        if (p is null || p.UserId == Guid.Empty || p.CompanyId == Guid.Empty || p.Permissions is null) { refusal = "principal_required"; return null; }
        if (!p.Permissions.Contains(permission)) { refusal = "permission_denied"; return null; }
        return p;
    }

    private static ConfigResult<T> Refuse<T>(ConfigStatus s, string code) => ConfigResult<T>.Fail(s, code);

    /// <summary>LW-M3 L4: a client code is ALWAYS a single stable code (so the message catalog and the client-code scan can see it); the specific validator issue travels in <c>fields</c>, never appended to the code.</summary>
    private static ConfigResult<T> BodyInvalid<T>(string code, string issue) => new(ConfigStatus.Invalid, code, default, [new FieldError("body", issue)]);

    private static ConfigResult<string> RenderRefusal(string error) =>
        error.StartsWith(RenderIssuePrefix, StringComparison.Ordinal) ? BodyInvalid<string>("template_invalid", error[RenderIssuePrefix.Length..]) : Refuse<string>(ConfigStatus.Invalid, error);

    private const string RenderIssuePrefix = "template_invalid:";

    /// <summary>Pure draft check: the issues of a body for a document type (a type without a registered dictionary has one issue and nothing else is examined).</summary>
    public IReadOnlyList<PrintTemplateIssue> Check(string documentType, string? body) =>
        dictionaries.For(documentType) is { } d ? PrintTemplateValidator.Validate(body, d, _limits) : [new("document_type_not_registered", "")];

    public ConfigResult<string> Preview(string documentType, string body, PrintRenderData data, bool html)
    {
        var p = Authorize(PrintTemplatePermissions.Design, out var why);
        if (p is null) return Refuse<string>(ConfigStatus.Forbidden, why!);
        if (dictionaries.For(documentType) is not { } d) return Refuse<string>(ConfigStatus.Invalid, "document_type_not_registered");
        var r = html ? PrintTemplateRenderer.RenderHtml(body, d, data, _limits) : PrintTemplateRenderer.RenderText(body, d, data, _limits);
        return r.IsOk ? ConfigResult<string>.Ok(r.Output!) : RenderRefusal(r.Error!);
    }

    public async Task<ConfigResult<PrintTemplateVersionView>> PublishAsync(Guid templateId, string body, CancellationToken ct = default)
    {
        var p = Authorize(PrintTemplatePermissions.Publish, out var why);
        if (p is null) return Refuse<PrintTemplateVersionView>(ConfigStatus.Forbidden, why!);
        if (templateId == Guid.Empty) return Refuse<PrintTemplateVersionView>(ConfigStatus.Invalid, "print_template_invalid");
        var t = await port.GetAsync(p.CompanyId, templateId, ct);
        if (t is null) return Refuse<PrintTemplateVersionView>(ConfigStatus.NotFound, "print_template_not_found");
        if (!t.IsActive) return Refuse<PrintTemplateVersionView>(ConfigStatus.Conflict, "print_template_inactive");
        if (dictionaries.For(t.DocumentType) is not { } d) return Refuse<PrintTemplateVersionView>(ConfigStatus.Invalid, "document_type_not_registered");
        var issues = PrintTemplateValidator.Validate(body, d, _limits);
        if (issues.Count > 0) return BodyInvalid<PrintTemplateVersionView>("print_template_body_invalid", issues[0].Code);
        return await port.AddVersionAsync(p.UserId, p.CompanyId, templateId, body, ct);
    }

    public async Task<ConfigResult<PrintTemplateView>> RetireAsync(Guid templateId, long expectedRevision, CancellationToken ct = default)
    {
        var p = Authorize(PrintTemplatePermissions.Retire, out var why);
        if (p is null) return Refuse<PrintTemplateView>(ConfigStatus.Forbidden, why!);
        if (templateId == Guid.Empty) return Refuse<PrintTemplateView>(ConfigStatus.Invalid, "print_template_invalid");
        return await port.DeactivateAsync(p.UserId, p.CompanyId, templateId, expectedRevision, ct);
    }

    public async Task<ConfigResult<PrintTemplateView>> ReactivateAsync(Guid templateId, long expectedRevision, CancellationToken ct = default)
    {
        var p = Authorize(PrintTemplatePermissions.Retire, out var why);
        if (p is null) return Refuse<PrintTemplateView>(ConfigStatus.Forbidden, why!);
        if (templateId == Guid.Empty) return Refuse<PrintTemplateView>(ConfigStatus.Invalid, "print_template_invalid");
        return await port.ReactivateAsync(p.UserId, p.CompanyId, templateId, expectedRevision, ct);
    }

    /// <summary>Seals a version onto a document once (PostgreSQL refuses a second seal). The template must be active, registered and of the document's type; a version that fails the current validator is not sealed.</summary>
    public async Task<ConfigResult<PrintTemplateSealView>> SealAsync(string documentType, Guid documentId, Guid templateId, int? version, CancellationToken ct = default)
    {
        var p = Authorize(PrintTemplatePermissions.Print, out var why);
        if (p is null) return Refuse<PrintTemplateSealView>(ConfigStatus.Forbidden, why!);
        if (documentId == Guid.Empty || templateId == Guid.Empty || string.IsNullOrEmpty(documentType) || version is < 1) return Refuse<PrintTemplateSealView>(ConfigStatus.Invalid, "print_seal_invalid");
        var t = await port.GetAsync(p.CompanyId, templateId, ct);
        if (t is null) return Refuse<PrintTemplateSealView>(ConfigStatus.NotFound, "print_template_not_found");
        if (!t.IsActive) return Refuse<PrintTemplateSealView>(ConfigStatus.Conflict, "print_template_inactive");
        if (t.DocumentType != documentType) return Refuse<PrintTemplateSealView>(ConfigStatus.Conflict, "print_template_document_type_mismatch");
        if (dictionaries.For(documentType) is not { } d) return Refuse<PrintTemplateSealView>(ConfigStatus.Invalid, "document_type_not_registered");
        var v = await port.GetVersionAsync(p.CompanyId, templateId, version ?? t.LatestVersion, ct);
        if (v is null) return Refuse<PrintTemplateSealView>(ConfigStatus.NotFound, "print_template_version_not_found");
        if (PrintTemplateValidator.Validate(v.Body, d, _limits).Count > 0) return Refuse<PrintTemplateSealView>(ConfigStatus.Conflict, "print_template_body_invalid");
        return await port.SealDocumentAsync(p.UserId, p.CompanyId, documentType, documentId, templateId, v.Version, ct);   // always a concrete version: "latest" is resolved here, then fixed
    }

    /// <summary>Reprint of a sealed document: the stored body must still hash to the seal (tamper check) before it is rendered with the current allow-list.</summary>
    public async Task<ConfigResult<string>> RenderSealedAsync(string documentType, Guid documentId, PrintRenderData data, bool html, CancellationToken ct = default)
    {
        var p = Authorize(PrintTemplatePermissions.Print, out var why);
        if (p is null) return Refuse<string>(ConfigStatus.Forbidden, why!);
        if (documentId == Guid.Empty || string.IsNullOrEmpty(documentType)) return Refuse<string>(ConfigStatus.Invalid, "print_seal_invalid");
        if (dictionaries.For(documentType) is not { } d) return Refuse<string>(ConfigStatus.Invalid, "document_type_not_registered");
        var seal = await port.GetSealAsync(p.CompanyId, documentType, documentId, ct);
        if (seal is null) return Refuse<string>(ConfigStatus.NotFound, "print_seal_not_found");
        var v = await port.GetVersionAsync(p.CompanyId, seal.TemplateId, seal.Version, ct);
        if (v is null) return Refuse<string>(ConfigStatus.NotFound, "print_template_version_not_found");
        if (!string.Equals(PrintTemplateService.BodyHash(v.Body), seal.BodySha256, StringComparison.Ordinal) || !string.Equals(v.BodySha256, seal.BodySha256, StringComparison.Ordinal))
            return Refuse<string>(ConfigStatus.Conflict, "sealed_body_integrity_failed");
        var r = html ? PrintTemplateRenderer.RenderHtml(v.Body, d, data, _limits) : PrintTemplateRenderer.RenderText(v.Body, d, data, _limits);
        return r.IsOk ? ConfigResult<string>.Ok(r.Output!) : RenderRefusal(r.Error!);
    }
}
