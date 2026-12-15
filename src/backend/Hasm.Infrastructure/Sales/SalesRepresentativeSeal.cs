using Hasm.Infrastructure.Commercial;

namespace Hasm.Infrastructure.Sales;

/// <summary>The representative change being checked. Reference only: there is no commission or target field (Q-S6).</summary>
public sealed record SalesRepresentativeChange(CommercialStatus Status, Guid? Current, Guid? Proposed);

/// <summary>B2-SAL-5 (PHASE-3.16 Q-S6, answered A): the representative reference may change while Draft and is sealed from then on (fail closed for every other status). A null representative stays allowed. An unchanged value is never a violation.</summary>
public static class SalesRepresentativeSeal
{
    public const string Sealed = "sales_representative_sealed";

    public static string? Check(SalesRepresentativeChange c)
    {
        ArgumentNullException.ThrowIfNull(c);
        if (c.Current == c.Proposed) return null;
        return c.Status == CommercialStatus.Draft ? null : Sealed;
    }
}
