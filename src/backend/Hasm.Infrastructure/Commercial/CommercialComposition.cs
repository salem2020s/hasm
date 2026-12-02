using Hasm.Infrastructure.CommercialAccounting;

namespace Hasm.Infrastructure.Commercial;

/// <summary>
/// Composition validation of the commercial registries (Phase 3.13 S3h, D-272 F-5, design 6.2). A type that should execute must be registered WITH its physical effect, and an effect must belong to a type that declares an executing role;
/// otherwise a document approves silently with no movement (F-5) or a role-0 document moves stock (the role-0 event gap of D-274 (2), review L3). The application refuses to start on any problem (<see cref="Hasm.Infrastructure.Commercial.CommercialCompositionException"/>).
/// Production registers one type, <c>purchase_order</c>, declared explicitly as role 0, and no effect, so it is valid; no production type may declare a role other than 0 before the activation criteria (D-274 (7)) hold.
/// </summary>
public static class CommercialComposition
{
    /// <summary>Stable problem codes, each followed by the offending type name: <c>role_not_declared</c> (a registered type with no declaration, even role 0), <c>role_out_of_range</c>, <c>role_for_unregistered_type</c>, <c>role_declared_twice</c>, <c>executing_role_without_effect</c> (roles 1 and 2), <c>return_role_without_effect</c> (role 3),
    /// <c>effect_for_unregistered_type</c>, <c>effect_for_role_0_type</c>, <c>effect_declared_twice</c>.</summary>
    public static IReadOnlyList<string> Validate(ICommercialDocumentTypeRegistry types, ICommercialPhysicalEffectRegistry effects)
    {
        var problems = new List<string>();
        foreach (var g in types.Roles.GroupBy(r => r.DocType, StringComparer.Ordinal))
        {
            if (!types.Types.Contains(g.Key)) problems.Add($"role_for_unregistered_type:{g.Key}");
            if (g.Select(r => r.Role).Distinct().Count() > 1) problems.Add($"role_declared_twice:{g.Key}");
            foreach (var r in g) if (!Enum.IsDefined(r.Role)) problems.Add($"role_out_of_range:{g.Key}");
        }
        foreach (var type in types.Types.Order(StringComparer.Ordinal))
        {
            if (!types.Roles.Any(r => r.DocType == type)) problems.Add($"role_not_declared:{type}");   // D-274 (7): a registered type must declare its role (role 0 explicitly), never by omission
            var role = types.RoleOf(type);
            var hasEffect = effects.HasPhysicalEffect(type);
            if (role is PhysicalRole.ExecutesInDirectMode or PhysicalRole.ExecutesAlways && !hasEffect) problems.Add($"executing_role_without_effect:{type}");
            if (role == PhysicalRole.Return && !hasEffect) problems.Add($"return_role_without_effect:{type}");
            if (role == PhysicalRole.None && hasEffect) problems.Add($"effect_for_role_0_type:{type}");
        }
        foreach (var effectType in effects.PhysicalTypes)
            if (!types.Types.Contains(effectType)) problems.Add($"effect_for_unregistered_type:{effectType}");
        return problems;
    }

    /// <summary>
    /// The composition problems when an ACCOUNTING effect registry is supplied (Phase 3.13 S4d-4): the physical problems above, plus <c>accounting_effect_for_unregistered_type</c> and <c>accounting_effect_for_role_0_type</c> (an accounting effect needs a type that declares an executing or return role; a role-0 type
    /// never posts). A null registry adds nothing (the physical-only composition). The rule that an accounting effect also needs a physical effect for its type belongs to the activation slice S4d-8 (plan section 3), not to this one.
    /// </summary>
    public static IReadOnlyList<string> Validate(ICommercialDocumentTypeRegistry types, ICommercialPhysicalEffectRegistry effects, ICommercialAccountingEffectRegistry? accounting)
    {
        var problems = Validate(types, effects).ToList();
        if (accounting is null) return problems;
        foreach (var accountingType in accounting.AccountingTypes)
        {
            if (!types.Types.Contains(accountingType)) problems.Add($"accounting_effect_for_unregistered_type:{accountingType}");
            else if (types.RoleOf(accountingType) == PhysicalRole.None) problems.Add($"accounting_effect_for_role_0_type:{accountingType}");
        }
        return problems;
    }

    public static void AssertValid(ICommercialDocumentTypeRegistry types, ICommercialPhysicalEffectRegistry effects, ICommercialAccountingEffectRegistry? accounting)
    {
        var problems = Validate(types, effects, accounting);
        if (problems.Count > 0) throw new CommercialCompositionException(problems);
    }

    /// <summary>Throws <see cref="CommercialCompositionException"/> with every problem when the composition is inconsistent.</summary>
    public static void AssertValid(ICommercialDocumentTypeRegistry types, ICommercialPhysicalEffectRegistry effects)
    {
        var problems = Validate(types, effects);
        if (problems.Count > 0) throw new CommercialCompositionException(problems);
    }
}

public sealed class CommercialCompositionException(IReadOnlyList<string> problems) : InvalidOperationException("Invalid commercial composition: " + string.Join(", ", problems))
{
    public IReadOnlyList<string> Problems { get; } = problems;
}
