using System.Globalization;
using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Npgsql;
using AP = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CashVoucherApproval;
using CD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument;
using CV = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CashVoucher;

namespace Hasm.Infrastructure.Receivables.Read;

/// <summary>The caller's suggestion request. <see cref="SourceOpenAmount"/> is an UNVERIFIED caller input: nothing in the product computes the open amount of a voucher or credit document.</summary>
public sealed record AllocationSuggestionRequest(AllocationSourceKind SourceKind, Guid SourceId, Guid? PartyId, string? Currency, decimal SourceOpenAmount);

/// <summary>The read-only answer. <see cref="AllocatableTypes"/> is <c>none</c> while the composition registers no allocatable document type (production today): the suggestion is then empty by construction.</summary>
public sealed record AllocationSuggestionResult(string AllocatableTypes, AllocationDirection? Direction, Guid? PartyId, string? Currency, decimal SourceOpenAmount, bool SourceOpenAmountVerified, bool PartialScope,
    bool OpenItemsTruncated, IReadOnlyList<AllocationSuggestionLine> Lines, decimal Unallocated, IReadOnlyList<(Guid DocumentId, string Reason)> Skipped, IReadOnlyList<Guid> Undated);

public sealed record AllocationRecordRead(AllocationRecordView Record, AllocationState? State);

public sealed record DocumentAllocationsRead(Guid DocumentId, bool PartialScope, IReadOnlyList<AllocationRecordView> Records);

/// <summary>
/// READ-ONLY authorized surface over the merged 3.17 allocation code (no request, approve or un-allocate: those need permission codes that do not exist). Needs <c>company.receivables.view</c> (existing code, in no preset), BRANCH scoped:
/// a record or document of a branch the caller does not hold answers not found, a suggestion contains only open items of the caller's branches, and the weak point is stated (<c>partialScope</c>) instead of hidden. The pure suggester is called unchanged;
/// party, currency and direction come from the sealed source, never from the caller (a caller value that disagrees is refused). Nothing is written.
/// </summary>
public sealed class AllocationReadManagementService(AccessService access, ReceivablesReadService receivables, AllocationService allocations, CompanyDatabaseResolver resolver, IAllocatableDocumentTypes types)
{
    public const int OpenItemCap = 2000;
    private const int Page = ReceivablesReadService.MaxLimit;

    public Task<bool> CanViewAsync(Guid userId, Guid companyId, CancellationToken ct = default) => receivables.CanViewAsync(userId, companyId, ct);

    private static ConfigResult<T> NotFound<T>(string code = "not_found") => ConfigResult<T>.Fail(ConfigStatus.NotFound, code);

    private async Task<EffectivePermissions?> ViewAsync(Guid userId, Guid companyId, CancellationToken ct)
    {
        var eff = await access.GetEffectivePermissionsAsync(userId, companyId, ct);
        return eff.HeldPermissionCodes.Contains(PermissionCatalog.Codes.ReceivablesView) ? eff : null;
    }

    private static bool Sees(EffectivePermissions eff, Guid branch) => eff.Has(PermissionCatalog.Codes.ReceivablesView, ScopeTarget.Branch(branch));

    private sealed record Source(AllocationDirection Direction, Guid? PartyId, string Currency, Guid BranchId);

