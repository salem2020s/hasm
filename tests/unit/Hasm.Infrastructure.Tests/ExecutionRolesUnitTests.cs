using Hasm.Infrastructure.Commercial;
using Hasm.Infrastructure.CompanyDatabase;

namespace Hasm.Infrastructure.Tests;

/// <summary>Phase 3.13 S3h sub-slice 1 (D-303): registry roles, mode rule and composition validation (F-5). No database.</summary>
public class ExecutionRolesUnitTests
{
    private sealed class Effect(string type) : ICommercialPhysicalEffect
    {
        public string DocType => type;
        public Task<PhysicalEffectResult> ApplyAsync(CompanyAuditedWork work, CommercialDocumentView document, Guid approver, CancellationToken ct = default) => Task.FromResult(PhysicalEffectResult.None);
    }

    private static CommercialDocumentTypeRegistry Reg(params (string, PhysicalRole)[] roles) =>
        new(["quote", "invoice", "delivery", "return"], null, null, roles.Concat(new[] { "quote", "invoice", "delivery", "return" }.Where(t => roles.All(r => r.Item1 != t)).Select(t => (t, PhysicalRole.None))));   // every registered type declares its role (F-5, D-274 (7))

    private static CommercialPhysicalEffectRegistry Effects(params string[] types) => new(types.Select(t => (ICommercialPhysicalEffect)new Effect(t)));

    [Fact]
    public void A_type_without_a_declared_role_and_an_unregistered_type_are_role_0()
    {
        var reg = Reg(("invoice", PhysicalRole.ExecutesInDirectMode));
        Assert.Equal(PhysicalRole.None, reg.RoleOf("quote"));
        Assert.Equal(PhysicalRole.None, reg.RoleOf("ghost"));
        Assert.Equal(PhysicalRole.ExecutesInDirectMode, reg.RoleOf("invoice"));
        Assert.Equal(PhysicalRole.None, new CommercialDocumentTypeRegistry(["a"]).RoleOf("a"));   // the production registry shape: no role anywhere
        Assert.Empty(new CommercialDocumentTypeRegistry(["a"]).Roles);
        Assert.Equal(["role_not_declared:a"], CommercialComposition.Validate(new CommercialDocumentTypeRegistry(["a"]), Effects()));   // ... but the composition refuses the omission
    }

    [Fact]
    public void A_role_declared_for_an_unregistered_type_is_ignored_by_the_lookup_and_reported_by_the_validation()
    {
        var reg = Reg(("ghost", PhysicalRole.ExecutesAlways));
        Assert.Equal(PhysicalRole.None, reg.RoleOf("ghost"));
        Assert.Contains("role_for_unregistered_type:ghost", CommercialComposition.Validate(reg, Effects()));
    }

    [Fact]
    public void A_type_declared_twice_with_different_roles_is_role_0_and_reported_while_the_same_role_twice_is_harmless()
    {
        var reg = Reg(("invoice", PhysicalRole.ExecutesInDirectMode), ("invoice", PhysicalRole.ExecutesAlways));
        Assert.Equal(PhysicalRole.None, reg.RoleOf("invoice"));   // fail closed: never executing
        Assert.Contains("role_declared_twice:invoice", CommercialComposition.Validate(reg, Effects("invoice")));
        var same = Reg(("invoice", PhysicalRole.ExecutesInDirectMode), ("invoice", PhysicalRole.ExecutesInDirectMode));
        Assert.Equal(PhysicalRole.ExecutesInDirectMode, same.RoleOf("invoice"));
        Assert.Empty(CommercialComposition.Validate(same, Effects("invoice")));
    }

    [Fact]
    public void A_role_outside_the_four_values_is_reported()
    {
        var reg = Reg(("invoice", (PhysicalRole)9));
        Assert.Contains("role_out_of_range:invoice", CommercialComposition.Validate(reg, Effects()));
    }

    [Fact]
    public void Only_the_always_executing_role_forces_the_separate_mode()
    {
        var reg = Reg(("invoice", PhysicalRole.ExecutesInDirectMode), ("delivery", PhysicalRole.ExecutesAlways), ("return", PhysicalRole.Return));
        Assert.False(reg.IsModeAllowed("delivery", CommercialMode.Direct));
        Assert.True(reg.IsModeAllowed("delivery", CommercialMode.Separate));
        foreach (var t in new[] { "invoice", "return", "quote", "ghost" })
            foreach (var m in new[] { CommercialMode.Direct, CommercialMode.Separate }) Assert.True(reg.IsModeAllowed(t, m), $"{t} {m}");
    }

