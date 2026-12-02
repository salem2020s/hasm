namespace Hasm.Infrastructure.CommercialAccounting;

/// <summary>
/// The COGS clearing composition flag (Phase 3.13 S4d3-5a, plan `docs/PHASE-3.13-S4D3-5-IMPLEMENTATION-PLAN.md` fact 9 and L5). A plain configuration object: it defaults to FALSE and is wired to NOTHING in this slice (no service, no DI, no posting reads it).
/// Later slices read it; production composition keeps it false until the activation slice (S4d-8). A test pins <see cref="Production"/> to false and scans that no production source enables it.
/// </summary>
public sealed record CommercialClearingOptions(bool ClearingEnabled = false)
{
    /// <summary>The production value. FALSE: no differing COGS account is selected, no clearing is posted.</summary>
    public static CommercialClearingOptions Production { get; } = new();
}
