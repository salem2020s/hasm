using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Npgsql;
using CD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument;
using CV = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CashVoucher;

namespace Hasm.Infrastructure.Receivables.Allocation;

/// <summary>The production gate of allocation WRITES (LW-M21 M-D, T-AR-001). It is CLOSED: nothing here opens it; Cloud decides activation after review. A test composition may pass an open gate to an isolated host.</summary>
public interface IAllocationWriteGate { bool IsOpen { get; } }

public sealed class ClosedAllocationWriteGate : IAllocationWriteGate
{
    public static readonly ClosedAllocationWriteGate Instance = new();
    public bool IsOpen => false;
}

/// <summary>Test-only open gate (never composed in production).</summary>
public sealed class FixedAllocationWriteGate(bool open) : IAllocationWriteGate { public bool IsOpen => open; }

/// <summary>
/// The INDEPENDENT FINANCIAL APPROVAL of an allocation request (D-637: <c>company.allocations.allocate</c> prepares and requests; it never approves and never bypasses the independent approval). No approved authorization mechanism for this approval exists in the catalogue
/// (the only approve code is <c>unallocate.approve</c>), so production composes <see cref="UnavailableAllocationApprovalAuthority"/>, which denies everyone: approval is FAIL CLOSED until Cloud supplies the approved mechanism.
/// </summary>
public interface IAllocationApprovalAuthority { Task<bool> MayApproveAsync(Guid userId, Guid companyId, Guid requestId, CancellationToken ct); }

public sealed class UnavailableAllocationApprovalAuthority : IAllocationApprovalAuthority
{
    public static readonly UnavailableAllocationApprovalAuthority Instance = new();
    public Task<bool> MayApproveAsync(Guid userId, Guid companyId, Guid requestId, CancellationToken ct) => Task.FromResult(false);
}

/// <summary>Test-only authority (never composed in production).</summary>
public sealed class FixedAllocationApprovalAuthority(bool allow) : IAllocationApprovalAuthority
{
    public Task<bool> MayApproveAsync(Guid userId, Guid companyId, Guid requestId, CancellationToken ct) => Task.FromResult(allow);
}

/// <summary>
/// LW-M21 M-D: the permission wrapper that <see cref="AllocationService"/> deliberately lacks (inert: no endpoint is mapped by Local; Cloud wires it). Fail closed in this order: (1) the caller must hold the code for the operation at the branch of the TARGET document
/// (a document the caller cannot see answers not found, never forbidden, so existence does not leak), (2) the gate must be open (<c>allocation_writes_not_enabled</c>, PreconditionFailed: the endpoint answers 501), (3) the audited service runs unchanged.
/// Codes (final catalogue, D-637/D-638; no new code, no preset grant): REQUESTING an allocation uses <c>company.allocations.allocate</c> (prepares and requests only, never approves). APPROVING an allocation is the independent financial approval and is decided by
/// <see cref="IAllocationApprovalAuthority"/> (production: denies, fail closed); an un-allocation uses <c>company.allocations.unallocate.request</c> and <c>.approve</c> (privileged by action).
/// </summary>
public sealed class AuthorizedAllocationService(AccessService access, AllocationService allocations, CompanyDatabaseResolver resolver, IAllocationWriteGate gate, IAllocationApprovalAuthority authority)
{
    public const string ApprovalNotAuthorizedCode = "allocation_approval_not_authorized";
    public const string Allocate = "company.allocations.allocate";
    public const string UnallocateRequest = "company.allocations.unallocate.request";
    public const string UnallocateApprove = "company.allocations.unallocate.approve";
    public const string GateClosedCode = "allocation_writes_not_enabled";

    private static ConfigResult<AllocationRecordView> Fail(ConfigStatus status, string code) => ConfigResult<AllocationRecordView>.Fail(status, code);

    private async Task<Guid?> BranchOfDocumentAsync(Guid companyId, Guid documentId, CancellationToken ct)
    {
        await using var conn = await resolver.OpenAsync(companyId, ct);
        await using var q = new NpgsqlCommand($"SELECT {CD.BranchId} FROM {CD.Table} WHERE {CD.Id} = @id", conn);
        q.Parameters.AddWithValue("id", documentId);
        return await q.ExecuteScalarAsync(ct) is Guid g ? g : null;
    }

    private async Task<Guid?> BranchOfSourceAsync(Guid companyId, AllocationSourceKind kind, Guid sourceId, CancellationToken ct)
    {
        if (kind == AllocationSourceKind.Document) return await BranchOfDocumentAsync(companyId, sourceId, ct);
        await using var conn = await resolver.OpenAsync(companyId, ct);
        await using var q = new NpgsqlCommand($"SELECT {CV.BranchId} FROM {CV.Table} WHERE {CV.Id} = @id", conn);
        q.Parameters.AddWithValue("id", sourceId);
        return await q.ExecuteScalarAsync(ct) is Guid g ? g : null;
    }

    /// <summary>
    /// Opus intake M-1: the SOURCE (cash voucher or credit document) must be covered by the same code at ITS branch, exactly like the target. A source the caller may not see is answered with the SAME
    /// field error the audited service gives for an id that does not exist (<c>sourceId</c>, <c>allocation_source_not_found</c> for a voucher, <c>allocation_document_not_found</c> for a document), so the answer never reveals whether a hidden source exists.
    /// </summary>
    internal static bool SourceVisible(EffectivePermissions eff, string code, Guid? sourceBranch) => sourceBranch is { } b && eff.Has(code, ScopeTarget.Branch(b));

