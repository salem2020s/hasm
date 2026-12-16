using Hasm.Infrastructure.Recurring;
using Hasm.Infrastructure.Recurring.Template;

namespace Hasm.Infrastructure.Tests.Recurring;

/// <summary>Validator rules copied from the 0079 CHECK constraints (document type pattern, payload 1..200 trimmed, every 1..366, end not before start, time zone 1..64 trimmed) plus the catch-up window 0..31 (D-637).</summary>
public class RecurringTemplateValidatorTests
{
    private static RecurringTemplateRequest Ok => new("sales_invoice", "p", RecurrenceUnit.Month, 1, new DateOnly(2026, 1, 1), null, "UTC");
    private static string[] Fields(RecurringTemplateRequest? r) => RecurringTemplateValidator.Validate(r).Select(f => f.Field).ToArray();

    [Fact] public void Valid_request_has_no_errors() => Assert.Empty(RecurringTemplateValidator.Validate(Ok));
    [Fact] public void Null_body() => Assert.Equal(["body"], Fields(null));

    [Theory]
    [InlineData("Sales")] [InlineData("1sales")] [InlineData("sales-invoice")] [InlineData("")] [InlineData("sales invoice")] [InlineData("_x")]
    public void Document_type_pattern_refuses(string t) => Assert.Equal(["documentType"], Fields(Ok with { DocumentType = t }));

    [Fact] public void Document_type_length_boundary()
    {
        Assert.Empty(Fields(Ok with { DocumentType = "a" + new string('b', 63) }));
        Assert.Equal(["documentType"], Fields(Ok with { DocumentType = "a" + new string('b', 64) }));
        Assert.Equal(["documentType"], Fields(Ok with { DocumentType = null }));
    }

    [Fact] public void Payload_reference_bounds_and_trim()
    {
        Assert.Empty(Fields(Ok with { PayloadRef = new string('x', 200) }));
        Assert.Equal(["payloadRef"], Fields(Ok with { PayloadRef = new string('x', 201) }));
        Assert.Equal(["payloadRef"], Fields(Ok with { PayloadRef = "" }));
        Assert.Equal(["payloadRef"], Fields(Ok with { PayloadRef = "x " }));
        Assert.Equal(["payloadRef"], Fields(Ok with { PayloadRef = null }));
    }

    [Theory]
    [InlineData(0, false)] [InlineData(1, true)] [InlineData(366, true)] [InlineData(367, false)] [InlineData(-1, false)]
    public void Every_boundaries(int every, bool ok) => Assert.Equal(ok, Fields(Ok with { Every = every }).Length == 0);

    [Fact] public void Unit_must_be_defined() { Assert.Equal(["unit"], Fields(Ok with { Unit = (RecurrenceUnit)0 })); Assert.Equal(["unit"], Fields(Ok with { Unit = (RecurrenceUnit)5 })); }

    [Fact] public void End_date_may_equal_start_not_precede_it()
    {
        Assert.Empty(Fields(Ok with { End = new DateOnly(2026, 1, 1) }));
        Assert.Equal(["end"], Fields(Ok with { End = new DateOnly(2025, 12, 31) }));
    }

    [Fact] public void Time_zone_must_be_trimmed_bounded_and_resolvable()
    {
        Assert.Equal(["timeZoneId"], Fields(Ok with { TimeZoneId = "" }));
        Assert.Equal(["timeZoneId"], Fields(Ok with { TimeZoneId = " UTC" }));
        Assert.Equal(["timeZoneId"], Fields(Ok with { TimeZoneId = new string('z', 65) }));
        Assert.Equal(["timeZoneId"], Fields(Ok with { TimeZoneId = "Not/AZone" }));
        Assert.Equal(["timeZoneId"], Fields(Ok with { TimeZoneId = null }));
    }

    [Fact] public void Several_errors_are_all_reported() => Assert.Equal(["documentType", "every"], Fields(Ok with { DocumentType = "X", Every = 0 }));

    [Fact] public void Change_validation_uses_the_frozen_start()
    {
        var t = new RecurringTemplate(Guid.NewGuid(), "sales_invoice", "p", RecurrenceUnit.Day, 1, new DateOnly(2026, 6, 1), null, "UTC", false, null, null, 1, Guid.NewGuid(), DateTimeOffset.UnixEpoch, Guid.NewGuid(), DateTimeOffset.UnixEpoch);
        Assert.Empty(RecurringTemplateValidator.ValidateChange(t, new RecurringTemplateChange(new DateOnly(2026, 6, 1), "q")));
        Assert.Single(RecurringTemplateValidator.ValidateChange(t, new RecurringTemplateChange(new DateOnly(2026, 5, 31), null)));
        Assert.Single(RecurringTemplateValidator.ValidateChange(t, new RecurringTemplateChange(null, " q")));
        Assert.Single(RecurringTemplateValidator.ValidateChange(t, null));
    }

    [Fact] public void Skip_reason_and_index()
    {
        Assert.Empty(RecurringTemplateValidator.ValidateSkip(0, new string('x', 200)));
        Assert.Single(RecurringTemplateValidator.ValidateSkip(0, new string('x', 201)));
        Assert.Single(RecurringTemplateValidator.ValidateSkip(-1, "x"));
        Assert.Single(RecurringTemplateValidator.ValidateSkip(0, null));
        Assert.Single(RecurringTemplateValidator.ValidateSkip(0, " x"));
    }

    [Theory]
    [InlineData(-1, false)] [InlineData(0, true)] [InlineData(31, true)] [InlineData(32, false)]
    public void Catch_up_window_is_zero_to_thirty_one(int days, bool ok)
    {
        Assert.Equal(ok, RecurringTemplateValidator.CatchUpWindowValid(days));
        Assert.Equal(ok, RecurringTemplateValidator.PolicyForWindow(days) is not null);
        if (ok) Assert.True(RecurringTemplateValidator.PolicyForWindow(days)!.IsValid);
    }
}
