using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.Reporting;

namespace Hasm.Infrastructure.Receivables.Reports;

/// <summary>
/// LW-M17 M-B: authorized entry point that builds the open-items export document. Inert (not registered in DI, no route). Same boundary as <see cref="ReceivablesReadService"/>: <c>company.receivables.view</c>, BRANCH scoped, the scope is applied in the
/// reader's SQL before any row is read (a hidden branch is never listed or totalled), no separate export code exists (the shared export gate applies where the export service is used). A row that breaks an open-item rule fails the read closed
/// with <c>invariant_violation</c>. The complete filtered list is exported (no paging).
/// </summary>
public sealed class OpenItemsExportService(AccessService access, OpenItemReader reader, IReceivableDocumentTypes types, TimeProvider clock)
{
    /// <summary>
    /// LW-M17 M-1 (intake review): the reader returns the CURRENT open amounts; no historical (as-of) computation exists. The <paramref name="asOf"/> parameter is therefore accepted only when it equals today (UTC); any other date
    /// is refused with <c>invalid_request</c> on field <c>asOf</c> (a past date would mislabel current balances, a future date is meaningless). The header says "current at".
    /// </summary>
    public async Task<ConfigResult<ReportDocument>> BuildAsync(Guid userId, Guid companyId, string? kind, DateOnly asOf, Guid? partyId, Guid? branchId, CancellationToken ct = default)
    {
        var eff = await access.GetEffectivePermissionsAsync(userId, companyId, ct);
        if (!eff.HeldPermissionCodes.Contains(PermissionCatalog.Codes.ReceivablesView)) return ConfigResult<ReportDocument>.Fail(ConfigStatus.Forbidden, "forbidden");
        if (!AsOfSupported(asOf, DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime))) return ConfigResult<ReportDocument>.Invalid([new FieldError("asOf", "as_of_not_supported")]);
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

    /// <summary>True only for today: the single date for which the current open amounts are truthful.</summary>
    public static bool AsOfSupported(DateOnly asOf, DateOnly today) => asOf == today;

    private static IReadOnlyCollection<Guid>? VisibleBranches(EffectivePermissions eff) =>
        eff.HasCompanyWide(PermissionCatalog.Codes.ReceivablesView) ? null
            : [.. eff.Grants.Where(g => g.Scope == ScopeKind.Branch && g.ScopeId is not null && g.Permissions.Contains(PermissionCatalog.Codes.ReceivablesView)).Select(g => g.ScopeId!.Value)
                .Distinct().Where(b => eff.Has(PermissionCatalog.Codes.ReceivablesView, ScopeTarget.Branch(b)))];
}
