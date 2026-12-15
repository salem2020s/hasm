using System.Text.RegularExpressions;
using Hasm.Infrastructure.CompanyConfiguration;

namespace Hasm.Infrastructure.Recurring.Template;

/// <summary>
/// Field rules copied from the 0079 candidate CHECK constraints (k_c20a701b, k_3140cc1b) and the skip CHECK (k_a73c4c94); nothing is added except that the time zone must resolve on this host (the run engine fails closed on an unknown zone, so a template that
/// could never run is refused at creation). The catch-up window is company configuration (D-634 D4 / D-637: default 0 days, configurable up to 31), not a template column.
/// </summary>
public static partial class RecurringTemplateValidator
{
    public const int MaxPayloadRef = 200, MaxTimeZone = 64, MaxReason = 200, MaxEvery = 366, MaxCatchUpWindowDays = 31;

    [GeneratedRegex("^[a-z][a-z0-9_]{0,63}$")] private static partial Regex DocumentTypePattern();

    private static bool Trimmed(string? s, int max) => s is not null && s == s.Trim() && s.Length >= 1 && s.Length <= max;

    public static IReadOnlyList<FieldError> Validate(RecurringTemplateRequest? r)
    {
        var e = new List<FieldError>();
        if (r is null) { e.Add(new("body", "required")); return e; }
        if (r.DocumentType is null || !DocumentTypePattern().IsMatch(r.DocumentType)) e.Add(new("documentType", "invalid"));
        if (!Trimmed(r.PayloadRef, MaxPayloadRef)) e.Add(new("payloadRef", "invalid"));
        if (!Enum.IsDefined(r.Unit)) e.Add(new("unit", "invalid"));
        if (r.Every is < 1 or > MaxEvery) e.Add(new("every", "invalid"));
        if (r.End is { } end && end < r.Start) e.Add(new("end", "before_start"));
        if (!Trimmed(r.TimeZoneId, MaxTimeZone)) e.Add(new("timeZoneId", "invalid"));
        else if (RecurringRunEngine.CompanyLocalDate(DateTimeOffset.UnixEpoch, r.TimeZoneId!) is null) e.Add(new("timeZoneId", "unknown"));
        return e;
    }

    public static IReadOnlyList<FieldError> ValidateChange(RecurringTemplate current, RecurringTemplateChange? c)
    {
        var e = new List<FieldError>();
        if (c is null) { e.Add(new("body", "required")); return e; }
        if (c.PayloadRef is not null && !Trimmed(c.PayloadRef, MaxPayloadRef)) e.Add(new("payloadRef", "invalid"));
        if (c.ClearEnd && c.End is not null) e.Add(new("end", "conflicts_with_clear"));
        if (c.End is { } end && end < current.Start) e.Add(new("end", "before_start"));
        return e;
    }

    /// <summary>Skip reason: trimmed, 1..200 (0079 k_a73c4c94); the cycle index is not negative.</summary>
    public static IReadOnlyList<FieldError> ValidateSkip(int cycleIndex, string? reason)
    {
        var e = new List<FieldError>();
        if (cycleIndex < 0) e.Add(new("cycleIndex", "invalid"));
        if (!Trimmed(reason, MaxReason)) e.Add(new("reason", "invalid"));
        return e;
    }

    /// <summary>Company catch-up window in days: 0 (default) to 31 (D-637).</summary>
    public static bool CatchUpWindowValid(int days) => days is >= 0 and <= MaxCatchUpWindowDays;

    /// <summary>The engine policy for a company-configured window; null when the window is outside 0..31 (fail closed: the caller keeps the default policy).</summary>
    public static RecurringRunPolicy? PolicyForWindow(int days) => CatchUpWindowValid(days) ? new RecurringRunPolicy(CatchUpWindowDays: days) : null;

    /// <summary>The pause shape of k_3140cc1b: paused with time and actor, or not paused with neither.</summary>
    public static bool PauseShapeValid(RecurringTemplate t) =>
        (t.Paused && t.PausedAtUtc is not null && t.PausedBy is not null) || (!t.Paused && t.PausedAtUtc is null && t.PausedBy is null);
}
