using Hasm.Infrastructure.Access;

namespace Hasm.Infrastructure.Inbox;

/// <summary>
/// One approval item of the Notification Center (D-576, docs/PHASE-NOTIFICATION-CENTER.md). DERIVED from the source's own records on every request (NC stores nothing); carries only fields the source's own list or detail
/// endpoint already returns to the same caller (FR-NC-2): the type, number, date, branch, the amount where the source shows it, the requester, the time of the last state change, the open stage and the revision the
/// source's decision route needs as If-Match. <see cref="Note"/> is the source's stored rejection note (my requests only).
/// </summary>
/// <param name="Source">Stable source key (<see cref="InboxSources"/>).</param>
/// <param name="Kind">The source's own document kind (journal type, commercial document type, stock document type, voucher kind, ...).</param>
/// <param name="State"><c>pending</c>, <c>approved</c> or <c>rejected</c>.</param>
/// <param name="Link">Stable in-app deep link; opening it re-runs the source's authorization (FR-NC-11).</param>
public sealed record InboxItem(string Source, Guid Id, string Kind, string State, string? Number, string? DocumentDate, Guid? BranchId, string? Amount, string? Currency,
    Guid? RequestedBy, DateTimeOffset AtUtc, int? Stage, string? Note, long Revision, string Link);

/// <summary>One operational alert (FR-NC-9): derived from existing state (low stock now). <see cref="Key"/> identifies the alert within its source; <see cref="Fields"/> are the source list's own fields, invariant text.</summary>
public sealed record InboxAlert(string Source, string Key, string Link, IReadOnlyDictionary<string, string?> Fields);

/// <summary>The answer of one source: its items, and whether the bounded scan stopped before the end (<see cref="Truncated"/>; the counts are then lower bounds).</summary>
public sealed record InboxSourceResult<T>(IReadOnlyList<T> Items, bool Truncated)
{
    public static readonly InboxSourceResult<T> Empty = new([], false);
}

/// <summary>
/// An approval source of the inbox (S1). An adapter lists the source's pending items through the source's own permission-scoped list and keeps an item only when the source's OWN decision-eligibility check (the
/// <c>DecisionRefusalAsync</c> of its management service, shared with the decide path) accepts the caller (FR-NC-1, SR-NC-4). "My requests" are items the caller created or submitted, read through the same
/// permission-scoped list (FR-NC-4). An adapter never decides anything, never writes and adds no route (FR-NC-3).
/// </summary>
public interface IApprovalInboxSource
{
    string Key { get; }
    Task<InboxSourceResult<InboxItem>> WaitingForAsync(Guid userId, Guid companyId, EffectivePermissions permissions, CancellationToken ct);
    Task<InboxSourceResult<InboxItem>> RequestedByAsync(Guid userId, Guid companyId, EffectivePermissions permissions, DateTimeOffset decidedSinceUtc, CancellationToken ct);
}

/// <summary>An operational alert source (S3; later phases register theirs: cheque due 3.19, due dates 3.17, recurring failures 3.21).</summary>
public interface IInboxAlertSource
{
    string Key { get; }
    Task<InboxSourceResult<InboxAlert>> AlertsAsync(Guid userId, Guid companyId, EffectivePermissions permissions, CancellationToken ct);
}

/// <summary>Stable source keys (part of the published API contract, docs/api-contracts/notification-center.md).</summary>
public static class InboxSources
{
    public const string Journal = "journal";
    public const string Commercial = "commercial";
    public const string StockDocument = "stock_document";
    public const string Stocktake = "stocktake";
    public const string CashVoucher = "cash_voucher";
    public const string CashTransfer = "cash_transfer";
    public const string FiscalReopen = "fiscal_reopen";
    public const string Import = "import";
    public const string FlowMode = "flow_mode";
    public const string CommercialAccounting = "commercial_accounting";
    public const string RetentionPolicy = "retention_policy";
    public const string LowStock = "low_stock";
    public const string Cheque = "cheque_due";
    public const string ReceivableDue = "receivable_due";
}

/// <summary>Bounds of the derived inbox (SR-NC-8, R2). Configurable defaults recorded under D-576; no accounting effect.</summary>
public static class InboxLimits
{
    /// <summary>At most this many candidate records are examined per source and list; beyond it the source reports <c>truncated</c> (counts become lower bounds) instead of scanning without bound.</summary>
    public const int ScanPerSource = 200;
    /// <summary>"My requests" shows decided (approved or rejected) items of the last this-many days; pending items are always shown.</summary>
    public const int MyRequestsDays = 30;
    /// <summary>Sources whose list rows carry no author (stock documents, stocktakes) read at most this many details per status for "my requests" (review M-2); beyond it the source is reported truncated.</summary>
    public const int DetailReadsPerList = 50;
    /// <summary>One source may take at most this long per request; a slower source is reported <c>unavailable</c> (fail closed, never guessed).</summary>
    public static readonly TimeSpan SourceTimeout = TimeSpan.FromSeconds(10);
}

/// <summary>The categories of the summary and of the mute preference.</summary>
public static class InboxCategories
{
    public const string Approvals = "approvals";
    public const string MyRequests = "myRequests";
    public const string Alerts = "alerts";
    public static readonly IReadOnlyList<string> All = [Approvals, MyRequests, Alerts];
}