    private async Task<Source?> SourceAsync(Guid companyId, AllocationSourceKind kind, Guid id, CancellationToken ct)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        if (kind == AllocationSourceKind.CashVoucher)
        {
            await using var q = new NpgsqlCommand($"SELECT v.{CV.Kind}, v.{CV.PartyId}, v.{CV.Currency}, v.{CV.BranchId} FROM {CV.Table} v WHERE v.{CV.Id} = @id AND EXISTS (SELECT 1 FROM {AP.Table} a WHERE a.{AP.VoucherId} = v.{CV.Id})", conn);
            q.Parameters.AddWithValue("id", id);
            await using var r = await q.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct)) return null;
            var direction = r.GetInt16(0) == 1 ? AllocationDirection.Receivable : AllocationDirection.Payable;
            return new Source(direction, r.IsDBNull(1) ? null : r.GetGuid(1), r.GetString(2).Trim(), r.GetGuid(3));
        }
        await using var d = new NpgsqlCommand($"SELECT {CD.DocType}, {CD.PartyId}, {CD.Currency}, {CD.BranchId} FROM {CD.Table} WHERE {CD.Id} = @id AND {CD.Status} = 3", conn);
        d.Parameters.AddWithValue("id", id);
        await using var dr = await d.ExecuteReaderAsync(ct);
        if (!await dr.ReadAsync(ct)) return null;
        if (types.ClassificationOf(dr.GetString(0)) is not { MaySource: true } cls) return null;
        return new Source(cls.Direction, dr.IsDBNull(1) ? null : dr.GetGuid(1), dr.GetString(2).Trim(), dr.GetGuid(3));
    }

    /// <summary>The branch of each existing commercial document among <paramref name="ids"/>.</summary>
    private async Task<Dictionary<Guid, Guid>> BranchesAsync(Guid companyId, IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        var map = new Dictionary<Guid, Guid>();
        if (ids.Count == 0) return map;
        await using var conn = await resolver.OpenAsync(companyId, ct);
        await using var q = new NpgsqlCommand($"SELECT {CD.Id}, {CD.BranchId} FROM {CD.Table} WHERE {CD.Id} = ANY(@ids)", conn);
        q.Parameters.AddWithValue("ids", ids.ToArray());
        await using var r = await q.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) map[r.GetGuid(0)] = r.GetGuid(1);
        return map;
    }

    public async Task<ConfigResult<AllocationSuggestionResult>> SuggestAsync(Guid userId, Guid companyId, AllocationSuggestionRequest request, CancellationToken ct = default)
    {
        if (await ViewAsync(userId, companyId, ct) is not { } eff) return ConfigResult<AllocationSuggestionResult>.Fail(ConfigStatus.Forbidden, "forbidden");
        var errors = new List<FieldError>();
        if (!Enum.IsDefined(request.SourceKind)) errors.Add(new("sourceKind", "invalid"));
        if (request.SourceId == Guid.Empty) errors.Add(new("sourceId", "required"));
        if (request.SourceOpenAmount <= 0m || request.SourceOpenAmount > AllocationService.MaxAmount || request.SourceOpenAmount.Scale > 6) errors.Add(new("sourceOpenAmount", "invalid"));
        if (request.Currency is { } c && (c.Length != 3 || !c.All(char.IsAsciiLetter))) errors.Add(new("currency", "invalid"));
        if (errors.Count > 0) return ConfigResult<AllocationSuggestionResult>.Invalid(errors);
        var partial = !eff.HasCompanyWide(PermissionCatalog.Codes.ReceivablesView);
        if (types is NoAllocatableDocumentTypes)
            return ConfigResult<AllocationSuggestionResult>.Ok(new AllocationSuggestionResult("none", null, null, null, request.SourceOpenAmount, false, partial, false, [], request.SourceOpenAmount, [], []));
        var source = await SourceAsync(companyId, request.SourceKind, request.SourceId, ct);
        if (source is null || !Sees(eff, source.BranchId)) return NotFound<AllocationSuggestionResult>("allocation_source_not_found");
        if (source.PartyId is not { } party) return ConfigResult<AllocationSuggestionResult>.Fail(ConfigStatus.Conflict, "allocation_voucher_party_missing");
        if (request.PartyId is { } given && given != party) return ConfigResult<AllocationSuggestionResult>.Invalid([new FieldError("partyId", "allocation_party_mismatch")]);
        if (request.Currency is { } cur && !string.Equals(cur, source.Currency, StringComparison.OrdinalIgnoreCase)) return ConfigResult<AllocationSuggestionResult>.Invalid([new FieldError("currency", "allocation_currency_mismatch")]);
        var kind = source.Direction == AllocationDirection.Receivable ? ReceivablesReadService.Receivable : ReceivablesReadService.Payable;
        var items = new List<OpenItem>();
        var truncated = false;
        for (var offset = 0; ; offset += Page)
        {
            var page = await receivables.OpenItemsAsync(userId, companyId, kind, party, null, offset, Page, ct);
            if (!page.IsOk) return new ConfigResult<AllocationSuggestionResult>(page.Status, page.Code, default, page.Fields, page.CurrentRevision);
            items.AddRange(page.Value!.Items);
            if (offset + Page >= page.Value.Total) break;
            if (items.Count >= OpenItemCap) { truncated = true; break; }
        }
        var s = AllocationSuggester.Suggest(request.SourceOpenAmount, party, source.Currency, items);
        return ConfigResult<AllocationSuggestionResult>.Ok(new AllocationSuggestionResult("registered", source.Direction, party, source.Currency, request.SourceOpenAmount, false, partial, truncated, s.Lines, s.Unallocated, s.Skipped, s.Undated));
    }

    public async Task<ConfigResult<AllocationRecordRead>> GetAsync(Guid userId, Guid companyId, Guid allocationId, CancellationToken ct = default)
    {
        if (await ViewAsync(userId, companyId, ct) is not { } eff) return ConfigResult<AllocationRecordRead>.Fail(ConfigStatus.Forbidden, "forbidden");
        var record = await allocations.GetAsync(companyId, allocationId, ct);
        if (record is null) return NotFound<AllocationRecordRead>();
        var branches = await BranchesAsync(companyId, [record.TargetDocumentId], ct);
        if (!branches.TryGetValue(record.TargetDocumentId, out var branch) || !Sees(eff, branch)) return NotFound<AllocationRecordRead>();
        return ConfigResult<AllocationRecordRead>.Ok(new AllocationRecordRead(record, await allocations.StateAsync(companyId, allocationId, ct)));
    }

    public async Task<ConfigResult<DocumentAllocationsRead>> ForDocumentAsync(Guid userId, Guid companyId, Guid documentId, CancellationToken ct = default)
    {
        if (await ViewAsync(userId, companyId, ct) is not { } eff) return ConfigResult<DocumentAllocationsRead>.Fail(ConfigStatus.Forbidden, "forbidden");
        var own = await BranchesAsync(companyId, [documentId], ct);
        if (!own.TryGetValue(documentId, out var branch) || !Sees(eff, branch)) return NotFound<DocumentAllocationsRead>();
        var all = await allocations.ActiveForDocumentAsync(companyId, documentId, ct);
        var branches = await BranchesAsync(companyId, [.. all.Select(a => a.TargetDocumentId).Distinct()], ct);
        var visible = all.Where(a => branches.TryGetValue(a.TargetDocumentId, out var b) && Sees(eff, b)).ToList();
        return ConfigResult<DocumentAllocationsRead>.Ok(new DocumentAllocationsRead(documentId, visible.Count != all.Count, visible));
    }

    public static string Dec(decimal d) => d.ToString("0.######", CultureInfo.InvariantCulture);
}
