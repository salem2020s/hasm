using Hasm.Infrastructure.Ledger.Fx;

namespace Hasm.Infrastructure.Ledger.FxRates;

/// <summary>The actions whose permission codes are the open owner question FXQ-6 / OA-21 (docs/strategy/mig/final/LB-NEXT-DEPENDENCY-READINESS-2026-12-15.md row "FX rate sources"): classification approval and spot/estimated rate confirmation.</summary>
public enum FxQ6Action { ClassificationApprove = 1, SpotRateConfirm = 2, EstimatedRateConfirm = 3 }

/// <summary>Stable refusal codes of the seam.</summary>
public static class FxQ6Codes
{
    public const string ClassificationApprovalNotEnabled = "fx_classification_approval_not_enabled";
    public const string SpotConfirmationNotEnabled = "fx_spot_confirmation_not_enabled";
    public const string EstimatedConfirmationNotEnabled = "fx_estimated_confirmation_not_enabled";
}

/// <summary>
/// Whether the FXQ-6 permission code of an action is registered in the catalogue. The ONLY production implementation is <see cref="UnregisteredFxQ6CodeRegistry"/> (answers false for every action): until the owner answers FXQ-6 (OA-21: codes privileged and in no preset)
/// and Cloud registers the codes, classification approval and spot/estimated confirmation are REFUSED by design. The code for classification approval is named in the register (<see cref="FxQ6Permissions.ClassificationApprove"/>); the spot/estimated confirmation code is not named
/// anywhere, so none is invented here.
/// </summary>
public interface IFxQ6CodeRegistry
{
    bool IsRegistered(FxQ6Action action);
}

public static class FxQ6Permissions
{
    /// <summary>Named in the dependency-readiness record; NOT in the catalogue until FXQ-6 is answered.</summary>
    public const string ClassificationApprove = "company.fxclassification.approve";
}

public sealed class UnregisteredFxQ6CodeRegistry : IFxQ6CodeRegistry
{
    public static readonly UnregisteredFxQ6CodeRegistry Instance = new();
    public bool IsRegistered(FxQ6Action action) => false;
}

/// <summary>
/// The fail-closed gate every classification approval and every spot or estimated confirmation passes BEFORE any other rule or any write. Two independent conditions must both hold: the code is registered (registry) AND the caller holds it (the caller's own check).
/// A caller-supplied "holds permission" flag alone can never pass (the registry decides first); a registry that answers true alone can never pass (the caller must hold the code).
/// </summary>
public static class FxQ6Refusal
{
    /// <summary>Null when allowed; otherwise the stable refusal code.</summary>
    public static string? Check(IFxQ6CodeRegistry? registry, FxQ6Action action, bool callerHoldsCode)
    {
        var registered = registry is not null && registry.IsRegistered(action);
        if (registered && callerHoldsCode) return null;
        return CodeFor(action);
    }

    public static string CodeFor(FxQ6Action action) => action switch
    {
        FxQ6Action.ClassificationApprove => FxQ6Codes.ClassificationApprovalNotEnabled,
        FxQ6Action.SpotRateConfirm => FxQ6Codes.SpotConfirmationNotEnabled,
        FxQ6Action.EstimatedRateConfirm => FxQ6Codes.EstimatedConfirmationNotEnabled,
        _ => FxQ6Codes.ClassificationApprovalNotEnabled,   // an undefined action is refused like the strictest one
    };

    /// <summary>The Q6 action for confirming a rate of this kind, or null for a kind that is not FXQ-6 gated (closing uses the existing closing.approve code).</summary>
    public static FxQ6Action? ActionForConfirm(FxRateKind kind) => kind switch
    {
        FxRateKind.Spot => FxQ6Action.SpotRateConfirm,
        FxRateKind.Estimated => FxQ6Action.EstimatedRateConfirm,
        _ => null,
    };
}
