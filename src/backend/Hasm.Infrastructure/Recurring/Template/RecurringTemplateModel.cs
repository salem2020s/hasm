namespace Hasm.Infrastructure.Recurring.Template;

/// <summary>
/// The durable recurring template of migration 0079 candidate (docs/strategy/mig/final/company/0079_company_recurring_template.sql.candidate). INERT: no table is installed, nothing registers or runs it.
/// FROZEN after creation (0079 trigger: "the document type, the cycle rule and the time zone never change"): Id, DocumentType, Unit, Every, Start, TimeZoneId, CreatedBy, CreatedAtUtc.
/// MUTABLE (revision advances by one on every change): End, PayloadRef, the pause state (Paused with PausedAtUtc and PausedBy, all set or all null), UpdatedBy, UpdatedAtUtc. Never deleted (pause instead).
/// The model stores NO approval mode, NO retry flag, NO catch-up window and NO stale-claim value (0079 header, D-634 D4, D-637, D-663): those are engine/company configuration.
/// </summary>
public sealed record RecurringTemplate(
    Guid Id, string DocumentType, string PayloadRef, RecurrenceUnit Unit, int Every, DateOnly Start, DateOnly? End, string TimeZoneId,
    bool Paused, DateTimeOffset? PausedAtUtc, Guid? PausedBy, long Revision, Guid CreatedBy, DateTimeOffset CreatedAtUtc, Guid UpdatedBy, DateTimeOffset UpdatedAtUtc)
{
    public RecurrenceRule Rule => new(Unit, Every, Start, End);

    /// <summary>The value the run engine works with (the engine keeps pause as a value).</summary>
    public RecurringTemplateState ToState() => new(Id, Rule, TimeZoneId, Paused);

    /// <summary>The columns the 0079 UPDATE trigger forbids changing.</summary>
    public bool FrozenColumnsEqual(RecurringTemplate other) =>
        Id == other.Id && DocumentType == other.DocumentType && Unit == other.Unit && Every == other.Every && Start == other.Start && TimeZoneId == other.TimeZoneId
        && CreatedBy == other.CreatedBy && CreatedAtUtc == other.CreatedAtUtc;
}

/// <summary>A skipped cycle: separate insert-only record (0079 design A2), written once, never changed or deleted. Allowed while the template is paused (A3).</summary>
public sealed record RecurringSkip(Guid TemplateId, int CycleIndex, DateOnly CycleDate, string Reason, Guid SkippedBy, DateTimeOffset SkippedAtUtc);

/// <summary>The input of a create (the id, revision and stamps are set by the service/store, never by the client).</summary>
public sealed record RecurringTemplateRequest(string? DocumentType, string? PayloadRef, RecurrenceUnit Unit, int Every, DateOnly Start, DateOnly? End, string? TimeZoneId);

/// <summary>The input of a change of the MUTABLE columns only.</summary>
public sealed record RecurringTemplateChange(DateOnly? End, string? PayloadRef, bool ClearEnd = false);

/// <summary>Stable refusal codes of the template service and the guarded claim.</summary>
public static class RecurringTemplateCodes
{
    public const string NotEnabled = "recurring_templates_not_enabled";
    public const string NotFound = "recurring_template_not_found";
    public const string RevisionMismatch = "recurring_template_revision_mismatch";
    public const string AlreadyPaused = "recurring_template_already_paused";
    public const string NotPaused = "recurring_template_not_paused";
    /// <summary>0079 f_bb3eb383 / f_cec5ebd1: a paused template is not claimed, neither a new cycle nor a retry.</summary>
    public const string Paused = "recurring_template_paused";
    /// <summary>0079 f_bb3eb383: a skipped cycle is not claimed.</summary>
    public const string CycleSkipped = "recurring_cycle_skipped";
    /// <summary>0079 f_9c9bd4a9: a cycle that has a run (claimed, produced or failed) cannot be skipped.</summary>
    public const string CycleHasRun = "recurring_cycle_has_run";
    public const string CycleAlreadySkipped = "recurring_cycle_already_skipped";
    public const string CycleOutOfRange = "recurring_cycle_out_of_range";
    public const string RunNotFound = "recurring_run_not_found";
    public const string RunNotFailed = "recurring_run_not_failed";
    public const string DuplicateTemplate = "recurring_template_duplicate";
    public const string FrozenColumn = "recurring_template_frozen_column";
}
