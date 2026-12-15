using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Hasm.Infrastructure.Recurring.Template;

namespace Hasm.Infrastructure.Recurring.Cycle;

/// <summary>
/// B2-REC-1: immutable snapshot of the template content a claimed cycle was generated from (SRS 12: a template change never alters earlier documents).
/// Canonical text = fixed property order, invariant culture, JSON-escaped strings; Sha256 is the lower-case hex hash of its UTF-8 bytes. Pure, no store.
/// </summary>
public sealed record RecurringCycleSnapshot(
    Guid TemplateId, int CycleIndex, long TemplateRevision, string DocumentType, string PayloadRef, RecurrenceUnit Unit, int Every,
    DateOnly Start, DateOnly? End, string TimeZoneId, string CanonicalText, string Sha256)
{
    public const string InvalidTemplate = "recurring_snapshot_template_invalid";
    public const string InvalidCycle = "recurring_snapshot_cycle_invalid";
    public const string InvalidContent = "recurring_snapshot_content_invalid";

    /// <summary>Builds the snapshot of <paramref name="t"/> for a cycle; refuses with a stable code (as <see cref="ArgumentException.Message"/>) on empty identity or content.</summary>
    public static RecurringCycleSnapshot Create(RecurringTemplate t, int cycleIndex)
    {
        ArgumentNullException.ThrowIfNull(t);
        return Create(t.Id, cycleIndex, t.Revision, t.DocumentType, t.PayloadRef, t.Unit, t.Every, t.Start, t.End, t.TimeZoneId);
    }

    public static RecurringCycleSnapshot Create(Guid templateId, int cycleIndex, long templateRevision, string? documentType, string? payloadRef, RecurrenceUnit unit, int every, DateOnly start, DateOnly? end, string? timeZoneId)
    {
        if (templateId == Guid.Empty) throw new ArgumentException(InvalidTemplate, nameof(templateId));
        if (cycleIndex < 0) throw new ArgumentException(InvalidCycle, nameof(cycleIndex));
        if (string.IsNullOrWhiteSpace(documentType) || string.IsNullOrWhiteSpace(payloadRef) || string.IsNullOrWhiteSpace(timeZoneId) || every < 1)
            throw new ArgumentException(InvalidContent, nameof(documentType));
        var text = Canonical(templateId, cycleIndex, templateRevision, documentType, payloadRef, unit, every, start, end, timeZoneId);
        var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
        return new(templateId, cycleIndex, templateRevision, documentType, payloadRef, unit, every, start, end, timeZoneId, text, hash);
    }

    private static readonly System.Text.Json.JsonSerializerOptions Opt = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private static string Q(string s) => System.Text.Json.JsonSerializer.Serialize(s, Opt);

    private static string Canonical(Guid id, int cycle, long rev, string type, string payload, RecurrenceUnit unit, int every, DateOnly start, DateOnly? end, string tz) =>
        "{" + $"\"cycleIndex\":{cycle.ToString(CultureInfo.InvariantCulture)},\"documentType\":{Q(type)},\"end\":{(end is { } e ? Q(e.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)) : "null")}," +
        $"\"every\":{every.ToString(CultureInfo.InvariantCulture)},\"payloadRef\":{Q(payload)},\"start\":{Q(start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))}," +
        $"\"templateId\":{Q(id.ToString("D"))},\"templateRevision\":{rev.ToString(CultureInfo.InvariantCulture)},\"timeZoneId\":{Q(tz)},\"unit\":{((int)unit).ToString(CultureInfo.InvariantCulture)}" + "}";
}
