using Hasm.Infrastructure.Identity;

namespace Hasm.Infrastructure.Access;

/// <summary>
/// Preview 18 (D-677 L-1): the arguments of the generic offline preset commands.
/// <code>
/// grant-preset            &lt;login&gt; &lt;company-id&gt; --preset &lt;key&gt; [--branch &lt;id&gt; | --warehouse &lt;id&gt;] [--approval &lt;request-id&gt;]
/// revoke-preset           &lt;login&gt; &lt;company-id&gt; --preset &lt;key&gt; [--branch &lt;id&gt; | --warehouse &lt;id&gt;] [--approval &lt;request-id&gt;]
/// approval-request-preset &lt;login&gt; &lt;company-id&gt; --preset &lt;key&gt; [--branch &lt;id&gt; | --warehouse &lt;id&gt;] --operator &lt;administrator-login&gt;
/// </code>
/// The preset must be assignable (<see cref="OfflinePresetGrants"/>) and the scope option must match its one scope kind: no option for a Company preset,
/// exactly <c>--branch</c> for a Branch preset, exactly <c>--warehouse</c> for a Warehouse preset. Anything else is a usage error (nothing is touched).
/// </summary>
public sealed record PresetGrantSpec(string Login, Guid CompanyId, string PresetKey, Guid RoleId, ScopeKind Scope, Guid? ScopeId, Guid? ApprovalId, string? OperatorLogin)
{
    public const string Grant = "grant-preset", Revoke = "revoke-preset", Request = "approval-request-preset";

    public static PresetGrantSpec? TryParse(string[] args)
    {
        if (args.Length < 5 || args[0] is not (Grant or Revoke or Request)) return null;
        if (!LoginName.TryNormalize(args[1], out _) || !Guid.TryParse(args[2], out var company) || company == Guid.Empty || args[3] != "--preset") return null;
        if (!OfflinePresetGrants.TryResolve(args[4], out var roleId, out var presetScope)) return null;
        ScopeKind? scope = null; Guid? scopeId = null, approval = null; string? op = null;
        for (var i = 5; i < args.Length; i += 2)
        {
            if (i + 1 >= args.Length || string.IsNullOrWhiteSpace(args[i + 1])) return null;
            switch (args[i])
            {
                case "--branch" or "--warehouse" when scope is null && Guid.TryParse(args[i + 1], out var sid) && sid != Guid.Empty:
                    scope = args[i] == "--branch" ? ScopeKind.Branch : ScopeKind.Warehouse; scopeId = sid; break;
                case "--approval" when args[0] != Request && approval is null && Guid.TryParse(args[i + 1], out var a) && a != Guid.Empty:
                    approval = a; break;
                case "--operator" when args[0] == Request && op is null:
                    op = args[i + 1]; break;
                default: return null;
            }
        }
        if ((scope ?? ScopeKind.Company) != presetScope) return null;   // the preset's own scope kind only
        if ((args[0] == Request) != (op is not null)) return null;
        return new PresetGrantSpec(args[1], company, args[4], roleId, presetScope, scopeId, approval, op);
    }
}
