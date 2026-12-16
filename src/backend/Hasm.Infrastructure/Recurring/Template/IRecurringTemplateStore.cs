using Hasm.Infrastructure.CompanyConfiguration;

namespace Hasm.Infrastructure.Recurring.Template;

/// <summary>
/// Work done while ONE template is locked (0079: the claim takes the template row FOR SHARE, a skip takes it FOR NO KEY UPDATE, so a claim and a skip of the same template are serialised).
/// An exception thrown by the work must undo everything the unit wrote.
/// </summary>
public interface IRecurringTemplateUnit
{
    DateTimeOffset NowUtc { get; }
    /// <summary>Null when the template does not exist.</summary>
    Task<RecurringTemplate?> GetAsync(CancellationToken ct);
    Task<bool> IsSkippedAsync(int cycleIndex, CancellationToken ct);
    /// <summary>Insert-only; false when the cycle is already skipped (primary key (template, cycle)).</summary>
    Task<bool> AddSkipAsync(RecurringSkip skip, CancellationToken ct);
    /// <summary>
    /// N-3: the same compare-and-set as <see cref="IRecurringTemplateStore.ReplaceAsync"/> but INSIDE the held template lock (same transaction), so a boundary check made through this unit and the replace are atomic.
    /// Same failures and same <see cref="RecurringTemplateRuleViolationException"/> rules; rolled back with the unit when the work throws.
    /// </summary>
    Task<ConfigResult<RecurringTemplate>> ReplaceAsync(RecurringTemplate next, long expectedRevision, CancellationToken ct);
}

/// <summary>
/// Template store port (T-PRT-002). INERT: the SQL implementation on 0079 is PENDING-CLOUD (N1-T3); the in-memory fake mirrors the 0079 triggers.
/// </summary>
public interface IRecurringTemplateStore
{
    /// <summary>False when the id already exists. Throws <see cref="RecurringTemplateRuleViolationException"/> for a row the 0079 CHECK/INSERT trigger would refuse.</summary>
    Task<bool> InsertAsync(RecurringTemplate template, CancellationToken ct);
    Task<RecurringTemplate?> GetAsync(Guid id, CancellationToken ct);
    Task<IReadOnlyList<RecurringTemplate>> ListAsync(CancellationToken ct);
    /// <summary>
    /// Compare-and-set on the revision: replaces the row when its stored revision is <paramref name="expectedRevision"/> and <paramref name="next"/> carries revision + 1. Fails with
    /// <see cref="RecurringTemplateCodes.NotFound"/> or <see cref="RecurringTemplateCodes.RevisionMismatch"/> (with the current revision); throws <see cref="RecurringTemplateRuleViolationException"/> when a frozen column changed (0079 UPDATE trigger).
    /// </summary>
    Task<ConfigResult<RecurringTemplate>> ReplaceAsync(RecurringTemplate next, long expectedRevision, CancellationToken ct);
    /// <summary>Opens a unit that holds the template lock (also for an unknown id: the unit then sees no template). Exceptions roll the unit back.</summary>
    Task<T> WithTemplateLockAsync<T>(Guid templateId, Func<IRecurringTemplateUnit, Task<T>> work, CancellationToken ct);
    Task<IReadOnlyList<RecurringSkip>> ListSkipsAsync(Guid templateId, CancellationToken ct);
    /// <summary>Always refused: templates are never deleted, pause instead (0079 f_86f61b90).</summary>
    Task DeleteAsync(Guid id, CancellationToken ct);
}

/// <summary>A write the 0079 candidate's CHECK constraint or trigger would refuse (the database raises an exception; the fake throws this one).</summary>
public sealed class RecurringTemplateRuleViolationException(string rule) : InvalidOperationException(rule)
{
    public string Rule { get; } = rule;
}

/// <summary>Rule names of the 0079 template guard.</summary>
public static class RecurringTemplateRules
{
    public const string StartsAtRevisionOne = "starts_at_revision_1";
    public const string FrozenColumns = "document_type_cycle_rule_time_zone_never_change";
    public const string RevisionAdvancesByOne = "revision_advances_by_one";
    public const string NeverDeleted = "never_deleted";
    public const string CheckConstraint = "row_check_constraint";
    public const string PauseShape = "pause_shape_check";
    public const string SkipUnknownTemplate = "skip_on_existing_template_only";
    public const string SkipWritten = "skip_written_once";
}
