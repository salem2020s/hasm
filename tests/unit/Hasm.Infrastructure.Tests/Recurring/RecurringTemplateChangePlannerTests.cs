using Hasm.Infrastructure.Recurring;
using Hasm.Infrastructure.Recurring.Template;

namespace Hasm.Infrastructure.Tests.Recurring;

public class RecurringTemplateChangePlannerTests
{
    [Fact] public void Payload_edit_applies_from_highest_claimed_plus_one() { var p = RecurringTemplateChangePlanner.Plan(4, new(PayloadRef: "x")); Assert.True(p.Allowed); Assert.Equal(5, p.AppliesFromCycle); }
    [Fact] public void No_claimed_cycles_applies_from_zero() { Assert.Equal(0, RecurringTemplateChangePlanner.Plan(null, new(PayloadRef: "x")).AppliesFromCycle); }
    [Fact] public void Boundary_mutation_proof_claimed_zero_gives_one() { Assert.Equal(1, RecurringTemplateChangePlanner.Plan(0, new(PayloadRef: "x")).AppliesFromCycle); Assert.NotEqual(0, RecurringTemplateChangePlanner.Plan(0, new(PayloadRef: "x")).AppliesFromCycle); }
    [Fact] public void End_edit_is_mutable() { var p = RecurringTemplateChangePlanner.Plan(2, new(EditsEnd: true, End: new DateOnly(2027, 1, 1))); Assert.True(p.Allowed); Assert.Equal(["end"], p.AppliedFields); }
    [Fact] public void End_cleared_is_an_edit() { Assert.True(RecurringTemplateChangePlanner.Plan(2, new(EditsEnd: true, End: null)).Allowed); }
    [Fact] public void Document_type_frozen() { Assert.Equal(["documentType"], RecurringTemplateChangePlanner.Plan(null, new(DocumentType: "Quote")).RefusedFrozenFields); }
    [Fact] public void Unit_frozen() { Assert.Contains("unit", RecurringTemplateChangePlanner.Plan(1, new(Unit: RecurrenceUnit.Day)).RefusedFrozenFields); }
    [Fact] public void Every_start_zone_frozen() { var p = RecurringTemplateChangePlanner.Plan(1, new(Every: 2, Start: new DateOnly(2026, 1, 1), TimeZoneId: "UTC")); Assert.Equal(["every", "start", "timeZoneId"], p.RefusedFrozenFields); Assert.False(p.Allowed); Assert.Null(p.AppliesFromCycle); }
    [Fact] public void Frozen_refusal_blocks_mixed_edit_entirely() { var p = RecurringTemplateChangePlanner.Plan(1, new(PayloadRef: "x", Unit: RecurrenceUnit.Week)); Assert.False(p.Allowed); Assert.Empty(p.AppliedFields); }
    [Fact] public void Empty_edit_changes_nothing() { var p = RecurringTemplateChangePlanner.Plan(3, new()); Assert.True(p.Allowed); Assert.Null(p.AppliesFromCycle); }
    [Fact] public void Per_field_code_is_stable() { Assert.Equal("recurring_template_frozen_column:unit", RecurringTemplateChangePlanner.FieldCode("unit")); }
    [Fact] public void Negative_claimed_refused() { Assert.Throws<ArgumentOutOfRangeException>(() => RecurringTemplateChangePlanner.Plan(-1, new())); }
}
