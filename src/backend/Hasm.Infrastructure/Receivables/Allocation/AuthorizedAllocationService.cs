using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyConfiguration;
using Hasm.Infrastructure.CompanyDatabase;
using Npgsql;
using CD = Hasm.Infrastructure.CompanyDatabase.CompanySchema.CommercialDocument;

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
/// LW-M21 M-D: the permission wrapper that <see cref="AllocationService"/> deliberately lacks (inert: no endpoint is mapped by Local; Cloud wires it). Fail closed in this order: (1) the caller must hold the code for the operation at the branch of the TARGET document
/// (a document the caller cannot see answers not found, never forbidden, so existence does not leak), (2) the gate must be open (<c>allocation_writes_not_enabled</c>, PreconditionFailed: the endpoint answers 501), (3) the audited service runs unchanged.
/// Codes (final catalogue, D-637/D-638; no new code, no preset grant): request and approve of an allocation use <c>company.allocations.allocate</c> (independence of approver from requester is enforced by the service);
/// an un-allocation uses <c>company.allocations.unallocate.request</c> and <c>.approve</c> (privileged by action). ASSUMPTION recorded in lw-m21/PERMISSION-NOTES.md: the owner has not separated an allocation approver code.
/// </summary>
public sealed class AuthorizedAllocationService(AccessService access, AllocationService allocations, CompanyDatabaseResolver resolver, IAllocationWriteGate gate)
{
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

    /// <summary>Common guard: held anywhere (else forbidden), branch of the target visible (else not found), then the gate.</summary>
    private async Task<ConfigResult<AllocationRecordView>?> GuardAsync(Guid userId, Guid companyId, string code, Guid targetDocumentId, CancellationToken ct)
    {
        var eff = await access.GetEffectivePermissionsAsync(userId, companyId, ct);
        if (!eff.HeldPermissionCodes.Contains(code)) return Fail(ConfigStatus.Forbidden, "forbidden");
        var branch = await BranchOfDocumentAsync(companyId, targetDocumentId, ct);
        if (branch is not { } b || !eff.Has(code, ScopeTarget.Branch(b))) return Fail(ConfigStatus.NotFound, "not_found");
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
        if (await GuardAsync(userId, companyId, Allocate, input.TargetDocumentId, ct) is { } refused) return refused;
        return await allocations.RequestAsync(userId, companyId, input, ct);
    }

    public async Task<ConfigResult<AllocationRecordView>> ApproveAsync(Guid userId, Guid companyId, Guid requestId, CancellationToken ct = default)
    {
        var request = await allocations.GetAsync(companyId, requestId, ct);
        if (request is null) return await UnknownAsync(userId, companyId, Allocate, "allocation_request_not_found", ct);
        if (await GuardAsync(userId, companyId, Allocate, request.TargetDocumentId, ct) is { } refused) return refused;
        return await allocations.ApproveAsync(userId, companyId, requestId, ct);
    }

    public async Task<ConfigResult<AllocationRecordView>> RequestUnallocationAsync(Guid userId, Guid companyId, Guid allocationId, decimal? amount, string? reason, string? idempotencyKey, CancellationToken ct = default)
    {
        var approval = await allocations.GetAsync(companyId, allocationId, ct);
        if (approval is null) return await UnknownAsync(userId, companyId, UnallocateRequest, "allocation_not_found", ct);
        if (await GuardAsync(userId, companyId, UnallocateRequest, approval.TargetDocumentId, ct) is { } refused) return refused;
        return await allocations.RequestUnallocationAsync(userId, companyId, allocationId, amount, reason, idempotencyKey, ct);
    }

    public async Task<ConfigResult<AllocationRecordView>> ApproveUnallocationAsync(Guid userId, Guid companyId, Guid unallocationRequestId, CancellationToken ct = default)
    {
        var request = await allocations.GetAsync(companyId, unallocationRequestId, ct);
        if (request is null) return await UnknownAsync(userId, companyId, UnallocateApprove, "allocation_unallocation_request_not_found", ct);
        if (await GuardAsync(userId, companyId, UnallocateApprove, request.TargetDocumentId, ct) is { } refused) return refused;
        return await allocations.ApproveUnallocationAsync(userId, companyId, unallocationRequestId, ct);
    }

    /// <summary>An unknown id: a caller without the code still gets forbidden (no probing), otherwise not found.</summary>
    private async Task<ConfigResult<AllocationRecordView>> UnknownAsync(Guid userId, Guid companyId, string code, string notFoundCode, CancellationToken ct)
    {
        var eff = await access.GetEffectivePermissionsAsync(userId, companyId, ct);
        return eff.HeldPermissionCodes.Contains(code) ? Fail(ConfigStatus.NotFound, notFoundCode) : Fail(ConfigStatus.Forbidden, "forbidden");
    }
}
