using System.Text;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.PrintTemplates.Layout;

namespace Hasm.Infrastructure.PrintTemplates.Documents;

/// <summary>
/// Phase 3.26 P3: prints a document as PDF. First print: picks the ONE active template of the document type and paper size, seals its latest version to the document (once; PostgreSQL refuses a second seal) and renders. Reprint: ALWAYS the sealed version,
/// after <see cref="PrintTemplateLifecycle.RenderSealedAsync"/> re-verified the stored body against the seal hash and the current allow-list (a missing, tampered or no-longer-valid version fails closed with a named code); a template retired after
/// sealing still reproduces its documents. Concurrent first prints seal exactly one version and both use it. Printed figures are exactly those of the source services. Only final documents are printed (assumption N-326-9). The actor and company come from the authenticated principal only.
/// Constructed by <c>AddHasmPrintApi</c> only (wired by the host; nobody holds the permissions until a role is granted).
/// </summary>
public sealed class DocumentPrintService(IPrintTemplatePort port, IPrintTemplateCatalog catalog, IPrintDocumentSource source, PrintTemplateLifecycle lifecycle, IPrintTemplatePrincipalSource principals, IPrintDataDictionaryProvider dictionaries, PrintTemplateLimits? limits = null)
{
    private readonly PrintTemplateLimits _limits = limits ?? new PrintTemplateLimits();

    private static ConfigResult<PrintedDocument> Fail(ConfigStatus s, string code) => ConfigResult<PrintedDocument>.Fail(s, code);

    public async Task<ConfigResult<PrintedDocument>> PrintAsync(string documentType, Guid documentId, PaperSize? paper, string language, int thermalWidthMm = 80, CancellationToken ct = default)
    {
        var p = principals.Current;
        if (p is null || p.UserId == Guid.Empty || p.CompanyId == Guid.Empty || p.Permissions is null) return Fail(ConfigStatus.Forbidden, "principal_required");
        if (!p.Permissions.Contains(PrintTemplatePermissions.Print)) return Fail(ConfigStatus.Forbidden, "permission_denied");
        if (string.IsNullOrEmpty(documentType) || documentId == Guid.Empty || (paper is { } ps && !Enum.IsDefined(ps)) || thermalWidthMm is not (58 or 80)) return Fail(ConfigStatus.Invalid, "print_request_invalid");
        if (language is not ("ar" or "en")) return Fail(ConfigStatus.Invalid, "print_language_invalid");
        if (dictionaries.For(documentType) is not { } dict) return Fail(ConfigStatus.Invalid, "document_type_not_registered");
        var arabic = language == "ar";

        var doc = await source.LoadAsync(p.CompanyId, p.UserId, documentType, documentId, arabic, ct);
        if (doc is null) return Fail(ConfigStatus.NotFound, "print_document_not_found");

        var firstPrint = false;
        var seal = await port.GetSealAsync(p.CompanyId, documentType, documentId, ct);
        if (seal is null)
        {
            if (!doc.IsFinal) return Fail(ConfigStatus.Conflict, "print_document_not_final");
            var wanted = paper ?? PaperSize.A4;
            var candidates = (await catalog.ListAsync(p.CompanyId, documentType, ct)).Where(t => t.IsActive && t.Paper == wanted && t.DocumentType == documentType).ToList();
            if (candidates.Count == 0) return Fail(ConfigStatus.NotFound, "print_template_not_found");
            if (candidates.Count > 1) return Fail(ConfigStatus.Conflict, "print_template_ambiguous");
            // review M-1 of LW-M12: lay the candidate version out BEFORE sealing; a layout failure must never leave a permanent seal on a document that then cannot be printed
            var candidate = await port.GetVersionAsync(p.CompanyId, candidates[0].Id, candidates[0].LatestVersion, ct);
            if (candidate is null) return Fail(ConfigStatus.NotFound, "print_template_version_not_found");
            var dry = PrintPdfRenderer.Render(candidate.Body, dict, doc.Render, new PrintLayoutOptions(candidates[0].Paper, arabic, thermalWidthMm, MaxPages: 200), _limits);
            if (!dry.IsOk) return Fail(ConfigStatus.Invalid, "print_layout_failed:" + dry.Error);
            var sealed1 = await lifecycle.SealAsync(documentType, documentId, candidates[0].Id, candidate.Version, ct);   // the version that was laid out, never "latest" re-read at seal time (review L-1)
            if (sealed1.IsOk) { seal = sealed1.Value; firstPrint = true; }
            else if (sealed1.Code == "document_already_sealed") seal = await port.GetSealAsync(p.CompanyId, documentType, documentId, ct);   // a concurrent first print won: use ITS version
            else return Fail(sealed1.Status, sealed1.Code ?? "print_seal_failed");
            if (seal is null) return Fail(ConfigStatus.Conflict, "print_seal_not_found");
        }

        // integrity gate: stored body hash equals the seal hash, the body still validates; any failure is a named refusal
        var gate = await lifecycle.RenderSealedAsync(documentType, documentId, doc.Render, false, ct);
        if (!gate.IsOk) return Fail(gate.Status, gate.Code ?? "print_render_failed");
        var version = await port.GetVersionAsync(p.CompanyId, seal.TemplateId, seal.Version, ct);
        var template = await port.GetAsync(p.CompanyId, seal.TemplateId, ct);
        if (version is null || template is null) return Fail(ConfigStatus.NotFound, "print_template_version_not_found");
        var rendered = PrintPdfRenderer.Render(version.Body, dict, doc.Render, new PrintLayoutOptions(template.Paper, arabic, thermalWidthMm, MaxPages: 200), _limits);
        if (!rendered.IsOk) return Fail(ConfigStatus.Invalid, "print_layout_failed:" + rendered.Error);
        // review M-2 of LW-M12: one audit event per delivered PDF; a failed audit refuses delivery (fail closed)
        try { await port.AuditPrintAsync(p.UserId, p.CompanyId, documentType, documentId, seal.TemplateId, seal.Version, firstPrint, ct); }
        catch (Exception ex) when (ex is not OperationCanceledException) { return Fail(ConfigStatus.Conflict, "print_audit_failed"); }
        return ConfigResult<PrintedDocument>.Ok(new PrintedDocument(rendered.Pdf!, FileName(documentType, doc.Number, documentId), seal.TemplateId, seal.Version, firstPrint, doc.Status));
    }

    private static string FileName(string type, string? number, Guid id)
    {
        var sb = new StringBuilder(type).Append('-');
        var n = string.IsNullOrEmpty(number) ? id.ToString("N") : number;
        foreach (var c in n.Take(60)) sb.Append(char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-' ? c : '_');
        return sb.Append(".pdf").ToString();
    }
}
