using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Reporting;

namespace Hasm.Infrastructure.Receivables.Reports;

/// <summary>
/// LW-M17 M-B: authorized entry point that builds the open-items export document. Inert (not registered in DI, no route). Same boundary as <see cref="ReceivablesReadService"/>: <c>company.receivables.view</c>, BRANCH scoped, the scope is applied in the
/// reader's SQL before any row is read (a hidden branch is never listed or totalled), no separate export code exists (the shared export gate applies where the export service is used). A row that breaks an open-item rule fails the read closed
/// with <c>invariant_violation</c>. The complete filtered list is exported (no paging).
/// </summary>
public sealed class OpenItemsExportService(AccessService access, OpenItemReader reader, IReceivableDocumentTypes types)
{
    public async Task<ConfigResult<ReportDocument>> BuildAsync(Guid userId, Guid companyId, string? kind, DateOnly asOf, Guid? partyId, Guid? branchId, CancellationToken ct = default)
    {
        var eff = await access.GetEffectivePermissionsAsync(userId, companyId, ct);
        if (!eff.HeldPermissionCodes.Contains(PermissionCatalog.Codes.ReceivablesView)) return ConfigResult<ReportDocument>.Fail(ConfigStatus.Forbidden, "forbidden");
        var docTypes = kind switch { ReceivablesReadService.Receivable => types.Receivable, ReceivablesReadService.Payable => types.Payable, _ => null };
        if (docTypes is null) return ConfigResult<ReportDocument>.Invalid([new FieldError("kind", "invalid")]);
        try
        {
            var items = await reader.ListAsync(companyId, docTypes, partyId, branchId, VisibleBranches(eff), ct);
            return ConfigResult<ReportDocument>.Ok(OpenItemsReportDocuments.Build(kind!, asOf, items, partyId, branchId));
        }
        catch (OpenItemException) { return ConfigResult<ReportDocument>.Fail(ConfigStatus.Conflict, "invariant_violation"); }
        catch (InvalidOperationException) { return ConfigResult<ReportDocument>.Fail(ConfigStatus.Conflict, "invariant_violation"); }
    }

    private static IReadOnlyCollection<Guid>? VisibleBranches(EffectivePermissions eff) =>
        eff.HasCompanyWide(PermissionCatalog.Codes.ReceivablesView) ? null
            : [.. eff.Grants.Where(g => g.Scope == ScopeKind.Branch && g.ScopeId is not null && g.Permissions.Contains(PermissionCatalog.Codes.ReceivablesView)).Select(g => g.ScopeId!.Value)
                .Distinct().Where(b => eff.Has(PermissionCatalog.Codes.ReceivablesView, ScopeTarget.Branch(b)))];
}
