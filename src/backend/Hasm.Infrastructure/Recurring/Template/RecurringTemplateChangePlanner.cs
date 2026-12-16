namespace Hasm.Infrastructure.Recurring.Template;

/// <summary>Own input record (no dependency on the template model types). Null = field not edited.</summary>
public sealed record RecurringTemplateEditProposal(
    string? DocumentType = null, RecurrenceUnit? Unit = null, int? Every = null, DateOnly? Start = null, string? TimeZoneId = null,
    DateOnly? End = null, bool EditsEnd = false, string? PayloadRef = null);

public sealed record RecurringTemplateChangePlan(bool Allowed, int? AppliesFromCycle, IReadOnlyList<string> RefusedFrozenFields, IReadOnlyList<string> AppliedFields);

/// <summary>
/// B2-REC-6: pure planner. 0079: the document type, unit, every, start and time zone never change after creation (RecurringTemplateCodes.FrozenColumn); only End and PayloadRef are mutable.
/// A mutable edit applies from the next unclaimed cycle (highest claimed + 1; cycle 0 when none is claimed); claimed cycles are never rewritten.
/// </summary>
public static class RecurringTemplateChangePlanner
{
    public const string FrozenCode = RecurringTemplateCodes.FrozenColumn;
    public static string FieldCode(string field) => FrozenCode + ":" + field;

    public static RecurringTemplateChangePlan Plan(int? highestClaimedCycle, RecurringTemplateEditProposal edit)
    {
        ArgumentNullException.ThrowIfNull(edit);
        if (highestClaimedCycle < 0) throw new ArgumentOutOfRangeException(nameof(highestClaimedCycle));
        var refused = new List<string>();
        if (edit.DocumentType is not null) refused.Add("documentType");
        if (edit.Unit is not null) refused.Add("unit");
        if (edit.Every is not null) refused.Add("every");
        if (edit.Start is not null) refused.Add("start");
        if (edit.TimeZoneId is not null) refused.Add("timeZoneId");
        var applied = new List<string>();
        if (edit.EditsEnd) applied.Add("end");
        if (edit.PayloadRef is not null) applied.Add("payloadRef");
        var from = highestClaimedCycle is { } h ? h + 1 : 0;
        return refused.Count > 0
            ? new(false, null, refused, [])
            : new(true, applied.Count == 0 ? null : from, [], applied);
    }
}
