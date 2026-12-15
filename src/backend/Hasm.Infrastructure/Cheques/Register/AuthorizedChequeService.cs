using Hasm.Infrastructure.Access;
using Hasm.Infrastructure.CompanyConfiguration;

namespace Hasm.Infrastructure.Cheques.Register;

/// <summary>The production gate of cheque register WRITES (LW-M23 M-C, T-CASH-005). CLOSED by default; nothing here opens it (activation is Cloud's reviewed decision).</summary>
public interface IChequeWriteGate { bool IsOpen { get; } }

public sealed class ClosedChequeWriteGate : IChequeWriteGate
{
    public static readonly ClosedChequeWriteGate Instance = new();
    public bool IsOpen => false;
}

/// <summary>Test-only gate value (never composed in production).</summary>
public sealed class FixedChequeWriteGate(bool open) : IChequeWriteGate { public bool IsOpen => open; }

/// <summary>
/// LW-M23 M-C: the permission wrapper that <see cref="ChequeRegisterService"/> deliberately lacks (Q-CHQ-4). Inert: no endpoint is mapped here; Cloud wires it. Fail closed in this order: (1) the caller must hold the code at the BRANCH of the cheque
/// (register: the input branch; transition: the cheque's branch; an unseen cheque answers not found, never forbidden, so existence does not leak), (2) the write gate must be open (<c>cheque_writes_not_enabled</c>, PreconditionFailed: the route answers 501),
/// (3) the register service runs unchanged. Codes of the final catalogue (no new code, no preset grant): <c>company.cheques.register</c> is ordinary, <c>company.cheques.transition</c> is privileged. No state, identity or uniqueness rule is changed
/// (Q-CASH-004/005/006 need Cloud's forward-fix migrations); endorsement stays refused by the service. No posting happens.
/// </summary>
public sealed class AuthorizedChequeService(AccessService access, ChequeRegisterService register, IChequeWriteGate gate)
{
    public const string RegisterCode = "company.cheques.register";
    public const string TransitionCode = "company.cheques.transition";
    public const string GateClosedCode = "cheque_writes_not_enabled";

    public async Task<ConfigResult<ChequeView>> RegisterAsync(Guid userId, Guid companyId, ChequeInput? input, CancellationToken ct = default)
    {
        if (input is null) return ConfigResult<ChequeView>.Invalid([new FieldError("input", "required")]);
        var eff = await access.GetEffectivePermissionsAsync(userId, companyId, ct);
        if (!eff.HeldPermissionCodes.Contains(RegisterCode)) return ConfigResult<ChequeView>.Fail(ConfigStatus.Forbidden, "forbidden");
        if (input.BranchId is not { } branch || branch == Guid.Empty) return ConfigResult<ChequeView>.Invalid([new FieldError("branchId", "required")]);
        if (!eff.Has(RegisterCode, ScopeTarget.Branch(branch))) return ConfigResult<ChequeView>.Fail(ConfigStatus.NotFound, "branch_not_found");
        if (!gate.IsOpen) return ConfigResult<ChequeView>.Fail(ConfigStatus.PreconditionFailed, GateClosedCode);
        return await register.RegisterAsync(userId, companyId, input, ct);
    }

    public async Task<ConfigResult<ChequeTransitionResult>> TransitionAsync(Guid userId, Guid companyId, Guid chequeId, long? expectedRevision, ChequeTransitionInput? input, CancellationToken ct = default)
    {
        var eff = await access.GetEffectivePermissionsAsync(userId, companyId, ct);
        if (!eff.HeldPermissionCodes.Contains(TransitionCode)) return ConfigResult<ChequeTransitionResult>.Fail(ConfigStatus.Forbidden, "forbidden");
        var cheque = chequeId == Guid.Empty ? null : await register.GetAsync(companyId, chequeId, ct);
        if (cheque is null || !eff.Has(TransitionCode, ScopeTarget.Branch(cheque.BranchId))) return ConfigResult<ChequeTransitionResult>.Fail(ConfigStatus.NotFound, "cheque_not_found");
        if (!gate.IsOpen) return ConfigResult<ChequeTransitionResult>.Fail(ConfigStatus.PreconditionFailed, GateClosedCode);
        return await register.TransitionAsync(userId, companyId, chequeId, expectedRevision, input, ct);
    }
}