    internal static ConfigResult<AllocationRecordView> SourceNotFound(AllocationSourceKind kind) =>
        ConfigResult<AllocationRecordView>.Invalid([new FieldError("sourceId", kind == AllocationSourceKind.CashVoucher ? "allocation_source_not_found" : "allocation_document_not_found")]);

    /// <summary>Common guard: held anywhere (else forbidden), branch of the target visible (else not found), branch of the source visible when one is named (else the unknown-source answer), then the gate.</summary>
    private async Task<ConfigResult<AllocationRecordView>?> GuardAsync(Guid userId, Guid companyId, string code, Guid targetDocumentId, CancellationToken ct, (AllocationSourceKind Kind, Guid Id)? source = null)
    {
        var eff = await access.GetEffectivePermissionsAsync(userId, companyId, ct);
        if (!eff.HeldPermissionCodes.Contains(code)) return Fail(ConfigStatus.Forbidden, "forbidden");
        var branch = await BranchOfDocumentAsync(companyId, targetDocumentId, ct);
        if (branch is not { } b || !eff.Has(code, ScopeTarget.Branch(b))) return Fail(ConfigStatus.NotFound, "not_found");
        if (source is { } s && !SourceVisible(eff, code, await BranchOfSourceAsync(companyId, s.Kind, s.Id, ct))) return SourceNotFound(s.Kind);
        if (!gate.IsOpen) return Fail(ConfigStatus.PreconditionFailed, GateClosedCode);
        return null;
    }

    public async Task<ConfigResult<AllocationRecordView>> RequestAsync(Guid userId, Guid companyId, AllocationInput? input, CancellationToken ct = default)
    {
        if (input is null) return ConfigResult<AllocationRecordView>.Invalid([new FieldError("body", "required")]);
        if (input.TargetDocumentId == Guid.Empty)
        {
            var eff = await access.GetEffectivePermissionsAsync(userId, companyId, ct);
            return eff.HeldPermissionCodes.Contains(Allocate) ? ConfigResult<AllocationRecordView>.Invalid([new FieldError("targetDocumentId", "required")]) : Fail(ConfigStatus.Forbidden, "forbidden");
        }
        if (await GuardAsync(userId, companyId, Allocate, input.TargetDocumentId, ct, (input.SourceKind, input.SourceId)) is { } refused) return refused;
        return await allocations.RequestAsync(userId, companyId, input, ct);
    }

    /// <summary>
    /// Independent financial approval (D-637). The ordinary <c>allocate</c> code NEVER authorizes it: only the injected <see cref="IAllocationApprovalAuthority"/> can, and production composes the denying one. Order: authority (403 <c>allocation_approval_not_authorized</c>,
    /// also for an unknown id, so nothing is probed), request exists (404), gate (501), then the audited service, whose own rule refuses the requester as approver (<c>allocation_approver_not_independent</c>).
    /// </summary>
    public async Task<ConfigResult<AllocationRecordView>> ApproveAsync(Guid userId, Guid companyId, Guid requestId, CancellationToken ct = default)
    {
        if (!await authority.MayApproveAsync(userId, companyId, requestId, ct)) return Fail(ConfigStatus.Forbidden, ApprovalNotAuthorizedCode);
        var request = await allocations.GetAsync(companyId, requestId, ct);
        if (request is null) return Fail(ConfigStatus.NotFound, "allocation_request_not_found");
        if (!gate.IsOpen) return Fail(ConfigStatus.PreconditionFailed, GateClosedCode);
        return await allocations.ApproveAsync(userId, companyId, requestId, ct);
    }

    public async Task<ConfigResult<AllocationRecordView>> RequestUnallocationAsync(Guid userId, Guid companyId, Guid allocationId, decimal? amount, string? reason, string? idempotencyKey, CancellationToken ct = default)
    {
        var approval = await allocations.GetAsync(companyId, allocationId, ct);
        if (approval is null) return await UnknownAsync(userId, companyId, UnallocateRequest, "allocation_not_found", ct);
        if (await GuardAsync(userId, companyId, UnallocateRequest, approval.TargetDocumentId, ct, SourceOf(approval)) is { } refused) return refused;
        return await allocations.RequestUnallocationAsync(userId, companyId, allocationId, amount, reason, idempotencyKey, ct);
    }

    public async Task<ConfigResult<AllocationRecordView>> ApproveUnallocationAsync(Guid userId, Guid companyId, Guid unallocationRequestId, CancellationToken ct = default)
    {
        var request = await allocations.GetAsync(companyId, unallocationRequestId, ct);
        if (request is null) return await UnknownAsync(userId, companyId, UnallocateApprove, "allocation_unallocation_request_not_found", ct);
        if (await GuardAsync(userId, companyId, UnallocateApprove, request.TargetDocumentId, ct, SourceOf(request)) is { } refused) return refused;
        return await allocations.ApproveUnallocationAsync(userId, companyId, unallocationRequestId, ct);
    }

    private static (AllocationSourceKind, Guid)? SourceOf(AllocationRecordView v) => (v.VoucherId ?? v.SourceDocumentId) is { } id ? (v.SourceKind, id) : null;

    /// <summary>An unknown id: a caller without the code still gets forbidden (no probing), otherwise not found.</summary>
    private async Task<ConfigResult<AllocationRecordView>> UnknownAsync(Guid userId, Guid companyId, string code, string notFoundCode, CancellationToken ct)
    {
        var eff = await access.GetEffectivePermissionsAsync(userId, companyId, ct);
        return eff.HeldPermissionCodes.Contains(code) ? Fail(ConfigStatus.NotFound, notFoundCode) : Fail(ConfigStatus.Forbidden, "forbidden");
    }
}