    [Theory]
    [InlineData(PhysicalRole.None, CommercialMode.Direct, false)]
    [InlineData(PhysicalRole.None, CommercialMode.Separate, false)]
    [InlineData(PhysicalRole.ExecutesInDirectMode, CommercialMode.Direct, true)]
    [InlineData(PhysicalRole.ExecutesInDirectMode, CommercialMode.Separate, false)]
    [InlineData(PhysicalRole.ExecutesAlways, CommercialMode.Direct, true)]   // never reachable (role 2 is separate mode only: CHECK and mode rule); the definition matches the SQL guard
    [InlineData(PhysicalRole.ExecutesAlways, CommercialMode.Separate, true)]
    [InlineData(PhysicalRole.Return, CommercialMode.Direct, false)]
    [InlineData(PhysicalRole.Return, CommercialMode.Separate, false)]
    public void The_executing_definition_is_the_one_of_the_database_guards(PhysicalRole role, CommercialMode mode, bool executing) =>
        Assert.Equal(executing, PhysicalRoles.IsExecuting(role, mode));

    [Fact]
    public void The_composition_is_valid_when_every_executing_type_has_its_effect_and_every_effect_has_an_executing_type()
    {
        var reg = Reg(("invoice", PhysicalRole.ExecutesInDirectMode), ("delivery", PhysicalRole.ExecutesAlways), ("return", PhysicalRole.Return));
        Assert.Empty(CommercialComposition.Validate(reg, Effects("invoice", "delivery", "return")));
        CommercialComposition.AssertValid(reg, Effects("invoice", "delivery", "return"));
    }

    [Theory]
    [InlineData("invoice", "executing_role_without_effect:invoice")]
    [InlineData("delivery", "executing_role_without_effect:delivery")]
    [InlineData("return", "return_role_without_effect:return")]
    public void F5_an_executing_or_return_role_without_its_effect_refuses_the_composition(string missing, string problem)
    {
        var reg = Reg(("invoice", PhysicalRole.ExecutesInDirectMode), ("delivery", PhysicalRole.ExecutesAlways), ("return", PhysicalRole.Return));
        var effects = Effects(new[] { "invoice", "delivery", "return" }.Where(t => t != missing).ToArray());
        Assert.Equal([problem], CommercialComposition.Validate(reg, effects));
        var ex = Assert.Throws<CommercialCompositionException>(() => CommercialComposition.AssertValid(reg, effects));
        Assert.Equal([problem], ex.Problems);
        Assert.Contains(problem, ex.Message);
    }

    [Fact]
    public void An_effect_for_a_role_0_type_the_role_0_event_gap_and_an_effect_for_an_unregistered_type_refuse_the_composition()
    {
        var reg = Reg(("invoice", PhysicalRole.ExecutesInDirectMode));
        var problems = CommercialComposition.Validate(reg, Effects("invoice", "quote", "ghost"));
        Assert.Equal(["effect_for_role_0_type:quote", "effect_for_unregistered_type:ghost"], problems.Order(StringComparer.Ordinal).ToList());
    }

    [Fact]
    public void The_production_composition_is_valid_one_role_0_type_and_no_effect_and_every_problem_is_reported_at_once()
    {
        Assert.Empty(CommercialComposition.Validate(new CommercialDocumentTypeRegistry(["purchase_order"], null, null, [("purchase_order", PhysicalRole.None)]), new CommercialPhysicalEffectRegistry([])));
        var bad = Reg(("invoice", PhysicalRole.ExecutesInDirectMode), ("delivery", PhysicalRole.ExecutesAlways));
        Assert.Equal(2, CommercialComposition.Validate(bad, Effects()).Count);
    }

    [Fact]
    public void Sources_are_canonical_only_when_present_so_a_document_without_sources_keeps_its_hashes()
    {
        var doc = Guid.Parse("00000000-0000-0000-0000-0000000000aa");
        var item = Guid.NewGuid(); var unit = Guid.NewGuid();
        CommercialDocumentService.SourceTargetLine L(params LineSourceView[] s) => new(item, unit, 5m, s);
        Assert.Equal("", CommercialDocumentService.SourcesCanonical([L(), L()]));
        var a = CommercialDocumentService.SourcesCanonical([L(new LineSourceView(doc, 2, CommercialLinkKind.Fulfils, 1.5m), new LineSourceView(doc, 1, CommercialLinkKind.Fulfils, 2m))]);
        var b = CommercialDocumentService.SourcesCanonical([L(new LineSourceView(doc, 1, CommercialLinkKind.Fulfils, 2m), new LineSourceView(doc, 2, CommercialLinkKind.Fulfils, 1.5m))]);
        Assert.Equal(a, b);   // order independent
        Assert.NotEqual(a, CommercialDocumentService.SourcesCanonical([L(new LineSourceView(doc, 1, CommercialLinkKind.Fulfils, 2m), new LineSourceView(doc, 2, CommercialLinkKind.Fulfils, 1.6m))]));
        Assert.NotEqual(a, CommercialDocumentService.SourcesCanonical([L(new LineSourceView(doc, 1, CommercialLinkKind.Invoices, 2m), new LineSourceView(doc, 2, CommercialLinkKind.Fulfils, 1.5m))]));
    }
}
